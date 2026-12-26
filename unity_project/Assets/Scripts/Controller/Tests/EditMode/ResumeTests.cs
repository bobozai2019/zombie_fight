using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
namespace Expedition.Tests
{
    public class ResumeTests
    {
        string dir,path;
        [SetUp] public void Init()
        {
            dir=Path.GetFullPath("../tmp/resume-"+Guid.NewGuid());
            Directory.CreateDirectory(dir);
            path=Path.Combine(dir,"campaign.json");
        }
        static Command Depart(SaveGame s)=>new Command{commandId="launch",squad=s.camp.roster.Take(4).Select(x=>x.id).ToArray(),doses=2};
        [TestCase(false)]
        [TestCase(true)]
        public void CheckModeIsolatedFromOrdinarySaves(bool upgrade)
        {
            File.WriteAllText(path,"ordinary");
            if(upgrade)File.Copy("TestData/Hospital/M5-Build/projects-locked.json",Path.Combine(dir,"projects-locked.json"));
            var files=new CheckFiles(dir);
            var game=files.Open(upgrade);
            Assert.AreEqual(upgrade,game.Snapshot.camp.ProjectsOpen);
            var order=Depart(game.Snapshot);
            order.runId=game.Snapshot.RunId;
            order.expectedRevision=game.Snapshot.revision;
            var reply=game.Execute(order);
            Assert.True(reply.accepted,reply.errorCode);
            files.Log("depart");
            files.Capture("after-depart",new byte[]{1,2,3});
            string output=Directory.GetDirectories(dir,"check-*").Single();
            Assert.AreEqual(File.ReadAllText(Path.Combine(output,"final.json")),File.ReadAllText(Path.Combine(output,"after-depart.json")));
            Assert.AreEqual("ordinary",File.ReadAllText(path));
            Assert.Throws<ArgumentException>(()=>files.Capture("../campaign",new byte[1]));
        }

        [Test] public void WriteFailureDoesNotAdvance()
        {
            var game=CampaignStore.Open(path);
            Directory.CreateDirectory(path+".tmp");
            var before=game.Serialize();
            Assert.AreEqual("SaveFailed",game.Execute(Depart(game.Snapshot)).errorCode);
            Assert.AreEqual(before,game.Serialize());
        }

        [Serializable] class Envelope {public string payload,checksum;}
        static void Save(string path,SaveGame s)
        {
            string json=JsonUtility.ToJson(s);
            using var sha=SHA256.Create();
            File.WriteAllText(path,JsonUtility.ToJson(new Envelope{
                payload=json,checksum=Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(json)))}));
        }
        [Test] public void ProtectFutureSchema()
        {
            var s=SaveGame.Create("future");
            s.schemaVersion=99;
            Save(path,s);
            var text=File.ReadAllText(path);
            var game=CampaignStore.Open(path);
            StringAssert.Contains("版本",game.Notice);
            Assert.False(game.Execute(Depart(game.Snapshot)).accepted);
            Assert.AreEqual(text,File.ReadAllText(path));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void IndependentGmRecovery(bool damaged)
        {
            var game=CampaignStore.Open(path);
            game.ApplyGm(game.NewGmRequest(GmAction.AddMember));
            game.ApplyGm(game.NewGmRequest(GmAction.Backup));
            var saved=game.Serialize();
            if(damaged)
            {
                File.WriteAllText(path,"bad main");
                File.WriteAllText(path+".bak","bad backup");
            }
            else File.Delete(path);
            game=CampaignStore.Open(path);
            Assert.IsTrue(game.RecoveryOnly);
            Assert.IsFalse(game.Execute(Depart(game.Snapshot)).accepted);
            StringAssert.StartsWith("失败",game.ApplyGm(game.NewGmRequest(GmAction.Backup)));
            game.ApplyGm(game.NewGmRequest(GmAction.Restore));
            Assert.IsFalse(game.RecoveryOnly);
            Assert.AreEqual(saved,CampaignStore.Open(path).Serialize());
            if(damaged)
            {
                Assert.AreEqual("bad main",File.ReadAllText(Directory.GetFiles(dir,"*.damaged-*").Single()));
                Assert.AreEqual("bad backup",File.ReadAllText(path+".bak"));
            }
        }

        [Test] public void ProtectOtherWindowAndMalformedBattle()
        {
            var a=CampaignStore.Open(path);
            a.ApplyGm(a.NewGmRequest(GmAction.Backup));
            var b=CampaignStore.Open(path);
            a.ApplyGm(a.NewGmRequest(GmAction.AddMember));
            StringAssert.StartsWith("失败",b.ApplyGm(b.NewGmRequest(GmAction.AddMember)));
            Assert.False(b.Execute(Depart(b.Snapshot)).accepted);
            Assert.AreEqual(5,CampaignStore.Open(path).Snapshot.camp.roster.Count);
            var invalid=a.Snapshot;
            invalid.activeRun=new Run{id="broken",rooms=Rules.Hospital(),battle=new Battle()};
            invalid.phase=Phase.Battle;
            Save(path+".gm",invalid);
            var fresh=CampaignStore.Open(path);
            StringAssert.StartsWith("失败",fresh.ApplyGm(fresh.NewGmRequest(GmAction.Restore)));
            Assert.AreEqual(a.Serialize(),CampaignStore.Open(path).Serialize());
        }

        [Test] public void EmergencyRestoreCannotReplaceFutureSchema()
        {
            var game=CampaignStore.Open(path);
            game.ApplyGm(game.NewGmRequest(GmAction.Backup));
            var future=game.Snapshot;
            future.schemaVersion++;
            Save(path,future);
            var before=File.ReadAllText(path);
            var locked=CampaignStore.Open(path);
            Assert.False(locked.CanRestoreGm);
            StringAssert.StartsWith("失败",locked.ApplyGm(locked.NewGmRequest(GmAction.Restore)));
            Assert.AreEqual(before,File.ReadAllText(path));
        }

        [Test] public void LockedOptionalGmDoesNotHidePrimary()
        {
            var a=CampaignStore.Open(path);
            a.ApplyGm(a.NewGmRequest(GmAction.Backup));
            using var locked=new FileStream(path+".gm",FileMode.Open,FileAccess.Read,FileShare.None);
            var b=CampaignStore.Open(path);
            Assert.AreEqual(a.Serialize(),b.Serialize());
            Assert.IsFalse(b.CanReadGmBackup);
            Assert.IsTrue(b.Execute(Depart(b.Snapshot)).accepted);
        }

        [TestCase("slot")]
        [TestCase("overlap")]
        [TestCase("door")]
        [TestCase("room")]
        public void RejectUnsafeRestoreBeforeWriting(string defect)
        {
            var a=CampaignStore.Open(path);
            var s=a.Execute(Depart(a.Snapshot)).snapshot;
            var b=Battle.Begin(s,false,false);
            if(defect=="slot") b.Actor.unit.slot=0;
            if(defect=="overlap") b.fighters[1].unit.slot=b.fighters[0].unit.slot;
            if(defect=="door") s.activeRun.rooms[0].doors.Add("nowhere");
            if(defect=="room") s.activeRun.rooms[0].x=5;
            Save(path+".gm",s);
            var original=File.ReadAllText(path);
            var game=CampaignStore.Open(path);
            Assert.IsFalse(game.CanReadGmBackup);
            StringAssert.StartsWith("失败",game.ApplyGm(game.NewGmRequest(GmAction.Restore)));
            Assert.AreEqual(original,File.ReadAllText(path));
        }

        [Test] public void BranchReplayAfterEveryCommand()
        {
            var initial=SaveGame.Create("checkpoint");
            var baseline=new Session(initial,()=>251);
            var first=baseline.Execute(Depart(initial)).snapshot;
            var hero=first.camp.roster[0];
            hero.infected=true;
            hero.infection=95;
            var hall=first.activeRun.rooms.Find(r=>r.id=="hall");
            hall.cleared=false;
            hall.enemies=3;
            hall.giant=false;
            Save(path,first);
            baseline=new Session(first);
            for(int i=0;i<100;i++)
            {
                var s=baseline.Snapshot;
                var c=new Command{commandId="step"+i,expectedRevision=s.revision,runId=s.RunId};
                if(i==0) {c.type=ActionType.Travel;c.target="hall";c.confirmed=true;}
                else if(s.phase==Phase.Battle)
                {
                    var b=s.activeRun.battle;
                    var f=b.Actor;
                    c.actorId=f.id;
                    if(f.Enemy){c.type=ActionType.ResolveAssist;c.hitId=b.HitId;}
                    else
                    {
                        c.type=ActionType.Act;
                        c.move=new[]{Move.精准射击,Move.短点射,Move.手枪射击,Move.应急射击}
                            .First(m=>b.fighters.Any(t=>b.Legal(f,m,t)));
                        c.target=b.fighters.First(t=>b.Legal(f,c.move,t)).id;
                    }
                }
                else break;
                var game=CampaignStore.Open(path);
                var expected=baseline.Execute(c);
                Assert.True(expected.accepted,expected.errorCode);
                var actual=game.Execute(c);
                Assert.True(actual.accepted,actual.errorCode);
                CollectionAssert.AreEqual(expected.events,actual.events);
                var restored=CampaignStore.Open(path);
                Assert.AreEqual(baseline.Serialize(),restored.Serialize());
                Assert.True(restored.Execute(c).accepted);
                Assert.AreEqual(baseline.Serialize(),restored.Serialize());
                if(i<2) File.Copy(path,Path.Combine(dir,"turn"+i+".json"));
            }
            Assert.AreEqual(Phase.Explore,baseline.Snapshot.phase);
        }
    }
}
