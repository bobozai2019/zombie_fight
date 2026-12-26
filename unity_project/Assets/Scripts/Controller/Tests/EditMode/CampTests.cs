using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        Session game;
        SaveGame S=>game.Snapshot;
        Run R=>S.activeRun;
        string folder;
        [SetUp] public void Init()
        {
            folder=Path.GetFullPath("../tmp/expedition-tests-"+Guid.NewGuid());
            Directory.CreateDirectory(folder);
            game=new Session(SaveGame.Create("hospital"),()=>217);
        }
        void Send(ActionType type,string target=null,bool ok=true,Command command=null)
        {
            var c=command??new Command();
            c.expectedRevision=S.revision;
            c.commandId="cmd"+S.revision;
            c.runId=S.RunId;
            c.type=type;
            c.target=target;
            c.confirmed=true;
            var reply=game.Execute(c);
            Assert.AreEqual(ok,reply.accepted,$"{type} {target} {reply.errorCode}");
        }
        void Start(int dose=2)
        {
            Send(ActionType.StartRun,command:new Command{doses=dose,squad=S.camp.roster.Take(4).Select(m=>m.id).ToArray()});
        }
        void Clear()
        {
            for(int i=0;i<150 && S.phase==Phase.Battle;i++)
            {
                var b=R.battle;
                var f=b.Actor;
                if(f.Enemy)
                {
                    Send(ActionType.ResolveAssist,command:new Command{actorId=f.id,hitId=b.HitId,helperId=b.Helpers().FirstOrDefault()?.id});
                    continue;
                }
                var move=new[]{Move.精准射击,Move.挥砍,Move.短点射,Move.手枪射击,Move.应急射击}
                    .First(m=>b.fighters.Any(t=>b.Legal(f,m,t)));
                var enemy=b.fighters.Where(t=>b.Legal(f,move,t)).OrderBy(t=>t.unit.hp).First();
                Send(ActionType.Act,enemy.id,command:new Command{actorId=f.id,move=move});
            }
            Assert.AreNotEqual(Phase.Battle,S.phase);
        }
        void Go(string target)
        {
            var run=R;
            var back=new Dictionary<string,string>{{run.position,null}};
            var q=new Queue<string>();
            q.Enqueue(run.position);
            while(q.Count>0)
            {
                var here=q.Dequeue();
                foreach(var id in run.rooms.Find(r=>r.id==here).doors)
                {
                    var next=run.rooms.Find(r=>r.id==id);
                    if(!next.locked && !next.hidden && back.TryAdd(id,here))q.Enqueue(id);
                }
            }
            var route=new Stack<string>();
            for(string p=target;p!=run.position;p=back[p])route.Push(p);
            foreach(var id in route)
            {
                if(id=="gate" && R.hasSample) Checkpoint("last-step");
                if(id=="gate" && (R.hasSample || R.orderClosed))
                    Checkpoint("return-"+R.area+"-"+R.mission);
                if(id=="lab" && R.IsCourier) Checkpoint("arrive-"+R.mission);
                Send(ActionType.Travel,id);
                Clear();
            }
        }

        [Serializable] class Envelope { public string payload,checksum; }
        void Checkpoint(string name)
        {
            var path=Path.Combine(folder,name+".json");
            var text=game.Serialize();
            using var sha=System.Security.Cryptography.SHA256.Create();
            var checksum=Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text)));
            File.WriteAllText(path,JsonUtility.ToJson(new Envelope{payload=text,checksum=checksum}));
            Assert.AreEqual(text,CampaignStore.Open(path).Serialize());
        }
        [Test] public void SixTripsSameCampaign()
        {
            for(int i=1;i<=6;i++)
            {
                Start(i>1?5:2);
                Go("lab");
                Send(ActionType.Search);
                Go("gate");
                Assert.AreEqual(i,S.camp.hospitalWins);
                Assert.AreEqual(i,S.receipts.Count);
                Assert.AreEqual(Math.Min(6,i+1),S.camp.roster[0].level);
                if(i<=4)Send(ActionType.Upgrade,new[]{"clinic","recruit","training","intel"}[i-1]);
                if(i==4) Checkpoint("projects-locked");
                File.WriteAllText(Path.Combine(folder,"camp"+i+".json"),game.Serialize());
                if(i==2)Assert.IsEmpty(S.camp.candidate);
                if(i==3)
                {
                    Send(ActionType.AcceptCandidate);
                    Assert.AreEqual(2,S.camp.roster.Last().level);
                    Send(ActionType.AcceptCandidate,ok:false);
                }
            }
            Assert.AreEqual(2,S.camp.points);
            Assert.AreEqual(8,S.camp.Capacity);
            Assert.AreEqual(2,S.camp.roster[4].level);
            Assert.AreEqual(6,S.camp.roster[0].experience);
            Assert.AreEqual(125,S.camp.roster[0].maxHp);
            Assert.IsNotEmpty(S.camp.preview.rooms);
            Send(ActionType.Upgrade,"clinic",false);
            Assert.AreEqual(2,S.camp.points);
        }

        [TestCase("recruit")]
        [TestCase("clinic")]
        [TestCase("training")]
        [TestCase("intel")]
        public void ThreeTripsByFirstFacility(string facility)
        {
            for(int i=1;i<=3;i++)
            {
                Start(S.camp.clinicUpgraded?5:2);
                Go("lab");
                Send(ActionType.Search);
                Go("gate");
                if(i==1) Send(ActionType.Upgrade,facility);
                if(i==2 && facility=="recruit") Send(ActionType.AcceptCandidate);
                Assert.AreEqual(i,S.camp.hospitalWins);
            }
            Checkpoint(facility);
            Assert.AreEqual(2,S.camp.points);
        }
        [Test] public void LegacyPriorityAndSlot()
        {
            Start();
            var s=S;
            foreach(var r in s.activeRun.rooms) r.enemies=0;
            var candidate=s.activeRun.rooms.Find(r=>r.id=="hall");
            candidate.enemies=2;
            candidate.giant=true;
            foreach(int i in new[]{12,7})
                s.camp.legacy.Add(new Legacy{id="m"+i,number=i,area="hospital",landmark="gate",job=Job.护士});
            Session.PlaceLegacy(s.camp,s.activeRun);
            Assert.AreEqual("m7",candidate.legacyId);
            Assert.AreEqual(2,candidate.legacySlot);
            Assert.AreEqual(2,s.camp.legacy.Count);
        }

        [Test] public void ReplacementAfterLoss()
        {
            var original=S.camp.roster.Select(m=>m.id).ToArray();
            for(int i=0;i<3;i++)
            {
                Start();
                var s=S;
                foreach(var m in s.camp.roster.Take(i<2?1:4)) {m.infected=true;m.infection=95;}
                var room=s.activeRun.rooms.Find(r=>r.id=="hall");
                room.cleared=true;
                game=new Session(s,()=>217);
                Go("hall");
                if(i==2)
                {
                    Assert.AreEqual(Phase.Failed,S.phase);
                    Send(ActionType.ReturnCamp);
                    Assert.AreEqual(4,S.camp.legacy.Count);
                    Checkpoint("recruit");
                }
                else Go("gate");
                while(S.camp.roster.Count<4) Send(ActionType.Recruit,command:new Command{job=(Job)S.camp.roster.Count});
                Send(ActionType.Recruit,ok:false);
            }
            Assert.False(S.camp.roster.Any(m=>original.Contains(m.id)));
            Start();
            Assert.True(R.rooms.Any(r=>!string.IsNullOrEmpty(r.legacyId)));
        }

        [Test] public void RelicPickupAndAbandon()
        {
            Start();
            var s=S;
            var dead=s.camp.roster[0];
            dead.infection=95;
            dead.infected=true;
            dead.equipment=new List<string>{"scope-1"};
            game=new Session(s);
            Go("hall");
            Send(ActionType.Pickup);
            Send(ActionType.Pickup,ok:false);
            Assert.AreEqual(1,R.carried.Count);
            Assert.AreEqual(0,S.camp.roster[0].equipment.Count);
            Go("lab");
            Send(ActionType.Search);
            var door=R.sealedFrom;
            Send(ActionType.Abandon);
            Assert.AreEqual("lab",R.position);
            Assert.False(R.hasSample);
            Send(ActionType.Travel,door,false);
            Go("gate");
            Assert.AreEqual(0,S.camp.hospitalWins);
            CollectionAssert.AreEqual(new[]{"scope-1"},S.camp.equipment);
        }
    }
}


