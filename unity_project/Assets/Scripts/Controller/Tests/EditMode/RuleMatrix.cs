using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;

namespace Expedition.Tests
{
    public class RuleMatrix
    {
        SaveGame state;
        Battle battle;
        void Start(params string[] names)
        {
            state=SaveGame.Create("matrix");
            var roster=state.camp.roster;
            int slot=0;
            foreach(var m in roster) m.slot=++slot;
            state.activeRun=new Run{id="matrix",rooms=Rules.Hospital(),position="lab",squad=roster.Select(m=>m.id).ToList()};
            battle=Battle.Start(state,names,false);
        }
        void Step(Move move=Move.招架,Fighter target=null)
        {
            var f=battle.Actor;
            var cmd=new Command{type=f.Enemy?ActionType.ResolveAssist:ActionType.Act,actorId=f.id,
                target=target?.id??f.id,hitId=battle.HitId,move=move};
            Assert.IsNull(battle.Step(state,cmd,new List<string>()));
        }
        [TestCase(false,false)]
        [TestCase(true,false)]
        [TestCase(false,true)]
        public void TieBreak(bool swapSlots,bool swapAgility)
        {
            Start("普通丧尸");
            var all=battle.fighters;
            var first=all[1];var second=all[2];var enemy=all.Last();
            all[0].serial=5;
            enemy.serial=1;
            all[0].unit.speed=all[3].unit.speed=5;
            first.unit.speed=second.unit.speed=enemy.unit.speed=8;
            enemy.unit.agility=14;
            first.unit.agility=swapAgility?10:4;
            second.unit.agility=swapAgility?4:10;
            if(swapSlots){first.unit.slot=3;second.unit.slot=2;}
            while(battle.round==1) Step();
            CollectionAssert.AreEqual(new[]{2,3,1},battle.order.Take(3).Select(id=>battle.Find(id).serial));
        }
        [Test] public void FlashThenShield()
        {
            Start("普通丧尸","巨型丧尸");
            var t=battle.fighters.Last();
            Step();Step();
            Step(Move.震撼弹,t);
            Assert.AreEqual(1,t.skip);
            Step(Move.盾击,t);
            Assert.AreEqual(1,t.skip);
            Assert.AreEqual(41,t.unit.hp);
            Step();
            Assert.AreEqual(1,t.consecutive);
            Assert.AreEqual(0,t.skip);
            var demo=battle.fighters[1];
            demo.flashCooldown=0;
            Step();Step();Step(Move.震撼弹,t);
            Assert.AreEqual(36,t.unit.hp);
            Assert.AreEqual(0,t.skip);
            Step();Step();Step();
            Assert.AreEqual(0,t.consecutive);
            Battle.Control(t,1);
            Assert.AreEqual(1,t.skip);
        }
        [Test] public void ShieldThenFlashFromTwoOperators()
        {
            Start("普通丧尸","巨型丧尸");
            // Arrange two demolition specialists so the second can act while the first is cooling down.
            var t=battle.fighters.Last();
            var team=battle.fighters;
            team[2].unit.job=Job.爆破手;
            team[0].unit.speed=8;
            battle.order=battle.order.OrderByDescending(id=>battle.Find(id).unit.speed).ToList();
            Step();
            Step(Move.盾击,t);
            Step();
            Step(Move.震撼弹,t);
            Assert.AreEqual(1,t.skip);
            Assert.AreEqual(41,t.unit.hp);
            Step();
            Assert.AreEqual(1,t.consecutive);
            Step();Step();Step(Move.震撼弹,t);
            Assert.AreEqual(36,t.unit.hp);
            Assert.Zero(t.skip);
            Assert.Greater(team[1].flashCooldown,0);
            Step();Step();Step();
            Assert.Zero(t.consecutive);
            Battle.Control(t,1);
            Assert.AreEqual(1,t.skip);
        }
        [Test] public void AssistOnceAndRearFallback()
        {
            Start("普通丧尸","普通丧尸","普通丧尸","普通丧尸");
            var guard=battle.fighters[0];
            var ally=battle.fighters[1];
            var enemy=battle.fighters.Last();
            guard.defense=Defense.Guard;guard.unit.guard=5;guard.unit.level=4;
            var hit=Hit.Resolve(enemy,ally,6,3,guard,null);
            Assert.AreEqual(5,hit.assisted);
            Assert.AreEqual(2,guard.Block);
            Assert.AreEqual(1,hit.damage);
            Assert.False(guard.CanHelp);
            Assert.Zero(Hit.Resolve(enemy,ally,6,3,guard,null).assisted);
            foreach(var f in battle.fighters.Where(f=>f!=guard && f!=enemy)) f.unit.hp=0;
            guard.unit.slot=4;
            battle.order=new List<string>{guard.id,enemy.id};
            battle.cursor=0;
            enemy.planned=false;
            Step();
            Step();
            Assert.AreEqual(Move.扑抓,enemy.intent);
            Assert.AreEqual(guard.id,enemy.aim);
            Assert.True(battle.Legal(guard,Move.应急射击,enemy));
            Step(Move.应急射击,enemy);
            Step();
            Assert.AreEqual(13,enemy.unit.hp);
            Assert.AreEqual(95,guard.unit.hp);
        }
    }
}
