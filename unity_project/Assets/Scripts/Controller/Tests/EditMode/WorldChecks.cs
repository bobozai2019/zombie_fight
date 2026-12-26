using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;

namespace Expedition.Tests
{
    public partial class CampTests
    {
        [Test] public void BlockBrokenLayoutAndCheckRoll()
        {
            var map=Rules.Hospital();
            Assert.True(Layout.CanReturn(map));
            map.Find(r=>r.id=="lab").doors.Remove("b");
            map.Find(r=>r.id=="b").doors.Remove("lab");
            Assert.False(Layout.CanReturn(map));
            Assert.True(Layout.IsGiant(30,30));
            Assert.False(Layout.IsGiant(31,30));
            Assert.True(Layout.IsGiant(31,80));
            Assert.True(Layout.CanReturn(Layout.Generate(new Run{rng=7},0)));
        }
        [Test] public void BothLootAndInventory()
        {
            var s=SaveGame.Create("origin");
            s.camp.bandages=5;
            game=new Session(s,()=>217);
            var c=new Command{mission="escort",bandages=3,doses=2,squad=s.camp.roster.Select(m=>m.id).ToArray()};
            Send(ActionType.StartRun,command:c);
            Assert.AreEqual(2,S.camp.bandages);
            s=S;
            var nurse=s.camp.roster[2];
            nurse.hp=20;
            game=new Session(s);
            for(int i=0;i<3;i++)Send(ActionType.Bandage,nurse.id);
            Assert.AreEqual(2,R.contractBandages);
            Assert.AreEqual(3,R.ownBandages);
            s=S;
            s.activeRun.bandages+=2;
            game=new Session(s);
            var run=R;
            run.CloseOrder();
            Assert.AreEqual(2,run.bandages);
            Assert.AreEqual(2,run.ownBandages);
            Assert.AreEqual(12,run.food);
            Assert.AreEqual(2,S.camp.bandages);
        }
        [Test] public void ShortDeliveryExcludesWarehouseAndRations()
        {
            var s=SaveGame.Create("short");
            s.camp.bandages=2;
            s.camp.projects.Add("lab");
            game=new Session(s,()=>217);
            var c=new Command{mission="escort",extraBandage=true,doses=2,squad=s.camp.roster.Select(m=>m.id).ToArray()};
            Send(ActionType.StartRun,command:c);
            s=S;
            s.camp.roster[2].hp=10;
            game=new Session(s);
            Send(ActionType.Bandage,s.camp.roster[2].id);
            Send(ActionType.Bandage,s.camp.roster[2].id);
            var run=R;
            run.CloseOrder();
            Assert.AreEqual(7,run.food);
            Assert.False(run.fullDelivery);
            Assert.AreEqual(1,run.issuedBandages);
            Assert.AreEqual(2,S.camp.bandages);
        }
        [Test] public void MixedWithCasualty()
        {
            Depart("mixed");
            Go("e");
            Send(ActionType.Search);
            var s=S;
            var victim=s.camp.roster[1];
            victim.infection=95;victim.infected=true;
            game=new Session(s);
            Go("lab");
            Assert.True(R.fullDelivery);
            Assert.AreEqual(0,R.contractBandages);
            Checkpoint("casualty");
            Go("gate");
            Assert.AreEqual(1,S.camp.points);
            Assert.False(S.camp.roster.Any(m=>m.id==victim.id));
            Assert.True(S.camp.roster.All(m=>m.experience==1));
        }
        [Test] public void LockHiddenPassageUntilSearch()
        {
            var s=S;
            s.camp.hospitalWins=6;
            var run=new Run{position="gate",id="r"};
            for(uint i=0;i<1000;i++)
            {
                run.rng=5797*i;
                run.rooms=Layout.Generate(run,6);
                if(run.rooms.Any(r=>r.hidden))break;
            }
            s.activeRun=run;
            run.squad=s.camp.roster.Select(m=>m.id).ToList();
            var clue=run.rooms.Single(r=>r.clue);
            clue.cleared=true;
            run.position=clue.id;
            s.phase=Phase.Explore;
            game=new Session(s);
            Send(ActionType.Travel,"supply",false);
            Send(ActionType.Search);
            Assert.False(R.rooms.Single(r=>r.id=="supply").hidden);
            Send(ActionType.Travel,"supply");
            Assert.AreEqual("supply",R.position);
        }
        [Test] public void TwoHallwaysDistinctAndPersistence()
        {
            Start();
            var s=S;
            var run=s.activeRun;
            foreach(var id in new[]{"hall","a"})
            {
                var room=run.rooms.Single(r=>r.id==id);
                room.corridor=true;
                room.label="走道";
                room.cleared=true;
            }
            var m=s.camp.roster[0];
            m.infected=true;m.infection=12;
            game=new Session(s);
            Send(ActionType.Travel,"hall");
            Assert.AreEqual(17,S.camp.roster[0].infection);
            Send(ActionType.Search);
            Assert.AreEqual(17,S.camp.roster[0].infection);
            Send(ActionType.Travel,"a");
            Assert.AreEqual(22,S.camp.roster[0].infection);
            Send(ActionType.Search);
            game=new Session(S);
            Send(ActionType.Travel,"hall");
            Assert.AreEqual(27,S.camp.roster[0].infection);
            Assert.AreEqual(2,R.depth);
            Send(ActionType.Search,ok:false);
        }
        [Test] public void MapAndLootStillLockedAtTen()
        {
            Start();
            var s=S;
            var room=s.activeRun.rooms.Find(r=>r.id=="hall");
            room.rewardRoll=11;
            room.buffRoll=25;
            room.bandages=0;
            room.cleared=true;
            s.activeRun.depth=3;
            game=new Session(s);
            Send(ActionType.Travel,"hall");
            Send(ActionType.Travel,"a");
            Clear();
            s=S;
            s.activeRun.depth=10;
            game=new Session(s);
            int n=R.bandages;
            Send(ActionType.Travel,"hall");
            Send(ActionType.Search);
            Assert.AreEqual(n,R.bandages);
            Assert.AreEqual(4,R.rooms.Find(r=>r.id=="hall").firstDepth);
        }
        [Test] public void RetainedAfterBypassInOtherArea()
        {
            var s=S;
            s.camp.legacy.Add(new Legacy{id="v7",number=7,area="hospital",job=Job.战士,landmark="gate"});
            game=new Session(s,()=>217);
            Depart("sample","control");
            Assert.False(R.rooms.Any(r=>r.legacyId=="v7"));
            Send(ActionType.Abandon);
            Depart("sample");
            Assert.AreEqual(1,R.rooms.Count(r=>r.legacyId=="v7"));
            Send(ActionType.Abandon);
            Start();
            Assert.AreEqual(1,R.rooms.Count(r=>r.legacyId=="v7"));
            Assert.AreEqual(1,S.camp.legacy.Count);
        }
    }
}

