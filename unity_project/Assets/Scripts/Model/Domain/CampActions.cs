using System;
using System.Collections.Generic;
using System.Linq;

namespace Expedition
{
    [Serializable] public class Legacy
    {
        internal Legacy Detached()
        {
            var copy=(Legacy)MemberwiseClone();
            return copy;
        }
        public string id,name,area,landmark;
        public Job job;
        public int batch,number;
    }

    [Serializable] public class Receipt
    {
        internal Receipt Detached()
        {
            var copy=(Receipt)MemberwiseClone();
            copy.survivors=new(survivors);
            copy.equipment=new(equipment);
            return copy;
        }
        public string id,message;
        public bool delivered,returned;
        public int points,wins,food,ammo,bandages;
        public List<string> survivors=new();
        public List<string> equipment=new();
    }

    public partial class Session
    {
        static string CampAction(SaveGame s,Command c,List<string> events)
        {
            if(s.phase!=Phase.Camp) return "WrongPhase";
            var camp=s.camp;
            switch(c.type)
            {
                case ActionType.Upgrade:
                    if(camp.points<1) return "InsufficientStock";
                    switch(c.target)
                    {
                        case "clinic" when !camp.clinicUpgraded: camp.clinicUpgraded=true;break;
                        case "recruit" when !camp.recruitUpgraded: camp.recruitUpgraded=true;break;
                        case "training" when !camp.trainingUpgraded: camp.trainingUpgraded=true;break;
                        case "intel" when !camp.intelUpgraded: camp.intelUpgraded=true;break;
                        default: return "InvalidTarget";
                    }
                    camp.points--;
                    events.Add("设施升级完成");
                    break;
                case ActionType.AcceptCandidate:
                case ActionType.DeclineCandidate:
                    if(!Enum.TryParse<Job>(camp.candidate,out var job)) return "InvalidTarget";
                    if(c.type==ActionType.AcceptCandidate)
                    {
                        if(camp.roster.Count>=camp.Capacity) return "RosterFull";
                        Recruit(s,job,events);
                    }
                    camp.candidate="";
                    break;
                case ActionType.Recruit:
                    if(!string.IsNullOrEmpty(camp.candidate) || camp.roster.Count>=4 || !Enum.IsDefined(typeof(Job),c.job))
                        return "InvalidTarget";
                    Recruit(s,c.job,events);
                    break;
                default:return "InvalidTarget";
            }
            return null;
        }

        static void Recruit(SaveGame s,Job job,List<string> events)
        {
            var camp=s.camp;
            var m=Rules.FirstTeam(s.campaignId)[(int)job];
            m.number=5+camp.recruits++;
            m.id=s.campaignId+"-M"+m.number;
            m.equipment.Add(m.Nameplate);
            m.slot=camp.roster.Count<4?camp.roster.Count+1:0;
            if(camp.trainingUpgraded){m.level=2;m.maxHp+=5;m.hp=m.maxHp;}
            camp.roster.Add(m);
            events.Add($"{m.Name}  {job} 已入队");
        }

        static Dictionary<string,int> Distance(Run run,string from)
        {
            var steps=new Dictionary<string,int>{{from,0}};
            var queue=new Queue<string>();
            queue.Enqueue(from);
            while(queue.Count>0)
            {
                string at=queue.Dequeue();
                foreach(string id in run.rooms.Find(r=>r.id==at).doors)
                {
                    var room=run.rooms.Find(r=>r.id==id);
                    if(!room.locked && !room.hidden && steps.TryAdd(id,steps[at]+1)) queue.Enqueue(id);
                }
            }
            return steps;
        }

        public static void PlaceLegacy(Camp camp,Run run)
        {
            foreach(var r in run.rooms) {r.legacyId="";r.legacyName="";r.legacySlot=0;}
            foreach(var lost in camp.legacy.Where(l=>l.area==run.area).OrderBy(l=>l.batch).ThenBy(l=>l.number))
            {
                var steps=Distance(run,lost.landmark);
                var room=run.rooms.Where(r=>r.id!="gate" && r.id!="lab" && steps.ContainsKey(r.id)
                    && r.enemies>=2 && string.IsNullOrEmpty(r.legacyId))
                    .OrderBy(r=>steps[r.id]).ThenBy(r=>r.y).ThenBy(r=>r.x).FirstOrDefault();
                if(room==null) continue;
                room.legacySlot=(room.giant || room.enemies==4)?2:1;
                room.legacyId=lost.id;
                room.legacyName=lost.name+" · "+lost.job;
                room.legacyJob=lost.job;
            }
        }
        static void Losses(SaveGame s)
        {
            var run=s.activeRun;
            var room=run.rooms.Find(r=>r.id==run.position);
            if(!string.IsNullOrEmpty(room.legacyId) && run.battle.Find(room.legacyId)?.Alive==false)
            {
                s.camp.legacy.RemoveAll(l=>l.id==room.legacyId);
                room.legacyId=room.legacyName="";
                room.legacySlot=0;
            }
            if(s.phase==Phase.Battle) return;
            foreach(var f in run.battle.fighters.Where(f=>run.squad.Contains(f.id) && (!f.Alive || f.Enemy)))
            {
                var m=s.camp.roster.Find(x=>x.id==f.id);
                if(s.phase!=Phase.Failed) room.relics.AddRange(m.equipment);
                m.equipment.Clear();
                f.unit.equipment.Clear();
                if(s.phase!=Phase.Failed || !f.Alive || !f.extra || s.camp.legacy.Any(l=>l.id==f.id)) continue;
                var d=Distance(run,run.position);
                var near=run.rooms.Where(r=>(r.id=="gate" || r.id=="lab") && d.ContainsKey(r.id))
                    .OrderBy(r=>d[r.id]).ThenBy(r=>r.y).ThenBy(r=>r.x).First();
                s.camp.legacy.Add(new Legacy {id=m.id,name=m.Name,job=m.job,number=m.number,
                    area=run.area,landmark=near.id,batch=s.runs});
            }
        }
    }
}
