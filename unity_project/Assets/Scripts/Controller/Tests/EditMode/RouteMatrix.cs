using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [Test] public void LegacyWaitsAndReplacesOnlyNormal()
        {
            Start();
            var s=S;
            var r=s.activeRun;
            foreach(var room in r.rooms){room.enemies=0;room.cleared=true;}
            var hall=r.rooms.Single(x=>x.id=="hall");
            hall.enemies=4;
            hall.giant=false;
            hall.cleared=false;
            hall.buffRoll=100;
            foreach(int n in new[]{7,12})
                s.camp.legacy.Add(new Legacy{id="old-"+n,name="队员 "+n,job=Job.护士,landmark="gate",
                    number=n,batch=n==12?1:2,area="hospital"});
            Session.PlaceLegacy(s.camp,r);
            Assert.AreEqual("old-12",hall.legacyId);
            Assert.AreEqual(2,hall.legacySlot);
            Assert.False(r.rooms.Any(x=>x.legacyId=="old-7"));
            var other=r.rooms.Single(x=>x.id=="c");
            other.enemies=2;
            other.giant=false;
            foreach(var old in s.camp.legacy)old.batch=1;
            Session.PlaceLegacy(s.camp,r);
            var first=new[]{hall,other}.OrderBy(x=>x.y).ThenBy(x=>x.x).First();
            Assert.AreEqual("old-7",first.legacyId);
            Assert.AreEqual("队员 7 · 护士",first.legacyName);
            Assert.AreEqual(2,r.rooms.Count(x=>!string.IsNullOrEmpty(x.legacyId)));
            game=new Session(s,()=>217);
            Checkpoint("four-before");
            Send(ActionType.Travel,"hall");
            Assert.AreEqual("撕咬者",R.battle.fighters.Single(x=>x.Enemy&&x.unit.slot==1).name);
            Assert.AreEqual(4,R.battle.fighters.Count(x=>x.Enemy));
            var f=R.battle.Find(hall.legacyId);
            Assert.AreEqual(2,f.unit.slot);
            Assert.False(f.extra);
            Assert.AreEqual("尸变护士",f.name);
            Checkpoint("four-in-battle");
            Clear();
            Assert.AreEqual(1,S.camp.legacy.Count);
            Go("gate");
            Start();
            Assert.False(R.rooms.Any(x=>x.legacyId==hall.legacyId));
            Assert.True(R.rooms.Any(x=>!string.IsNullOrEmpty(x.legacyId)));
            Checkpoint("four-next");
        }

        [Test] public void NoExtraLootAfterReentry()
        {
            Start();
            Go("lab");
            Assert.True(R.rooms.Single(x=>x.id=="lab").lootChecked);
            Assert.False(R.hasSample);
            Assert.False(R.rooms.Single(x=>x.id=="lab").searched);
            var lab=R.rooms.Single(x=>x.id=="lab");
            var before=R.food+R.ammo+R.bandages;
            Send(ActionType.Search);
            Assert.AreEqual(before+lab.food+lab.ammo+lab.bandages,R.food+R.ammo+R.bandages);
            var door=R.rooms.Single(x=>x.id=="lab").doors.Single();
            Send(ActionType.Travel,door);
            Clear();
            var after=R;
            Send(ActionType.Travel,"lab");
            Send(ActionType.Search,ok:false);
            Assert.AreEqual(after.draws,R.draws);
            Assert.AreEqual((after.food,after.ammo,after.bandages),(R.food,R.ammo,R.bandages));
            Assert.AreEqual(after.depth,R.depth);
            Assert.True(R.hasSample);
        }

        [TestCase(15,true)]
        [TestCase(15,false)]
        [TestCase(17,true)]
        [TestCase(17,false)]
        public void SealEitherDoorWithoutSpecialists(int count,bool shortWay)
        {
            int chosen=Enumerable.Range(0,1000).First(seed=>{
                var test=new Run{rng=(uint)seed};
                for(int i=0;i<5;i++)test.Roll(100);
                return Layout.Generate(test,0).Count==count;
            });
            var s=S;
            game=new Session(s,()=>chosen);
            Start();
            s=S;
            Assert.AreEqual(count,s.activeRun.rooms.Count);
            foreach(var x in s.activeRun.rooms)x.cleared=true;
            Assert.True(s.activeRun.rooms.Any(x=>x.id=="cross"&&!x.locked));
            var demo=s.camp.roster.Single(x=>x.job==Job.爆破手);
            game=new Session(s,()=>chosen);
            var a=new[]{"hall","a","ward","b"};
            var b=new[]{"c","triage","d","er","e","office"};
            foreach(var id in shortWay?a:b) Send(ActionType.Travel,id);
            Send(ActionType.Travel,"lab");
            Send(ActionType.Search);
            Assert.AreEqual(shortWay?"b":"office",R.sealedFrom);
            Send(ActionType.MapSkill,R.sealedFrom,false,new Command{actorId=demo.id});
            Send(ActionType.Travel,R.sealedFrom,false);
            foreach(var id in (shortWay?b:a).Reverse()) Send(ActionType.Travel,id);
            Assert.AreEqual(11,R.depth);
            Send(ActionType.Travel,"gate");
            Assert.AreEqual(1,S.camp.hospitalWins);
        }
        [Test] public void VisitThenReloadSideRoom()
        {
            Start();
            var s=S;
            var m=s.camp.roster[2];m.infected=true;m.infection=12;
            var r=s.activeRun;
            var med=r.rooms.Single(x=>x.id=="med");
            med.cleared=true;
            r.position=med.doors.Single();
            var junction=r.rooms.Single(x=>x.id==r.position);
            junction.visited=true;
            junction.cleared=true;
            game=new Session(s,()=>217);
            Send(ActionType.Travel,med.id);
            Send(ActionType.Search);
            var depth=R.depth;
            var supplies=R.bandages;
            Send(ActionType.Travel,med.doors.Single());
            Send(ActionType.Travel,med.id);
            Checkpoint("side-room");
            game=CampaignStore.Open(Path.Combine(folder,"side-room.json"));
            Send(ActionType.Search,ok:false);
            Assert.AreEqual(27,S.camp.roster[2].infection);
            Assert.AreEqual(depth,R.depth);
            Assert.AreEqual(supplies,R.bandages);
            CollectionAssert.AreEqual(med.doors,R.rooms.Single(x=>x.id==med.id).doors);
        }
        [Test] public void OldItemCannotFinishOrReplaceSample()
        {
            var s=S;
            s.camp.equipment.Add("医疗样本");
            game=new Session(s,()=>217);
            Start();
            Go("lab");
            Go("gate");
            Assert.Zero(S.camp.points);
            Assert.Zero(S.camp.hospitalWins);
            Start();
            Go("lab");
            Send(ActionType.Search);
            Send(ActionType.Search,ok:false);
            s=S;
            s.camp.roster[1].hp=0;
            game=new Session(s,()=>217);
            Go("gate");
            var receipt=S.receipts.Last();
            Assert.True(receipt.delivered);
            Assert.AreEqual(3,receipt.survivors.Count);
            Assert.AreEqual(1,S.camp.hospitalWins);
            Assert.AreEqual(1,S.camp.points);
            Checkpoint("sole-sample");
            game=CampaignStore.Open(Path.Combine(folder,"sole-sample.json"));
            Send(ActionType.ReturnCamp,ok:false);
            Assert.AreEqual(1,S.camp.points);
            Assert.AreEqual(1,S.camp.equipment.Count);
            Assert.True(S.camp.roster.All(x=>x.experience==1));
        }
    }
}
