using System;
using System.Collections.Generic;
using System.Linq;
using Expedition.Contracts;
using Expedition.Hospital;

namespace Expedition.Controllers
{
    public sealed class CombatController
    {
        readonly HospitalCampaign game;
        readonly IProgressStore store;
        Binding current;
        Projection pending;
        public SaveOutcome LastSave { get; private set; }
        readonly MapController.Execution execution;
        public CombatController(HospitalCampaign game,IProgressStore store):this(game,store,new MapController.Execution()) {}
        internal CombatController(HospitalCampaign game,IProgressStore store,MapController.Execution execution)
        {
            this.execution=execution;
            this.game=game;
            this.store=store;
        }

        public ICombatInput Bind()
        {
            Detach();
            return current=game.state==ScreenState.Combat?new Binding(this):null;
        }
        public void Detach(){pending=null;current=null;}

        sealed class Binding : ICombatInput
        {
            readonly CombatController owner;
            readonly HospitalCampaign game;
            public CombatFrame Frame { get; }
            public Binding(CombatController owner)
            {
                this.owner=owner;
                game=owner.game;
                var fight=game.Battle;
                var actor=fight.window?null:game.Current;
                var allies=game.Living.Select(u=>(u.id,u.name,u.hp,game.Guard(u).guard,u.inf,false));
                var foes=fight.foes.Select(e=>(e.id,e.Slot+" "+e.name,e.hp,e.shield,0,true));
                var skills=Enumerable.Range(0,actor==null?0:HospitalRules.SkillCount(actor.job))
                    .Select(i=>(i,HospitalRules.Skill(actor.job,i).name,game.Blocked(i)));
                var intents=fight.foes.SelectMany(e=>e.aim.targets.DefaultIfEmpty(0)
                    .Select(t=>(e.id,t,e.aim.kind,e.aim.move,e.aim.damage,e.aim.infection)));
                Frame=new CombatFrame(Describe(game,actor),fight.round,actor?.id??0,game.trip.doses,fight.pending.Count,fight.window,
                    actor!=null&&game.CanDose(actor),fight.order,allies.Concat(foes),skills,intents);
            }
            static EncounterInfo Describe(HospitalCampaign g,Person actor)
            {
                StatusInfo Status(Effects x)=>new StatusInfo(x.Label,x.skipAt,x.releaseAt,x.locked);
                CombatAlly Ally(Person u)
                {
                    var f=g.Guard(u);
                    return new CombatAlly(u.id,u.hp,g.MaxLife(u),u.position,u.rank,u.job,u.inf,f.guard,
                        g.Capacity(u),f.cover,g.Speed(u.id),u.name,u.Role,u.Condition,u.escort,u.wrapped,
                        f.safe,f.dodge,Status(f.fx),g.Protectors(u.id).Select(p=>p.id));
                }
                CombatFoe Foe(Hostile e)
                {
                    var a=e.aim;
                    var aim=new IntentInfo(a.move,a.kind,a.DamageLabel(e.weak-e.fx.boost.power),a.infection,
                        a.taken,a.targets,a.targets.Select(id=>g.Ally(id)==null?"":g.Odds(e.id,id,a.mod).Odds));
                    var ranges=Enumerable.Range(0,actor==null?0:HospitalRules.SkillCount(actor.job))
                        .Select(i=>g.AttackRange(actor,HospitalRules.Skill(actor.job,i),e));
                    return new CombatFoe(e.id,e.hp,e.Max,e.pos,e.type,e.shield,e.held,e.weak,e.mark,e.stun,
                        g.Speed(e.id),e.extra,e.immune,e.charging,e.name,e.Slot,Status(e.fx),aim,ranges);
                }
                var r=g.trip;
                int Bearing(int other){
                    var here=g.Layout[r.at];var there=g.Layout[other];
                    if(here.x!=there.x)return there.x>here.x?1:3;
                    return there.y<here.y?0:2;
                }
                int passages=0,barriers=0;
                foreach(var edge in g.Doors()){
                    if(edge.a!=r.at&&edge.b!=r.at)continue;
                    int bit=1<<Bearing(edge.a==r.at?edge.b:edge.a);
                    if(g.Sealed(edge.a,edge.b))barriers|=bit;else passages|=bit;
                }
                int approach=r.from>=0&&r.from<g.Layout.Length?(Bearing(r.from)+2)%4:0;
                return new EncounterInfo(r.at,r.kills,r.hits,r.at==HospitalRules.Objective,g.EscortFailed,
                    g.Layout[r.at].title,g.message,g.Here.HasPatient?g.Here.person.name:null,
                    g.Living.Select(Ally),g.Battle.foes.Select(Foe),r.from<0?null:r.from,r.from>=0&&r.from<g.Layout.Length&&
                    (g.Layout[r.from].x>g.Layout[r.at].x||g.Layout[r.from].x==g.Layout[r.at].x&&g.Layout[r.from].y<g.Layout[r.at].y),passages,barriers,approach);
            }

            bool Active=>owner.current==this&&game.state==ScreenState.Combat;
            public IReadOnlyList<int> Targets(int skill)=>Active?Array.AsReadOnly(game.Targets(skill).ToArray()):Array.Empty<int>();
            public ICombatPreview Preview(int skill,int target)
            {
                if(owner.execution.Busy||!Active)return null;
                owner.pending=null;
                if(!Targets(skill).Contains(target))return null;
                return owner.pending=new Projection(owner,skill,target);
            }
            public Reply Decide(bool leave)
            {
                if(owner.execution.Busy||!Active)return Reply.Expired;
                if(!game.Battle.window)return Reply.Invalid;
                owner.Detach();
                game.StunDecision(leave);
                return owner.Save();
            }
            public Reply Dose(int id)
            {
                if(owner.execution.Busy||!Active)return Reply.Expired;
                var person=game.Current;
                if(person==null||person.id!=id||!game.CanDose(person))return Reply.Invalid;
                owner.Detach();
                game.Use(id,false);
                return owner.Save();
            }
        }

        Reply Save()
        {
            LastSave=HospitalMapSession.SaveTo(store);
            return Reply.Applied;
        }

        sealed class Projection : ICombatPreview
        {
            readonly CombatController owner;
            readonly int skill,target,actor,round;
            public IReadOnlyList<OutcomeBranch> Branches { get; }
            public IReadOnlyList<string> Rows { get; }
            public IReadOnlyList<CombatEvent> Events { get; private set; }=Array.Empty<CombatEvent>();
            public Projection(CombatController owner,int skill,int target)
            {
                this.owner=owner;this.skill=skill;this.target=target;
                var game=owner.game;
                actor=game.Current.id;round=game.Battle.round;
                var branches=new List<OutcomeBranch>();
                Rows=Array.AsReadOnly(game.Preview(skill,target,(first,second,edge,other,leave)=>
                    branches.Add(new OutcomeBranch(target,other,edge,(Forecast)first,(Forecast)second,leave))));
                Branches=branches.AsReadOnly();
            }

            public void Cancel(){if(owner.pending==this)owner.pending=null;}
            public Reply Accept()
            {
                if(owner.execution.Busy||owner.pending!=this)return Reply.Expired;
                owner.pending=null;
                var game=owner.game;
                if(game.state!=ScreenState.Combat||game.Current?.id!=actor||game.Battle.round!=round||
                    !game.Targets(skill).Contains(target))return Reply.Expired;
                owner.Detach();
                var events=new List<CombatEvent>();
                int firstAction=-1;
                void Record(ImpactEvent e)
                {
                    if(firstAction<0)firstAction=e.action;
                    events.Add(new CombatEvent(e.action-firstAction+1,events.Count+1,e.round,e.source,e.target,
                        e.amount,e.armor,e.skill,e.label,(CombatResult)e.kind));
                }
                owner.execution.Busy = true;
                try
                {
                    if (!game.Act(skill, target, out var batch)) return Reply.Invalid;
                    foreach (var impact in batch) Record(impact);
                    var result = owner.Save();
                    Events = events.AsReadOnly();
                    return result;
                }
                finally { owner.execution.Busy = false; }
            }
        }
    }
}
