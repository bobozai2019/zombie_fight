using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Expedition.Tests
{
    public class RuleExamples
    {
        SaveGame s;
        Battle b;
        Member nurse,warrior;
        Fighter N=>b.Find(nurse.id);
        Fighter W=>b.Find(warrior.id);
        [SetUp] public void Prepare()
        {
            s=SaveGame.Create("check");
            nurse=s.camp.roster[2];
            warrior=s.camp.roster[0];
            nurse.speed=12; nurse.slot=2; warrior.speed=8;
            s.activeRun=new Run {id="round",position="hall",doses=2,rooms=Rules.Hospital(),squad=new List<string>{nurse.id,warrior.id}};
            b=Battle.Begin(s,true,true);
        }
        void Act(Move m=Move.招架,Fighter t=null)
        {
            var f=b.Actor;
            var c=new Command{type=f.Enemy?ActionType.ResolveAssist:ActionType.Act,hitId=b.HitId,
                actorId=f.id,target=t?.id??f.id,move=m};
            Assert.IsNull(b.Step(s,c,new List<string>()));
        }
        [Test] public void NextIntentVisibleBeforeRoundEnds()
        {
            while(!b.Actor.Enemy) Act();
            var enemy=b.Actor;
            Act();
            Assert.True(enemy.planned);
            Assert.IsNotEmpty(enemy.aim);
            var locked=enemy.aim;
            b.Find(locked).unit.hp=99;
            int round=b.round;
            while(b.round==round) Act();
            Assert.AreEqual(locked,enemy.aim);
        }
        [Test] public void LockedFocusAndKill()
        {
            var first=b.fighters[2];var last=b.fighters[3];
            first.unit.speed=10; last.unit.speed=6;
            first.unit.hp=last.unit.hp=10;
            b.order=b.fighters.OrderByDescending(f=>f.unit.speed).Select(f=>f.id).ToList();
            CollectionAssert.AreEqual(new[]{N.id,first.id,W.id,last.id},b.order);
            Assert.AreEqual(N.id,last.aim);
            Assert.AreEqual(N.id,first.aim);
            Assert.AreEqual((6,18),Battle.Preview(first));
            Act(); Act(); Act(Move.挥砍,last);
            Assert.False(last.Alive);
            CollectionAssert.DoesNotContain(b.order,last.id);
            Assert.AreEqual("",last.aim);
        }
        [Test] public void SwapAndEmptySeat()
        {
            warrior.slot=3; nurse.slot=1;
            Act();
            Assert.False(b.Legal(W,Move.盾击,b.fighters[2]));
            Act(Move.前进);
            Assert.AreEqual(2,warrior.slot);
            Act();Act();Act();
            Assert.True(b.Legal(W,Move.盾击,b.fighters[2]));
            Act(Move.前进);
            Assert.AreEqual(1,warrior.slot);
            Assert.AreEqual(2,nurse.slot);
        }
        [Test] public void UnusedDodgeExpires()
        {
            foreach(var enemy in b.fighters.Where(f=>f.Enemy)) enemy.aim=warrior.id;
            nurse.hp--;
            Act(Move.躲闪);Act();Act();Act();
            Assert.AreEqual(Defense.None,N.defense);
            Act(Move.包扎,N);
            Assert.AreEqual(65,nurse.hp);
            Assert.AreEqual(Defense.None,N.defense);
        }
        [Test] public void RoundEachHitIndependently()
        {
            for(int i=0;i<2;i++)
            {
                nurse.guard=3;
                N.defense=Defense.Guard;
                var hit=Hit.Resolve(b.fighters.Last(),N,4,2,null,null);
                Assert.AreEqual(1,hit.infection);
            }
            Assert.AreEqual(2,nurse.infection);
        }
        [Test] public void CapacityForTurnedOnly()
        {
            s.activeRun.squad=s.camp.roster.Select(m=>m.id).ToList();
            nurse.slot=3;
            Assert.Throws<ArgumentOutOfRangeException>(()=>Battle.Begin(s,false,false,false,false,false));
            foreach(var m in s.camp.roster) m.infection=100;
            b=Battle.Begin(s,false,false,false,false);
            Assert.AreEqual(4,b.fighters.Count(f=>f.extra));
            Assert.AreEqual(8,b.fighters.Count(f=>f.Enemy));
            Assert.AreEqual(Phase.Failed,s.phase);
        }
        [Test] public void ControlNeverAdds()
        {
            Battle.Control(N,1);
            Battle.Control(N,1);
            Assert.AreEqual(1,N.skip);
            Battle.Control(N,2);
            Assert.AreEqual(2,N.skip);
        }
        [Test] public void DoubleDoseAndLock()
        {
            nurse.infected=true;nurse.infection=96;
            var game=new Session(s);
            for(int i=0;i<3;i++)
            {
                var r=game.Execute(new Command{commandId="drug"+i,expectedRevision=i,runId="round",type=ActionType.UseDose,target=nurse.id});
                Assert.AreEqual(i<2,r.accepted);
                Assert.AreEqual(i==0?86:76,r.snapshot.activeRun.battle.Actor.unit.infection);
                Assert.AreEqual(i==0?1:0,r.snapshot.activeRun.doses);
            }
            var cmd=new Command{commandId="guard",expectedRevision=2,runId="round",type=ActionType.Act,actorId=nurse.id,target=nurse.id,move=Move.招架};
            Assert.True(game.Execute(cmd).accepted);
            Assert.AreEqual(warrior.id,game.Snapshot.activeRun.battle.Actor.id);
        }
        [Test] public void FiveOnly()
        {
            var save=SaveGame.Create("stock");
            save.camp.clinicUpgraded=true;save.camp.stock=1;
            var game=new Session(save,()=>17);
            var c=new Command{commandId="go",doses=5,fromStock=1,squad=save.camp.roster.Select(x=>x.id).ToArray()};
            Assert.False(game.Execute(c).accepted);
            c.fromStock=0;
            Assert.True(game.Execute(c).accepted);
            Assert.AreEqual(5,game.Snapshot.activeRun.doses);
        }
        [TestCase(94,Phase.Camp)]
        [TestCase(95,Phase.Failed)]
        public void LastSurvivor(int infection,Phase phase)
        {
            s.phase=Phase.Return;
            s.activeRun.hasSample=true;
            s.activeRun.squad.Remove(warrior.id);
            nurse.infected=true;nurse.infection=infection;
            var game=new Session(s);
            var r=game.Execute(new Command{commandId="move",runId="round",type=ActionType.Travel,target="gate",confirmed=true});
            Assert.True(r.accepted);
            Assert.AreEqual(phase,r.snapshot.phase);
            Assert.AreEqual(infection==94?1:0,r.snapshot.camp.points);
            if(infection==94)
            {
                var m=r.snapshot.camp.roster.Find(x=>x.id==nurse.id);
                Assert.False(m.infected);Assert.AreEqual(0,m.infection);
            }
        }
        [Test] public void MultiLineIndependentRewards()
        {
            var run=new Run{mission="freight",bandages=2,ownBandages=2,issuedBandages=0};
            foreach(var item in new[]{"food","ammo","bandage"})
                run.freight.Add(new Freight{item=item,needed=5,remaining=5,fullReward=12});
            for(int i=0;i<2;i++) Assert.True(run.Consume("food"));
            for(int i=0;i<5;i++) Assert.True(run.Consume("ammo"));
            for(int i=0;i<3;i++) Assert.True(run.UseBandage());
            string preview=run.PreviewDelivery();
            run.CloseOrder();
            Assert.AreEqual(preview,run.deliveryText);
            Assert.AreEqual(16,run.food);
            Assert.False(run.fullDelivery);
            Assert.AreEqual(0,run.bandages);
            Assert.AreEqual(0,run.Total("ammo"));
        }
    }
}
