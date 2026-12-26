using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
namespace Expedition.Tests
{
    public class AdvancedTests
    {
        [TestCase(Job.战士,4)]
        [TestCase(Job.爆破手,5)]
        [TestCase(Job.护士,2)]
        [TestCase(Job.狙击手,3)]
        public void UniformSurvivesLegacyLoadTurnAndReplacement(Job job,int alternate)
        {
            var source=SaveGame.Create("looks");
            var a=source.camp.roster[(int)job];
            var b=new Member{id="looks-M5",number=5,hp=15,job=job,slot=1};
            a.slot=2;
            source.camp.roster=new List<Member>{a,b};
            source.camp.recruits=1;
            source.phase=Phase.Battle;
            source.activeRun=new Run{id="r",squad=new List<string>{b.id,a.id},battle=new Battle()};
            source.activeRun.battle.fighters.Add(new Fighter{id=b.id,unit=b,extra=true});
            var legacy=UnityEngine.JsonUtility.ToJson(source).Replace("\"uniform\":0,","");
            Assert.False(legacy.Contains("\"uniform\""));
            var game=new Session(UnityEngine.JsonUtility.FromJson<SaveGame>(legacy));
            var loaded=game.Snapshot;
            var second=loaded.camp.roster[1];
            Assert.AreEqual(alternate,second.TravelLook);
            Assert.AreEqual(2,loaded.activeRun.battle.Find(b.id).unit.uniform);
            loaded.camp.roster.Reverse();
            loaded.camp.roster[1].hp=0;
            loaded.camp.AssignUniforms();
            Assert.AreEqual(2,second.uniform);
            loaded.camp.roster.RemoveAt(1);
            loaded.phase=Phase.Camp;
            loaded.activeRun=null;
            var resumed=new Session(loaded);
            var result=resumed.Execute(new Command{commandId="fill",type=ActionType.Recruit,job=job});
            Assert.True(result.accepted,result.errorCode);
            Assert.AreEqual(1,result.snapshot.camp.roster.Last().uniform);
            var restored=new Session(UnityEngine.JsonUtility.FromJson<SaveGame>(resumed.Serialize()));
            Assert.AreEqual(alternate,restored.Snapshot.camp.roster[0].TravelLook);
            Assert.AreEqual(resumed.Serialize(),restored.Serialize());
        }

        Battle b;
        SaveGame s;
        Fighter hero;
        void Begin(Job job,int slot,params string[] names)
        {
            s=SaveGame.Create("skills");
            var m=s.camp.roster.Single(x=>x.job==job);
            m.level=4;
            m.slot=slot;
            s.activeRun=new Run{id="match",rooms=Rules.Hospital(),position="lab",squad=new List<string>{m.id}};
            b=Battle.Start(s,names,false);
            hero=b.fighters.First();
        }
        void Step(Move move=Move.应急射击,Fighter target=null,Fighter second=null)
        {
            var f=b.Actor;
            var command=new Command {actorId=f.id,move=move,target=target?.id??f.id,secondTarget=second?.id,
                type=f.Enemy?ActionType.ResolveAssist:ActionType.Act,hitId=b.HitId};
            Assert.IsNull(b.Step(s,command,new List<string>()));
        }
        [Test] public void GiantChargeAndShieldBreak()
        {
            Begin(Job.战士,1,"巨型丧尸");
            var boss=b.fighters.Last();
            Step(Move.招架);Step();
            Assert.True(boss.charging);
            Step(Move.盾击,boss);
            Assert.False(boss.charging);
            Assert.AreEqual(2,boss.cooldown);
            Assert.AreEqual(1,boss.consecutive);
            Assert.AreEqual(100,hero.unit.hp);
            Assert.False(b.Legal(hero,Move.盾击,boss));
            Assert.AreEqual(Move.扑抓,boss.intent);
        }
        [Test] public void TwoSkipsAndProtection()
        {
            Begin(Job.战士,1,"巨型丧尸");
            Step(Move.招架);Step();
            Step(Move.招架);Step();
            Assert.AreEqual(96,hero.unit.hp);
            Assert.AreEqual(1,hero.skip);
            Battle.Control(hero,2);
            Assert.AreEqual(1,hero.skip);
            Step();
            Assert.AreEqual(2,hero.consecutive);
            Battle.Control(hero,1);
            Assert.AreEqual(0,hero.skip);
            Step();Step(Move.招架);
            Battle.Control(hero,1);
            Assert.AreEqual(1,hero.skip);
        }
        [Test] public void DoubleTargetFlashAndGrenade()
        {
            Begin(Job.爆破手,2,"普通丧尸","普通丧尸","普通丧尸","普通丧尸");
            Assert.True(b.LegalSecond(hero,Move.破片弹,b.fighters[1],b.fighters[2]));
            Assert.False(b.LegalSecond(hero,Move.破片弹,b.fighters[1],b.fighters[4]));
            Step(Move.震撼弹,b.fighters[2],b.fighters[4]);
            Assert.AreEqual(13,b.fighters[2].unit.hp);
            Assert.AreEqual(13,b.fighters[4].unit.hp);
            Assert.True(hero.usedFlash);
            Assert.AreEqual(3,hero.flashCooldown);
        }
        [Test] public void MarkAndCounter()
        {
            Begin(Job.狙击手,4,"普通丧尸");
            var foe=b.fighters.Last();
            Step(Move.弱点标记,foe);
            Assert.AreEqual(1,Battle.Preview(foe).power);
            Step();
            Assert.AreEqual(69,hero.unit.hp);
            Assert.AreEqual(4,hero.unit.infection);
            Step(Move.应急射击,foe);
            Assert.AreEqual(7,foe.unit.hp);
            Assert.False(foe.marked);
        }
        [Test] public void DragSwapsAndInvalidates()
        {
            Begin(Job.战士,1,"普通丧尸","普通丧尸","喷吐者");
            var rear=b.fighters[3];
            Assert.AreEqual(Move.扑抓,rear.intent);
            Step(Move.拖拽,rear);
            Assert.AreEqual(2,rear.unit.slot);
            Assert.AreEqual(3,b.fighters[2].unit.slot);
            Assert.AreEqual(10,rear.unit.hp);
        }
        [Test] public void PounceDoesNotRetarget()
        {
            Begin(Job.护士,3,"尸变狙击手");
            var foe=b.fighters.Last();
            Step();
            Assert.True(foe.charging);
            Step(Move.前进);
            Assert.AreEqual("",foe.aim);
            Step();
            Assert.AreEqual(65,hero.unit.hp);
        }
        [Test] public void DetonationResumesPerTarget()
        {
            Begin(Job.战士,1,"尸变爆破手");
            s.activeRun.squad.Add(s.camp.roster[1].id);
            b=Battle.Start(s,new[]{"尸变爆破手"},false);
            for(int i=0;i<2;i++){Step(Move.招架);Step(Move.招架);Step();}
            Assert.AreEqual(1,b.subHit);
            Assert.AreEqual(1,b.reports.Count);
            Step();
            Assert.AreEqual(2,b.reports.Count);
            Assert.True(b.Won);
        }
        [Test] public void KilledBomberNeverDetonates()
        {
            Begin(Job.狙击手,4,"普通丧尸","尸变爆破手");
            var bomber=b.fighters.Last();
            bomber.unit.hp=5;
            Step(Move.招架);Step();Step();
            Assert.True(bomber.charging);
            Step(Move.应急射击,bomber);
            Assert.False(bomber.Alive);
            Assert.False(b.reports.Any(r=>r.source==bomber.id));
        }
        [Test] public void SeparateRegularAndTurnedSlot()
        {
            Begin(Job.狙击手,3,"普通丧尸");
            s.camp.roster[2].slot=4;
            s.camp.roster[2].infection=100;
            s.activeRun.squad.Add(s.camp.roster[2].id);
            b=Battle.Start(s,Enumerable.Repeat("普通丧尸",4).ToArray(),true);
            var extra=b.fighters.Single(x=>x.extra);
            var regular=b.fighters.Last();
            Assert.True(b.Legal(b.Actor,Move.精准射击,regular));
            Assert.True(b.Legal(b.Actor,Move.精准射击,extra));
            Step(Move.精准射击,extra);
            Assert.AreEqual(6,extra.unit.hp);
            Assert.AreEqual(23,regular.unit.hp);
        }
    }
}
