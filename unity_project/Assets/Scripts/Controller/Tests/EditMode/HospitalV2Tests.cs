using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Expedition.Hospital;
namespace Expedition.Tests
{
    public partial class HospitalV2Tests
    {
        // Fixed encounter seeds make the two no-hit routes replayable across reloads.
        static readonly Dictionary<int,(int seed,string actions)> route=new(){
            [1]=(13,"0:3 0:3 0:2 10:1 1:2 11:2 1:2"),
            [3]=(1464,"0:3 0:3 0:2 1:4 1:2 0:4 2:1 0:1 0:2 11:1"),
            [4]=(262,"0:2 0:4 1:3 1:1 1:3 0:1 10:3 0:4 1:1"),
            [5]=(286,"0:1 11:4 1:4 1:2 1:3 10:2 10:2"),
            [7]=(2619,"0:1 11:4 1:4 0:3 11:2 2:2 0:2"),
            [-7]=(1203,"1:4 0:2 1:3 0:1 0:1 0:3 2:3 10:2"),
            [-5]=(101,"0:1 0:3 1:2 1:3 1:2 0:2 0:4 0:2 11:3"),
            [-4]=(326,"0:1 0:4 1:4 1:2 1:2 0:3 2:3 0:3 1:3"),
            [-3]=(4819,"0:1 0:4 1:4 0:2 1:3 0:3 10:2"),
        };
        static HospitalCampaign Reload(HospitalCampaign g)=>JsonUtility.FromJson<HospitalCampaign>(JsonUtility.ToJson(g));
        static void Clear(HospitalCampaign g)
        {
            int count=0;
            while(g.state==ScreenState.Combat){
                Assert.Less(++count,90);
                if(g.Battle.window){g.StunDecision(false);continue;}
                if(g.Escorts.FirstOrDefault(x=>x.name=="小夏"&&x.hp<45) is Person patient&&g.Current.job==2&&g.Blocked(2)==""){
                    Assert.True(g.Act(2,patient.id));continue;
                }
                int k=new[]{8,0,1,3}.First(i=>g.Blocked(i)==""&&HospitalRules.Skill(g.Current.job,i).type is "hit" or "aim" or "pistol" or "close");
                Assert.IsTrue(g.Act(k,g.Targets(k).OrderBy(id=>g.Enemy(id).hp).First()));
            }
        }
        [TestCase(true,91)][TestCase(false,99)]
        public void Isolation(bool north,int infection)
        {
            var g=HospitalCampaign.Challenge(7);
            var path=north?new[]{1,2,3,4,11,5,12,6,7,8,1,0}:new[]{1,8,7,6,12,5,11,4,3,2,1,0};
            int actions=0;
            foreach(int room in path){
                if(route.TryGetValue(north||room==1?room:-room,out var script))g.trip.sites[room].fight.seed=script.seed;
                Assert.IsTrue(g.Travel(room),room.ToString());
                if(g.state==ScreenState.Combat){
                    foreach(string cmd in script.actions.Split(' ')){
                        if(g.Battle.window)g.StunDecision(false);
                        var input=cmd.Split(':').Select(int.Parse).ToArray();
                        int target=input[0]==4?g.trip.patient:g.Battle.foes.First(e=>e.pos==input[1]).id;
                        Assert.IsTrue(g.Act(input[0],target),room+" "+cmd);
                        if(++actions%3==0)g=Reload(g);
                    }
                    Assert.AreEqual(ScreenState.Map,g.state);
                }
                if(room==1||room==3){HospitalTripActions.Collect(g);g.Rescue();}
                if(room==5){Assert.True(g.trip.held);Assert.False(g.Here.searched);Assert.IsFalse(g.Adjacent(room).Contains(north?11:12));}
            }
            Assert.AreEqual(40,actions);Assert.AreEqual(98,g.Ally(g.trip.patient).inf);
            Assert.AreEqual(infection,g.Escorts.Single(u=>u.name=="小夏").inf);
            Assert.True(g.Has(Benefit.Tools)&&g.Has(Benefit.Recon));
            g.ReturnHome();Assert.True(g.flawless);Assert.AreEqual(5,g.trip.doses);
            Assert.AreEqual(19,g.trip.kills);Assert.AreEqual(12,g.trip.steps);
            Assert.AreEqual(1,HospitalCampaign.Challenge(8,Reload(g)).records.Count);
        }
        static HospitalCampaign RescueRoom(int infection=16)
        {
            var g=StartTrip();g.trip.sites[1].mobs="1";g.trip.sites[1].fight.seed=82;g.Travel(1);
            var e=g.Battle.foes.Single();
            e.held=1;e.aim=new Intent{kind="harm",move="撕咬",damage=10,infection=22,targets=new(){1}};
            g.roll=()=>50;g.Ally(1).inf=infection;g.Ally(1).hp=53;
            g.Battle.order=new(){4,e.id,1,3,2};
            return g;
        }
        [TestCase(16,false)][TestCase(16,true)][TestCase(78,false)][TestCase(78,true)]
        public void Rescue205(int infection,bool rescue)
        {
            var g=RescueRoom(infection);var e=g.Battle.foes.Single();var z=g.Ally(1);
            int k=rescue?6:1;
            var before=JsonUtility.ToJson(g);
            string preview=string.Join(" ",g.Preview(k,e.id));
            Assert.AreEqual(before,JsonUtility.ToJson(g));
            Assert.AreEqual(!rescue&&infection==78,preview.Contains("老周尸变"));
            UseSkill(g,k,e.id);
            Assert.AreEqual(!rescue&&infection==78,z.turned);
            if(z.turned){Assert.Zero(e.held);Assert.False(g.Battle.order.Contains(g.Battle.foes.Last().id));return;}
            Assert.AreEqual(rescue?4:1,e.held);
            Assert.AreEqual(rescue?53:40,z.hp);
            Assert.AreEqual(rescue,g.Blocked(8)!="");
            UseSkill(g,rescue?0:8,e.id);
            Assert.AreEqual(rescue?2:0,e.hp);
        }
        [Test] public void RescueLocksAndShield()
        {
            var g=RescueRoom();var e=g.Battle.foes.Single();e.shield=8;
            g.Battle.order=new(){4,3,2,e.id,1};
            UseSkill(g,6,e.id);Assert.AreEqual(24,e.hp);g=Reload(g);g.roll=()=>50;e=g.Battle.foes.Single();
            Assert.False(g.Act(6,e.id));Assert.True(e.aim.taken);Assert.AreEqual(4,e.held);
            UseSkill(g,9,e.id);Assert.Zero(e.held);Assert.AreEqual(4,e.aim.targets.Single());
            Assert.False(g.Act(6,e.id));UseSkill(g,4,4);
            Assert.AreEqual(65,g.Ally(4).hp);Assert.AreEqual(11,g.Ally(4).inf);
            Assert.AreEqual(80,g.Ally(2).hp);Assert.AreEqual(11,g.Ally(2).inf);
            g=RescueRoom();e=g.Battle.foes.Single();e.shield=8;
            UseSkill(g,9,e.id);Assert.AreEqual(8,e.shield);Assert.AreEqual(14,e.hp);
        }
        [Test] public void PushProtectionEndsOnCommit()
        {
            var g=RescueRoom();var e=g.Battle.foes.Single();
            e.aim=new Intent{kind="basic",move="扑抓",damage=5,infection=4,targets=new(){1}};
            g.Battle.order=new(){1,e.id,4};
            UseSkill(g,7,e.id);Assert.Zero(e.held);Assert.AreEqual(48,g.Ally(1).hp);
            Assert.AreEqual(20,g.Ally(1).inf);
            g=Reload(g);g.roll=()=>50;e=g.Battle.foes.Single();g.Battle.order=new(){1,e.id,4};
            g.Preview(3,e.id);Assert.True(g.Guard(g.Current).safe);
            UseSkill(g,3,e.id);Assert.AreEqual(1,e.held);Assert.AreEqual("撕咬",e.aim.move);
        }
        [Test] public void StunAndFailedRelief()
        {
            var g=RescueRoom();var e=g.Battle.foes.Single();e.shield=8;
            g.Battle.order=new(){3,1,e.id,2};
            Assert.True(g.Targets(6).Contains(e.id));
            UseSkill(g,9,e.id);Assert.AreEqual(1,e.held);Assert.AreEqual(1,e.shield);
            UseSkill(g,1,e.id);Assert.Zero(e.held);Assert.True(g.Battle.window);
        }
        [Test] public void DeferredRescueAndNoDoubleGrab()
        {
            var g=RescueRoom();var e=g.Battle.foes.Single();
            g.Battle.order=new(){4,3,2,1};g.Current.hp=4;
            string message=string.Join(" ",g.Preview(6,e.id));
            StringAssert.Contains("下轮",message);StringAssert.Contains("闻川阵亡",message);
            Assert.AreEqual(1,e.held);
            e.aim.targets[0]=2;Assert.False(g.Act(6,e.id));
            e.aim.targets[0]=1;e.aim.move="改名后的撕咬";
            Assert.Contains(e.id,g.Targets(6).ToArray());
            e.type=2;e.aim.move="喷吐";Assert.False(g.Act(6,e.id));
            g=StartTrip();g.trip.sites[1].mobs="11";g.Travel(1);
            var a=g.Battle.foes[0];var b=g.Battle.foes[1];
            g.Battle.order=new(){4,a.id,b.id,3,2,1};
            UseSkill(g,4,4);
            Assert.AreEqual(3,a.held);Assert.Zero(b.held);Assert.AreEqual(55,g.Current.hp);
            Assert.IsEmpty(g.Targets(2));Assert.True(g.Targets(0).Contains(b.id));
            Assert.False(g.Act(8,b.id));
        }
        [Test] public void RangesOrderAndLegacyCooldown()
        {
            var aimed=new HashSet<int>();var pistol=new HashSet<int>();
            for(int seed=1;seed<=64;seed++){
                var g=StartTrip();g.trip.sites[1].fight.seed=seed;g.Travel(1);
                var order=g.Battle.order;
                CollectionAssert.AreEqual(order,order.OrderByDescending(g.Speed));
                Assert.AreEqual(order.Count,order.Distinct().Count());
                foreach(int id in order){
                    var enemy=g.Enemy(id);
                    int speed=enemy==null?HospitalRules.Jobs[g.Ally(id).job].speed:HospitalRules.Foes[enemy.type].speed;
                    Assert.That(g.Speed(id),Is.InRange(speed-1,speed+1));
                }
                var e=g.Battle.foes.First();g.Battle.order=new(){4,3,2};
                g.Guard(g.Current).cooldown=new int[7];
                var restored=Reload(g);restored.roll=g.roll=()=>50;UseSkill(restored,0,e.id);UseSkill(g,0,e.id);
                Assert.AreEqual(e.hp,restored.Enemy(e.id).hp);
                aimed.Add(22-e.hp);var other=g.Battle.foes.Last();UseSkill(g,0,other.id);pistol.Add(22-other.hp);
            }
            CollectionAssert.AreEquivalent(Enumerable.Range(15,7),aimed);
            CollectionAssert.AreEquivalent(Enumerable.Range(7,3),pistol);
        }

        [Test] public void EveryAttackHasSpread()
        {
            for(int job=0;job<4;job++)for(int k=0;k<HospitalRules.SkillCount(job);k++){
                var skill=HospitalRules.Skill(job,k);
                bool fixedEffect=skill.type is "first" or "heal" or "block" or "dodge" or "mark";
                Assert.AreEqual(!fixedEffect,skill.Spread>0,skill.name);
            }
            foreach(string kind in new[]{"0","1","2","3","4","5","6"}){
                var rolls=new HashSet<int>();
                for(int seed=1;seed<=32;seed++){
                    var g=StartTrip();g.trip.sites[1].mobs=kind;g.trip.sites[1].fight.seed=seed;g.Travel(1);
                    var a=g.Battle.foes.Single().aim;
                    int radius=HospitalRules.AttackSpread(a.baseDamage);
                    Assert.That(a.damage,Is.InRange(a.baseDamage-radius,a.baseDamage+radius));
                    rolls.Add(a.damage);
                }
                Assert.Greater(rolls.Count,1,kind);
            }
        }
        [Test] public void AttackAndRedirectRollsSurviveReload()
        {
            var attacks=new HashSet<int>();var bites=new HashSet<int>();
            for(int seed=1;seed<=64;seed++){
                var g=StartTrip();g.trip.sites[1].mobs="1";g.trip.sites[1].fight.seed=seed;g.Travel(1);
                var e=g.Battle.foes.Single();int locked=e.aim.damage;
                g.Battle.order=new(){4,3,e.id,2,1};
                g.roll=()=>50;g.Preview(6,e.id);UseSkill(g,6,e.id);
                attacks.Add(26-e.hp);Assert.True(e.aim.taken);
                g=Reload(g);g.roll=()=>50;Assert.AreEqual(locked,g.Enemy(e.id).aim.damage);
                UseSkill(g,4,3);Assert.AreEqual(70-locked,g.Ally(4).hp);
                var bite=g.Enemy(e.id).aim;
                Assert.AreEqual("撕咬",bite.move);bites.Add(bite.damage);
            }
            CollectionAssert.AreEquivalent(new[]{9,10,11},attacks);
            CollectionAssert.AreEquivalent(new[]{9,10,11},bites);
        }
        [Test] public void CampAfterRescueAndLoss()
        {
            var g=HospitalCampaign.Example(3);
            var nurse=g.roster.First(u=>u.name=="叶宁");var patient=g.roster.First(u=>u.name=="小夏");
            g.Appoint(nurse.id);g.BuildWard();g.Treat(patient.id,false);g.Assign(1,patient.id);
            Assert.AreEqual(1,g.bandages);Assert.IsTrue(g.ward);Assert.IsFalse(patient.injured);
            g.Depart(5);Assert.NotNull(g.Ally(patient.id));Assert.False(g.trip.sites[2].HasPatient);
            g=HospitalCampaign.Example(4);Assert.AreEqual(1,g.roster.Count);Assert.True(g.NeedHelp);
            g.Hire(0);g.Hire(1);g.Hire(3);g.Hire(2);Assert.AreEqual(4,g.roster.Count);
        }
        [Test] public void EscapeAndResume()
        {
            var g=HospitalCampaign.Example(1);Assert.True(g.Battle.window);g.StunDecision(true);
            Assert.False(g.CanSearch);Assert.IsTrue(g.Travel(8));g=Reload(g);Assert.IsTrue(g.Travel(7));
            Assert.AreEqual(ScreenState.Combat,g.state);Assert.AreEqual(2,g.Battle.foes.Count);
            Clear(g);HospitalTripActions.Collect(g);g.Rescue();Assert.False(g.Has(Benefit.Recon));
        }
        [TestCase(false)][TestCase(true)]
        public void LastStep(bool band)
        {
            var g=HospitalCampaign.Example(2);var patient=g.Escorts.First();
            Assert.False(g.Travel(0));g.Use(patient.id,band);Assert.True(g.Travel(0));
            Assert.AreEqual(band?95:90,patient.inf);g.ReturnHome();Assert.True(g.success);
        }
        [Test] public void InfectionBeforeLab()
        {
            var g=HospitalCampaign.Fresh();g.Depart(5);g.trip.at=4;
            var u=g.Crew.First();u.inf=95;
            Assert.False(g.Travel(16));Assert.True(g.Travel(16,true));Assert.True(u.turned);
            Assert.AreEqual(ScreenState.Combat,g.state);Assert.True(g.Battle.foes.Single().extra);
        }
        [Test] public void WrappedAndMinimum()
        {
            var g=HospitalCampaign.Fresh();g.Depart(5);g.trip.at=4;
            g.Ally(1).inf=95;g.Ally(2).inf=15;g.Use(1,true);g.Travel(16);g=Reload(g);
            Assert.AreEqual(70,g.Ally(1).inf);Assert.AreEqual(1,g.Ally(2).inf);Assert.AreEqual(0,g.Ally(3).inf);
            g.Use(2,false);Assert.AreEqual(5,g.trip.doses);g.trip.sites[4].mobs="";
            g.Travel(4);g.Travel(16);Assert.AreEqual(70,g.Ally(1).inf);Assert.AreEqual(11,g.Ally(2).inf);
        }
        [TestCase(true)][TestCase(false)] public void RescueOnFirstVisit(bool early)
        {
            var g=HospitalCampaign.Fresh();g.Depart(5);g.Travel(1);Clear(g);g.Travel(2);HospitalTripActions.Collect(g);
            if(!early){g.Travel(3);g=Reload(g);g.Travel(2);}
            g.Rescue();g.Travel(3);
            Assert.AreEqual(1,g.Escorts.Count());Assert.AreEqual(early,g.Adjacent(3).Contains(18));
            if(!early)return;
            g.Travel(18);Clear(g);HospitalTripActions.Collect(g);g.Travel(19);HospitalTripActions.Collect(g);g=Reload(g);HospitalTripActions.Collect(g);Assert.AreEqual(6,g.trip.bandages);
            CollectionAssert.AreEquivalent(new[]{18},g.Adjacent(19));
        }

        [Test] public void BackRouteRescueAndDoses()
        {
            var g=HospitalCampaign.Challenge(7);g.trip.at=3;
            var u=g.Here.person;
            Assert.AreEqual((9,0,0),g.Estimate(u));
            g.trip.at=7;g.Here.visits=1;g.Here.mobs="";HospitalTripActions.Collect(g);g.Rescue();
            Assert.True(g.Adjacent(7).Contains(15));g.trip.sites[15].fight.seed=4;g.Travel(15);Clear(g);HospitalTripActions.Collect(g);g.Travel(16);
            int before=g.Ally(g.trip.patient).hp;
            HospitalTripActions.Collect(g);Assert.AreEqual(before+15,g.Ally(g.trip.patient).hp);
            Assert.AreEqual(5,g.trip.bandages);
        }
        [TestCase(true,50,false)][TestCase(false,99,true)][TestCase(false,20,false)]
        public void WrappedGuardAndDodge(bool block,int roll,bool keep)
        {
            var g=HospitalCampaign.Fresh();g.Depart(5);
            var u=g.Ally(1);u.inf=15;g.Use(1,true);
            g.trip.sites[1].mobs="0";g.Ally(2).hp=85;u.hp=50;
            g.roll=()=>roll;g.trip.sites[1].fight.seed=8468;g.Travel(1);
            for(int i=0;i<4;i++){
                var actor=g.Current;
                Assert.True(g.Act(actor==u&&block?4:5,actor.id));
            }
            Assert.AreEqual(keep,u.wrapped);
            Assert.AreEqual(keep?15:block?17:21,u.inf);
        }
        [Test] public void AutomaticPickupOnlyAfterClear()
        {
            var g=HospitalCampaign.Example(5);Assert.False(g.trip.held);
            Clear(g);Assert.True(g.trip.held);Assert.False(g.Here.searched);
            Assert.True(g.Adjacent(5).SequenceEqual(new[]{17}));
        }
        [Test] public void EarlyRescueReturnsWithNoLevelGain()
        {
            var g=HospitalCampaign.Fresh();g.Depart(5);
            g.Travel(11);g.Travel(10);HospitalTripActions.Collect(g);g.Rescue();
            Assert.True(g.Has(Benefit.Supplies));
            g.Travel(11);g.Travel(0);g.ReturnHome();
            Assert.False(g.success);Assert.AreEqual(1,g.bandages);Assert.AreEqual(6,g.roster.Count);
            Assert.AreEqual(1,g.Find(1).level);Assert.AreEqual(0,g.roster.Single(x=>x.name=="许墨").inf);
        }
        [Test] public void DeathBeforeTurnAndExtraPositions()
        {
            var g=HospitalCampaign.Fresh();g.Depart(5);
            for(int n=0;n<4;n++)g.trip.party.Add(new Person{id=++g.nextId,name="护送"+n,job=n,hp=24,max=70,escort=true,position=3+n%2,inf=96});
            g.Ally(1).inf=96;g.Travel(1,true);
            Assert.AreEqual(4,g.Battle.foes.Count(e=>e.extra));Assert.AreEqual(1,g.Battle.pending.Count);
            Assert.AreEqual(3,g.Crew.Count());Assert.AreEqual(0,g.Escorts.Count());
            var h=HospitalCampaign.Fresh();h.Depart(5);h.trip.sites[1].mobs="0";h.trip.sites[1].fight.seed=8468;
            var victim=h.Ally(1);victim.hp=1;victim.inf=94;h.Travel(1);h.roll=()=>20;
            for(int i=0;i<4;i++)h.Act(5,h.Current.id);
            Assert.IsTrue(victim.dead);Assert.IsFalse(victim.turned);
        }
        [Test] public void RegularTripAndSecondWin()
        {
            var g=HospitalCampaign.Fresh();
            for(int i=0;i<2;i++){
                g.Depart(5);Assert.False(g.Adjacent(2).Contains(15));
                foreach(int room in new[]{1,13,1,2,3,14,3,4,16,5,17,6,7,8,9,10,11,0}){
                    foreach(var u in g.Living.Where(g.Risk))g.Use(u.id,false);
                    Assert.True(g.Travel(room,true));Clear(g);
                    if(room==13||room==14||room==2){HospitalTripActions.Collect(g);g.Rescue();}
                }
                Assert.True(g.trip.held);g.ReturnHome();Assert.True(g.success);g.BackToCamp();
            }
            Assert.True(g.device&&g.trained);Assert.AreEqual(2,g.kits);
            g.Depart(5);Assert.True(g.Adjacent(2).Contains(15));
        }
    }
}
