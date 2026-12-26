using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
namespace Expedition.Tests
{
    public class BoundaryTests
    {
        Fighter Member(Job job)
        {
            var m=Rules.FirstTeam("test")[(int)job];
            return new Fighter{id=m.id,name=job.ToString(),unit=m};
        }

        [TestCase(2,8,6,1,4,4,0,0)]
        [TestCase(0,4,6,1,4,0,2,6)]
        [TestCase(0,8,9,1,6,2,3,6)]
        [TestCase(0,5,6,4,5,2,1,3)]
        [TestCase(6,5,6,4,0,5,0,0)]
        public void GuardMatrix(int personal,int backup,int attack,int level,int saved,int balance,int damage,int infection)
        {
            var nurse=Member(Job.护士);
            var guard=Member(Job.战士);
            guard.defense=nurse.defense=Defense.Guard;
            guard.unit.level=level;
            guard.unit.guard=backup;
            nurse.unit.guard=personal;
            var h=Hit.Resolve(Member(Job.爆破手),nurse,attack,18,guard,null);
            Assert.AreEqual(saved,h.assisted);
            Assert.AreEqual(balance,guard.unit.guard);
            Assert.AreEqual(damage,h.damage);
            Assert.AreEqual(infection,h.infection);
            Assert.AreEqual(saved>0,guard.helped);
            Assert.AreEqual(0,nurse.unit.guard);
        }
        [TestCase(8,8,50)]
        [TestCase(1,11,10)]
        [TestCase(11,1,85)]
        [TestCase(10,8,60)]
        public void AgilityMatrix(int defense,int attack,int expected)
        {
            var a=Member(Job.护士);
            var b=Member(Job.战士);
            a.unit.agility=defense;
            b.unit.agility=attack;
            Assert.AreEqual(expected,a.DodgeChance(b));
            var h=Hit.Resolve(b,a,6,18,null,null);
            Assert.AreEqual(6,h.damage);
            Assert.AreEqual(0,h.roll);
        }

        [TestCase(Job.战士,"store")]
        [TestCase(Job.爆破手,"link")]
        [TestCase(Job.护士,"med")]
        [TestCase(Job.狙击手,"a")]
        public void UseMapSkillOnce(Job job,string target)
        {
            var s=SaveGame.Create("skills");
            var run=new Run{id="trip"};
            s.phase=Phase.Explore;
            s.activeRun=run;
            run.squad=s.camp.roster.Select(m=>m.id).ToList();
            for(uint i=1;i<600;i++)
            {
                run.rng=i*7919;
                run.rooms=Layout.Generate(run,0);
                if(run.rooms.Any(r=>r.id==target && (target!="link" || r.locked))) break;
            }
            var room=run.rooms.Single(r=>r.id==target);
            run.position=job==Job.护士?target:job==Job.狙击手?"gate":room.doors.First();
            run.rooms.Single(r=>r.id==run.position).cleared=true;
            var m=s.camp.roster[(int)job];
            m.charges=1;
            var game=new Session(s);
            var c=new Command{type=ActionType.MapSkill,runId="trip",commandId="a",actorId=m.id,target=target};
            Assert.True(game.Execute(c).accepted);
            game=new Session(game.Snapshot);
            var after=game.Snapshot.activeRun;
            Assert.AreEqual(0,after.depth);
            Assert.AreEqual(0,game.Snapshot.camp.roster[(int)job].charges);
            var result=after.rooms.Single(r=>r.id==target);
            Assert.False(result.locked);
            if(job==Job.护士) {Assert.AreEqual(3,after.bandages);Assert.True(result.searched);}
            if(job==Job.狙击手) {Assert.True(result.scouted);Assert.False(result.visited);}
            c.commandId="b";
            c.expectedRevision=1;
            string before=game.Serialize();
            Assert.False(game.Execute(c).accepted);
            Assert.AreEqual(before,game.Serialize());
        }

        [Test] public void LegacyKilledThenWipe()
        {
            var s=SaveGame.Create("legacy");
            s.camp.legacy.Add(new Legacy{id="old7",number=7,landmark="gate",area="hospital",job=Job.护士});
            var run=new Run{id="trip",rooms=Rules.Hospital(),position="hall"};
            s.activeRun=run;
            s.phase=Phase.Explore;
            run.squad=s.camp.roster.Select(m=>m.id).ToList();
            var room=run.rooms.Find(r=>r.id=="hall");
            room.enemies=2;
            Session.PlaceLegacy(s.camp,run);
            Assert.AreEqual("old7",room.legacyId);
            var battle=Battle.Start(s,new[]{"尸变护士","普通丧尸"},false);
            var old=battle.Find("old7");
            old.unit.hp=5;
            Assert.False(old.extra);
            var game=new Session(s);
            var killed=game.Execute(new Command{commandId="kill",runId=run.id,type=ActionType.Act,
                actorId=battle.Actor.id,target=old.id,move=Move.应急射击});
            Assert.True(killed.accepted);
            Assert.IsEmpty(killed.snapshot.camp.legacy);
            s=killed.snapshot;
            battle=s.activeRun.battle;
            Assert.IsEmpty(s.activeRun.rooms.Find(r=>r.id=="hall").relics);
            foreach(var actor in battle.fighters.Where(f=>!f.Enemy)) actor.unit.hp=0;
            var actorLeft=battle.fighters[0];
            actorLeft.unit.hp=1;
            var attacker=battle.fighters.Last();
            attacker.aim=actorLeft.id;
            attacker.aims=new List<string>{actorLeft.id};
            battle.cursor=battle.order.IndexOf(attacker.id);
            game=new Session(s);
            var wipe=game.Execute(new Command{commandId="wipe",expectedRevision=1,runId=run.id,
                actorId=attacker.id,hitId=battle.HitId,type=ActionType.ResolveAssist});
            Assert.AreEqual(Phase.Failed,wipe.snapshot.phase);
            Assert.IsEmpty(wipe.snapshot.camp.legacy);
        }
    }
}
