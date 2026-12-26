using static Expedition.Hospital.HospitalRules;
using System;
using System.Linq;
using Expedition.Contracts;
using Expedition.Controllers;

namespace Expedition.Hospital
{
    public sealed class HospitalMapSession : IMapSession
    {
        readonly HospitalCampaign campaign;
        readonly IProgressStore store;

        public HospitalMapSession(HospitalCampaign campaign, IProgressStore store)
        {
            this.campaign=campaign;
            this.store=store;
        }

        public object JourneyIdentity=>campaign.trip;
        public Reply CheckPoint(PointAction action,PointKey key)
        {
            if(campaign.state!=ScreenState.Map||key.isolation!=campaign.hard||key.room!=campaign.trip.at||
                action!=PointAction.Inspect&&action!=PointAction.Claim)return Reply.Invalid;
            return campaign.CanPoint(key.pointId,action==PointAction.Claim)?Reply.Applied:Reply.Invalid;
        }
        public bool ApplyPoint(PointAction action,PointKey key)=>CheckPoint(action,key)==Reply.Applied&&
            (action==PointAction.Inspect?campaign.Inspect(key.pointId):campaign.Claim(key.pointId));
        public SaveOutcome Save()=>SaveTo(store);
        internal static SaveOutcome SaveTo(IProgressStore store) => HospitalSession.Outcome(store?.Save());

        public MapFrame Read()
        {
            var g=campaign;
            if(g.state!=ScreenState.Map)return null;
            var trip=g.trip;
            var route=g.Path(trip.at,0);
            var exits=g.Adjacent(trip.at).ToArray();
            MapPerson PersonValue(Person u)=>new MapPerson(u.id,u.job,u.name,u.Role,u.Condition,u.hp,u.max,
                u.inf,u.position,u.injured,u.wrapped,u.escort,g.Risk(u),g.CanDose(u),g.CanWrap(u),g.DosesFor(u,route));
            MapSite Room(Site c,int i)
            {
                var d=g.Layout[i];
                bool locked=!g.hard&&i==15&&g.wins<2;
                bool visible=!locked&&!g.Hidden(i);
                bool recon=visible&&g.Has(Benefit.Recon);
                var remaining=g.PointsAt(i).Where(p=>visible&&p.Reward&&!c.Claimed(p.id)&&
                    (c.Inspected(p.id)||g.Has(Benefit.Supplies))).ToArray();
                bool showEnemy=visible&&c.HasEnemies&&(exits.Contains(i)||c.visits>0||recon);
                bool showPatient=visible&&c.HasPatient&&(i==trip.at||g.hard||g.Has(Benefit.Radio)||c.searched||i==14&&!g.hard);
                var enemies=(recon||g.hard&&exits.Contains(i))&&c.HasEnemies
                    ?(c.mobs??"").Select(k=>Foes[k-'0'].name).Concat(c.fight.foes.Concat(c.fight.pending).Select(e=>e.name))
                    :Enumerable.Empty<string>();
                return new MapSite(g.Hidden(i)?"":d.title,d.x,d.y,c.visits,c.searched,c.escaped,g.Hidden(i),locked,g.IsLab(i),
                    i==Objective,remaining.Any(p=>p.kind==PointKind.Treatment),showPatient,showPatient,showEnemy?c.EnemyCount:0,
                    remaining.Where(p=>p.kind==PointKind.Medicine).Sum(p=>p.count),
                    remaining.Where(p=>p.kind==PointKind.Bandages).Sum(p=>p.count),remaining.Length>0,
                    visible&&g.Has(Benefit.Radio)&&c.HasPatient?c.person.name+" "+c.person.Role+" "+c.person.Condition:null,enemies);
            }
            var patient=g.Here.HasPatient&&g.Here.Inspected(3)&&g.SafeToInspect?g.Here.person:null;
            var points=g.SafeToInspect?g.PointsAt(trip.at).Select(p=>{
                bool seen=g.Here.Inspected(p.id),taken=g.Here.Claimed(p.id);
                string label=p.kind switch{
                    PointKind.Note=>p.note,PointKind.Bandages=>"绷带",PointKind.Medicine=>"抑制剂",
                    PointKind.Treatment=>"全队治疗",_=>g.Here.person.name
                };
                string kind=p.kind switch{
                    PointKind.Note=>"note",PointKind.Patient=>"patient",PointKind.Treatment=>"facility",
                    PointKind.Medicine=>"vial",_=>"box"
                };
                return new MapPoint(new PointKey(g.hard,trip.at,p.id),kind,seen?label:null,seen,taken,
                    seen&&!taken&&p.Reward,seen&&!taken?p.count:0);
            }):Enumerable.Empty<MapPoint>();
            bool preview=!trip.held&&exits.Contains(Objective);
            string warning=patient!=null&&g.Here.visits==1&&g.Layout[trip.at].reward!=Benefit.None?
                "离开后再接"+patient.name+"将失去首访收益："+g.Offer:null;
            var details=new MapDetails(g.hard,g.EscortFailed,g.hard?g.attempt:g.trips,trip.steps,trip.rate,trip.hits,
                trip.lost.Count,g.Escorts.Count(),route.Count,trip.goal,HospitalSession.VisibleHistory(g.message),patient==null?null:g.Offer,
                patient==null?default:g.Estimate(patient),patient==null?null:PersonValue(patient),
                trip.sites.Select(Room),g.Doors().Select(edge=>(edge.a,edge.b,g.Sealed(edge.a,edge.b))),
                g.Living.OrderBy(x=>x.escort?5+x.rank:x.position).Select(PersonValue),
                trip.rewards.Select(b=>Rewards[(int)b]));
            return new MapFrame(details,trip.at,trip.bandages,trip.doses,g.Here.HasPatient?g.Here.person.id:0,
                g.CanSearch,g.CanRescue,trip.held,g.Adjacent(trip.at),
                g.Living.Where(g.Risk).Select(p=>(p.id,p.name,p.inf)),
                g.Layout[trip.at].title,g.Here.HasPatient?g.Here.person.name:null,
                g.Adjacent(trip.at).ToDictionary(i=>i,i=>g.Layout[i].title),
                g.Living.Select(u=>(u.id,u.name,u.hp,u.inf,g.CanWrap(u),g.CanDose(u))),trip.from<0?null:trip.from,points,warning,
                preview?g.Path(Objective,0)?.Count:null,preview?g.Path(Objective,0,-1,trip.at)?.Count:null);
        }

        public Reply Check(MapAction action, int id)
        {
            var g=campaign;
            if(g.state!=ScreenState.Map)return Reply.Invalid;
            switch(action)
            {
                case MapAction.Rescue when g.CanRescue && g.Here.person.id==id:
                case MapAction.Wrap when g.Ally(id) is Person p && g.CanWrap(p):
                case MapAction.Dose when g.Ally(id) is Person u && g.CanDose(u):
                    return Reply.Applied;
                case MapAction.Walk when g.Adjacent(g.trip.at).Contains(id):
                    return g.Living.Any(g.Risk)?Reply.ConfirmRisk:Reply.Applied;
                case MapAction.Return when g.trip.at==0:
                    return g.trip.held?Reply.Applied:Reply.ConfirmReturn;
                default:return Reply.Invalid;
            }
        }

        public bool Apply(MapAction action,int id)
        {
            if(Check(action,id)==Reply.Invalid)return false;
            switch(action)
            {
                case MapAction.Rescue:campaign.Rescue();break;
                case MapAction.Walk:return campaign.Travel(id,true);
                case MapAction.Wrap:campaign.Use(id,true);break;
                case MapAction.Dose:campaign.Use(id,false);break;
                case MapAction.Return:campaign.ReturnHome();break;
                default:return false;
            }
            return true;
        }
    }
}

