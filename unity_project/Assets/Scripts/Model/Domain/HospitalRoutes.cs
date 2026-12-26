using System;
using System.Collections.Generic;
using System.Linq;
using static Expedition.Hospital.HospitalRules;

namespace Expedition.Hospital
{
    internal static class InfectionRules
    {
        internal static int Required(Person person, int rate, IEnumerable<int> route, Func<int, bool> freshLab)
        {
            if (!ValidRate(rate)) throw new ArgumentOutOfRangeException(nameof(rate));
            if (person.inf == 0 || person.wrapped) return 0;
            if (person.inf < 0 || person.inf >= 100) throw new ArgumentOutOfRangeException(nameof(person));
            int infection = person.inf, count = 0;
            var used = new HashSet<int>();
            foreach (int room in route)
            {
                // Smallest number of doses leaving infection + rate strictly below 100.
                int needed = Math.Max(0, infection + rate - 99 + Dose - 1) / Dose;
                count += needed;
                infection = Math.Max(1, infection - needed * Dose) + rate;
                if (freshLab(room) && used.Add(room)) infection = Clean(infection);
            }
            return count;
        }

        internal static int Clean(int infection) => Math.Max(1, infection - Decon);
    }

    public sealed partial class HospitalCampaign
    {
        public IEnumerable<(int a,int b)> Doors()
        {
            foreach(var edge in hard?IsolationDoors:HospitalDoors)yield return edge;
            if(!hard&&wins>=2)yield return (2,15);
            if(Has(Benefit.Tools)){yield return (3,South+1);yield return (South+1,South+2);}
            if(Has(Benefit.Aid)){yield return (hard?7:4,South+3);yield return (South+3,South+4);}
        }
        public bool Hidden(int i)=>i>South&&!Has(i<=South+2?Benefit.Tools:Benefit.Aid);
        public bool Has(Benefit b)=>trip.rewards.Contains(b);
        public bool Sealed(int a,int b)=>a==Objective&&b==trip.seal||b==Objective&&a==trip.seal;
        public IEnumerable<int> Adjacent(int i)
        {
            foreach(var (a,b) in Doors()){
                if(Sealed(a,b))continue;
                if(a==i)yield return b;
                if(b==i)yield return a;
            }
        }
        public List<int> Path(int start,int end,int avoid=-1,int sealFrom=-1)
        {
            var q=new Queue<int>();var parent=new Dictionary<int,int>{{start,-1}};q.Enqueue(start);
            while(q.Count>0){
                int v=q.Dequeue();
                if(v==end){
                    var route=new List<int>();
                    for(int k=v;k!=start;k=parent[k])route.Add(k);
                    route.Reverse();return route;
                }
                foreach(int n in Adjacent(v))if(n!=avoid&&!parent.ContainsKey(n)&&
                    !(v==Objective&&n==sealFrom||v==sealFrom&&n==Objective)){
                    parent[n]=v;q.Enqueue(n);
                }
            }
            return null;
        }
        public int DosesFor(Person u, IEnumerable<int> route) =>
            InfectionRules.Required(u, trip.rate, route, i => IsLab(i) && trip.sites[i].visits == 0);

        public (int steps,int doses,int total) Estimate(Person patient)
        {
            var routes=new List<List<int>>();
            if(!hard||trip.held||EscortFailed)routes.Add(Path(trip.at,0));
            else foreach(var (a,b) in new[]{(North,South),(South,North)}){
                var route=Path(trip.at,a,Objective);
                route.Add(Objective);route.Add(b);route.AddRange(Path(b,0,Objective));routes.Add(route);
            }
            return routes.Select(p=>(steps:p.Count,doses:DosesFor(patient,p),total:Living.Sum(u=>DosesFor(u,p))+DosesFor(patient,p)))
                .OrderBy(x=>x.steps).ThenBy(x=>x.total).First();
        }
        public bool Travel(int id,bool confirmed=false)
        {
            if(state!=ScreenState.Map||!ValidRate(trip.rate)||!Adjacent(trip.at).Contains(id)||(!confirmed&&Living.Any(Risk)))return false;
            trip.from=trip.at;trip.at=id;trip.steps++;
            Here.visits++;Here.escaped=false;
            Note("抵达"+Layout[id].title);
            foreach(var u in Living.Where(u=>u.inf>0&&!u.wrapped).ToArray())Infect(u,trip.rate);
            if(IsLab(id)){
                if(Here.visits==1){
                    foreach(var u in Living.Where(u=>u.inf>0))u.inf=InfectionRules.Clean(u.inf);
                    Note(Layout[id].title+" · 全体感染者 −25 个百分点，最低 1%。本趟已使用。");
                }else Note("已消杀过，本次不再生效。");
            }
            if(!Crew.Any())Finish(false);
            else if(Here.HasEnemies)EnterBattle();
            return true;
        }
        void Infect(Person u,int amount)
        {
            if (u.dead) return;
            u.inf=Math.Min(100,u.inf+amount);
            if(u.inf==100)Lose(u,true);
        }
        void Lose(Person u,bool turn)
        {
            if(u.dead)return;
            u.Die(turn);
            if(state==ScreenState.Combat)Emit(u.id,turn?ImpactKind.Turn:ImpactKind.Death,"");
            foreach(var site in trip.sites){
                var fight=site.fight;
                foreach(var f in fight.defences){
                    if(f.cover==u.id||f.id==u.id)f.cover=0;
                    if(f.id==u.id)f.fx=new Effects();
                }
                foreach(var foe in fight.foes)if(foe.held==u.id)foe.held=0;
            }
            string s=u.name+(turn?"尸变":"阵亡");trip.lost.Add(s);Note(s);
            if(turn)AddEnemy(3+u.job,u.position,u.name);
        }
        void ClearRoom()
        {
            LeaveEffects();state=ScreenState.Map;Here.fight=new Fight();
            if(trip.at==Objective&&!trip.held){
                trip.held=true;trip.seal=trip.from;
                Note("检验科已清场，自动取得"+trip.goal+"。通往"+Layout[trip.seal].title+"的来门已封。");
            }else Note(Layout[trip.at].title+"已清场。");
        }
        void HealAll(int n){foreach(var u in Living)u.Restore(n);}
        // Trips saved before R4 keep their original supply location until return.
        public int BandagesAt(int i)=>!hard&&!trip.westSupplies&&i is 9 or 10
            ?(i==10?Layout[9].bandages:0):Layout[i].bandages;
        public string Offer=>Here.visits==1?"首访接走 · "+Rewards[(int)Layout[trip.at].reward]:"已回访，仍可接走，额外收益已失效。";
        public void Rescue(){if(CanRescue)Join();}
        void Join()
        {
            var u=Here.person;
            u.rank=Enumerable.Range(0,4).First(i=>!Escorts.Any(v=>v.rank==i));
            u.position=3+u.rank%2;
            trip.party.Add(u);Here.person=null;
            var benefit=Layout[trip.at].reward;
            string extra="";
            if(Here.visits==1&&benefit!=Benefit.None&&!Has(benefit)){
                trip.rewards.Add(benefit);extra=Rewards[(int)benefit];
                if(benefit==Benefit.Bandages)trip.Credit(PointKind.Bandages,2);
                if(benefit==Benefit.Care)HealAll(12);
            }
            Note("已接走"+u.name+"。"+extra);
        }
        public bool CanWrap(Person u)=>state==ScreenState.Map&&trip.bandages>0&&(u.hp<u.max||u.inf>0&&!u.wrapped);
        public bool CanDose(Person u)=>trip.doses>0&&u.inf>1&&(state==ScreenState.Map||state==ScreenState.Combat&&!Battle.window&&Current==u);
        public void Use(int id,bool wrap)
        {
            var u=Ally(id);if(u==null)return;
            if(wrap&&CanWrap(u)&&trip.Spend(true)){
                u.Restore(8);u.wrapped=true;
                Note(u.name+" 已包扎，移动不再增加感染。被命中后失效。");
            }else if(!wrap&&CanDose(u)&&trip.Spend(false)){
                u.inf=Math.Max(1,u.inf-Dose);
                Note(u.name+" 使用抑制剂，感染降至 "+u.inf+"%。");
            }
        }
    }
}
