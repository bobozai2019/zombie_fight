using System;
using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;

namespace Expedition.Tests
{
    public class BattleTests
    {
        SaveGame state;
        Battle b;
        Fighter nurse, warrior, sniper, demo, biter;
        [SetUp] public void Init()
        {
            var s = SaveGame.Create("fixture");
            state = new Session(s,()=>73).Execute(new Command {
                commandId="go", squad=s.camp.roster.Select(m=>m.id).ToArray(), doses=2
            }).snapshot;
            state.activeRun.position="hall";
            b=Battle.Begin(state,true,true,false,false);
            warrior=b.fighters[0]; demo=b.fighters[1]; nurse=b.fighters[2]; sniper=b.fighters[3]; biter=b.fighters[4];
        }
        [Test] public void SpeedSideSerialAndFocus()
        {
            CollectionAssert.AreEqual(new[]{4,3,5,6,2,1,7,8},b.order.Select(id=>b.Find(id).serial));
            Assert.True(b.fighters.Where(f=>f.Enemy).All(e=>e.aim==demo.id));
            Assert.AreEqual(Move.撕咬,biter.intent);
            Assert.False(b.Legal(sniper,Move.精准射击,biter));
            Assert.True(b.Legal(sniper,Move.精准射击,b.fighters[5]));
        }
        [Test] public void GuardRemainderAndHalfUp()
        {
            nurse.defense=Defense.Guard;
            var first=Hit.Resolve(biter,nurse,6,18,null,null);
            Assert.AreEqual(0,first.damage);
            Assert.AreEqual(2,nurse.Block);
            var second=Hit.Resolve(biter,nurse,6,18,null,null);
            Assert.AreEqual(4,second.damage);
            Assert.AreEqual(12,second.infection);
            Assert.AreEqual(61,nurse.unit.hp);
            Assert.AreEqual(Defense.None,nurse.defense);
            nurse.defense=Defense.Guard;
            nurse.unit.guard=5;
            Assert.AreEqual(1,Hit.Resolve(biter,nurse,6,3,null,null).infection);
        }
        [TestCase(60,0,0)]
        [TestCase(61,6,18)]
        public void DodgeBoundary(int roll,int damage,int infection)
        {
            warrior.defense=Defense.Guard;
            sniper.defense=Defense.Dodge;
            var h=Hit.Resolve(biter,sniper,6,18,warrior,()=>roll);
            Assert.AreEqual(damage,h.damage);
            Assert.AreEqual(infection,h.infection);
            Assert.AreEqual(12,warrior.Block);
            Assert.AreEqual(Defense.None,sniper.defense);
            Assert.AreEqual(6,Hit.Resolve(biter,sniper,6,18,warrior,null).assisted);
            Assert.AreEqual(0,Hit.Resolve(biter,sniper,6,18,warrior,null).assisted);
        }
        [Test] public void LethalBeforeConversion()
        {
            demo.unit.infection=95;
            demo.unit.hp=6;
            var h=Hit.Resolve(biter,demo,6,18,null,null);
            Assert.True(h.killed);
            Assert.False(h.turned);
            Assert.AreEqual(95,demo.unit.infection);
        }
        Command Next(SaveGame s,Move move=Move.应急射击,string target=null)
        {
            var battle=s.activeRun.battle;
            var f=battle.Actor;
            return new Command {
                commandId="act-"+s.revision,expectedRevision=s.revision,runId=s.RunId,
                type=f.Enemy?ActionType.ResolveAssist:ActionType.Act, actorId=f.id,hitId=battle.HitId,
                move=move,target=target??battle.fighters.FirstOrDefault(x=>x.Enemy && x.Alive)?.id
            };
        }
        [Test] public void DefenseConsumesActionAndSkippedTurnExpires()
        {
            nurse.skip=1;
            var game=new Session(state);
            var c=Next(state,Move.招架,sniper.id);
            var result=game.Execute(c);
            Assert.True(result.accepted);
            Assert.AreEqual(biter.id,result.snapshot.activeRun.battle.Actor.id);
            Assert.AreEqual(Defense.Guard,result.snapshot.activeRun.battle.Find(sniper.id).defense);
            c.commandId="second"; c.expectedRevision++;
            Assert.False(game.Execute(c).accepted);
            var s=result.snapshot;
            while (s.activeRun.battle.round==1)
            {
                var r=game.Execute(Next(s));
                Assert.True(r.accepted);
                s=r.snapshot;
            }
            Assert.AreEqual(Defense.None,s.activeRun.battle.Find(sniper.id).defense);
            Assert.AreEqual(7,s.activeRun.battle.Find(sniper.id).unit.guard);
        }
        [Test] public void EnemyOpenerLocksIdentity()
        {
            foreach (var m in state.camp.roster) m.speed=1;
            demo.unit.hp=6;
            b=Battle.Begin(state,true,true);
            Assert.True(b.Actor.Enemy);
            var game=new Session(state);
            var s=game.Execute(Next(state)).snapshot;
            Assert.AreEqual("",s.activeRun.battle.Actor.aim);
            var result=game.Execute(Next(s));
            CollectionAssert.Contains(result.events,"目标失效");
            Assert.AreEqual(1,result.snapshot.activeRun.battle.reports.Count);
        }
        [Test] public void AssistResumeAndDecline()
        {
            var game=new Session(state);
            var s=game.Execute(Next(state,Move.招架,sniper.id)).snapshot;
            s=game.Execute(Next(s,Move.招架,nurse.id)).snapshot;
            var c=Next(s);
            c.helperId=nurse.id;
            var resumed=new Session(s);
            var reply=resumed.Execute(c);
            Assert.True(reply.accepted);
            var battle=reply.snapshot.activeRun.battle;
            Assert.AreEqual(2,battle.Find(nurse.id).Block);
            Assert.False(battle.Helpers().Any(x=>x.id==nurse.id));
            Assert.AreEqual(85,battle.Find(demo.id).unit.hp);
            var decline=resumed.Execute(Next(reply.snapshot));
            Assert.AreEqual(79,decline.snapshot.activeRun.battle.Find(demo.id).unit.hp);
        }
        [TestCase(true)]
        [TestCase(false)]
        public void Replay(bool win)
        {
            if (!win) foreach (var f in b.fighters.Where(x=>!x.Enemy)) f.unit.hp=4;
            string Run()
            {
                var game=new Session(state);
                var s=game.Snapshot;
                var log=new List<string>();
                while (s.phase==Phase.Battle && s.revision<120)
                {
                    var actor=s.activeRun.battle.Actor;
                    var c=Next(s);
                    if (!win && !actor.Enemy) {c.move=Move.躲闪;c.target=actor.id;}
                    var reply=game.Execute(c);
                    Assert.True(reply.accepted,reply.errorCode);
                    s=reply.snapshot;
                    log.AddRange(reply.events);
                }
                Assert.AreEqual(win?Phase.Explore:Phase.Failed,s.phase);
                Assert.AreEqual(win,s.activeRun.battle.Won);
                return string.Join("\n",log)+"\n"+game.Serialize();
            }
            Assert.AreEqual(Run(),Run());
        }
    }
}
