using System.Linq;
using NUnit.Framework;

namespace Expedition.Tests
{
    public class HospitalPlanningTests
    {
        static SaveGame Fixture()
        {
            var s=SaveGame.Create("preview");
            s.phase=Phase.Explore;
            s.activeRun=new Run{id="hospital-1",rooms=Rules.Hospital(),squad=s.camp.roster.Select(m=>m.id).ToList()};
            return s;
        }

        [TestCase("office",7,5)]
        [TestCase("b",5,7)]
        public void BothEntriesAreReadOnly(string entry,int outward,int home)
        {
            var session=new Session(Fixture());
            string before=session.Serialize();
            var s=session.Snapshot;
            var floor=new HospitalFloor(s);
            var route=floor.Preview(entry).Single();
            Assert.AreEqual(outward,route.Out.Length-1);
            Assert.AreEqual(home,route.Back.Length-1);
            Assert.AreEqual(entry,route.Out[^2]);
            Assert.AreNotEqual(entry,route.Back[1]);
            Assert.AreEqual("gate",route.Back.Last());
            Assert.AreEqual(2,floor.Preview().Length);
            Assert.IsFalse(floor.Matches(s.activeRun.id,s.revision+1));
            Assert.AreEqual(before,session.Serialize());
            Assert.AreEqual(before,UnityEngine.JsonUtility.ToJson(s));
        }

        [Test] public void KnowledgeAndLocks()
        {
            var s=Fixture();
            var run=s.activeRun;
            var secret=run.rooms.Single(r=>r.id=="med");
            secret.hidden=true;
            var far=run.rooms.Single(r=>r.id=="a");
            far.legacyName="hidden";far.enemies=2;
            run.rooms.Single(r=>r.id=="c").locked=true;
            var f=new HospitalFloor(s);
            Assert.False(f.Rooms.ContainsKey("med"));
            Assert.False(f.Rooms["hall"].Exits.Any(e=>e.To=="med"));
            Assert.Null(f.Rooms["a"].Enemies);
            Assert.IsEmpty(f.Rooms["a"].Legacy);
            Assert.IsEmpty(f.Preview("b",new[]{"med"}));
            Assert.IsEmpty(f.Preview("office",new[]{"c"}));
            far.scouted=true;
            secret.hidden=false;
            f=new HospitalFloor(s);
            Assert.AreEqual(2,f.Rooms["a"].Enemies);
            StringAssert.Contains("hidden",f.Rooms["a"].Legacy);
            Assert.True(f.Rooms["hall"].Exits.Any(e=>e.To=="med"));
        }

        [Test] public void ReturnTripRisks()
        {
            var s=Fixture();
            var r=s.activeRun;
            r.position="lab";r.sealedFrom="office";r.hasSample=true;s.phase=Phase.Return;
            r.rooms.Find(a=>a.id=="lab").doors.Remove("office");
            r.rooms.Find(a=>a.id=="office").doors.Remove("lab");
            var team=s.camp.roster;
            team[0].infected=team[1].infected=team[2].infected=true;
            team[0].infection=95;team[2].infection=70;
            var f=new HospitalFloor(s);
            Assert.AreEqual(2,f.Rooms.Values.SelectMany(a=>a.Exits).Count(e=>e.State==DoorState.Sealed));
            Assert.AreEqual(95,f.Preview().Single().Risks.Last(x=>x.Id==team[2].id).Value);
            var detour=f.Preview(null,null,new[]{"med"}).Single();
            Assert.AreEqual(8,detour.Back.Length);
            var turn=detour.Risks.Single(x=>x.Id==team[2].id && x.Value==100);
            Assert.AreEqual((6,"med","hall"),(turn.Step,turn.From,turn.To));
            Assert.AreEqual(1,detour.Risks.Count(x=>x.Id==team[0].id));
            Assert.AreEqual(5,detour.Risks.First(x=>x.Id==team[1].id).Value);
            Assert.False(detour.Risks.Any(x=>x.Id==team[3].id));
            team[2].infection=60;
            Assert.AreEqual(95,new HospitalFloor(s).Preview(null,null,new[]{"med"}).Single().Risks.Last(x=>x.Id==team[2].id).Value);
        }

        [Test] public void ActualEntryAndDisconnectedGraph()
        {
            var s=Fixture();
            var r=s.activeRun;
            r.position="lab";r.previous="office";
            var option=new HospitalFloor(s).Preview().Single();
            Assert.AreEqual("office",option.Entry);
            Assert.AreEqual(1,option.Out.Length);
            r.previous=null;
            Assert.IsEmpty(new HospitalFloor(s).Preview());
            r.position="gate";
            r.rooms.Find(x=>x.id=="b").locked=true;
            Assert.IsEmpty(new HospitalFloor(s).Preview());
        }

        [TestCase(0)][TestCase(2)][TestCase(4)][TestCase(6)]
        public void SeededFloors(int wins)
        {
            for(int seed=1;seed<=32;seed++)
            {
                var s=Fixture();
                var r=s.activeRun;
                r.seed=seed;r.rng=(uint)seed;
                for(int i=0;i<5;i++)r.Roll(100);
                r.rooms=Layout.Generate(r,wins);
                var floor=new HospitalFloor(s);
                Assert.AreEqual(r.rooms.Count(x=>!x.hidden),floor.Rooms.Count);
                var routes=floor.Preview();
                Assert.GreaterOrEqual(routes.Length,2,$"{wins} / {seed}");
                foreach(var option in routes)
                foreach(var path in new[]{option.Out,option.Back})
                for(int i=1;i<path.Length;i++)
                {
                    var edge=floor.Rooms[path[i-1]].Exits.Single(e=>e.To==path[i]);
                    Assert.AreEqual(DoorState.Open,edge.State);
                    Assert.True(floor.Rooms[path[i]].Exits.Any(e=>e.To==path[i-1] && (e.Direction+2)%4==edge.Direction));
                }
            }
        }
    }
}
