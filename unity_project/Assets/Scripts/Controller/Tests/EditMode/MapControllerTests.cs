using System.Linq;
using NUnit.Framework;
using Expedition.Contracts;
using Expedition.Controllers;
using Expedition.Hospital;

namespace Expedition.Tests
{
    public sealed class MapControllerTests : IProgressStore
    {
        sealed class Recorder : IMapView
        {
            public MapFrame frame;
            public IMapInput input;
            public IConfirmation token;
            public SaveOutcome saved;
            public bool left;
            public System.Action onRender,onLeave;
            public void Render(MapFrame state,IMapInput input,SaveOutcome save)
            {
                frame=state;
                this.input=input;
                saved=save;
                onRender?.Invoke();
            }
            public void Confirm(Reply reason,int target,IConfirmation confirmation)=>token=confirmation;
            public void LeaveMap(SaveOutcome save){left=true;saved=save;onLeave?.Invoke();}
            public void Detach() { input=null; }
        }

        HospitalCampaign game;
        Recorder screen;
        MapController controller;
        int writes;
        WriteStatus status;
        HospitalStore disk;
        WriteStatus IProgressStore.Save()
        {
            writes++;
            return disk != null && status == WriteStatus.Written ? disk.Save() : status;
        }

        [SetUp] public void Start()
        {
            game=HospitalCampaign.Fresh();
            game.Depart(5);
            game.trip.at=2;
            game.Here.visits=1;
            disk=null;
            writes=0;
            status=WriteStatus.Written;
            controller=new MapController(new HospitalMapSession(game,this));
            screen=new Recorder();
            controller.Attach(screen);
        }

        static void Walk(Recorder screen,int to)
        {
            var offer=screen.input.PrepareWalk(to);
            Assert.AreEqual(WalkStatus.Ready,offer.Status);
            Assert.AreEqual(WalkStart.Started,offer.Ticket.Begin());
            Assert.AreEqual(Reply.Applied,offer.Ticket.Arrive());
        }

        [Test] public void ReturnAndWalkAreExclusive()
        {
            game.trip.at=0;
            controller.Refresh();
            Assert.AreEqual(Reply.ConfirmReturn,screen.input.Request(MapAction.Return));
            Assert.AreEqual(WalkStatus.Invalid,screen.input.PrepareWalk(1).Status);
            var token=screen.token;
            token.Cancel();
            var ticket=screen.input.PrepareWalk(1).Ticket;
            Assert.AreEqual(Reply.Expired,token.Accept());
            Assert.AreEqual(Reply.Invalid,screen.input.Request(MapAction.Return));
            Assert.AreEqual(Reply.Expired,ticket.Arrive());
            ticket.Cancel();
            Assert.Zero(writes);
        }

        [Test] public void RiskChangeInvalidatesStartedWalk()
        {
            var ticket=screen.input.PrepareWalk(3).Ticket;
            Assert.AreEqual(WalkStart.Started,ticket.Begin());
            game.Ally(1).inf=95;
            Assert.AreEqual(Reply.Expired,ticket.Arrive());
            Assert.AreEqual(95,screen.frame.AtRisk.Single().infection);
            Assert.AreEqual(WalkStatus.ConfirmRisk,screen.input.PrepareWalk(3).Status);
            Assert.Zero(writes);
        }

        [Test] public void DetachedWalkMustNotRefreshTheReplacement()
        {
            var old=screen.input.PrepareWalk(3).Ticket;
            Assert.AreEqual(WalkStart.Started,old.Begin());
            var next=new Recorder();
            controller.Attach(next);
            var live=next.input;
            game.Ally(1).inf=95;
            Assert.AreEqual(Reply.Expired,old.Arrive());
            Assert.AreSame(live,next.input);
            Assert.Zero(writes);
        }

        [Test] public void RebindingDuringRenderDoesNotUnlockSession()
        {
            var session=new HospitalSession(new HospitalBook{normal=game},this);
            session.BindMap(screen);
            var next=new Recorder();
            screen.onRender=()=>{
                session.BindMap(next);
                Assert.AreEqual(WalkStatus.Expired,next.input.PrepareWalk(2).Status);
            };
            Walk(screen,3);
            Assert.AreEqual(2,next.frame.entryFrom);
            Assert.AreEqual(1,writes);
            Walk(next,2);
            Assert.AreEqual(2,writes);
        }

        [Test] public void RetryWritesBookWithoutReplayingMovement()
        {
            var session=new HospitalSession(new HospitalBook{normal=game},this);
            session.BindMap(screen);
            status=WriteStatus.Failed;
            Walk(screen,3);
            session.BindMap(screen);
            Assert.AreEqual(SaveOutcome.Failed,screen.saved);
            session.StartExample(5);
            Assert.True(session.Unsaved);Assert.False(session.CanRetrySave);
            Assert.AreEqual(SaveOutcome.Failed,session.LastSave);
            Assert.AreEqual(SaveOutcome.Skipped,session.RetrySave());
            Assert.AreEqual(1,writes);
            session.MainGame();
            Assert.AreEqual(2,writes);
            status=WriteStatus.Written;
            Assert.AreEqual(SaveOutcome.Written,session.RetrySave());
            Assert.AreEqual(SaveOutcome.Written,session.RetrySave());
            Assert.AreEqual(3,writes);
            Assert.AreEqual(1,game.trip.steps);
        }

        [TestCase(94,false,74)]
        [TestCase(95,true,70)]
        public void FirstDeconOnly(int infection,bool wrapped,int after)
        {
            game.trip.at=4;
            var u=game.Ally(1);
            u.inf=infection;
            u.wrapped=wrapped;
            controller.Refresh();
            Walk(screen,16);
            Assert.AreEqual(after,u.inf);
            Assert.AreEqual(1,writes);
            game.trip.at=4;
            u.wrapped=true;
            controller.Refresh();
            Walk(screen,16);
            Assert.AreEqual(after,u.inf);
            Assert.AreEqual(2,writes);
        }

        [Test] public void LeaveMapRejectsSynchronousCombatActions()
        {
            game.trip.at=0;
            game.trip.sites[1].fight.seed=8468;
            var session=new HospitalSession(new HospitalBook{normal=game},this);
            session.BindMap(screen);
            ICombatInput battle=null;
            screen.onLeave=()=>{
                battle=session.BindCombat();
                Assert.AreEqual(0,battle.Frame.Encounter.entryFrom);
                Assert.AreEqual(Reply.Expired,battle.Decide(false));
                Assert.AreEqual(Reply.Expired,battle.Dose(battle.Frame.actor));
                Assert.AreEqual(Reply.Expired,session.SetRates(8,12));
            };
            Walk(screen,1);
            Assert.NotNull(battle);
            Assert.AreEqual(1,writes);
            Assert.AreEqual(1,game.trip.steps);
        }

        [Test] public void InvalidPointKeysAndStaleCallbacksNeverSave()
        {
            var old=screen.input;
            var key=new PointKey(false,2,1);
            Assert.AreEqual(Reply.Invalid,old.RequestPoint(PointAction.Inspect,new PointKey(true,2,1)));
            Assert.AreEqual(Reply.Invalid,old.RequestPoint(PointAction.Inspect,new PointKey(false,13,1)));
            Assert.AreEqual(Reply.Invalid,old.Request(MapAction.Search));
            Assert.Zero(writes);
            Assert.AreEqual(Reply.Applied,old.RequestPoint(PointAction.Inspect,key));
            Assert.AreEqual(Reply.Expired,old.RequestPoint(PointAction.Claim,key));
            var claim=screen.input;
            Assert.AreEqual(Reply.Applied,claim.RequestPoint(PointAction.Claim,key));
            Assert.AreEqual(Reply.Expired,claim.RequestPoint(PointAction.Claim,key));
            Assert.AreEqual(Reply.Invalid,screen.input.RequestPoint(PointAction.Claim,key));
            Assert.AreEqual(2,screen.frame.Bandages);
            Assert.AreEqual(2,writes);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RescueOnceAfterRebind(bool early)
        {
            var before=screen.frame;
            var click=screen.input;
            Assert.AreEqual(Reply.Applied,click.RequestPoint(PointAction.Inspect,new PointKey(false,2,3)));
            Assert.AreEqual(Reply.Expired,click.RequestPoint(PointAction.Inspect,new PointKey(false,2,3)));
            Assert.AreEqual(Reply.Invalid,screen.input.RequestPoint(PointAction.Inspect,new PointKey(false,2,3)));
            Assert.AreEqual(before.Bandages,screen.frame.Bandages);
            var old=screen.input;
            var second=new Recorder();
            controller.Attach(second);
            Assert.AreEqual(Reply.Expired,old.Request(MapAction.Rescue,second.frame.Patient));
            Assert.AreEqual(1,writes);
            if(!early){
                Walk(second,3);
                Walk(second,2);
            }
            Assert.AreEqual(Reply.Applied,second.input.Request(MapAction.Rescue,second.frame.Patient));
            Assert.AreEqual("小夏",game.Escorts.Single().name);
            Walk(second,3);
            Assert.AreEqual(early,second.frame.Exits.Contains(18));
            Assert.AreEqual(early?3:5,writes);
        }

        [Test] public void CancelOrDetachInvalidatesConfirmation()
        {
            game.trip.at=4;
            game.Ally(1).inf=95;
            game.trip.sites[16].fight.seed=8468;
            controller.Refresh();
            var input=screen.input;
            Assert.AreEqual(Reply.Invalid,input.Request(MapAction.Walk,16));
            var first=input.PrepareWalk(16);
            Assert.AreEqual(WalkStatus.ConfirmRisk,first.Status);
            first.Ticket.Cancel();
            Assert.AreEqual(WalkStart.Expired,first.Ticket.Begin());
            var previous=input.PrepareWalk(16).Ticket;
            controller.Attach(screen);
            Assert.AreEqual(WalkStart.Expired,previous.Begin());
            var retreat=screen.input.PrepareWalk(16).Ticket;
            Assert.AreEqual(WalkStart.Started,retreat.Begin());
            retreat.Cancel();
            Assert.AreEqual(Reply.Expired,retreat.Arrive());
            Assert.Zero(writes);
            Assert.Zero(game.trip.steps);
            Assert.AreEqual(95,game.Ally(1).inf);
            var ticket=screen.input.PrepareWalk(16).Ticket;
            Assert.AreEqual(WalkStart.Started,ticket.Begin());
            Assert.AreEqual(WalkStart.Expired,ticket.Begin());
            Assert.Zero(writes);
            Assert.AreEqual(Reply.Applied,ticket.Arrive());
            Assert.AreEqual(Reply.Expired,ticket.Arrive());
            Assert.IsTrue(game.trip.party.Single(x=>x.id==1).turned);
            Assert.IsTrue(screen.left);
            Assert.AreEqual(1,writes);
        }

        [Test] public void SaveFailureSurvivesRebindWithoutReplay()
        {
            status=WriteStatus.Failed;
            screen.input.RequestPoint(PointAction.Inspect,new PointKey(false,2,3));
            controller.Attach(screen);
            Assert.IsTrue(screen.frame.CanRescue);
            Assert.AreEqual(SaveOutcome.Failed,screen.saved);
            Assert.AreEqual(1,writes);
        }

        [Test] public void FailedBottleClaimAcrossExamplesAndRetry()
        {
            game.trip.at=13;game.Here.visits=1;
            var session=new HospitalSession(new HospitalBook{normal=game},this);
            session.BindMap(screen);
            var key=new PointKey(false,13,1);
            Assert.AreEqual(Reply.Applied,screen.input.RequestPoint(PointAction.Inspect,key));
            status=WriteStatus.Failed;
            Assert.AreEqual(Reply.Applied,screen.input.RequestPoint(PointAction.Claim,key));
            Assert.AreEqual((6,2),(game.trip.doses,writes));
            session.BindMap(screen);
            Assert.AreEqual(SaveOutcome.Failed,screen.saved);
            session.StartExample(5);
            Assert.True(session.Unsaved);Assert.False(session.CanRetrySave);
            Assert.AreEqual(SaveOutcome.Failed,session.LastSave);
            Assert.AreEqual(SaveOutcome.Skipped,session.RetrySave());
            Assert.True(session.Current.trip.sites[13].Claimed(1));
            Assert.True(session.Current.trip.sites[13].Claimed(2));
            session.StartExample(9);
            Assert.True(session.Unsaved);Assert.False(session.CanRetrySave);
            var sample=session.Current;
            sample.state=ScreenState.Map;sample.Here.mobs="";sample.Battle.foes.Clear();
            session.BindMap(screen);
            var cache=new PointKey(false,1,4);
            Assert.AreEqual(Reply.Applied,screen.input.RequestPoint(PointAction.Inspect,cache));
            Assert.AreEqual(Reply.Applied,screen.input.RequestPoint(PointAction.Claim,cache));
            Assert.AreEqual(Reply.Invalid,screen.input.RequestPoint(PointAction.Claim,cache));
            Assert.AreEqual((3,0,2),(sample.trip.bandages,sample.Here.cache,writes));
            Assert.AreEqual(SaveOutcome.Failed,session.LastSave);
            session.SetRates(5,7);
            Assert.AreEqual(3,writes);
            session.MainGame();
            Assert.AreEqual(4,writes);
            Assert.True(session.CanRetrySave);
            status=WriteStatus.Written;
            Assert.AreEqual(SaveOutcome.Written,session.RetrySave());
            Assert.AreEqual(SaveOutcome.Written,session.RetrySave());
            Assert.AreEqual((6,5),(game.trip.doses,writes));
        }

        [TestCase(false)][TestCase(true)]
        public void SosDoesNotMaskAnEncounter(bool hard)
        {
            if(hard)game=HospitalCampaign.Challenge(7);
            game.trip.at=hard?0:3;
            int dest=hard?1:14;
            var session=new HospitalSession(new HospitalBook{normal=game},this);
            session.BindMap(screen);
            var site=screen.frame.Details.sites[dest];
            Assert.True(site.sos);
            Assert.AreEqual(hard?3:2,site.enemyCount);
            status=WriteStatus.Failed;
            Walk(screen,dest);
            Assert.AreEqual(ScreenState.Combat,game.state);
            Assert.AreEqual(SaveOutcome.Failed,session.LastSave);
            Assert.False(game.CanRescue);
            Assert.False(game.Inspect(3));
            status=WriteStatus.Written;
            Assert.AreEqual(SaveOutcome.Written,session.RetrySave());
            Assert.AreEqual((1,2),(game.trip.steps,writes));
        }

        [TestCase(1647)]
        [TestCase(9821)]
        public void PointCommandReplay(int seed)
        {
            var random = new System.Random(seed);
            for (int run = 0; run < 20; run++)
            {
                game.trip.at = 13;
                game.Here.visits = 1;
                controller.Attach(screen);
                int initial = game.trip.bandages;
                var seen = new bool[3];
                var claimed = new bool[3];
                for (int i = 0; i < 100; i++)
                {
                    int id = random.Next(1,4);
                    bool claim = random.Next(2) == 1;
                    var action = claim ? PointAction.Claim : PointAction.Inspect;
                    var key = new PointKey(false,13,id);
                    var binding = screen.input;
                    bool valid = id < 3 && (claim ? seen[id] && !claimed[id] : !seen[id]);
                    int before = writes;
                    string step = $"seed={seed} trip={run} step={i} action={action} id={id}";
                    Assert.AreEqual(valid ? Reply.Applied : Reply.Invalid, binding.RequestPoint(action,key),step);
                    if (valid)
                    {
                        seen[id] = true;
                        claimed[id] = claim;
                        Assert.AreEqual(Reply.Expired,binding.RequestPoint(action,key),step);
                    }
                    Assert.AreEqual((before+(valid?1:0),initial+(claimed[2]?2:0),claimed[1]?6:5),
                        (writes,game.trip.bandages,game.trip.doses),step);
                }
                game.trip.at = 0;
                game.ReturnHome();
                game.BackToCamp();
                Assert.True(game.Depart(5));
            }
        }

        [Test] public void PharmacyDiskRetryAndNewTrip()
        {
            string folder = System.IO.Path.GetFullPath("../tmp/quality-tests/" + System.Guid.NewGuid());
            disk = new HospitalStore(folder);
            game = disk.data.normal;
            Assert.True(game.Depart(5));
            game.trip.at = 13;
            game.Here.visits = 1;
            var session = new HospitalSession(disk.data, this);
            session.BindMap(screen);
            var bottle = new PointKey(false, 13, 1);
            var box = new PointKey(false, 13, 2);
            int changes = 0;
            void Apply(PointAction action, PointKey key)
            {
                Assert.AreEqual(Reply.Applied, screen.input.RequestPoint(action, key));
                changes++;
            }
            void Check(int wraps, int doses, int applied, int attempts)
            {
                Assert.AreEqual((wraps,doses,applied,attempts), (game.trip.bandages,game.trip.doses,changes,writes));
            }
            void Cold()
            {
                session.Detach();
                disk = new HospitalStore(folder);
                Assert.False(disk.readOnly);
                game = disk.data.normal;
                session = new HospitalSession(disk.data, this);
                session.BindMap(screen);
            }
            Apply(PointAction.Inspect, box);
            Apply(PointAction.Inspect, bottle);
            Check(1,5,2,2);
            var stale = screen.input;
            status = WriteStatus.Failed;
            Apply(PointAction.Claim, bottle);
            Check(1,6,3,3);
            var last = new HospitalStore(folder).data.normal;
            Assert.AreEqual((1,5,false), (last.trip.bandages,last.trip.doses,last.Here.Claimed(1)));
            session.BindMap(screen);
            Assert.AreEqual(SaveOutcome.Failed, screen.saved);
            Assert.True(session.Unsaved && session.CanRetrySave);
            Assert.AreEqual(Reply.Expired, stale.RequestPoint(PointAction.Claim, bottle));
            Assert.AreEqual(Reply.Invalid, screen.input.RequestPoint(PointAction.Claim, bottle));
            Check(1,6,3,3);
            status = WriteStatus.Written;
            Assert.AreEqual(SaveOutcome.Written, session.RetrySave());
            Assert.False(session.Unsaved || session.CanRetrySave);
            Cold();
            Assert.AreEqual(Reply.Invalid, screen.input.RequestPoint(PointAction.Claim, bottle));
            Check(1,6,3,4);
            Apply(PointAction.Claim, box);
            Cold();
            Check(3,6,4,5);
            Assert.True(game.Here.Claimed(1) && game.Here.Claimed(2));
            var previous = screen.input;
            game.trip.at = 0;
            game.ReturnHome();
            int stock = game.bandages;
            game.ReturnHome();
            Assert.AreEqual(stock, game.bandages);
            Assert.AreEqual(Reply.Applied, session.FinishReport());
            Assert.AreEqual(Reply.Invalid, session.FinishReport());
            Assert.True(game.Depart(5));
            game.trip.at = 13;
            game.Here.visits = 1;
            session.BindMap(screen);
            changes = writes = 0;
            Assert.AreEqual(Reply.Expired, previous.RequestPoint(PointAction.Claim, bottle));
            var before = screen.input;
            Apply(PointAction.Inspect, bottle);
            Assert.AreEqual(Reply.Expired, before.RequestPoint(PointAction.Claim, bottle));
            Apply(PointAction.Claim, bottle);
            Check(stock,6,2,2);
        }
    }
}

