using System;
using System.Linq;
using System.Collections.Generic;

namespace Expedition
{
    public enum DoorState { Open, Locked, Sealed }
    public sealed class HospitalDoor
    {
        public readonly string To;
        public readonly int Direction;
        public readonly DoorState State;
        public HospitalDoor(string To,int Direction,DoorState State)
        {
            this.To=To;
            this.Direction=Direction;
            this.State=State;
        }
    }
    public sealed class HospitalRoom
    {
        public readonly string Id;
        public readonly string Label;
        public readonly int X;
        public readonly int Y;
        public readonly bool Corridor;
        public readonly bool Locked;
        public readonly bool Visited;
        public readonly bool Cleared;
        public readonly bool Searched;
        public readonly bool Scouted;
        public readonly int? Enemies;
        public readonly string Legacy;
        public readonly HospitalDoor[] Exits;
        public HospitalRoom(string Id,string Label,int X,int Y,bool Corridor,bool Locked,
        bool Visited,bool Cleared,bool Searched,bool Scouted,int? Enemies,string Legacy,HospitalDoor[] Exits)
        {
            this.Id=Id;
            this.Label=Label;
            this.X=X;
            this.Y=Y;
            this.Corridor=Corridor;
            this.Locked=Locked;
            this.Visited=Visited;
            this.Cleared=Cleared;
            this.Searched=Searched;
            this.Scouted=Scouted;
            this.Enemies=Enemies;
            this.Legacy=Legacy;
            this.Exits=Exits;
        }
    }
    public sealed class SearchSite
    {
        public readonly bool Available;
        public readonly bool Nurse;
        public readonly bool Sample;
        public readonly bool Cargo;
        public readonly string Cue;
        public SearchSite(bool Available,bool Nurse,bool Sample,bool Cargo,string Cue)
        {
            this.Available=Available;
            this.Nurse=Nurse;
            this.Sample=Sample;
            this.Cargo=Cargo;
            this.Cue=Cue;
        }
    }
    public sealed class TravelRisk
    {
        public readonly string Id;
        public readonly int Step;
        public readonly string From;
        public readonly string To;
        public readonly int Value;
        public TravelRisk(string Id,int Step,string From,string To,int Value)
        {
            this.Id=Id;
            this.Step=Step;
            this.From=From;
            this.To=To;
            this.Value=Value;
        }
    }
    public sealed class HospitalRoute
    {
        public readonly string Entry;
        public readonly string[] Out;
        public readonly string[] Back;
        public readonly TravelRisk[] Risks;
        public HospitalRoute(string Entry,string[] Out,string[] Back,TravelRisk[] Risks)
        {
            this.Entry=Entry;
            this.Out=Out;
            this.Back=Back;
            this.Risks=Risks;
        }
        public int OutSteps=>Math.Max(0,Out.Length-1);
        public int BackSteps=>Math.Max(0,Back.Length-1);
        public string Next=>Out.Length>1?Out[1]:Back.Length>1?Back[1]:null;
    }

    // A detached projection. Never retain Room, Member, Run or the live Session.
    public sealed class HospitalFloor
    {
        public readonly string Id,Current,Previous,Sealed;
        public readonly int Revision;
        public readonly bool Returning,Delivery,NeedsItem;
        public readonly SearchSite Search;
        public readonly IReadOnlyDictionary<string,HospitalRoom> Rooms;
        readonly (string id,int infection)[] infected;

        public HospitalFloor(SaveGame snapshot)
        {
            var run=snapshot.activeRun;
            Id=run.id; Current=run.position; Revision=snapshot.revision;
            Returning=run.abandoned||run.orderClosed||(!run.IsCourier&&run.hasSample);
            Delivery=!Returning&&run.IsCourier;
            NeedsItem=Delivery&&run.NeedsItem&&!run.hasSample;
            var visible=run.rooms.Where(r=>!r.hidden).ToDictionary(r=>r.id);
            if(!visible.TryGetValue(Current,out var here)||!visible.ContainsKey("lab")||!visible.ContainsKey("gate")
                ||visible.Values.Select(r=>(r.x,r.y)).Distinct().Count()!=visible.Count)
                throw new ArgumentException("房图缺少关键房间或房间重叠");
            Previous=visible.ContainsKey(run.previous??"")?run.previous:null;
            Sealed=visible.ContainsKey(run.sealedFrom??"")?run.sealedFrom:null;
            var live=snapshot.camp.roster.Where(m=>run.squad.Contains(m.id)&&m.hp>0&&!m.hostile).OrderBy(m=>m.slot).ToArray();
            infected=live.Where(m=>m.infected).Select(m=>(m.id,m.infection)).ToArray();
            bool available=here.cleared&&!here.searched;
            bool nurse=available&&(Current=="med"||here.label=="隐藏药库")&&live.Any(m=>m.job==Job.护士&&m.charges>0);
            Search=new(available,nurse,Current=="lab"&&!Returning&&!Delivery,Current=="e"&&NeedsItem,
                Current=="e"?"拖痕":here.clue?"搜查线索":IsCorridor(here)?"空包装":"物资箱");
            var rooms=new Dictionary<string,HospitalRoom>();
            foreach(var r in visible.Values)
            {
                var exits=new List<HospitalDoor>();
                foreach(var t in visible.Values)
                {
                    bool seal=r.id=="lab"&&t.id==Sealed||t.id=="lab"&&r.id==Sealed;
                    if(!seal&&!r.doors.Contains(t.id))continue;
                    int x=t.x-r.x,y=t.y-r.y;
                    if(Math.Abs(x)+Math.Abs(y)!=1||(!seal&&!t.doors.Contains(r.id)))
                        throw new ArgumentException($"门表不一致 {r.id} → {t.id}");
                    exits.Add(new(t.id,y<0?0:x>0?1:y>0?2:3,seal?DoorState.Sealed:
                        r.locked||t.locked?DoorState.Locked:DoorState.Open));
                }
                bool known=r.scouted||r.visited&&r.cleared||exits.Any(e=>e.To==Current&&e.State==DoorState.Open);
                string legacy="";
                if(known&&!r.cleared&&(!string.IsNullOrEmpty(r.legacyId)||!string.IsNullOrEmpty(r.legacyName)))
                {
                    legacy=string.IsNullOrEmpty(r.legacyName)?r.legacyJob.ToString():r.legacyName;
                    if(!legacy.Contains("尸变"))legacy="尸变 "+legacy;
                    if(r.legacySlot>0)legacy+=" "+r.legacySlot+"A";
                }
                rooms.Add(r.id,new(r.id,r.label,r.x,r.y,IsCorridor(r),r.locked,r.visited,r.visited&&r.cleared,
                    r.searched,r.scouted,known?(r.cleared?0:r.enemies):null,legacy,exits.OrderBy(e=>e.Direction).ToArray()));
            }
            Rooms=rooms;
        }
        static bool IsCorridor(Room r)=>r.corridor||r.label is "走道" or "联络廊";
        public bool Matches(string id,int revision)=>Id==id&&Revision==revision;

        // Stop at the gate, and keep the lab out of the outbound path until the chosen final door.
        bool Append(List<string> path,string to,string blocked,bool finalGate=false)
        {
            if(to==null||!Rooms.ContainsKey(to)||(!finalGate&&to=="gate")||to=="lab")return false;
            var start=path.Last();
            var parent=new Dictionary<string,string>{{start,null}};
            var queue=new Queue<string>();
            queue.Enqueue(start);
            while(queue.Count>0&&!parent.ContainsKey(to))
            {
                var from=queue.Dequeue();
                foreach(var door in Rooms[from].Exits)
                {
                    var next=door.To;
                    if(door.State!=DoorState.Open||next=="lab"||next=="gate"&&!finalGate||
                        from=="lab"&&next==blocked||!parent.TryAdd(next,from))continue;
                    queue.Enqueue(next);
                }
            }
            if(!parent.ContainsKey(to))return false;
            int offset=path.Count;
            for(var p=to;p!=start;p=parent[p])path.Add(p);
            path.Reverse(offset,path.Count-offset);
            return true;
        }

        public HospitalRoute[] Preview(string entry=null,string[] viaOut=null,string[] viaBack=null)
        {
            var options=new List<HospitalRoute>();
            var entries=Returning?new string[]{null}:Rooms["lab"].Exits.Where(d=>d.State==DoorState.Open&&
                (Current=="lab"?d.To==Previous:entry==null||d.To==entry)).Select(d=>d.To).ToArray();
            foreach(string candidate in entries)
            {
                var outward=new List<string>();
                if(!Returning)
                {
                    outward.Add(Current);
                    if(Current!="lab")
                    {
                        if((viaOut??Array.Empty<string>()).Any(p=>!Append(outward,p,null)))continue;
                        if(NeedsItem&&!outward.Contains("e")&&!Append(outward,"e",null))continue;
                        if(!Append(outward,candidate,null))continue;
                        outward.Add("lab");
                    }
                }
                var home=new List<string>{Returning?Current:"lab"};
                if((viaBack??Array.Empty<string>()).Any(p=>!Append(home,p,candidate)))continue;
                if(!Append(home,"gate",candidate,true))continue;
                var path=outward.Take(Math.Max(0,outward.Count-1)).Concat(home).ToArray();
                var risks=new List<TravelRisk>();
                foreach(var m in infected)
                {
                    int level=m.infection;
                    for(int i=1;i<path.Length&&level<100;i++)
                    {
                        level=Math.Min(100,level+5);
                        risks.Add(new(m.id,i,path[i-1],path[i],level));
                    }
                }
                options.Add(new(candidate,outward.ToArray(),home.ToArray(),risks.OrderBy(r=>r.Step).ToArray()));
            }
            return options.ToArray();
        }
    }
}
