using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Expedition.Tests
{
    public class CombatGrid
    {
        SaveGame s;
        Battle b;
        Fighter Hero(Job job)=>b.fighters.First(x=>!x.Enemy && x.unit.job==job);
        Fighter Foe(int slot)=>b.fighters.Single(x=>x.Enemy && x.unit.slot==slot);
        void Start(params string[] names)
        {
            s=SaveGame.Create("grid");
            s.activeRun=new Run{id="fixture",position="lab",rooms=Rules.Hospital(),squad=s.camp.roster.Select(x=>x.id).ToList()};
            b=Battle.Start(s,names,false);
        }
        void Step(Move move=Move.招架,Fighter target=null,Fighter helper=null)
        {
            var f=b.Actor;
            var c=new Command{type=f.Enemy?ActionType.ResolveAssist:ActionType.Act,actorId=f.id,
                move=move,target=target?.id??f.id,hitId=b.HitId,helperId=helper?.id};
            Assert.IsNull(b.Step(s,c,new List<string>()));
        }

        [TestCase(Job.战士,100,12,5,4,1)]
        [TestCase(Job.爆破手,85,9,6,6,2)]
        [TestCase(Job.护士,65,8,7,7,3)]
        [TestCase(Job.狙击手,70,7,9,9,4)]
        public void BaseJob(Job job,int hp,int guard,int speed,int agility,int slot)
        {
            Start("普通丧尸");
            var m=Hero(job).unit;
            Assert.AreEqual((hp,hp,guard,guard,speed,agility,slot),(m.hp,m.maxHp,m.guard,m.maxGuard,m.speed,m.agility,m.slot));
        }

        [TestCase(Job.战士,Move.挥砍,"12","12",14)]
        [TestCase(Job.战士,Move.盾击,"12","12",8)]
        [TestCase(Job.战士,Move.拖拽,"12","34",6)]
        [TestCase(Job.爆破手,Move.短点射,"234","123",10)]
        [TestCase(Job.爆破手,Move.破片弹,"234","1234",9)]
        [TestCase(Job.爆破手,Move.震撼弹,"234","234",5)]
        [TestCase(Job.护士,Move.手枪射击,"1234","123",8)]
        [TestCase(Job.护士,Move.包扎,"234","1234",0)]
        [TestCase(Job.护士,Move.急救,"34","1234",0)]
        [TestCase(Job.狙击手,Move.精准射击,"34","234",18)]
        [TestCase(Job.狙击手,Move.侧臂射击,"123","12",10)]
        [TestCase(Job.狙击手,Move.弱点标记,"234","1234",0)]
        [TestCase(Job.战士,Move.应急射击,"1234","1234",5)]
        [TestCase(Job.爆破手,Move.应急射击,"1234","1234",5)]
        [TestCase(Job.护士,Move.应急射击,"1234","1234",5)]
        [TestCase(Job.狙击手,Move.应急射击,"1234","1234",5)]
        public void SkillRange(Job job,Move move,string from,string to,int damage)
        {
            Start("普通丧尸","普通丧尸","普通丧尸","普通丧尸");
            var actor=Hero(job);
            b.cursor=b.order.IndexOf(actor.id);
            foreach(var t in b.fighters) t.unit.hp--;
            for(int i=1;i<=4;i++)
            {
                var swap=b.fighters.Single(x=>!x.Enemy && x.unit.slot==i);
                swap.unit.slot=actor.unit.slot;
                actor.unit.slot=i;
                foreach(var t in b.fighters)
                {
                    bool heal=move==Move.包扎||move==Move.急救;
                    bool allow=heal!=t.Enemy && from.Contains(i.ToString()) && to.Contains(t.unit.slot.ToString());
                    Assert.AreEqual(allow,b.Legal(actor,move,t),$"{job} {i}->{t.name} {t.unit.slot}");
                }
            }
            Assert.AreEqual((damage,0),Battle.Stats(move));
        }

        [TestCase("普通丧尸",18,4,4,Move.抓挠,6,3)]
        [TestCase("撕咬者",22,7,7,Move.撕咬,6,18)]
        [TestCase("喷吐者",16,5,5,Move.喷吐,8,12)]
        [TestCase("巨型丧尸",54,3,2,Move.蓄力猛砸,16,6)]
        [TestCase("尸变战士",36,5,4,Move.本能护卫,0,0)]
        [TestCase("尸变护士",24,6,6,Move.扑抓,5,4)]
        [TestCase("尸变狙击手",22,8,8,Move.锁定扑击,14,12)]
        [TestCase("尸变爆破手",28,5,5,Move.引爆,12,16)]
        public void EnemyGrid(string name,int hp,int speed,int agility,Move move,int power,int infection)
        {
            var names=name=="喷吐者"?new[]{"普通丧尸","普通丧尸",name}:new[]{name,"普通丧尸"};
            Start(names);
            var slot=name=="喷吐者"?3:1;
            foreach(bool buff in new[]{false,true})
            {
                b=Battle.Start(s,names,buff);
                var foe=Foe(slot);
                int expected=buff && !name.StartsWith("尸变")?(int)Math.Round(hp*1.25,MidpointRounding.AwayFromZero):hp;
                Assert.AreEqual((expected,expected,speed,agility),(foe.unit.hp,foe.unit.maxHp,foe.unit.speed,foe.unit.agility));
                Assert.AreEqual(move,foe.intent);
                Assert.AreEqual((power,infection),Battle.Preview(foe));
                Assert.AreEqual(move==Move.引爆?4:1,foe.aims.Count);
            }
        }

        [Test] public void FirstAidAndBandage()
        {
            Start("普通丧尸");
            var n=Hero(Job.护士);
            n.unit.level=4;
            n.unit.guard=6;n.unit.hp=60;n.unit.infected=true;n.unit.infection=7;
            b.cursor=b.order.IndexOf(n.id);
            Step(Move.包扎,n);
            Assert.AreEqual((65,8,7,Defense.None),(n.unit.hp,n.unit.guard,n.unit.infection,n.defense));
            while(b.Actor!=n)Step();
            n.unit.hp=20;n.unit.guard=1;
            Assert.False(b.Legal(n,Move.包扎,n));
            Step(Move.急救,n);
            Assert.AreEqual((40,1),(n.unit.hp,n.unit.guard));
            while(b.Actor!=n)Step();
            Assert.False(b.Legal(n,Move.急救,n));
            Assert.True(b.Legal(n,Move.包扎,n));
            Step(Move.包扎,n);
            Assert.AreEqual(52,n.unit.hp);
        }

        [Test] public void ZombieNurseSelectsMostMissingThenLocks()
        {
            Start("尸变护士","普通丧尸","撕咬者");
            var n=Foe(1);
            var ally=Foe(2);
            var rival=Foe(3);
            ally.unit.hp=8;rival.unit.hp=15;
            b.cursor=b.order.IndexOf(n.id);
            Assert.AreEqual(Move.扑抓,n.intent);
            Step();
            Assert.AreEqual(Move.感染液,n.intent);
            Assert.AreEqual(ally.id,n.aim);
            rival.unit.hp=1;
            while(b.Actor!=n)Step();
            Step();
            Assert.AreEqual(18,ally.unit.hp);
            Assert.AreEqual(1,rival.unit.hp);
            Assert.AreEqual(2,n.cooldown);
            for(int i=0;i<2;i++)
            {
                while(b.Actor!=n)Step();
                Assert.AreEqual(Move.扑抓,n.intent);
                Step();
            }
            Assert.AreEqual(Move.感染液,n.intent);
            Assert.AreEqual(rival.id,n.aim);
        }

        [Test] public void GuardianInterceptsOnlyOnce()
        {
            Start("尸变战士","普通丧尸");
            var g=Foe(1);var t=Foe(2);
            b.cursor=b.order.IndexOf(g.id);
            Step();
            Assert.AreEqual(8,t.shield);
            while(b.Actor.Enemy)Step();
            Step(Move.应急射击,t);
            Assert.AreEqual(18,t.unit.hp);
            Assert.Zero(t.shield);
            Step(Move.手枪射击,t);
            Assert.AreEqual(10,t.unit.hp);
        }
    }
}
