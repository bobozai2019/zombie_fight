using System;
using System.Collections.Generic;
using System.Linq;
using static Expedition.Hospital.HospitalRules;

namespace Expedition.Hospital
{
    [Serializable] public sealed class Defence
    {
        internal Defence Detached()
        {
            var copy=(Defence)MemberwiseClone();
            copy.fx=fx?.Detached();
            copy.cooldown=(int[])cooldown.Clone();
            return copy;
        }
        public int id,guard,cover,joined,started;
        public Effects fx=new();
        public int[] cooldown=new int[12];
        public bool safe;
        public bool dodge,assisted,once,bonus;
    }
    [Serializable] public sealed class Intent
    {
        internal Intent Detached()
        {
            var copy=(Intent)MemberwiseClone();
            copy.mod=mod?.Detached();
            copy.targets=new(targets);
            return copy;
        }
        public string kind,move;
        // Both fields already exist in v2 and v3. Labels may be translated freely.
        internal bool Interceptable(Hostile source) => kind == "basic" ||
            kind == "harm" && !source.boss && !source.elite && source.type is 0 or 1;
        public Attributes mod=new();
        public bool taken;
        public int damage,infection,baseDamage;
        public string DamageLabel(int weak)
        {
            int actual=Math.Max(0,damage-weak);
            if(baseDamage<=0)return actual.ToString();
            int spread=AttackSpread(baseDamage);
            return $"{actual}（{Math.Max(0,baseDamage-spread-weak)}–{Math.Max(0,baseDamage+spread-weak)}）";
        }
        public List<int> targets=new();
    }
    [Serializable] public sealed class Hostile
    {
        internal Hostile Detached()
        {
            var copy=(Hostile)MemberwiseClone();
            copy.stats=stats?.Detached();
            copy.fx=fx?.Detached();
            copy.aim=aim?.Detached();
            return copy;
        }
        public Attributes stats=Attributes.Base();
        public Effects fx=new();
        public int held; // Single source of truth for both sides of a grapple.
        public int id,type,pos,hp,stun,cd,mark,shield,weak;
        public string name;
        public bool extra,immune,charging,join,boss,elite,enraged;
        public Intent aim=new();
        public string Slot=>pos+(extra?"B":"A");
        public int Max=>boss?120:elite?48:Foes[type].hp;
    }
    [Serializable] public sealed class Fight
    {
        internal Fight Detached()
        {
            var copy=(Fight)MemberwiseClone();
            copy.order=new(order);
            copy.foes=foes?.ConvertAll(item=>item?.Detached());
            copy.pending=pending?.ConvertAll(item=>item?.Detached());
            copy.defences=defences?.ConvertAll(item=>item?.Detached());
            return copy;
        }
        public int round,seed,sequence;
        public bool window,continued;
        public List<int> order=new();
        public List<Hostile> foes=new(),pending=new();
        public List<Defence> defences=new();
    }

    public sealed partial class HospitalCampaign
    {
        public Fight Battle=>Here.fight;
        public Person Current=>state==ScreenState.Combat&&Battle.order.Count>0?Ally(Battle.order[0]):null;
        public Hostile Enemy(int id)=>Battle.foes.Find(e=>e.id==id);
        public string NameOf(int id)=>Ally(id)?.name??Enemy(id)?.name??"";
        public int Position(int id)=>Ally(id)?.position??Enemy(id)?.pos??0;
        public Defence Guard(Person u)
        {
            var f=Battle.defences.Find(x=>x.id==u.id);
            if(f==null){f=new Defence{id=u.id};Battle.defences.Add(f);}
            if(f.cooldown==null||f.cooldown.Length<12)Array.Resize(ref f.cooldown,12);
            return f;
        }
        public void PrepareCombat()
        {
            if(state!=ScreenState.Combat)return;
            foreach(var unit in Living)Guard(unit);
        }
        [NonSerialized] public Func<int> seedSource;
        void EnsureSeed()
        {
            if(Battle.seed!=0)return;
            int seed=seedSource?.Invoke() ?? (Guid.NewGuid().GetHashCode() & int.MaxValue);
            Battle.seed=seed==0?1:seed;
        }

        void AddEnemy(int kind,int pos,string name=null)
        {
            var e=new Hostile{id=++nextId,type=kind,pos=pos,extra=name!=null,hp=Foes[kind].hp,
                name=name==null?Foes[kind].name:"尸·"+name};
            if(e.extra){
                e.pos=new[]{pos,pos%2==1?pos+1:pos-1,1,2,3,4}.FirstOrDefault(p=>!Battle.foes.Any(f=>f.extra&&f.pos==p));
                if(e.pos==0){Battle.pending.Add(e);return;}
            }
            Battle.foes.Add(e);
            if(Battle.round>0){e.aim=Plan(e);e.join=state==ScreenState.Map;}
        }
        Intent Plan(Hostile e)
        {
            var d=Foes[e.type];
            if(e.boss||e.elite){
                bool wind=e.boss&&e.cd==0;
                bool over=e.elite&&e.cd==0;
                int basic=e.boss?10:5;
                int damage=wind?22:over?7:basic;
                return new Intent{kind=wind?"wind":over?"over":"basic",move=wind?"蓄力猛砸":over?"透支扑击":"扑抓",
                    damage=damage,infection=wind?22:6,targets=Living.OrderBy(v=>v.hp).Take(1).Select(v=>v.id).ToList()};
            }
            if(e.cd==0&&(e.type==3||e.type==5)){
                var companion=Battle.foes.Where(x=>x!=e&&(e.type==3||x.hp<x.Max))
                    .OrderBy(x=>e.type==3?x.hp:x.hp-x.Max).FirstOrDefault();
                if(companion!=null)return new Intent{kind="aid",move=d.move,damage=8,targets=new(){companion.id}};
            }
            var a=new Intent{kind="harm",move=d.move,damage=d.damage,infection=d.infection};
            if(e.cd>0||e.type is 3 or 5||e.type==1&&e.held==0||e.type==2&&e.held!=0)
                a=new Intent{kind="basic",move="扑抓",damage=5,infection=4};
            else if(e.type==4||e.type==6){a.kind="wind";a.move="蓄力"+a.move;}
            // Lock one roll per intent, including wind-up, redirected hits and area attacks.
            a.baseDamage=a.damage;
            a.damage+=Roll(e.id,2,AttackSpread(a.damage));
            a.targets=Living.OrderByDescending(u=>u.id==e.held).ThenBy(u=>u.hp).ThenBy(u=>u.id)
                .Take(e.type==4&&a.kind!="basic"?8:1).Select(u=>u.id).ToList();
            return a;
        }
        void Recheck()
        {
            foreach(var e in Battle.foes){
                if(Ally(e.held)==null)e.held=0;
                e.aim.targets.RemoveAll(id=>e.aim.kind=="aid"?Enemy(id)==null:Ally(id)==null);
            }
        }
        public Hostile Opponent(int id)=>Battle.foes.Find(e=>e.held==id&&id!=0);
        public int Speed(int id)
        {
            int speed=Enemy(id) is Hostile e?Foes[e.type].speed:Jobs[Ally(id).job].speed;
            var fx=Status(id);
            if(fx.speedRound==Battle.round&&Battle.round>0)return fx.lockedSpeed;
            speed+=fx.boost.speed-(fx.slow>0?2:0);
            return Battle.seed==0?speed:speed+Roll(id,0,1);
        }
        // Keyed by actor and round so viewing a preview or reloading never rerolls.
        int Roll(int id,int channel,int spread)
        {
            int key=unchecked(Battle.seed ^ (Battle.round*73856093) ^ (id*19349663) ^ (channel*83492791));
            return new Random(key).Next(-spread,spread+1);
        }
        void NextRound()
        {
            EnsureSeed();
            Battle.round++;
            foreach(var u in Crew)Guard(u).assisted=false;
            Battle.order=Crew.Select(u=>(id:u.id,speed:Jobs[u.job].speed,foe:false))
                .Concat(Battle.foes.Select(e=>(id:e.id,speed:Foes[e.type].speed,foe:true)))
                .OrderByDescending(x=>Speed(x.id)).ThenBy(x=>x.foe).ThenByDescending(x=>x.speed).ThenBy(x=>x.id).Select(x=>x.id).ToList();
            foreach(int id in Battle.order){
                var x=Status(id);x.lockedSpeed=Speed(id);x.speedRound=Battle.round;x.slow=0;
            }
            foreach(var v in Escorts.ToArray()){
                // Escorts have no queue entry. Their round-start tick is their personal turn.
                var fx=Guard(v).fx;
                int loss=Math.Min(v.hp,fx.Tick());
                fx.sluggish=0;
                if(loss>0){v.TakeDamage(loss);RecordLoss(v,loss,"持续伤害");Note(v.name+" 持续伤害 −"+loss);if(v.hp==0)Lose(v,false);}
            }
            Recheck();
        }
        void EnterBattle()
        {
            EnsureSeed();
            int pos=0;
            foreach(char kind in Here.mobs)AddEnemy(kind-'0',++pos);
            Here.mobs="";state=ScreenState.Combat;
            PrepareCombat();
            foreach(var e in Battle.foes)if(string.IsNullOrEmpty(e.aim.kind))e.aim=Plan(e);
            if(Battle.round==0)NextRound();
            else{
                Recheck();
                Battle.order.RemoveAll(id=>Ally(id)==null&&Enemy(id)==null);
                foreach(var e in Battle.foes.Where(x=>x.join)){Battle.order.Add(e.id);e.join=false;}
            }
            Note(Layout[trip.at].title+"遇敌，查看意图后选择行动。");Advance();
        }

        // Presentation consumes these cues after the entire atomic turn is resolved.
        [NonSerialized] public Action<int,int,string,int> cue;
        [NonSerialized] public Func<int> roll;
        void TakeHit(Hostile e,Person u)
        {
            var a=e.aim;var f=Guard(u);
            var people=new List<Person>{u};
            if(a.targets.Count==1&&!(e.type==4&&a.kind=="harm"))people.AddRange(Protectors(u.id));
            var shares=people.Select(v=>new Impact.Share(Guard(v).guard,v.hp)).ToArray();
            var attack=Odds(e.id,u.id,a.mod);
            attack.Resolve(a.damage-e.weak+e.fx.boost.power,a.infection,shares,Samples(e.id,u.id),e.fx.boost.pierce+a.mod.pierce);
            f.dodge=false;
            if(attack.missed){Note(e.name+" "+a.move+" → "+u.name+" 未命中");Emit(u.id,ImpactKind.Miss,a.move);cue?.Invoke(e.id,u.id,"闪避",0);return;}
            Note($"{e.name} {a.move} → {u.name} {(attack.crit?"暴击":"命中")}{attack.power} "+attack.Odds);
            for(int i=0;i<people.Count;i++){
                var v=people[i];var def=Guard(v);var part=shares[i];
                if(i>0){def.cover=0;def.assisted=true;}
                def.guard-=part.spent;
                if(i==0||part.loss>0)v.wrapped=false;
                v.TakeDamage(part.loss);RecordLoss(v,part.loss,e.name);
                part.infection=Math.Min(100-v.inf,part.infection);
                Note($"{(i==0?"目标":"护卫"+i)} {v.name} 耗甲{part.spent} 余甲{def.guard} 分伤{part.portion} 实扣{part.loss} 感染+{part.infection}%"+(part.portion==0&&i==0&&shares.All(x=>x.portion==0)?" 完全挡下":""));
                Emit(v.id,part.loss==0&&part.spent>0?ImpactKind.Absorbed:ImpactKind.Hit,a.move,part.loss,part.spent);
                cue?.Invoke(e.id,v.id,a.move,part.loss);
            }
            foreach(var v in people.Where(v=>v.hp==0))Lose(v,false);
            for(int i=0;i<people.Count;i++)if(!people[i].dead&&shares[i].infection>0)Infect(people[i],shares[i].infection);
            if(u.dead||shares[0].loss==0)return;
            if(a.kind=="basic"&&!f.safe&&e.held==0&&Opponent(u.id)==null){
                e.held=u.id;Note(e.name+" 缠住 "+u.name);
            }
            if(a.kind=="harm"&&e.type is 1 or 2 or 6)
                Inflict(e.id,u.id,e.type==1?"流血":e.type==2?"中毒":"迟缓");
        }
        void EnemyTurn(Hostile e)
        {
            var a=e.aim;
            BeginImpact(e.id,a.kind);
            int tick=Math.Min(e.hp,e.fx.Tick());
            if(tick>0){e.hp-=tick;Emit(e.id,ImpactKind.Tick,"持续伤害",tick);if(e.hp==0)Emit(e.id,ImpactKind.Death,"持续伤害");Note(e.name+" 持续伤害 −"+tick);if(e.hp==0)return;}
            bool debt=e.fx.skipAt>0&&e.fx.skipAt<=Battle.round;
            if(debt)e.fx.skipAt=0;
            if(debt&&e.stun==0){Note(e.name+" 透支，跳过行动");return;}
            if(e.stun>0){
                e.stun--;e.immune=true;
                if(e.charging){e.charging=false;e.cd=Foes[e.type].cd;e.aim=Plan(e);}
                Note(e.name+" 眩晕，跳过行动");return;
            }
            e.immune=false;Recheck();
            if(a.targets.Count==0)Note(e.name+" 目标失效，攻击落空");
            else if(a.kind=="wind"){
                e.charging=true;a.kind="harm";a.move=e.boss?"猛砸":Foes[e.type].move;
                Note(e.name+" 蓄力，下次行动释放");return;
            }else if(a.kind=="aid"){
                var target=Enemy(a.targets[0]);
                int before=e.type==3?target.shield:target.hp;
                if(e.type==3)target.shield=Math.Min(8,target.shield+8);else target.hp=Math.Min(target.Max,target.hp+8);
                Emit(target.id,e.type==3?ImpactKind.Guard:ImpactKind.Heal,a.move,e.type==3?0:before-target.hp,e.type==3?target.shield-before:0);
                Note(e.name+" 对 "+target.name+" 使用"+a.move);
            }else foreach(int id in a.targets){var u=Ally(id);if(u!=null)TakeHit(e,u);}
            e.charging=false;e.weak=0;
            e.cd=a.kind=="basic"?Math.Max(0,e.cd-1):Foes[e.type].cd;
            if(e.type==4&&a.kind=="harm"&&a.targets.Count>0){e.hp=0;Note(e.name+" 已引爆");}
            if(e.boss||e.elite){
                if(a.kind=="over"){e.fx.skipAt=Battle.round+1;Note(e.name+" 下轮跳过");}
                if(a.kind!="basic")e.cd=1;
            }
            if(e.hp>0)e.aim=Plan(e);
        }
        bool Resolve()
        {
            foreach(var foe in Battle.foes){
                if(foe.hp<=0||Ally(foe.held)==null)foe.held=0;
                if(foe.boss&&!foe.enraged&&foe.hp>0&&foe.hp<=foe.Max/2){
                    foe.enraged=true;foe.fx.boost.power+=2;Note(foe.name+" 半血狂暴，伤害 +2");
                }
            }
            if(!Crew.Any()){Finish(false);return true;}
            foreach(var e in Battle.foes.Where(x=>x.hp<=0)){trip.kills++;Note(e.name+" 被消灭");}
            Battle.foes.RemoveAll(e=>e.hp<=0);
            while(Battle.pending.Count>0){
                int pos=Enumerable.Range(1,4).FirstOrDefault(p=>!Battle.foes.Any(x=>x.extra&&x.pos==p));
                if(pos==0)break;
                var e=Battle.pending[0];Battle.pending.RemoveAt(0);e.pos=pos;Battle.foes.Add(e);e.aim=Plan(e);
            }
            Recheck();
            Battle.order.RemoveAll(id=>Ally(id)==null&&Enemy(id)==null);
            if(Battle.foes.Count==0){ClearRoom();return true;}
            if(Battle.foes.Any(e=>e.stun==0))Battle.continued=false;
            if(!Battle.continued&&Battle.pending.Count==0&&Battle.foes.All(e=>e.stun>0&&!e.boss)){
                Battle.window=true;Note("所有敌人同时眩晕。可无损脱战，也可继续清场。");return true;
            }
            return false;
        }
        void Advance(bool projectRound=false)
        {
            while(state==ScreenState.Combat&&!Battle.window){
                if(Battle.order.Count==0){
                    if(projectRound)return;
                    NextRound();
                }
                if(Current!=null){
                    if(!BeginAction(Current)){
                        if(!projectRound)return;
                        // Preview only the already committed actions of subsequent allies.
                        Battle.order.RemoveAt(0);
                        continue;
                    }
                    if(Resolve())return;
                    continue;
                }
                var e=Enemy(Battle.order[0]);Battle.order.RemoveAt(0);
                if(e==null)continue;
                EnemyTurn(e);e.fx.sluggish=0;if(Resolve())return;
            }
        }
        void LeaveEffects(){
            foreach(var u in Living)u.hp=Math.Min(u.max,u.hp);
        }
        public void StunDecision(bool leave)
        {
            if(state!=ScreenState.Combat||!Battle.window)return;
            Battle.window=false;
            if(!leave){Battle.continued=true;Advance();return;}
            LeaveEffects();Here.escaped=true;trip.exits++;state=ScreenState.Map;
            Note("全队无损脱战。房内仍有敌人，无法搜索。请选择相邻出口。");
        }
    }
}
