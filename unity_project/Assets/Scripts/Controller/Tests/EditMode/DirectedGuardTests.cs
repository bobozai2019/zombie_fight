using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Expedition.Tests
{
    public class DirectedGuardTests
    {
        SaveGame save;
        Battle battle;
        Fighter self, ally, enemy, other;
        [SetUp] public void Begin()
        {
            save=SaveGame.Create("guard");
            var team=save.camp.roster;
            for(int i=0;i<team.Count;i++)team[i].slot=i+1;
            save.activeRun=new Run{id="trip",position="hall",rooms=Rules.Hospital(),squad=team.Select(x=>x.id).ToList()};
            battle=Battle.Begin(save,true,true);
            self=battle.fighters[0];ally=battle.fighters[1];other=battle.fighters[2];
            enemy=battle.fighters.First(x=>x.Enemy);
            var next=battle.fighters.Last();
            battle.order=new(){self.id,enemy.id,next.id,other.id,ally.id,battle.fighters[3].id};
            foreach(var e in new[]{enemy,next}) {e.aim=ally.id;e.aims=new(){ally.id};}
        }
        void Step(Move move=default,Fighter target=null)
        {
            var f=battle.Actor;
            Assert.IsNull(battle.Step(save,new Command{actorId=f.id,hitId=battle.HitId,
                type=f.Enemy?ActionType.ResolveAssist:ActionType.Act,move=move,target=target?.id},new List<string>()));
        }
        [Test] public void DirectedAssistSurvivesReloadAndBlocksOnce()
        {
            self.unit.level=4;
            Step(Move.招架,ally);
            Assert.Zero(self.Block);
            Assert.IsEmpty(battle.Helpers());
            var restored=JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(save));
            save=restored;battle=restored.activeRun.battle;
            Assert.AreEqual(self.id,battle.DirectedHelper().id);
            int guard=self.unit.guard;
            Step();
            var hit=battle.reports.Last();
            Assert.AreEqual(6,hit.assisted);Assert.Zero(hit.damage);Assert.Zero(hit.infection);
            Assert.AreEqual(guard-3,battle.Find(self.id).unit.guard);
            Assert.IsNull(battle.DirectedHelper());
            Step();
            Assert.AreEqual(6,battle.reports.Last().damage);
        }
        [Test] public void GuardingOthersDoesNotProtectSelfOrUnrelatedTargets()
        {
            enemy.aim=self.id;enemy.aims=new(){self.id};
            Step(Move.招架,ally);
            Assert.IsNull(battle.DirectedHelper());
            Step();
            Assert.AreEqual(6,battle.reports.Last().damage);
            Assert.AreSame(self,battle.DirectedHelper());
        }
        [Test] public void DodgeAndFullBlockDoNotSpendReservedGuard()
        {
            ally.defense=Defense.Dodge;
            Assert.False(battle.Legal(self,Move.招架,ally));
            Assert.False(battle.Legal(self,Move.招架,enemy));
            ally.defense=Defense.Guard;ally.unit.guard=6;
            Step(Move.招架,ally);
            Assert.IsNull(battle.DirectedHelper());
            Step();
            Assert.False(self.helped);
            Assert.AreSame(self,battle.DirectedHelper());
            ally.defense=Defense.Dodge;
            Assert.IsNull(battle.DirectedHelper());
            Step();
            Assert.False(self.helped);
        }
        [Test] public void OnlyOneVolunteerPerStrike()
        {
            other.defense=Defense.Guard;other.guardTarget=ally.id;
            ally.defense=Defense.Guard;ally.unit.guard=3;
            Step(Move.招架,ally);
            Step();
            Assert.AreEqual(3,battle.reports.Last().blocked);
            Assert.AreEqual(3,battle.reports.Last().assisted);
            Assert.True(self.helped);Assert.False(other.helped);
            Assert.AreSame(other,battle.DirectedHelper());
        }
        [Test] public void ExpiresAtNextAction()
        {
            enemy.aim=self.id;enemy.aims=new(){self.id};
            battle.order=new(){self.id,enemy.id,self.id};
            Step(Move.招架,ally);Step();
            Assert.IsNull(self.guardTarget);Assert.AreEqual(Defense.None,self.defense);
        }
        [TestCase(0,false,false,18,5)]
        [TestCase(8,false,false,18,0)]
        [TestCase(8,true,true,18,5)]
        [TestCase(0,true,true,9,9)]
        public void PreviewMatchesActualHealth(int shield,bool mark,bool tuned,int hp,int loss)
        {
            enemy.shield=shield;enemy.marked=mark;enemy.unit.hp=hp;
            if(tuned)save.activeRun.calibrated=self.id;
            var before=JsonUtility.ToJson(save);
            Assert.AreEqual(loss,Battle.PreviewDamage(save,self,Move.应急射击,enemy));
            Assert.Zero(Battle.PreviewDamage(save,self,Move.弱点标记,enemy));
            Assert.AreEqual(before,JsonUtility.ToJson(save));
            Step(Move.应急射击,enemy);
            Assert.AreEqual(hp-loss,enemy.unit.hp);
            Assert.AreEqual(hp==loss,battle.reports.Last().killed);
        }
    }
}
