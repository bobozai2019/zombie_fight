using System;
using System.Collections.Generic;
using System.Linq;

namespace Expedition.Hospital
{
    public enum PointKind { Note, Bandages, Medicine, Treatment, Patient }
    public readonly struct PointSpec
    {
        public readonly int id,count;
        public readonly PointKind kind;
        public readonly string note;
        public bool Reward=>kind!=PointKind.Note&&kind!=PointKind.Patient;
        public PointSpec(int id,PointKind kind,int count=0,string note=null)
        {this.id=id;this.kind=kind;this.count=count;this.note=note;}
    }

    public sealed partial class HospitalCampaign
    {
        // Historical registration survives removal of a patient or an exhausted cache.
        public IEnumerable<PointSpec> PointsAt(int room,bool historical=false)
        {
            if(room==0||IsLab(room))yield break;
            var site=trip.sites[room];
            int wraps=BandagesAt(room),bottles=Layout[room].doses;
            if(bottles>0)yield return new PointSpec(1,PointKind.Medicine,bottles);
            if(wraps>0)yield return new PointSpec(bottles>0?2:1,PointKind.Bandages,wraps);
            if(room==South+4)yield return new PointSpec(2,PointKind.Treatment,15);
            if(!hard&&room==1){
                yield return new PointSpec(1,PointKind.Note,0,"病历夹 · 门诊在北走道东侧。");
                yield return new PointSpec(2,PointKind.Note,0,"空包装 · 包装内没有药品。");
                if(historical||site.cache>0||site.Claimed(4))
                    yield return new PointSpec(4,PointKind.Bandages,site.cache);
            }
            if(!hard&&room==2)yield return new PointSpec(2,PointKind.Note,0,"交接夹 · 候诊厅北侧是护士站。");
            if(historical?Layout[room].survivor!="":site.HasPatient)
                yield return new PointSpec(3,PointKind.Patient);
        }

        public bool SafeToInspect=>state==ScreenState.Map&&trip.at!=0&&!IsLab(trip.at)&&!Here.escaped&&!Here.HasEnemies;
        public bool CanSearch=>SafeToInspect&&PointsAt(trip.at).Any(p=>!Here.Inspected(p.id)||p.Reward&&!Here.Claimed(p.id));
        public bool CanRescue=>SafeToInspect&&Here.HasPatient&&Here.Inspected(3)&&Escorts.Count()<4&&!Here.person.dead&&Here.person.hp>0;

        public bool CanPoint(int id,bool claim)
        {
            if(id<=0||!SafeToInspect)return false;
            var p=PointsAt(trip.at).FirstOrDefault(x=>x.id==id);
            return p.id==id&&(claim?p.Reward&&p.count>0&&Here.Inspected(id)&&!Here.Claimed(id):!Here.Inspected(id));
        }

        public bool Inspect(int id)
        {
            if(!CanPoint(id,false))return false;
            Here.Mark(id,false);
            Note("已检查"+Layout[trip.at].title+"内的"+(id==3?Here.person.name:"物件")+"。");
            return true;
        }

        public bool Claim(int id)
        {
            if(!CanPoint(id,true))return false;
            var p=PointsAt(trip.at).Single(x=>x.id==id);
            if (!Grant(p)) return false;
            Here.Mark(id,true);
            if(id==4)Here.cache=0;
            return true;
        }

        bool Grant(PointSpec p)
        {
            if (p.kind == PointKind.Treatment)
            {
                HealAll(p.count);
                Note("全队治疗 +" + p.count);
                return true;
            }
            if (!trip.Credit(p.kind, p.count)) return false;
            Note((p.kind == PointKind.Bandages ? "绷带 +" : "抑制剂 +") + p.count);
            return true;
        }

        void ImportSearched(int room)
        {
            var site=trip.sites[room];
            foreach(var p in PointsAt(room).ToArray())
                if(p.Reward||p.kind==PointKind.Patient)site.Mark(p.id,p.Reward);
            site.cache=0;
        }

        public bool LoadPoints(bool legacy)
        {
            if(AtCamp&&trip?.sites?.Count is null or 0){version=3;return true;}
            if(trip?.sites?.Count!=Layout.Length)return false;
            // A deployed crew member can also be on the roster. A waiting survivor
            // must be distinct from both, and from all other waiting survivors.
            var occupied=new HashSet<int>(roster.Select(u=>u.id));
            occupied.UnionWith(trip.party.Select(u=>u.id));
            for(int i=0;i<trip.sites.Count;i++){
                var s=trip.sites[i];
                if(s==null||s.cache<0||s.cache>0&&(hard||i!=1))return false;
                if(s.HasPatient){
                    var patient=s.person;
                    if(patient.inf<0||patient.inf>=100||Layout[i].survivor==""||patient.home!=i||patient.job!=Layout[i].job||
                        !patient.escort||!occupied.Add(patient.id))return false;
                }
                if(legacy){
                    s.pointRevision=1;s.inspectedIds=s.claimedIds=Array.Empty<int>();
                    if(s.searched)ImportSearched(i);
                    continue;
                }
                if(s.pointRevision!=1||s.inspectedIds==null||s.claimedIds==null)return false;
                var registered=PointsAt(i,true).ToDictionary(p=>p.id);
                bool Ordered(int[] ids)=>ids.SequenceEqual(ids.Distinct().OrderBy(x=>x));
                if(!Ordered(s.inspectedIds)||!Ordered(s.claimedIds)||
                    s.inspectedIds.Any(id=>!registered.ContainsKey(id))||
                    s.claimedIds.Any(id=>!s.Inspected(id)||!registered[id].Reward)||
                    s.inspectedIds.Length>0&&!s.searched||s.Claimed(4)&&s.cache>0)return false;
            }
            version=3;
            return true;
        }
    }
}
