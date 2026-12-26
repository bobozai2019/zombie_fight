using System.Linq;
using NUnit.Framework;
using UnityEngine;
namespace Expedition.Tests
{
    public class CampaignTests
    {
        SaveGame save;
        Session session;
        Command start;

        [SetUp] public void Prepare()
        {
            save = SaveGame.Create("alpha");
            save.camp.stock = 2;
            start = new Command { commandId="go", squad=save.camp.roster.Select(m => m.id).ToArray(), doses=2, fromStock=1 };
            session = new Session(save, () => 217);
        }
        [Test] public void RebuildAndRestore()
        {
            var run = session.Execute(start).snapshot.activeRun;
            Assert.That(run.rooms.Count,Is.InRange(15,17));
            Assert.AreEqual(run.rooms.Count,run.rooms.Select(r=>r.id).Distinct().Count());
            Assert.AreEqual(4, run.squad.Distinct().Count());
            var second = new Session(save, () => 217);
            Assert.True(second.Execute(start).accepted);
            Assert.AreEqual(session.Serialize(),second.Serialize());
            var restored = new Session(JsonUtility.FromJson<SaveGame>(session.Serialize()));
            Assert.AreEqual(session.Serialize(), restored.Serialize());
            Assert.AreEqual(run.Roll(100),restored.Snapshot.activeRun.Roll(100));
        }
        [Test] public void RetriesDoNotDebit()
        {
            session.Execute(start).snapshot.camp.stock = 99;
            Assert.AreEqual(1,session.Execute(start).snapshot.camp.stock);
            var resumed = new Session(JsonUtility.FromJson<SaveGame>(session.Serialize()));
            Assert.True(resumed.Execute(start).accepted);
            Assert.AreEqual(1,resumed.Snapshot.revision);
            Assert.AreEqual(3,resumed.Snapshot.activeRun.doses);
            Assert.AreEqual(1,resumed.Snapshot.camp.stock);
        }
        [Test] public void ReplaysReturnCurrentStateWithoutReplayingEvents()
        {
            var first=session.Execute(start);
            Assert.True(first.accepted);
            var second=session.Execute(new Command{type=ActionType.Abandon,commandId="back",
                runId=first.snapshot.RunId,expectedRevision=first.revision});
            Assert.True(second.accepted,second.errorCode);
            foreach(var game in new[]{session,new Session(JsonUtility.FromJson<SaveGame>(session.Serialize()))})
            {
                var retry=game.Execute(start);
                Assert.True(retry.accepted);
                Assert.AreEqual(second.revision,retry.snapshot.revision);
                Assert.IsEmpty(retry.events);
                start.doses++;
                Assert.AreEqual("CommandMismatch",game.Execute(start).errorCode);
                start.doses--;
                Assert.AreEqual(second.revision,game.Snapshot.revision);
            }
        }

        [Test] public void RejectWithoutMutation()
        {
            var before = session.Serialize();
            start.doses = 3;
            Assert.AreEqual("InsufficientStock",session.Execute(start).errorCode);
            start.doses = 2;
            start.squad[0] = start.squad[1];
            Assert.AreEqual("InvalidTarget",session.Execute(start).errorCode);
            Assert.AreEqual(before,session.Serialize());
        }
        [Test] public void CheckRunAndPhase()
        {
            var s = session.Execute(start).snapshot;
            var before = session.Serialize();
            var bad = new Command { commandId="bad" };
            Assert.AreEqual("StaleRevision",session.Execute(bad).errorCode);
            bad.expectedRevision = 1;
            Assert.AreEqual("InvalidTarget",session.Execute(bad).errorCode);
            bad.runId = s.RunId;
            Assert.AreEqual("WrongPhase",session.Execute(bad).errorCode);
            bad.type = ActionType.UseDose;
            bad.target = s.activeRun.squad[2];
            Assert.AreEqual("InvalidTarget",session.Execute(bad).errorCode);
            Assert.AreEqual(before,session.Serialize());
        }
    }
}

