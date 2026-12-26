using System;
using System.Collections.Generic;
using System.Linq;

namespace Expedition
{
    public static class Layout
    {
        // 5 x 5. Working offsets are row-major, with gate at (0,0).
        static IEnumerable<int> Adjacent(int n)
        {
            if(n>=5) yield return n-5;
            if(n<20) yield return n+5;
            if(n%5>0) yield return n-1;
            if(n%5<4) yield return n+1;
        }
        static IEnumerable<int[]> Routes(int length)
        {
            var route=new int[length+1];
            route[0]=5;
            IEnumerable<int[]> Walk(int i)
            {
                if(i==length) { if(route[i]==14) yield return route.ToArray(); yield break; }
                if(route[i]==14) yield break;
                foreach(int next in Adjacent(route[i]))
                {
                    if(Array.IndexOf(route,next,0,i+1)>=0) continue;
                    route[i+1]=next;
                    foreach(var path in Walk(i+1)) yield return path;
                }
            }
            return Walk(0);
        }
        sealed class Pair
        {
            public int[] a,b,bridges;
        }
        static readonly Pair[] layouts=Pairs().ToArray();
        static IEnumerable<Pair> Pairs()
        {
            var longRoutes=Routes(7).ToList();
            foreach(var a in Routes(5))
            foreach(var b in longRoutes)
            {
                if(a.Intersect(b).Count()!=2) continue;
                var bridges=a.Skip(1).Take(4).SelectMany(Adjacent).Intersect(b.Skip(1).Take(6).SelectMany(Adjacent))
                    .Except(a).Except(b).ToArray();
                if(bridges.Length>=2) yield return new Pair{a=a,b=b,bridges=bridges};
            }
        }
        public static List<Room> Generate(Run run,int wins,int infection=30)
        {
            int road=run.Roll(wins>=4?4:2);
            bool storage=run.Roll(2)==0;
            int type=run.Roll(wins>=6?6:wins>=2?5:3);
            bool leftClinic=run.Roll(2)==0;
            T Pick<T>(IList<T> items)=>items[run.Roll(items.Count)];
            for(int trial=0;trial<512;trial++)
            {
                var layout=Pick(layouts);
                var cells=new Dictionary<int,Room>();
                void Join(int i,int j)
                {
                    cells[i].doors.Add(cells[j].id);
                    cells[j].doors.Add(cells[i].id);
                }
                Room Add(int k,string id,string label)
                {
                    var r=new Room {x=k%5,y=k/5-1,id=id,label=label};
                    cells.Add(k,r);
                    return r;
                }
                Add(5,"gate","院门").visited=true;
                Add(14,"lab","检验科");
                void Main(int[] route,string[] ids,string[] names)
                {
                    for(int j=1;j<route.Length-1;j++) Add(route[j],ids[j-1],names[j-1]);
                    for(int j=1;j<route.Length;j++) Join(route[j-1],route[j]);
                }
                Main(layout.a,new[]{"hall","a","ward","b"},new[]{"候诊厅","走道","病房","走道"});
                Main(layout.b,new[]{"c","triage","d","er","e","office"},new[]{"走道","分诊台","走道","急诊室","仓储房","值班室"});
                void Bridge(int pos,string id,string name,bool locked)
                {
                    Add(pos,id,name).locked=locked;
                    foreach(var path in new[]{layout.a,layout.b})
                        Join(pos,Pick(Adjacent(pos).Intersect(path.Skip(1).Take(path.Length-2)).ToArray()));
                }
                int bridge=Pick(layout.bridges);
                Bridge(bridge,"cross","联络廊",false);
                if (road!=0)
                    Bridge(Pick(layout.bridges.Where(k=>k!=bridge).ToArray()),"link",road>=2?"连廊天桥":"封锁通道",road==1);
                bool Branch(int[] route,string id)
                {
                    var options=(from src in route.Skip(1).Take(route.Length-2)
                        from k in Adjacent(src) where !cells.ContainsKey(k) select (src,k)).ToArray();
                    if(options.Length==0) return false;
                    var (parent,pos)=Pick(options);
                    var name=id=="med"?"治疗室":id=="store"?"封锁库房":type<3?"后勤库房":type<5?"住院楼器械室":"隐藏药库";
                    var branch=Add(pos,id,name);
                    branch.locked=id=="store";
                    branch.hidden=id!="med"&&id!="store"&&type>=5;
                    if(branch.hidden) cells[parent].clue=true;
                    Join(parent,pos);
                    return true;
                }
                if(!Branch(layout.a,leftClinic?"med":"supply") || !Branch(layout.b,leftClinic?"supply":"med")) continue;
                if(storage && !Branch(run.Roll(2)==0?layout.a:layout.b,"store")) continue;
                foreach (var r in cells.Values)
                {
                    bool hall=r.label=="走道" || r.id=="cross" || r.id=="link";
                    r.corridor=hall;
                    bool side=r.doors.Count==1;
                    r.enemies=r.id=="gate"?0:r.id=="lab"?4:run.Roll(100)<(hall?20:side?25:35)?(hall||side?2:3):0;
                }
                foreach(var route in new[]{layout.a,layout.b})
                {
                    var middle=route.Skip(1).Take(route.Length-2).Select(k=>cells[k]).ToArray();
                    var fights=middle.Where(r=>r.enemies>0).ToList();
                    if (fights.Count==0)
                    {
                        var room=Pick(middle);
                        room.enemies=room.corridor?2:3;
                    }
                    while(fights.Count>2)
                    {
                        var drop=Pick(fights);
                        drop.enemies=0;
                        fights.Remove(drop);
                    }
                }
                foreach(var r in cells.Values)
                {
                    r.cleared=r.enemies==0;
                    r.giant=!r.cleared && IsGiant(run.Roll(200)+1,infection);
                    r.rewardRoll=1+run.Roll(100);
                    r.buffRoll=1+run.Roll(100);
                    int count=r.id switch {
                        "med"=>0, "e" or "store"=>2, "supply"=>type==5?0:2,
                        _=>r.corridor || r.id=="gate" ? (run.Roll(100)<40?1:0) : 1
                    };
                    r.bandages=r.id=="med"?2:r.id=="supply"?(type==5?3:type>=3?1:0):0;
                    for(int i=0;i<count;i++)
                        switch(run.Roll(3)) {case 0:r.food++;break;case 1:r.ammo++;break;default:r.bandages++;break;}
                }
                if(!CanReturn(cells.Values.ToList())) continue;
                Visit(cells[5],0);
                return cells.Values.ToList();
            }
            throw new InvalidOperationException("无法放置医院支房");
        }
        public static bool IsGiant(int roll,int infection) => roll>=1 && roll<=infection;
        public static bool CanReturn(List<Room> rooms)
        {
            var goal=rooms.Find(r=>r.id=="lab");
            if(goal==null || goal.doors.Distinct().Count()!=2) return false;
            var open=new HashSet<string>{"gate"};
            var queue=new Queue<string>();
            queue.Enqueue("gate");
            while(queue.Count>0)
            {
                var id=queue.Dequeue();
                var from=rooms.Find(r=>r.id==id);
                if(from==null)return false;
                foreach(var n in from.doors)
                {
                    var to=rooms.Find(x=>x.id==n);
                    if(to==null || !to.doors.Contains(from.id)) return false;
                    if(!to.hidden && !to.locked && n!="lab" && open.Add(n)) queue.Enqueue(n);
                }
            }
            return goal.doors.All(open.Contains);
        }
        public static void Visit(Room room,int depth)
        {
            room.visited=true;
            room.firstDepth=depth;
            if(room.rewardRoll<=(depth<5?10:depth<10?25:40)) room.bandages++;
            room.enhanced=room.buffRoll<=(depth<5?0:depth<10?25:50);
        }
    }
}


