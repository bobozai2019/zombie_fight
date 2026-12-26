using System.Linq;
using NUnit.Framework;
using Expedition.Contracts;
using Expedition.Controllers;
using Expedition.Hospital;

namespace Expedition.Tests
{
    public class CampControllerTests : IProgressStore
    {
        int writes;
        public WriteStatus Save(){writes++;return WriteStatus.Written;}

        [SetUp] public void Reset()=>writes=0;

        [Test] public void LateDestroyCannotReleaseReplacementOrResetItsProgress()
        {
            var original=HospitalCampaign.Fresh();
            var session=new HospitalSession(new HospitalBook{normal=original},this);
            var old=session.AttachView();
            var input=session.BindCamp();
            var reset=session.RequestReset();
            using var active=session.AttachView();
            var next=session.BindCamp();
            old.Dispose();
            Assert.AreEqual(Reply.Expired,reset.Confirm());
            Assert.AreEqual(Reply.Expired,input.Request(CampAction.Depart));
            var beforeDeparture=session.RequestReset();
            Assert.AreEqual(Reply.Applied,next.Request(CampAction.Depart));
            Assert.AreEqual(Reply.Expired,beforeDeparture.Confirm());
            Assert.AreSame(original,session.Current);
            Assert.AreEqual(1,writes);
        }

        [Test] public void ResetConfirmationIsCancelableAndSingleUse()
        {
            var original=HospitalCampaign.Fresh();
            var session=new HospitalSession(new HospitalBook{normal=original},this);
            using var view=session.AttachView();
            var canceled=session.RequestReset();
            canceled.Cancel();
            Assert.AreEqual(Reply.Expired,canceled.Confirm());
            var pending=session.RequestReset();
            session.StartExample(1);
            session.MainGame();
            Assert.AreEqual(Reply.Expired,pending.Confirm());
            Assert.AreSame(original,session.Current);
            int count=writes;
            var ticket=session.RequestReset();
            Assert.AreEqual(Reply.Applied,ticket.Confirm());
            Assert.AreEqual(Reply.Expired,ticket.Confirm());
            Assert.AreNotSame(original,session.Current);
            Assert.AreEqual(count+1,writes);
        }

        [Test] public void OffPageMemberSurvivesRebindAndCanUndoBeforeDeparting()
        {
            var g=HospitalCampaign.Fresh();
            var controller=new CampController(g,this,()=>5);
            var first=controller.Bind();
            var order=new[]{5,2,3,4};
            Assert.AreEqual(Reply.Applied,first.Arrange(order));
            order[0]=1;
            Assert.AreEqual(5,g.seats[0]);
            Assert.AreEqual(1,first.Seats[0]);
            controller.Detach();
            var second=controller.Bind();
            Assert.AreEqual(Reply.Expired,first.Request(CampAction.Undo));
            Assert.AreEqual(Reply.Applied,second.Request(CampAction.Undo));
            CollectionAssert.AreEqual(new[]{1,2,3,4},g.seats);
            Assert.AreEqual(Reply.Applied,controller.Bind().Request(CampAction.Depart));
            CollectionAssert.AreEqual(g.seats,g.trip.party.Select(x=>x.id));
            Assert.AreEqual(3,writes);
        }

        [Test] public void RejectedFormationCannotWriteOrPolluteUndo()
        {
            var g=HospitalCampaign.Fresh();
            g.seats[2]=0;
            g.Appoint(3);
            g.Find(5).injured=true;
            var input=new CampController(g,this,()=>5).Bind();
            foreach(int id in new[]{1,3,5,999})
                Assert.AreEqual(Reply.Invalid,input.Arrange(1,2,id,4));
            Assert.AreEqual(Reply.Invalid,input.Request(CampAction.Undo));
            CollectionAssert.AreEqual(new[]{1,2,0,4},g.seats);
            Assert.AreEqual(0,writes);
        }

        [Test] public void GearRequestCannotRepeatOrTargetMissingMember()
        {
            var g=HospitalCampaign.Fresh();
            var input=new CampController(g,this,()=>5).Bind();
            Assert.AreEqual(Reply.Invalid,input.Request(CampAction.ChangeGear,88));
            Assert.AreEqual(Reply.Applied,input.Request(CampAction.ChangeGear,1));
            Assert.AreEqual(Reply.Expired,input.Request(CampAction.ChangeGear,1));
            Assert.AreEqual(1,g.Find(1).gear);
            Assert.AreEqual(0,input.Frame.Find(1).gear);
            Assert.AreEqual(1,writes);
        }

        [Test] public void SessionDetachesInputButRetainsUndoAcrossExamples()
        {
            var g=HospitalCampaign.Fresh();
            var session=new HospitalSession(new HospitalBook{normal=g},this);
            session.BindCamp().Arrange(2,1,3,4);
            var stale=session.BindCamp();
            session.Detach();
            session.StartExample(1);
            session.Commit();
            Assert.AreEqual(1,writes);
            Assert.AreEqual(SaveOutcome.Skipped,session.LastSave);
            session.MainGame();
            Assert.AreEqual(Reply.Expired,stale.Request(CampAction.Undo));
            Assert.AreEqual(Reply.Applied,session.BindCamp().Request(CampAction.Undo));
            Assert.AreEqual(1,g.seats[0]);
            Assert.AreEqual(3,writes);
        }

        [Test] public void SettingsApplyOnlyToNextTripAndSixResumesRealIsolation()
        {
            var g=HospitalCampaign.Fresh();
            var session=new HospitalSession(new HospitalBook{normal=g},this);
            Assert.AreEqual(Reply.Invalid,session.SetRates(0,7));
            Assert.AreEqual(0,writes);
            session.SetRates(5,7);
            session.StartExample(6);
            var high=session.Current;
            Assert.AreEqual(7,high.trip.rate);
            session.SetRates(6,8);
            session.MainGame();
            session.StartExample(6);
            Assert.AreSame(high,session.Current);
            Assert.AreEqual(7,high.trip.rate);
            session.High(true);
            Assert.AreEqual(8,session.Current.trip.rate);
            session.MainGame();
            session.BindCamp().Request(CampAction.Depart);
            Assert.AreEqual(6,g.trip.rate);
        }
    }
}
