using System.IO;
using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using Expedition.Hospital;

namespace Expedition.Tests
{
    // Fixtures specify preconditions only. All actions and outcomes use production rules.
    public partial class HospitalV2Tests
    {
        static HospitalCampaign StartTrip(int rate=5)
        {
            var g=HospitalCampaign.Fresh(); Assert.True(g.Depart(rate));foreach(var site in g.trip.sites)site.fight.seed=8468;return g;
        }
        static void Walk(HospitalCampaign g,params int[] rooms)
        {
            foreach(int i in rooms){
                if(g.trip.sites[i].fight.round==0)g.trip.sites[i].fight.seed=g.wins==1?1:8468;
                Assert.True(g.Travel(i),g.message+" -> "+i);
                Clear(g); Assert.AreEqual(ScreenState.Map,g.state,g.message);
            }
        }
        static void JoinHere(HospitalCampaign g)
        {
            HospitalTripActions.Collect(g); Assert.True(g.CanRescue); g.Rescue();
        }
        static void UseSkill(HospitalCampaign g,int skill,int? target=null)
        {
            Assert.NotNull(g.Current,g.message);
            Assert.True(g.Act(skill,target??g.Current.id),g.message);
        }
        static void StrikeSlot(HospitalCampaign g,int skill,string slot)=>
            UseSkill(g,skill,g.Battle.foes.Single(x=>x.Slot==slot).id);

        [Test] public void T02_StaffAndHire()
        {
            var g=HospitalCampaign.Fresh();
            for(int i=0;i<4;i++)g.Assign(i,0);
            Assert.False(g.Depart(5));Assert.AreEqual(0,g.trips);Assert.AreEqual(1,g.bandages);
            g.Appoint(3);for(int i=0;i<4;i++)g.Assign(i,i+1);
            Assert.True(g.Depart(5));Assert.AreEqual(3,g.Crew.Count());Assert.Null(g.Ally(3));
            g=HospitalCampaign.Example(4);
            for(int i=0;i<3;i++)g.Hire(0);
            g.Assign(3,5);Assert.True(g.Depart(5));Assert.AreEqual(4,g.Crew.Count(u=>u.job==0));
        }

        static HospitalCampaign HospitalRun(bool second)
        {
            var g=StartTrip();
            Walk(g,1,13);HospitalTripActions.Collect(g);Walk(g,1,2,3,14);JoinHere(g);
            Walk(g,3,4,16,5);
            Assert.True(g.trip.held&&!g.Here.searched);Assert.AreEqual(16,g.trip.seal);
            Walk(g,17,6,7,8,9,10,11,0);g.ReturnHome();
            Assert.AreEqual(18,g.trip.steps);Assert.True(g.trained&&g.device&&g.wins==1);
            g.BackToCamp();g.Appoint(g.roster.Single(u=>u.name=="叶宁").id);g.BuildWard();
            Assert.True(g.ward);Assert.AreEqual(3,g.bandages);
            if(!second)return g;
            Assert.True(g.Depart(5));Walk(g,1,2);JoinHere(g);g.Use(g.Escorts.Single().id,true);
            Walk(g,3,4,16,5,17,6,7,8,9,10,11,0);g.ReturnHome();
            Assert.AreEqual(2,g.wins);Assert.AreEqual(2,g.kits);
            g.BackToCamp();var x=g.roster.Single(u=>u.name=="小夏");
            Assert.AreEqual(1,x.cost);g.Treat(x.id,true);Assert.AreEqual(1,g.kits);
            g.Assign(1,x.id);Assert.True(g.Depart(5));Assert.NotNull(g.Ally(x.id));
            Walk(g,1,2);Assert.False(g.Here.HasPatient);Assert.True(g.Adjacent(2).Contains(15));
            Walk(g,15);return g;
        }
        [Test] public void T03_Equipment()=>HospitalRun(false);
        [Test] public void T04_ThreeTrips()=>HospitalRun(true);

        [TestCase(true)][TestCase(false)]
        public void T06_Return(bool early)
        {
            var g=StartTrip();Walk(g,1,2);HospitalTripActions.Collect(g);if(!early)Walk(g,1,2);
            g=Reload(g);g.Rescue();Assert.AreEqual(1,g.Escorts.Count());
            Walk(g,3);Assert.AreEqual(early,g.Adjacent(3).Contains(18));
            if(!early)return;
            int steps=g.trip.steps,b=g.trip.bandages;
            Walk(g,18);HospitalTripActions.Collect(g);Walk(g,19);HospitalTripActions.Collect(g);Walk(g,18,3);
            Assert.AreEqual(4,g.trip.steps-steps);Assert.AreEqual(4,g.trip.bandages-b);
        }
        [Test] public void T07_FullEscort()
        {
            var g=HospitalCampaign.Challenge(7);
            foreach(int room in new[]{1,8,7,6,12,5}){
                g.trip.sites[room].fight.seed=8468;
                Assert.True(g.Travel(room));
                // Isolate capacity from combat attrition on this route.
                if(g.state==ScreenState.Combat){
                    foreach(var e in g.Battle.foes){e.hp=1;e.aim.targets.Clear();}
                    Clear(g);
                }
                if(room==1||room==8||room==7)JoinHere(g);
            }
            int b=g.trip.bandages;HospitalTripActions.Collect(g);g.Rescue();
            Assert.AreEqual(4,g.Escorts.Count());Assert.True(g.Here.HasPatient);
            Assert.AreEqual(b+1,g.trip.bandages);
            g.Escorts.First(x=>x.name=="唐桥").inf=93;
            Assert.True(g.Travel(11,true));Clear(g);Walk(g,5);JoinHere(g);
            Assert.AreEqual(4,g.Escorts.Count());Assert.AreEqual(b+1,g.trip.bandages);
            Assert.True(g.Escorts.Any(u=>u.name=="叶宁"));
        }
        [Test] public void T08_LabOrder()
        {
            var g=StartTrip();g.trip.at=4;g.Ally(1).inf=94;g.Ally(2).inf=g.Ally(3).inf=95;g.Use(3,true);
            Assert.False(g.Travel(16));Assert.AreEqual(0,g.trip.sites[16].visits);
            Assert.True(g.Travel(16,true));Assert.Null(g.Ally(2));
            Assert.AreEqual(74,g.Ally(1).inf);Assert.AreEqual(70,g.Ally(3).inf);Assert.AreEqual(0,g.Ally(4).inf);
            Clear(g);g.trip.sites[4].mobs="";Walk(g,4,16);
            Assert.AreEqual(84,g.Ally(1).inf);Assert.AreEqual(0,g.trip.sites[17].visits);
        }
        [Test] public void T09_MissAndHeal()
        {
            var g=StartTrip();g.trip.sites[1].mobs="0";var a=g.Ally(2);
            a.hp=50;g.Use(2,true);g.Travel(1);g.Battle.foes[0].aim.targets.Clear();UseSkill(g,4);UseSkill(g,4);
            UseSkill(g,4);UseSkill(g,4);Assert.True(a.wrapped);Assert.AreEqual(58,a.hp);
            g=StartTrip();g.Ally(1).hp=50;g.Travel(1);UseSkill(g,4);UseSkill(g,1,1);
            Assert.False(g.Ally(1).wrapped);Assert.AreEqual(62,g.Ally(1).hp);
        }
        [Test] public void T10_SpeedAndIntent()
        {
            var g=StartTrip();g.trip.sites[1].mobs="01";g.Travel(1);
            StrikeSlot(g,0,"2A");StrikeSlot(g,0,"2A");
            Assert.AreEqual(1,g.Battle.foes.Count);Assert.AreEqual(0,g.trip.hits);
            foreach(int i in new[]{3,4}){
                g=StartTrip();g.roll=()=>50;g.trip.sites[1].mobs=i==3?"332":"3332";g.Travel(1);
                var spit=g.Battle.foes.Last();
                UseSkill(g,4);UseSkill(g,3,spit.id);UseSkill(g,4);UseSkill(g,2,spit.id);
                Assert.AreEqual(i,spit.pos);Assert.AreEqual(1,g.trip.hits);
                Assert.AreEqual(1,spit.held);Assert.AreEqual("扑抓",spit.aim.move);
            }
        }
        [TestCase(4,false)][TestCase(6,false)][TestCase(60,true)]
        public void T11_Cover(int hp,bool dodge)
        {
            var g=StartTrip();g.trip.sites[1].mobs="1";g.Travel(1);
            var victim=g.Ally(2);victim.hp=hp;victim.inf=dodge?0:91;
            var bite=g.Battle.foes.Single();
            bite.held=2;bite.aim=new Intent{kind="harm",move="撕咬",damage=10,infection=22,targets=new(){2}};
            g.Battle.order=new(){4,3,bite.id,2,1};
            g.Guard(victim).dodge=dodge;g.roll=()=>20;UseSkill(g,4,2);UseSkill(g,4);
            Assert.AreEqual(System.Math.Min(5,hp)+5+(dodge?3:0),g.trip.damage);
            Assert.AreEqual(hp==6,victim.turned);
            Assert.True(g.Guard(g.Ally(4)).assisted);
            if(dodge)Assert.AreEqual(11,victim.inf);
            else Assert.AreEqual(1,g.trip.lost.Count);
        }
        [Test] public void T12_Stun()
        {
            foreach(int mark in new[]{0,6}){
                var g=StartTrip();g.trip.sites[1].mobs="0";g.Travel(1);
                g.roll=()=>50;var e=g.Battle.foes.First();e.shield=9;e.mark=mark;
                UseSkill(g,4);UseSkill(g,4);UseSkill(g,4);UseSkill(g,1,e.id);
                Assert.AreEqual(22-mark,e.hp);Assert.AreEqual(mark==6,g.Battle.window);
                Assert.AreEqual(0,e.shield+e.mark);
            }
            foreach(bool after in new[]{false,true}){
                var g=StartTrip();g.roll=()=>50;g.trip.sites[1].mobs="54";g.Travel(1);
                var e=g.Battle.foes.Last();
                g.Guard(g.Ally(3)).guard=4; // Isolate charge interruption from the nurse’s basic attack.
                if(after)for(int i=0;i<4;i++)UseSkill(g,4);
                Assert.AreEqual(after,e.charging);
                UseSkill(g,4);UseSkill(g,4);UseSkill(g,2,e.id);UseSkill(g,4);
                Assert.True(e.immune&&!e.charging);Assert.AreEqual("wind",e.aim.kind);
                Assert.AreEqual(0,g.trip.hits);
            }
        }

        [Test] public void T13_Pending()
        {
            var g=StartTrip();
            for(int i=0;i<4;i++)g.trip.party.Add(new Person{id=++g.nextId,name="护送"+i,escort=true,position=3+i%2,inf=95,hp=24,job=0});
            g.Ally(1).inf=95;g.Travel(1,true);
            var queued=g.Battle.pending.Single();
            foreach(var e in g.Battle.foes){e.hp=1;e.stun=1;}
            StrikeSlot(g,3,"1A");Assert.AreEqual(1,g.Battle.pending.Count);Assert.False(g.Battle.window);
            StrikeSlot(g,3,"1B");Assert.AreEqual(0,g.Battle.pending.Count);
            Assert.AreEqual("1B",g.Enemy(queued.id).Slot);Assert.False(g.Battle.window);
            Assert.False(g.Battle.order.Contains(queued.id));
        }
        static HospitalCampaign PauseBattle(int from,int at)
        {
            var g=StartTrip();g.roll=()=>50;g.trip.at=from;g.trip.sites[at].mobs="00";
            g.Ally(1).hp=70;g.Ally(1).inf=20;Assert.True(g.Travel(at));
            UseSkill(g,4);UseSkill(g,2,1);StrikeSlot(g,2,"2A");StrikeSlot(g,1,"1A");
            Assert.True(g.Battle.window);g.StunDecision(true);Assert.False(g.CanSearch);
            return g;
        }
        [Test] public void T14_SealAfterResume()
        {
            var g=PauseBattle(16,5);
            Assert.False(g.trip.held);Assert.AreEqual(-1,g.trip.seal);Walk(g,17);
            g=Reload(g);Assert.True(g.Travel(5));
            Assert.True(g.Guard(g.Ally(3)).once);Clear(g);
            g=Reload(g);Assert.True(g.trip.held);Assert.AreEqual(17,g.trip.seal);
            Walk(g,16,5);Assert.AreEqual(17,g.trip.seal);Assert.True(g.CanSearch);
        }
        static void Wipe(HospitalCampaign g)
        {
            foreach(var p in g.Crew)p.inf=99;
            Assert.True(g.Travel(11,true));Assert.AreEqual(ScreenState.Report,g.state);Assert.False(g.returned);
        }
        [Test] public void T15_Wipe()
        {
            var g=StartTrip();Walk(g,11,10);JoinHere(g);g.trip.held=true;
            Wipe(g);Assert.AreEqual(0,g.bandages);Assert.False(g.device);Assert.True(g.trip.lost.Contains("许墨失联"));
            g.BackToCamp();for(int i=0;i<4;i++)g.Hire(0);Assert.AreEqual(4,g.roster.Count);
            g=HospitalCampaign.Fresh();for(int i=1;i<4;i++)g.Assign(i,0);
            g.Depart(5);Wipe(g);g.BackToCamp();Assert.False(g.NeedHelp);
        }
        [Test] public void T16_LevelAndReplacement()
        {
            var g=HospitalCampaign.Fresh();g.Find(1).level=3;g.Find(2).level=6;g.Depart(5);
            Walk(g,11,10);JoinHere(g);g.Escorts.Single().inf=95;
            g.Travel(11,true);Clear(g);Walk(g,0);g.ReturnHome();Assert.AreEqual(3,g.Find(1).level);
            g.BackToCamp();g.Depart(5);Walk(g,11,10);Assert.AreNotEqual("许墨",g.Here.person.name);
            JoinHere(g);Walk(g,11,0);g.trip.held=true;g.ReturnHome();
            Assert.AreEqual(4,g.Find(1).level);Assert.AreEqual(115,g.Find(1).max);Assert.AreEqual(6,g.Find(2).level);
            g.BackToCamp();g.Depart(5);Assert.False(g.trip.sites[10].HasPatient);
            g.trip.sites[1].mobs="0";g.Ally(2).hp=60;g.trip.sites[1].fight.seed=8468;g.Travel(1);
            UseSkill(g,4);UseSkill(g,4);UseSkill(g,3,g.Battle.foes.First().id);
            // Veteran parry grants 6 + 3 armor on the opening round.
            int guardAtHit=-1;
            g.cue=(a,b,m,d)=>{if(b==2)guardAtHit=g.Guard(g.Ally(1)).guard;};
            UseSkill(g,4,1);
            Assert.AreEqual(9,guardAtHit);
        }
        [TestCase(0,"无伤通关")][TestCase(1,"全员生还")][TestCase(2,"护送完成")][TestCase(3,"护送失败")]
        public void T17_Result(int mode,string result)
        {
            var g=HospitalCampaign.Challenge(7);g.trip.held=true;
            if(mode==1){g.trip.hits=1;g.trip.damage=4;g.Ally(1).hp=g.Ally(1).max;}
            if(mode==2){var t=g.trip.sites[1].person;t.dead=true;g.trip.party.Add(t);g.trip.lost.Add("唐桥阵亡");}
            if(mode==3){g.Escorts.Single().dead=true;g.trip.lost.Add("温遥阵亡");}
            g.ReturnHome();Assert.AreEqual(result,g.result);Assert.AreEqual(mode<=1?1:0,g.records.Count);
        }
        [TestCase(0)][TestCase(1)][TestCase(2)]
        public void T20_BrokenReferences(int mode)
        {
            string root=Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"../../tmp/hospital-v2/profiles",System.Guid.NewGuid().ToString("N")));
            var store=new HospitalStore(root);var g=store.data.normal;g.Depart(5);
            Assert.False(g.CanSearch);g.Travel(1);store.data.isolation=HospitalCampaign.Challenge(7);
            store.Commit();Assert.False(new HospitalStore(root).readOnly);
            if(mode==0)g.trip.sites.Clear();
            if(mode==1)store.data.isolation.hard=false;
            if(mode==2)g.Battle.order[0]=99999;
            store.Commit();var backup=new HospitalStore(root);
            Assert.False(backup.readOnly);Assert.IsNotEmpty(backup.notice);
            Assert.True(backup.data.isolation.hard);Assert.NotNull(backup.data.normal.Current);
        }
        [Test] public void T20_Recovery()
        {
            string root=Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"../../tmp/hospital-v2/profiles",System.Guid.NewGuid().ToString("N")));
            var store=new HospitalStore(root);var g=store.data.normal;g.Depart(5);g.trip.held=true;g.ReturnHome();
            store.Commit();store.Commit();string f=Path.Combine(root,"hospital-v3.json");
            var reloaded=new HospitalStore(root).data.normal;reloaded.ReturnHome();
            Assert.AreEqual(1,reloaded.wins);Assert.AreEqual(0,reloaded.kits);
            File.WriteAllText(f,"{bad");var fromBackup=new HospitalStore(root);
            Assert.AreEqual(1,fromBackup.data.normal.wins);Assert.IsNotEmpty(fromBackup.notice);
            File.WriteAllText(f,"{broken");File.WriteAllText(f+".bak","{bad");
            var locked=new HospitalStore(root);locked.Commit();
            Assert.True(locked.readOnly);Assert.AreEqual("{broken",File.ReadAllText(f));Assert.IsNotEmpty(locked.notice);
            var failed=new HospitalStore(f);failed.Commit();Assert.IsNotEmpty(failed.notice);
        }
        [TestCase(false)][TestCase(true)]
        public void T21_Warehouse(bool turn)
        {
            var g=StartTrip();Walk(g,11,10);JoinHere(g);var x=g.Escorts.Single();Assert.AreEqual(2,x.job);
            if(turn){x.inf=95;g.Travel(11,true);Assert.AreEqual(5,g.Battle.foes.Single().type);return;}
            Walk(g,11,0);g.ReturnHome();g.BackToCamp();g.Appoint(x.id);
            Assert.AreEqual(x.id,g.staff);Assert.False(g.trained);
        }
        [Test] public void T22_Support()
        {
            foreach(string mobs in new[]{"3","50","30"}){
                var g=StartTrip();g.trip.sites[1].mobs=mobs;g.Travel(1);var a=g.Battle.foes.First().aim;
                if(mobs=="30"){
                    Assert.AreEqual("aid",a.kind);g.Battle.foes.Last().hp=1;StrikeSlot(g,3,"2A");
                    Assert.IsEmpty(a.targets);UseSkill(g,4);UseSkill(g,4);UseSkill(g,4);
                    Assert.AreEqual(0,g.trip.hits);Assert.True(g.history.Any(x=>x.Contains("落空")));
                }else{Assert.AreEqual("basic",a.kind);Assert.AreEqual(5,a.baseDamage);Assert.That(a.damage,Is.InRange(4,6));Assert.AreEqual(4,a.infection);}
            }
        }
        [Test] public void T23_RoomScope()
        {
            var g=PauseBattle(0,1);g.trip.sites[2].mobs="0";g.Travel(2);
            UseSkill(g,4);Assert.AreEqual("",g.Blocked(2));UseSkill(g,4);UseSkill(g,4,1);Clear(g);
            g.Use(1,false);WalkBack(g);
            void WalkBack(HospitalCampaign trip){
                Assert.True(trip.Travel(1));Assert.AreEqual(2,trip.Battle.round);UseSkill(trip,4);
                Assert.AreEqual("本战已用",trip.Blocked(2));Assert.AreEqual(1,trip.Ally(1).position);
                Assert.AreEqual(4,trip.trip.doses);
            }
        }
        [Test] public void T24_NoNurse()
        {
            var g=StartTrip();Walk(g,11,10);JoinHere(g);Walk(g,11,0);g.ReturnHome();g.BackToCamp();
            g.Depart(5);Walk(g,1,2,3,14);JoinHere(g);Walk(g,3,2,1,0);g.trip.held=true;g.ReturnHome();g.BackToCamp();
            Assert.True(g.trained&&g.device&&!g.ward);
            var ids=g.roster.Where(u=>u.job==2).Select(u=>u.id).ToArray();Assert.AreEqual(3,ids.Length);
            for(int i=0;i<4;i++)g.Assign(i,0);
            for(int i=0;i<3;i++)g.Assign(i,ids[i]);
            g.Depart(5);Wipe(g);g.BackToCamp();Assert.False(g.NeedHelp);g.Hire(2);
            var nurse=g.roster.Single(u=>u.job==2);
            Assert.AreEqual(1,nurse.level);Assert.False(g.seats.Contains(nurse.id));
            g.Hire(2);g.Hire(0);Assert.AreEqual(5,g.roster.Count);
            g.Appoint(nurse.id);Assert.AreEqual(nurse.id,g.staff);
            g.Assign(0,1);g.Assign(1,2);g.Assign(2,4);g.Assign(3,5);Assert.True(g.Depart(5));
            Walk(g,11,10,9);HospitalTripActions.Collect(g);Walk(g,10,11,0);g.ReturnHome();g.BackToCamp();
            g.BuildWard();Assert.True(g.ward);
            Assert.False(g.NurseShortage);
            Assert.True(g.roster.Any(u=>u.job==2));
        }
        [Test] public void T25_SafeLoop()
        {
            var g=HospitalCampaign.Fresh();for(int i=1;i<4;i++)g.Assign(i,0);
            foreach(int b in new[]{1,1}){
                g.Depart(5);Walk(g,11,10);HospitalTripActions.Collect(g);Walk(g,11,0);g.ReturnHome();
                Assert.AreEqual(4,g.trip.steps);Assert.AreEqual(0,g.trip.kills+g.trip.hits+g.wins);
                Assert.AreEqual(b,g.bandages);g.BackToCamp();
            }
        }
        [Test] public void T25_WestSupplies()
        {
            var g=StartTrip();Walk(g,11,10);Assert.True(g.Travel(9));Assert.False(g.CanSearch);
            HospitalTripActions.Collect(g);Assert.AreEqual(1,g.trip.bandages);
            Clear(g);HospitalTripActions.Collect(g);HospitalTripActions.Collect(g);Assert.AreEqual(3,g.trip.bandages);
            g=StartTrip();g.trip.westSupplies=false;g=Reload(g);
            Walk(g,11,10);HospitalTripActions.Collect(g);Walk(g,9);HospitalTripActions.Collect(g);Assert.AreEqual(3,g.trip.bandages);
        }
        [Test] public void T26_Parity()
        {
            var g=StartTrip();g.ReturnHome();g.BackToCamp();g.Depart(5);
            Assert.AreEqual("00",g.trip.sites[1].mobs);Assert.AreEqual("012",g.trip.sites[4].mobs);
            Walk(g,11,0);g.ReturnHome();g.BackToCamp();g.Depart(5);
            Assert.AreEqual("00",g.trip.sites[1].mobs);Assert.AreEqual(0,g.wins);
            g=HospitalRun(false);Assert.True(g.Depart(5));
            Assert.AreEqual("002",g.trip.sites[1].mobs);Assert.AreEqual("00",g.trip.sites[4].mobs);
            Assert.AreEqual(1,g.wins);Assert.AreEqual("补给药箱",g.trip.goal);
        }
        [Test] public void T27_Extreme()
        {
            var g=StartTrip(98);Walk(g,11,10);HospitalTripActions.Collect(g);Assert.AreEqual((2,16,16),g.Estimate(g.Here.person));
            g.Rescue();var x=g.Escorts.Single();g.Use(x.id,true);Walk(g,11,0);Assert.AreEqual(55,x.inf);
        }
        [Test] public void T28_GateEscape()
        {
            var g=HospitalCampaign.Example(2);g.trip.sites[0].fight.seed=8468;g.Travel(0,true);UseSkill(g,4);UseSkill(g,4);
            StrikeSlot(g,2,"3B");Assert.True(g.Battle.window);g.StunDecision(true);g.ReturnHome();
            Assert.True(g.success);Assert.True(g.trip.lost.Contains("温遥尸变"));
        }
        [Test] public void T29_Best()
        {
            HospitalCampaign g=null;Score best=null;
            foreach(var (d,n) in new[]{(10,16),(10,14),(11,12),(10,14)}){
                g=HospitalCampaign.Challenge(7,g);g.trip.held=true;g.trip.damage=d;g.trip.hits=1;g.trip.steps=n;g.ReturnHome();
                var record=g.records.Single();if(best!=null&&best.steps==14)Assert.AreSame(best,record);
                Assert.AreEqual(10,record.damage);Assert.AreEqual(best==null?16:14,record.steps);best=record;
            }
            g=HospitalCampaign.Challenge(8,g);g.trip.held=true;g.ReturnHome();Assert.AreEqual(2,g.records.Count);
        }
    }
}
