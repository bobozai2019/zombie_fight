using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace Expedition.Tests
{
    public partial class CampTests
    {
        void Depart(string mission,string area="hospital",bool extras=false,bool accept=true)
        {
            var team=S.camp.roster.Take(4).Select(m=>m.id).ToArray();
            Send(ActionType.StartRun,ok:accept,command:new Command {mission=mission,area=area,
                doses=S.camp.clinicUpgraded?5:2,squad=team,extraBandage=extras,actorId=extras?team[0]:null});
        }
        [TestCase("escort",false,true)]
        [TestCase("freight",false,true)]
        [TestCase("special",false,false)]
        [TestCase("mixed",false,false)]
        [TestCase("special",true,true)]
        [TestCase("mixed",true,true)]
        public void RealDelivery(string mission,bool fetch,bool expected)
        {
            Depart(mission);
            if(fetch)
            {
                Go("e");
                Send(ActionType.Search);
                Assert.True(R.hasSample);
                Send(ActionType.Search,ok:false);
            }
            Go("lab");
            Assert.True(R.orderClosed);
            Assert.AreEqual(expected,R.fullDelivery);
            Assert.False(R.hasSample);
            Assert.AreEqual(Phase.Return,S.phase);
            Assert.AreEqual(0,R.contractBandages);
            Checkpoint("order-"+mission);
            Go("gate");
            Assert.AreEqual(expected?1:0,S.camp.hospitalWins);
            Assert.AreEqual(expected?1:0,S.camp.points);
            if(expected) Assert.GreaterOrEqual(S.camp.food,12);
        }

        [Test] public void ProjectsFromMidpoint()
        {
            Depart("lab",accept:false);
            var source=Path.GetFullPath("TestData/Hospital/M5-Build/projects-locked.json");
            Assert.True(File.Exists(source));
            game=new Session(CampaignStore.Open(source).Snapshot,()=>217);
            Assert.True(S.camp.ProjectsOpen);
            Assert.GreaterOrEqual(S.camp.controlPreview.rooms.Count,15);
            Assert.AreEqual(game.Serialize(),CampaignStore.Open(source).Serialize());
            foreach(var project in new[]{"dorm","lab","workshop","transport"})
            {
                Send(ActionType.BuildProject,project,false);
                Depart(project);
                Go("lab"); Send(ActionType.Search);
                Assert.AreEqual(Session.Devices[project],R.specialName);
                Go("gate");
                CollectionAssert.Contains(S.camp.devices,project);
                int before=S.camp.points;
                Send(ActionType.BuildProject,project);
                Send(ActionType.BuildProject,project,false);
                Assert.AreEqual(before-1,S.camp.points);
                Checkpoint(project+"-built");
                game=new Session(CampaignStore.Open(Path.Combine(folder,project+"-built.json")).Snapshot,()=>217);
            }
            Assert.AreEqual(10,S.camp.Capacity);
            Assert.AreEqual(4,S.camp.projects.Count);
            Depart("sample",extras:true);
            Assert.AreEqual(5,R.doses);
            Assert.AreEqual(1,R.issuedBandages);
            Assert.AreEqual(1,R.bandages);
            Assert.AreEqual(R.squad[0],R.calibrated);
            var s=S;
            var battle=Battle.Start(s,new[]{"普通丧尸"},false);
            battle.cursor=battle.order.IndexOf(R.calibrated);
            var actor=battle.Actor;
            var enemy=battle.fighters.Last();
            Assert.IsNull(battle.Step(s,new Command{type=ActionType.Act,move=Move.应急射击,actorId=actor.id,target=enemy.id},new System.Collections.Generic.List<string>()));
            Assert.AreEqual(11,enemy.unit.hp);
        }

        [Test] public void DifferentAreas()
        {
            Depart("sample","control");
            Go("lab"); Send(ActionType.Search); Go("gate");
            Assert.AreEqual(0,S.camp.hospitalWins);
            Assert.AreEqual(1,S.camp.controlWins);
            Depart("sample");
            Go("lab"); Send(ActionType.Search); Go("gate");
            Assert.AreEqual(1,S.camp.hospitalWins);
            Assert.AreEqual(1,S.camp.controlWins);
        }
    }
}
