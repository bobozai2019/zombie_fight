using Expedition.Controllers;
using Expedition.Contracts;
using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Expedition.Hospital;
using static Expedition.Hospital.HospitalRules;
using Share=Expedition.Hospital.Impact.Share;

namespace Expedition.Tests
{
    public class HospitalImpactTests
    {
        static HospitalCampaign Room(string mobs="0"){
            var g=HospitalCampaign.Fresh();g.Depart(5);
            g.trip.sites[1].mobs=mobs;g.trip.sites[1].fight.seed=8468;
            g.roll=()=>50;g.Travel(1);
            g.Battle.foes.First().hp=100;
            return g;
        }
        sealed class Counter:IProgressStore
        {
            public int writes;
            public WriteStatus Save(){writes++;return WriteStatus.Written;}
        }

        [Test] public void FlashAgainstBurstOneAction()
        {
            // GD-006. One free grenadier, one unarmoured target, fixed non-critical hit.
            foreach (int seed in Enumerable.Range(1, 32))
            {
                int Score(int slot, bool stun)
                {
                    var game = Room();
                    game.Battle.order = new(){2,3};
                    game.Battle.seed = seed;
                    var target = game.Battle.foes.Single();
                    int before = target.hp;
                    int power = Skill(1, slot).power;
                    Assert.True(game.Act(slot,target.id));
                    int loss = before - target.hp;
                    Assert.That(loss,Is.InRange(power-AttackSpread(power),power+AttackSpread(power)));
                    Assert.AreEqual(stun,target.stun > 0);
                    return 10 * loss;
                }
                Assert.AreEqual(50,Score(0,false)-Score(2,true), "seed=" + seed);
            }
        }

        [Test] public void FlashPlanHasStableOrder()
        {
            var skill = Skill(1, 2);
            Assert.AreEqual(SkillPlan.FlashId, skill.Plan.Id);
            Assert.AreEqual((5,3,true), (skill.power,skill.cooldown,skill.FreeOnly));
            Assert.False(skill.Plan.Bonus(3));
            Assert.True(skill.Plan.Bonus(4));
            Assert.Throws<ArgumentException>(() => new SkillPlan(SkillPlan.FlashId,4,
                SkillTarget.EnemyAndWeakest,SkillEffect.StunSurvivor,SkillEffect.Damage));
        }

        [TestCase(8468)]
        [TestCase(205)]
        public void PreviewReplay(int seed)
        {
            string Run(int previews)
            {
                var game = Room("01");
                var actor = game.Ally(2);
                actor.level = 4;
                game.Battle.order = new(){2,3};
                game.Battle.seed = seed;
                var random = new System.Random(seed);
                var rolls = new System.Collections.Generic.List<int>();
                game.roll = () => { int n = random.Next(1,101); rolls.Add(n); return n; };
                var store = new Counter();
                var input = new CombatController(game,store).Bind();
                int id = game.Battle.foes[0].id;
                string initial = JsonUtility.ToJson(game);
                for (int i = 0; i < previews; i++)
                {
                    var rejected = input.Preview(2,id);
                    rejected.Cancel();
                    Assert.AreEqual(Reply.Expired,rejected.Accept());
                }
                Assert.AreEqual(initial,JsonUtility.ToJson(game));
                Assert.Zero(store.writes);
                Assert.IsEmpty(rolls);
                var shot = input.Preview(2,id);
                Assert.AreEqual(Reply.Applied,shot.Accept());
                Assert.AreEqual(Reply.Expired,shot.Accept());
                Assert.AreEqual(1,store.writes);
                Assert.IsNotEmpty(shot.Events);
                return JsonUtility.ToJson(game) + "|" + string.Join(",",rolls) + "|" +
                    string.Join("/",shot.Events.Select(e =>
                        $"{e.action}:{e.sequence}:{e.round}:{e.from}:{e.to}:{e.damage}:{e.armor}:{e.skill}:{e.ability}:{e.result}"));
            }
            Assert.AreEqual(Run(0),Run(100), "seed=" + seed);
        }

        [Test] public void TurnCommitsOnceBeforeAnyPresentation()
        {
            var g=Room();var e=g.Battle.foes.First();
            g.Battle.order=new(){1,e.id,2};e.aim.targets=new(){1};e.aim.damage=4;
            var store=new Counter();
            var controller=new CombatController(g,store);
            var input=controller.Bind();
            var old=input.Preview(4,2);
            var now=input.Preview(4,1);
            Assert.AreEqual(Reply.Expired,old.Accept());
            Assert.Zero(store.writes);
            Assert.AreEqual(Reply.Applied,now.Accept());
            Assert.AreEqual(Reply.Expired,now.Accept());
            controller.Detach();
            Assert.AreEqual(Reply.Expired,input.Decide(false));
            Assert.AreEqual(1,store.writes);
            Assert.AreEqual(CombatResult.Guard,now.Events[0].result);
            Assert.AreEqual(CombatResult.Absorbed,now.Events[1].result);
            Assert.AreEqual(4,now.Events[1].armor);
            Assert.AreEqual(2,now.Events[1].action);
            Assert.AreEqual(2,now.Events[1].sequence);
            Assert.IsNotNull(controller.Bind());
            Assert.AreEqual(1,store.writes);
        }

        [Test] public void T01_Parry(){
            var g=Room();var e=g.Battle.foes.First();
            g.Battle.order=new(){1,e.id,2};e.aim.targets=new(){1};e.aim.damage=4;
            Assert.True(g.Act(4,1));Assert.AreEqual(2,g.Guard(g.Ally(1)).guard);
            Assert.AreEqual(100,g.Ally(1).hp);StringAssert.Contains("余甲2",g.message);
        }
        [TestCase(1,1,0,0)][TestCase(2,1,1,0)][TestCase(3,1,1,1)][TestCase(4,2,1,1)]
        public void T02_Order(int damage,int a,int b,int c){
            foreach(bool reverse in new[]{false,true}){
                var g=Room();var e=g.Battle.foes.First();
                int first=reverse?3:2,last=reverse?2:3;
                g.Battle.order=new(){first,last,e.id,1};
                e.aim.targets=new(){1};e.aim.damage=damage;
                Assert.True(g.Act(4,1));Assert.True(g.Act(4,1));
                CollectionAssert.AreEqual(new[]{a,b,c},new[]{1,first,last}.Select(id=>g.Ally(id).max-g.Ally(id).hp));
            }
        }
        [Test] public void T03_Conservation(){
            for(int n=1;n<=4;n++)for(int power=1;power<=100;power++){
                var shares=Enumerable.Range(0,n).Select(i=>new Share(2,100)).ToArray();
                var hit=Impact.Chance(Attributes.Base(),0,new Attributes());
                hit.Resolve(power,22,shares,()=>50);
                Assert.AreEqual(power,shares.Sum(x=>x.spent+x.portion));
                Assert.LessOrEqual(shares.Max(x=>x.portion)-shares.Min(x=>x.portion),1);
                if(n==3&&power==10)CollectionAssert.AreEqual(new[]{5,2,2},shares.Select(x=>x.infection));
            }
        }
        [Test] public void T04_AreaAndDeath(){
            var g=Room("4");var e=g.Battle.foes.First();e.aim.kind="harm";e.aim.damage=10;
            e.aim.targets=new(){1,2};g.Battle.order=new(){2,e.id,3};g.Ally(2).hp=1;
            g.Battle.foes.Add(new Hostile{id=990,type=0,hp=20});
            Assert.True(g.Act(4,1));Assert.AreEqual(90,g.Ally(1).hp);
            Assert.Null(g.Ally(2));Assert.AreEqual(11,g.trip.damage);Assert.IsEmpty(g.Protectors(1));
        }
        [TestCase(95,0,1)][TestCase(94,5,2)][TestCase(0,4,2)]
        public void T05_T06_Odds(int first,int second,int count){
            var h=Impact.Chance(Attributes.Base(),0,new Attributes{hit=5,critical=-5,multiplier=20});
            Assert.AreEqual((95,5,170),(h.hit,h.critical,h.multiplier));
            int n=0;var parts=new[]{new Share(10,30),new Share(0,30)};
            h.Resolve(10,22,parts,()=>n++==0?first:second);
            Assert.AreEqual(count,n);Assert.AreEqual(first==95?0:second<5?17:10,h.power);
            Assert.AreEqual(first==95?0:10,parts[0].spent);
            Assert.AreEqual(first==0?4:0,parts[0].loss);
        }
        [Test] public void T07_Ticks(){
            var x=new Effects();Assert.False(x.Apply("中毒",100,99));
            x.Apply("流血",0,0);x.Apply("中毒",0,0);Assert.AreEqual(5,x.Tick());
            x.Apply("中毒",0,0);Assert.AreEqual(5,x.Tick());Assert.AreEqual(2,x.Tick());Assert.AreEqual(2,x.Tick());Assert.Zero(x.Tick());
            var g=Room();g.Battle.order=new(){3,2,1,4};var u=g.Ally(2);u.inf=45;
            x=g.Status(2);x.poison=3;x.bleed=2;x.skipAt=1;
            Assert.True(g.Act(1,2));Assert.AreEqual(83,u.hp);Assert.Zero(x.bleed);Assert.AreEqual(2,x.poison);
            Assert.AreEqual(1,g.Current.id);Assert.AreEqual(45,u.inf);
        }
        [Test] public void T08_Agility(){
            var g=Room();var m=new Attributes();var x=g.Status(1);int speed=g.Speed(1);
            int Chance()=>g.Odds(1,2,m).hit;
            int before=Chance();x.slow=1;Assert.AreEqual(before,Chance());Assert.AreEqual(speed,g.Speed(1));g.Battle.round++;Assert.AreEqual(speed-2,g.Speed(1),1);
            x.sluggish=1;Assert.AreEqual(before-4,Chance());g.Status(2).sluggish=1;Assert.AreEqual(before,Chance());
            x.boost.hit=80;Assert.AreEqual(100,Chance());
        }
        [TestCase(true,200,220,22)][TestCase(false,150,140,14)]
        public void T09_T10_Ratios(bool charge,int bad,int good,int power){
            var basic=Skill(1,0);
            Assert.Throws<ArgumentException>(()=>new Technique(basic,bad,charge));
            Assert.AreEqual(power,new Technique(basic,good,charge).power);
            var g=Room();var e=g.Battle.foes.First();g.Battle.order=new(){2,1};
            Assert.True(g.Act(SpecialStart(1)+(charge?0:1),e.id));
            Assert.AreEqual(charge,e.hp==100);int hp=e.hp;
            g=JsonUtility.FromJson<HospitalCampaign>(JsonUtility.ToJson(g));g.roll=()=>50;
            g.Battle.round=2;g.Battle.order=new(){1,2,3};Assert.True(g.Act(4,1));
            Assert.AreEqual(3,g.Current.id);Assert.AreEqual(charge,g.Enemy(e.id).hp<hp);
            Assert.Zero(g.Status(2).skipAt+g.Status(2).releaseAt);
        }
        [Test] public void T11_T12_Preview(){
            var g=Room("2");var e=g.Battle.foes.First();
            Assert.AreEqual(98,g.Odds(4,e.id,Skill(3,3).mod).hit);
            string before=JsonUtility.ToJson(g);string report=string.Join(" ",g.Preview(3,e.id));
            foreach(var text in new[]{"命中","暴击","失手","耗甲","感染"})StringAssert.Contains(text,report);
            Assert.AreEqual(before,JsonUtility.ToJson(g));
        }

        [Test] public void LegacyUpgradeIsIdempotent(){
            var g=Room();g.combatRevision=0;
            var guard=g.Guard(g.Ally(1));guard.cover=2;guard.guard=12;
            g.UpgradeCombat();Assert.Zero(guard.guard);Assert.AreEqual(2,guard.cover);
            Assert.AreEqual(90,g.Current.stats.hit);guard.guard=6;g.UpgradeCombat();Assert.AreEqual(6,guard.guard);
        }
        [Test] public void T07_CleanseOnlyPoison(){
            var g=Room();g.Battle.order=new(){3,1,2};var u=g.Ally(2);var x=g.Status(2);
            x.poison=3;x.bleed=2;u.inf=71;u.hp=50;
            Assert.True(g.Act(2,2));Assert.Zero(x.poison);Assert.AreEqual(2,x.bleed);
            Assert.AreEqual(71,u.inf);Assert.AreEqual(70,u.hp);
        }
        [Test] public void T08_LimitsAndConsumption(){
            var g=Room();var u=g.Current;var e=g.Battle.foes.First();int before=g.Agility(4);
            g.Boost(u,new Attributes{power=3,hit=-20,critical=25,multiplier=50,vitality=10,capacity=4,parry=2,pierce=3,agility=2},2,1);
            var chance=g.Odds(4,e.id,new Attributes());
            Assert.AreEqual(35,chance.critical);Assert.AreEqual(200,chance.multiplier);
            Assert.AreEqual(84,chance.hit);Assert.AreEqual(before+2,g.Agility(4));Assert.AreEqual(80,g.MaxLife(u));
            Assert.AreEqual(11,g.Capacity(u));Assert.AreEqual(5,g.Parry(u));
            u.gear=1;Assert.AreEqual(89,g.Odds(4,e.id,new Attributes()).hit);
            u.gear=2;Assert.AreEqual(15,g.Capacity(u));Assert.AreEqual(84,g.Odds(4,e.id,new Attributes()).hit);
            e.shield=20;Assert.True(g.Act(1,e.id));Assert.AreEqual(97,e.hp);Assert.Greater(e.shield,0);
            Assert.AreEqual(70,g.MaxLife(u));Assert.AreEqual(11,g.Capacity(u));Assert.Zero(g.Status(4).boost.power);
        }
        [Test] public void T08_Healing(){
            var g=Room();g.Battle.order=new(){3,1,2};var v=g.Ally(2);v.hp=30;
            g.Boost(g.Current,new Attributes{healing=2},1);g.Boost(v,new Attributes{received=4},1);
            Assert.True(g.Act(1,2));Assert.AreEqual(48,v.hp);
        }
        [TestCase("被抓")][TestCase("获救")][TestCase("目标死亡")][TestCase("眩晕")]
        public void T09_BreakCharge(string mode){
            var g=Room("00");var e=g.Battle.foes.First();g.Battle.order=new(){4,3,2,1};
            Assert.True(g.Act(SpecialStart(3),e.id));
            g.Battle.round++;g.Battle.order=new(){3,4,2,1};
            if(mode=="眩晕")g.Status(4).stun=1;
            if(mode=="目标死亡")e.hp=0;
            if(mode is "获救" or "被抓")e.held=4;
            if(mode=="获救")Assert.True(g.Act(9,e.id));else Assert.True(g.Act(4,3));
            Assert.Zero(g.Status(4).releaseAt);
            Assert.AreEqual(mode is "获救" or "眩晕"?2:4,g.Current.id);
            Assert.AreEqual(mode=="获救",g.history.Any(h=>h.Contains("蓄力强攻")));
        }
        [Test] public void T10_MissGearStun(){
            var g=Room();var e=g.Battle.foes.First();g.roll=()=>99;
            g.Battle.order=new(){2,3,4,1};Assert.True(g.Act(SpecialStart(1)+1,e.id));Assert.AreEqual(100,e.hp);
            g.Ally(2).gear=2;g.Status(2).stun=1;
            g.Battle.round++;g.Battle.order=new(){3,2,1};
            Assert.True(g.Act(4,3));Assert.AreEqual(1,g.Current.id);Assert.Zero(g.Status(2).skipAt+g.Status(2).stun);
        }
        [Test] public void T10_AllOverdraw(){
            var g=Room();var e=g.Battle.foes.First();e.hp=500;
            g.Battle.order=new(){4,3,2,1,e.id};
            for(int i=0;i<4;i++)Assert.True(g.Act(SpecialStart(g.Current.job)+1,e.id));
            Assert.AreEqual(3,g.Battle.round);Assert.AreEqual(4,g.history.Count(h=>h.Contains("透支，跳过本轮")));
        }
        [Test] public void T12_TwoAreas(){
            var normal=Room();var hard=HospitalCampaign.Challenge(7);
            hard.trip.party.RemoveAll(u=>u.escort);hard.trip.sites[1].mobs="0";hard.trip.sites[1].fight.seed=8468;
            hard.roll=()=>50;hard.Travel(1);hard.Battle.foes.First().hp=100;
            foreach(var g in new[]{normal,hard}){
                g.Battle.order=new(){4,3,2,1};
                Assert.True(g.Act(0,g.Battle.foes.First().id));
            }
            Assert.AreEqual(normal.Battle.foes.First().hp,hard.Battle.foes.First().hp);
        }
        [Test] public void T12_ResourceBoss(){
            var g=HospitalCampaign.Example(9);g.roll=()=>50;
            int n=0;while(g.state==ScreenState.Combat){
                Assert.Less(++n,60);Assert.False(g.Battle.window);
                var u=g.Current;int k=g.Blocked(8)==""?8:g.Blocked(0)==""?0:3;
                Assert.True(g.Act(k,g.Targets(k).First()));
            }
            Assert.AreEqual(2,g.trip.kills);int count=g.trip.bandages;
            HospitalTripActions.Collect(g);HospitalTripActions.Collect(g);Assert.AreEqual(count+2,g.trip.bandages);
        }

        [Test] public void R8_EscortTickClearsDeadTargetsAndSluggish(){
            var g=Room();
            var dead=new Person{id=++g.nextId,escort=true,hp=2,max=56,name="伤员"};
            var live=new Person{id=++g.nextId,escort=true,hp=56,max=56,name="病人"};
            g.trip.party.AddRange(new[]{dead,live});
            g.Status(dead.id).poison=1;g.Status(live.id).sluggish=1;
            var e=g.Battle.foes.First();e.aim.targets=new(){dead.id,live.id};
            g.Battle.order=new(){4};
            Assert.True(g.Act(4,4));Assert.True(dead.dead);
            CollectionAssert.AreEqual(new[]{live.id},e.aim.targets);
            Assert.Zero(g.Status(live.id).sluggish);
            Assert.DoesNotThrow(()=>g.Odds(e.id,e.aim.targets[0],e.aim.mod));
        }
        [Test] public void R8_EnrageForecastMatchesHit(){
            var g=HospitalCampaign.Example(9);g.roll=()=>50;
            var e=g.Battle.foes.Single(v=>v.boss);
            e.hp=65;e.charging=true;e.aim.kind="harm";e.aim.move="猛砸";
            g.Battle.order=new(){4,e.id,3};
            string before=JsonUtility.ToJson(g);
            string report=string.Join(" ",g.Preview(1,e.id));
            StringAssert.Contains("半血狂暴",report);
            StringAssert.Contains("实扣24",report);
            Assert.AreEqual(before,JsonUtility.ToJson(g));
            Assert.True(g.Act(1,e.id));Assert.AreEqual(24,g.trip.damage);
        }
        [Test] public void R8_PreviewReinforcementPreventsFalseEscape(){
            var g=Room("00");var f=g.Battle;var e=f.foes.First();
            e.hp=1;f.foes.Last().stun=1;
            f.pending.Add(new Hostile{id=++g.nextId,type=3,extra=true,hp=36,name="候场"});
            f.order=new(){4,3};
            Assert.False(g.Preview(0,e.id).Any(row=>row.Contains("可无损脱战")||row.Contains("可脱战")));
            Assert.True(g.Act(0,e.id));Assert.IsEmpty(f.pending);Assert.False(f.window);
            Assert.True(f.foes.Any(x=>x.name=="候场"));
        }
        [Test] public void R8_ImpossibleBranches(){
            var g=Room("2");var target=g.Battle.foes.First().id;
            Assert.AreEqual(100,g.Odds(4,target,Skill(3,0).mod).hit);
            CollectionAssert.DoesNotContain(g.Preview(0,target),"失手");
            g.Current.stats.critical=100;
            Assert.False(g.Preview(0,target).Any(s=>s.StartsWith("普通命中")));
            g.Current.stats.hit=-100;
            var rows=g.Preview(0,target);
            CollectionAssert.Contains(rows,"失手");
            Assert.False(rows.Any(s=>s.StartsWith("暴击")||s.StartsWith("普通命中")));
        }
        [TestCase(false)]
        [TestCase(true)]
        public void R9_StunForecastSplitsTargets(bool reverse){
            var g=Room("01");var f=g.Battle;var u=g.Ally(2);
            f.order=new(){2,3};u.level=4;u.gear=1;
            g.Boost(u,new Attributes{hit=5},2,1);
            var normal=f.foes[0];var biter=f.foes[1];var mod=Skill(1,2).mod;
            Assert.AreEqual(100,g.Odds(2,normal.id,mod).hit);
            Assert.AreEqual(98,g.Odds(2,biter.id,mod).hit);
            int target=reverse?biter.id:normal.id;
            string before=JsonUtility.ToJson(g);
            var preview=new CombatController(g,null).Bind().Preview(2,target);
            Assert.AreEqual(12,preview.Branches.Count);
            Assert.AreEqual(8,preview.Branches.Count(b=>b.canLeave));
            Assert.True(preview.Branches.All(b=>b.target==target&&b.secondary!=target));
            preview.Cancel();
            Assert.AreEqual(Reply.Expired,preview.Accept());
            var rows=g.Preview(2,target);
            Assert.AreEqual(before,JsonUtility.ToJson(g));
            string mixed=reverse?"主目标失手 · 副目标普通命中":"主目标普通命中 · 副目标失手";
            Assert.False(rows.Any(s=>s.Contains(reverse?"副目标失手":"主目标失手")));
            Assert.AreEqual(12,rows.Count(s=>s.StartsWith("主目标")&&s.Contains(" · 副目标")));
            Assert.AreEqual(8,rows.Count(s=>s.Contains("可无损脱战")));
            foreach(string edge in new[]{"最低伤害","最高伤害"}){
                int start=Array.IndexOf(rows,mixed+" · "+edge);
                Assert.GreaterOrEqual(start,0);
                var lines=rows.Skip(start+1).TakeWhile(s=>!s.StartsWith("主目标")).ToArray();
                Assert.True(lines.Any(s=>s.Contains("撕咬者 未命中")));
                Assert.False(lines.Any(s=>s.Contains("可无损脱战")));
            }
            var rolls=new System.Collections.Generic.Queue<int>(reverse?new[]{99,50,50}:new[]{50,50,99});
            g.roll=()=>rolls.Dequeue();
            Assert.True(g.Act(2,target));Assert.False(f.window);
            Assert.AreEqual(1,normal.stun);Assert.Zero(biter.stun);
        }
        [Test] public void R8_OnlyUsefulCleanses(){
            var g=Room();g.Battle.order=new(){3,1};
            var x=g.Status(2);x.poison=1;
            Assert.False(g.Act(1,2));Assert.True(g.Targets(2).Contains(2));
            x.poison=0;x.bleed=1;
            Assert.False(g.Act(2,2));Assert.False(g.Guard(g.Current).once);
            Assert.True(g.Targets(1).Contains(2));
            g.Ally(2).hp--;Assert.True(g.Targets(2).Contains(2));
        }
        [Test] public void R8_DebtAndFixedDamage(){
            var g=HospitalCampaign.Example(9);
            var elite=g.Battle.foes.Single(e=>e.elite);
            Assert.AreEqual("7",elite.aim.DamageLabel(0));
            Assert.AreEqual("22",g.Battle.foes.Single(e=>e.boss).aim.DamageLabel(0));
            elite.aim=new Intent{kind="basic",move="扑抓",targets=new(){1}};
            elite.fx.skipAt=g.Battle.round+1;
            Assert.False(g.Act(6,elite.id));Assert.Zero(elite.held);
            elite.fx.skipAt=0;Assert.True(g.Targets(6).Contains(elite.id));
        }
        [Test] public void R8_RejectWrongReferences(){
            foreach(var invalid in new[]{Skill(2,1),Skill(2,2),Skill(1,1),Skill(3,2),Skill(1,SpecialStart(1))})
                Assert.Throws<ArgumentException>(()=>new Technique(invalid,220,true));
            Assert.Throws<ArgumentException>(()=>new Technique(0,Skill(1,0),140,false));
            for(int job=0;job<4;job++){
                var basic=Skill(job,SpecialStart(job)).reference;
                Assert.AreSame(basic,new Technique(job,basic,220,true).reference);
            }
        }
    }
}
