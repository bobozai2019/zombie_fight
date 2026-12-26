using NUnit.Framework;
using System.IO;
using System.Linq;

namespace Expedition.Tests
{
    public partial class CampTests
    {
        [Test] public void PairedMapsAndBridgeWeights()
        {
            var lines=new System.Collections.Generic.List<string>{"wins,seed,bridge,supply,encounters,giants30,giants80"};
            foreach(int wins in new[]{0,2,4,6})
            {
                int bridges=0,blocked=0,equipment=0,hidden=0;
                for(int seed=0;seed<250;seed++)
                {
                    var rng=new Run{rng=(uint)seed};
                    for(int i=0;i<5;i++) rng.Roll(100);
                    var other=new Run{rng=rng.rng};
                    var a=Layout.Generate(rng,wins,30);
                    var b=Layout.Generate(other,wins,80);
                    var link=a.FirstOrDefault(r=>r.id=="link");
                    var supply=a.Single(r=>r.id=="supply");
                    if(link!=null && !link.locked) bridges++;
                    if(link!=null && link.locked) blocked++;
                    if(supply.label=="住院楼器械室") equipment++;
                    if(supply.hidden) hidden++;
                    CollectionAssert.AreEqual(a.Select(r=>r.enemies),b.Select(r=>r.enemies));
                    Assert.True(a.Where(r=>r.giant).All(r=>b.Single(t=>t.id==r.id).giant));
                    lines.Add($"{wins},{seed},{link?.label},{supply.label},{a.Count(r=>!r.cleared)},{a.Count(r=>r.giant)},{b.Count(r=>r.giant)}");
                }
                Assert.That(bridges,Is.InRange(wins>=4?115:0,wins>=4?135:0));
                Assert.That(blocked,Is.InRange(wins>=4?55:115,wins>=4?70:135));
                Assert.That(equipment,Is.InRange(wins<2?0:wins<6?90:75,wins<2?0:wins<6?110:95));
                Assert.That(hidden,Is.InRange(wins<6?0:35,wins<6?0:50));
            }
            File.WriteAllLines(Path.Combine(folder,"weights.csv"),lines);
        }
        [Test] public void GiantInCorridor()
        {
            Depart("sample");
            Go("hall");
            Send(ActionType.Travel,"a");
            Assert.AreEqual(Phase.Battle,S.phase);
            bool struck=false;
            for(int i=0;i<20 && !struck;i++)
            {
                var b=R.battle;
                var f=b.Actor;
                if(!f.Enemy)
                {
                    Send(ActionType.Act,f.id,command:new Command{actorId=f.id,move=Move.招架});
                    continue;
                }
                struck=f.charging && f.intent==Move.蓄力猛砸;
                var helper=struck?b.Helpers().First():null;
                if(struck) Checkpoint("giant-assist");
                var victim=b.Find(f.aim);
                Send(ActionType.ResolveAssist,command:new Command{actorId=f.id,hitId=b.HitId,helperId=helper?.id});
                if(!struck) continue;
                int loss=16-victim.Block-6;
                var after=R.battle.Find(victim.id);
                Assert.AreEqual(victim.unit.hp-loss,after.unit.hp);
                Assert.Greater(after.unit.infection,victim.unit.infection);
                Checkpoint("giant-hit");
            }
            Assert.True(struck);
            Clear();
            Go("gate");
            Assert.AreEqual(Phase.Camp,S.phase);
            Assert.AreEqual(0,S.camp.points);
            Checkpoint("giant-home");
        }

        [Test] public void CampaignFromM5ThroughLegacy()
        {
            var source=Path.GetFullPath("TestData/Hospital/M5-Build/projects-locked.json");
            game=new Session(CampaignStore.Open(source).Snapshot,()=>217);
            int wins=S.camp.hospitalWins;
            Depart("escort");
            Go("lab");
            Go("gate");
            Assert.AreEqual(wins+1,S.camp.hospitalWins);
            Depart("dorm");
            Go("lab");
            Send(ActionType.Search);
            Go("gate");
            Send(ActionType.BuildProject,"dorm");
            Checkpoint("before-loss");
            Depart("mixed");
            // Isolate the simultaneous conversion boundary. Keep actual generated map, gear and IDs.
            var s=S;
            var party=R.squad;
            foreach(var m in s.camp.roster.Where(x=>party.Contains(x.id)))
            {
                m.infection=95;
                m.infected=true;
            }
            game=new Session(s,()=>217);
            Send(ActionType.Travel,"hall");
            Assert.AreEqual(Phase.Failed,S.phase);
            Checkpoint("failed-mixed");
            Send(ActionType.ReturnCamp);
            Send(ActionType.ReturnCamp,ok:false);
            Assert.AreEqual(4,S.camp.legacy.Count);
            Assert.AreEqual(wins+2,S.camp.hospitalWins);
            if(!string.IsNullOrEmpty(S.camp.candidate)) Send(ActionType.DeclineCandidate);
            while(S.camp.roster.Count<4)
                Send(ActionType.Recruit,command:new Command{job=(Job)S.camp.roster.Count});
            Checkpoint("new-squad");
            game=new Session(CampaignStore.Open(Path.Combine(folder,"new-squad.json")).Snapshot,()=>217);
            Depart("sample","control");
            Assert.False(R.rooms.Any(r=>party.Contains(r.legacyId)));
            Send(ActionType.Abandon);
            Depart("sample");
            var room=R.rooms.First(r=>r.id=="hall");
            CollectionAssert.Contains(party,room.legacyId);
            Send(ActionType.Travel,"hall");
            Assert.True(R.battle.Find(room.legacyId).Enemy);
            Checkpoint("legacy-return");
            Clear();
            Assert.False(S.camp.legacy.Any(l=>l.id==room.legacyId));
            Go("gate");
            Assert.AreEqual(wins+2,S.camp.hospitalWins);
            Assert.AreEqual(3,S.camp.legacy.Count);
            Assert.AreEqual(S.receipts.Count,S.receipts.Select(r=>r.id).Distinct().Count());
            Checkpoint("legacy-finished");
        }
    }
}
