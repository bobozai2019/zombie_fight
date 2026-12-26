using System.IO;
using System.Linq;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [TestCase("escort",false,2,0,0,7,false)]
        [TestCase("escort",false,2,2,0,12,false)]
        [TestCase("escort",false,3,2,3,12,false)]
        [TestCase("mixed",false,2,2,0,0,false)]
        [TestCase("mixed",true,5,0,0,0,false)]
        [TestCase("mixed",true,2,2,0,12,true)]
        public void DockAndReload(string order,bool fetch,int used,int found,int own,int expected,bool casualty)
        {
            var s=S;
            s.camp.bandages=own+2;
            s.camp.equipment.Add("密封检材");
            game=new Session(s,()=>217);
            Send(ActionType.StartRun,command:new Command{mission=order,bandages=own,squad=s.camp.roster.Select(m=>m.id).ToArray()});
            s=S;
            var patient=s.camp.roster[2];
            patient.hp=15;
            game=new Session(s);
            for(int i=0;i<used;i++) Send(ActionType.Bandage,patient.id);
            Assert.AreEqual(5-used,R.contractBandages);
            Assert.AreEqual(own,R.ownBandages);
            if(fetch)
            {
                Go("e");
                Send(ActionType.Search);
                Send(ActionType.Search,ok:false);
                Send(ActionType.UseSupply,R.specialName,false);
            }
            // Hold random loot and travel hazards constant at the final doorway.
            s=S;
            var r=s.activeRun;
            var lab=r.rooms.Single(x=>x.id=="lab");
            r.position=lab.doors[0];
            lab.cleared=true;
            r.bandages=own+found;
            r.food=0;
            if(casualty) s.camp.roster[1].hp=0;
            game=new Session(s,()=>217);
            var before=R.PreviewDelivery();
            Assert.AreEqual(fetch,R.hasSample);
            Checkpoint("before-delivery");
            Send(ActionType.Travel,"lab");
            Assert.AreEqual(expected,R.food);
            Assert.AreEqual(before,R.deliveryText);
            Assert.AreEqual(expected==12,R.fullDelivery);
            Assert.AreEqual(0,R.contractBandages);
            Assert.False(R.hasSample);
            int left=expected==12?found+own-used:found+own;
            Assert.AreEqual(left,R.bandages);
            Checkpoint("delivery");
            game=new Session(CampaignStore.Open(Path.Combine(folder,"delivery.json")).Snapshot,()=>217);
            Assert.AreEqual(expected,R.food);
            s=S;
            foreach(var room in s.activeRun.rooms) room.cleared=true;
            foreach(var member in s.camp.roster) {member.infection=0;member.infected=false;}
            game=new Session(s,()=>217);
            Go("gate");
            Assert.AreEqual(2+left,S.camp.bandages);
            Assert.AreEqual(expected,S.camp.food);
            Assert.AreEqual(expected==12?1:0,S.camp.points);
            Assert.AreEqual(S.camp.points,S.camp.hospitalWins);
            Assert.AreEqual(casualty?3:4,S.camp.roster.Count);
            Assert.True(S.camp.roster.All(m=>m.experience==S.camp.points));
            Checkpoint("after-delivery");
        }
        [TestCase(false)]
        [TestCase(true)]
        public void AbandonMixedAwayFromHome(bool wipe)
        {
            Depart("mixed");
            Go("e");
            Send(ActionType.Search);
            var s=S;
            var r=s.activeRun;
            r.food=0;r.ammo=0;r.bandages=r.ownBandages=1;
            r.freight.Single().remaining=3;
            foreach(var room in r.rooms)room.cleared=true;
            foreach(var m in s.camp.roster){m.infected=wipe;m.infection=wipe?95:0;}
            game=new Session(s,()=>217);
            Send(ActionType.Abandon);
            Assert.AreEqual(Phase.Return,S.phase);
            Assert.False(R.hasSample);
            Assert.Zero(R.contractBandages);
            Assert.AreEqual(1,R.bandages);
            Send(ActionType.ReturnCamp,ok:false);
            if(wipe)
            {
                Send(ActionType.Travel,"er");
                Assert.AreEqual(Phase.Failed,S.phase);
                Send(ActionType.ReturnCamp);
            }
            else Go("gate");
            Assert.AreEqual(wipe?0:1,S.camp.bandages);
            Assert.Zero(S.camp.food);
            Assert.Zero(S.camp.points);
            Assert.Zero(S.camp.hospitalWins);
            Assert.False(S.receipts.Single().delivered);
            Checkpoint(wipe?"abandon-wipe":"abandon-live");
        }
    }
}
