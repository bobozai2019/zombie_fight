using System;
using System.Linq;
using Expedition.Contracts;

namespace Expedition.Controllers
{
    public interface IMapSession
    {
        object JourneyIdentity { get; }
        Reply CheckPoint(PointAction action,PointKey key);
        bool ApplyPoint(PointAction action,PointKey key);
        MapFrame Read();
        Reply Check(MapAction action, int id);
        bool Apply(MapAction action, int id);
        SaveOutcome Save();
    }

    public sealed class MapController
    {
        readonly IMapSession session;
        IMapView view;
        Binding current;
        Confirmation pending;
        SaveOutcome saved;
        Walk walk;
        internal sealed class Execution { internal bool Busy; }
        readonly Execution execution;
        bool Occupied=>pending!=null||walk!=null;

        public MapController(IMapSession session):this(session,new Execution(),SaveOutcome.Skipped) {}

        internal MapController(IMapSession session,Execution execution,SaveOutcome saved)
        {
            this.execution=execution;
            this.saved=saved;
            this.session=session ?? throw new ArgumentNullException(nameof(session));
        }

        public void Attach(IMapView next)
        {
            Detach();
            view=next ?? throw new ArgumentNullException(nameof(next));
            Refresh();
        }

        public void Detach()
        {
            var previous=view;
            view=null;
            current=null;
            pending=null;
            walk=null;
            previous?.Detach();
        }

        public void Refresh()
        {
            pending=null;
            walk=null;
            current=null;
            if(view==null)return;
            var frame=session.Read();
            if(frame==null) view.LeaveMap(saved);
            else view.Render(frame,current=new Binding(this),saved);
        }

        sealed class Binding : IMapInput
        {
            readonly MapController owner;
            readonly object journey;
            public Binding(MapController owner)
            {
                this.owner=owner;
                journey=owner.session.JourneyIdentity;
            }
            public bool Active=>owner.current==this&&!owner.execution.Busy&&
                ReferenceEquals(journey,owner.session.JourneyIdentity);
            public WalkOffer PrepareWalk(int to)
            {
                if(!Active)return new WalkOffer(WalkStatus.Expired);
                if(owner.Occupied)return new WalkOffer(WalkStatus.Invalid);
                var result=owner.session.Check(MapAction.Walk,to);
                if(result!=Reply.Applied&&result!=Reply.ConfirmRisk)return new WalkOffer(WalkStatus.Invalid);
                owner.walk=new Walk(owner,this,to,result);
                return new WalkOffer(result==Reply.Applied?WalkStatus.Ready:WalkStatus.ConfirmRisk,owner.walk);
            }
            public Reply RequestPoint(PointAction action,PointKey key)
            {
                if(!Active)return Reply.Expired;
                if(owner.Occupied)return Reply.Invalid;
                var result=owner.session.CheckPoint(action,key);
                return result==Reply.Applied?owner.Commit(()=>owner.session.ApplyPoint(action,key)):result;
            }
            public Reply Request(MapAction action, int id)
            {
                if(!Active)return Reply.Expired;
                if(owner.Occupied||action==MapAction.Walk)return Reply.Invalid;
                var result=owner.session.Check(action,id);
                if(result==Reply.ConfirmReturn)
                {
                    var token=new Confirmation(owner,action,id,result);
                    owner.pending=token;
                    owner.view.Confirm(result,id,token);
                }
                else if(result==Reply.Applied)return owner.Commit(()=>owner.session.Apply(action,id));
                return result;
            }
        }

        sealed class Walk : IWalkTicket
        {
            readonly MapController owner;
            readonly Binding binding;
            readonly MapFrame source;
            readonly int to;
            readonly Reply expected;
            bool started;
            internal Walk(MapController owner,Binding binding,int to,Reply expected)
            {
                this.owner=owner;
                this.binding=binding;
                this.to=to;
                this.expected=expected;
                source=owner.session.Read();
            }
            bool Valid()
            {
                if(owner.walk!=this||!binding.Active||owner.session.Check(MapAction.Walk,to)!=expected)return false;
                var now=owner.session.Read();
                return now!=null&&now.Room==source.Room&&now.Details.steps==source.Details.steps&&
                    now.Details.rate==source.Details.rate&&now.AtRisk.SequenceEqual(source.AtRisk);
            }
            void Expire()
            {
                if(owner.walk!=this)return;
                Cancel();
                // Only the still-bound view may receive a replacement risk snapshot.
                if(binding.Active)owner.Refresh();
            }
            public WalkStart Begin()
            {
                if(started)return WalkStart.Expired;
                if(!Valid()){Expire();return WalkStart.Expired;}
                started=true;
                return WalkStart.Started;
            }
            public void Cancel()
            {
                if(owner.walk==this)owner.walk=null;
            }
            public Reply Arrive()
            {
                if(!started)return Reply.Expired;
                if(!Valid()){Expire();return Reply.Expired;}
                owner.walk=null;
                return owner.Commit(()=>owner.session.Apply(MapAction.Walk,to));
            }
        }

        sealed class Confirmation : IConfirmation
        {
            readonly MapController owner;
            readonly MapAction action;
            readonly int target;
            readonly Reply reason;
            public Confirmation(MapController owner, MapAction action, int target, Reply reason)
            {
                this.owner=owner;
                this.action=action;
                this.target=target;
                this.reason=reason;
            }
            public void Cancel()
            {
                if(owner.pending==this)owner.pending=null;
            }
            public Reply Accept()
            {
                if(owner.pending!=this || owner.execution.Busy)return Reply.Expired;
                owner.pending=null;
                if(owner.session.Check(action,target)!=reason)return Reply.Expired;
                return owner.Commit(()=>owner.session.Apply(action,target));
            }
        }

        Reply Commit(Func<bool> apply)
        {
            execution.Busy=true;
            try
            {
                if(!apply())return Reply.Invalid;
                current=null;
                saved=session.Save();
                Refresh();
                return Reply.Applied;
            }
            finally { execution.Busy=false; }
        }
    }
}
