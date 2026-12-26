using System;
using System.Linq;
using System.Collections.Generic;
using static Expedition.Hospital.HospitalRules;

namespace Expedition.Hospital
{
    public sealed partial class HospitalCampaign
    {
        public Effects Status(int id)=>Ally(id) is Person u?Guard(u).fx:Enemy(id).fx;
        public IEnumerable<Person> Protectors(int id)=>Crew.Where(v=>v.id!=id&&Guard(v).cover==id)
            .OrderBy(v=>Guard(v).joined);
        public int MaxLife(Person u)=>Math.Max(1,u.max+Guard(u).fx.boost.vitality);
        public void Boost(Person u,Attributes value,int rounds,int charges=0){
            var f=Guard(u);
            f.fx.boost=value;f.fx.expires=Battle.round+Math.Max(1,rounds);f.fx.charges=Math.Max(0,charges);
            f.guard=Math.Min(Capacity(u),f.guard);u.hp=Math.Min(MaxLife(u),u.hp);
        }
        public int Capacity(Person u)=>Math.Max(0,Jobs[u.job].guard+Guard(u).fx.boost.capacity+(u.gear==2?4:0));
        public int Parry(Person u)=>Math.Max(0,Jobs[u.job].guard/2+Guard(u).fx.boost.parry+
            (u.job==0&&u.level>=4&&Battle.round==1?3:0));
        public int Agility(int id){
            var fx=Status(id);
            return (Ally(id) is Person u?Jobs[u.job].agility:Foes[Enemy(id).type].agility)+fx.boost.agility-(fx.sluggish>0?2:0);
        }
        public Impact Odds(int source,int target,Attributes mod)
        {
            var u=Ally(source);
            var b=u?.stats??Enemy(source).stats;
            var x=Status(source).boost;
            var stats=new Attributes{hit=b.hit+x.hit+(u?.gear==1?5:0),critical=b.critical+x.critical,multiplier=b.multiplier+x.multiplier};
            return Impact.Chance(stats,Agility(source)-Agility(target),mod,Ally(target) is Person v&&Guard(v).dodge);
        }
        [NonSerialized] int branch;
        Func<int> Samples(int source,int target)
        {
            int n=0;
            return ()=>{
                if(branch!=0)return n++==0?(branch==3?99:0):(branch==2?0:99);
                return roll?.Invoke()??new Random(unchecked(Battle.seed^Battle.round*73856093^source*19349663^target*83492791^++n*12582917)).Next(100);
            };
        }
        void Inflict(int source,int id,string kind){
            var x=Status(id);
            int sample=new Random(unchecked(Battle.seed+source*431+id*31+Battle.round)).Next(100);
            bool applied=x.Apply(kind,x.boost.resistance,sample);
            Note(NameOf(id)+(applied?" 获得":" 抵抗")+kind);
        }
        void RecordLoss(Person u,int n,string source){
            if(n<=0)return;
            if(trip.hits==0)trip.first=$"{Layout[trip.at].title} · 第 {Battle.round} 轮 · {source} → {u.name} −{n}";
            trip.hits++;trip.damage+=n;
        }
        bool BeginAction(Person u){
            var f=Guard(u);var x=f.fx;
            if(f.started==Battle.round)return false;
            f.started=Battle.round;f.cover=0;f.dodge=false;
            if(x.expires>0&&x.expires<=Battle.round){
                x.boost=new Attributes();x.expires=x.charges=0;f.guard=Math.Min(f.guard,Capacity(u));u.hp=Math.Min(u.hp,MaxLife(u));
            }
            int loss=Math.Min(u.hp,x.Tick());
            if(loss>0){
                BeginImpact(u.id,"tick");Emit(u.id,ImpactKind.Tick,"持续伤害",loss);
                u.TakeDamage(loss);RecordLoss(u,loss,"持续伤害");Note(u.name+" 中毒/流血 −"+loss+x.Label);
                if(u.hp==0){Lose(u,false);Battle.order.RemoveAt(0);return true;}
            }
            if(x.skipAt>0&&x.skipAt<=Battle.round||x.stun>0){
                Note(u.name+(x.stun>0?" 眩晕":" 透支")+"，跳过本轮");
                x.stun=Math.Max(0,x.stun-1);x.skipAt=x.releaseAt=0;f.safe=false;
                x.sluggish=0;Battle.order.RemoveAt(0);return true;
            }
            if(x.releaseAt>0&&x.releaseAt<=Battle.round){
                x.releaseAt=0;
                if(Opponent(u.id)!=null||Enemy(x.locked)==null){
                    Note(u.name+(Enemy(x.locked)==null?" 目标失效":" 仍被缠住")+"，蓄力中断，可重新行动");return false;
                }
                BeginImpact(u.id,Skill(u.job,x.prepared).type);
                f.safe=false;Strike(u,Skill(u.job,x.prepared),Enemy(x.locked));Consume(u);
                EndAction(u);return true;
            }
            return false;
        }
        void Consume(Person u){
            var x=Guard(u).fx;
            if(x.charges>0&&--x.charges==0){Boost(u,new Attributes(),1);x.expires=0;}
        }
        void EndAction(Person u){
            var f=Guard(u);
            f.fx.sluggish=0;
            for(int k=0;k<f.cooldown.Length;k++)f.cooldown[k]=Math.Max(0,f.cooldown[k]-1);
            Battle.order.RemoveAt(0);
        }
    }
}
