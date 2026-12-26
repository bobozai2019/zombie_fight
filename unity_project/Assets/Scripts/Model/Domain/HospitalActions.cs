using System;
using System.Collections.Generic;
using System.Linq;
using static Expedition.Hospital.HospitalRules;

namespace Expedition.Hospital
{
    public sealed partial class HospitalCampaign
    {
        bool CanIntercept(Person u,Hostile e)
        {
            var a=e.aim;
            if(e.stun>0||e.fx.skipAt>0||a.taken||a.targets.Count!=1||!a.Interceptable(e))return false;
            int victim=a.targets[0];
            return victim!=u.id&&Ally(victim)!=null&&(e.held==0||e.held==victim);
        }
        IEnumerable<int> Candidates(Person u,Technique s)
        {
            var opponent=Opponent(u.id);
            switch(s.type){
                case "block":return Living.Select(x=>x.id);
                case "dodge":return new[]{u.id};
                case "heal":case "first":return Living.Where(v=>v.hp<MaxLife(v)||(s.type=="heal"?Guard(v).fx.bleed:Guard(v).fx.poison)>0).Select(v=>v.id);
            }
            return Battle.foes.Where(e=>s.type switch{
                "pin"=>e.held==0&&e.stun==0,
                "pierce" or "cut"=>e.held!=0&&e.held!=u.id,
                "swap"=>CanIntercept(u,e),
                "push" or "close"=>e==opponent,
                "stun" when opponent!=null=>e==opponent,
                _=>true
            }).Select(e=>e.id);
        }
        public IEnumerable<int> Targets(int index)=>Blocked(index)==""?
            Candidates(Current,Skill(Current.job,index)):Array.Empty<int>();
        public string Blocked(int index)
        {
            var u=Current;
            if(u==null||Battle.window||index<0||index>=SkillCount(u.job))return "等待";
            var s=Skill(u.job,index);var f=Guard(u);
            if(Opponent(u.id)!=null?s.FreeOnly:s.BoundOnly)return s.FreeOnly?"缠斗中":"需缠斗";
            if(f.cooldown[index]>0)return "冷却 "+f.cooldown[index];
            if(s.type=="first"&&f.once)return "本战已用";
            if(!Candidates(u,s).Any())return s.type switch{
                "heal" or "first"=>"生命已满","swap"=>"无可接攻击",
                "pierce" or "cut"=>"需队友牵制",_=>"无目标"};
            return "";
        }
        public IEnumerable<Hostile> Affected(int index,Hostile target)
        {
            var u=Current;var s=Skill(u.job,index);
            yield return target;
            if(s.type!="blast"&&!(s.Plan?.Bonus(u.level)==true&&!Guard(u).bonus))yield break;
            var other=Battle.foes.Where(e=>e!=target).OrderBy(e=>e.hp).ThenBy(e=>e.id).FirstOrDefault();
            if(other!=null)yield return other;
        }
        public static int Damage(Technique s,Hostile e,int delta=0)=>
            Math.Max(0,s.power+delta+e.mark-(s.type=="pierce"?0:e.shield));
        public static string RangeText(Technique s,Hostile e)
        {
            int lo=Damage(s,e,-s.Spread),hi=Damage(s,e,s.Spread);
            return lo==hi?lo.ToString():lo+"–"+hi;
        }
        public string AttackRange(Person u,Technique s,Hostile e){
            var x=Guard(u).fx.boost;
            int Value(int delta){
                int raw=Math.Max(0,s.power+delta+e.mark+x.power);
                return raw-Math.Min(e.shield,Math.Max(0,raw-s.mod.pierce-x.pierce));
            }
            return Value(-s.Spread)+"–"+Value(s.Spread);
        }
        [NonSerialized] int forecastEdge;
        void Strike(Person u,Technique s,Hostile e)
        {
            var f=Guard(u);
            if(s.type=="mark"){
                e.mark=6;if(u.level>=4&&!f.bonus){e.weak=4;f.bonus=true;}
                Note(u.name+" 标记 "+e.Slot+e.name);Emit(e.id,ImpactKind.Mark,s.name);cue?.Invoke(u.id,e.id,s.name,0);return;
            }
            int delta=s.Spread==0?0:forecastEdge!=0?forecastEdge*s.Spread:Roll(u.id,1,s.Spread);
            var attack=Odds(u.id,e.id,s.mod);
            var share=new Impact.Share(e.shield,e.hp);
            int raw=s.power+delta+e.mark+f.fx.boost.power;
            attack.Resolve(raw,0,new[]{share},Samples(u.id,e.id),s.mod.pierce+f.fx.boost.pierce);
            if(attack.missed){Note(u.name+" "+s.name+" → "+e.name+" 未命中");Emit(e.id,ImpactKind.Miss,s.name);cue?.Invoke(u.id,e.id,"闪避",0);return;}
            int damage=share.loss;
            string extra = "";
            void Execute(SkillEffect effect)
            {
                switch (effect)
                {
                    case SkillEffect.Damage:
                        e.mark = 0;
                        e.shield -= share.spent;
                        e.hp -= damage;
                        extra = (attack.crit ? " 暴击" : "") + " 耗甲" + share.spent + " 余甲" + e.shield;
                        break;
                    case SkillEffect.StunSurvivor when damage > 0 && e.hp > 0:
                        if (e.immune) extra += "，控制保护";
                        else { e.held = 0; e.stun = 1; extra += "，眩晕"; }
                        break;
                }
            }
            if (s.Plan != null)
            {
                foreach (var effect in s.Plan.Effects) Execute(effect);
            }
            else
            {
                Execute(SkillEffect.Damage);
                if (s.type == "stun") Execute(SkillEffect.StunSurvivor);
            }
            if(damage>0&&e.hp>0){
                if(s.type=="blast")Inflict(u.id,e.id,"流血");
                if(s.type=="pin")Inflict(u.id,e.id,"减速");
                if(s.type=="close")Inflict(u.id,e.id,"迟缓");
            }
            if(s.type=="push"){e.held=0;f.safe=true;extra+="，脱身并免抓";}
            if(e.hp==0){e.held=0;extra+="，击杀";}
            else if(damage>0){
                if(s.type=="cut"){extra+="，解开"+NameOf(e.held)+"，预告不变";e.held=0;}
                if(s.type=="pin"){e.held=u.id;extra+="，牵制";}
                if(s.type=="swap"){
                    extra+="，替"+NameOf(e.aim.targets[0])+"接下"+e.aim.move;
                    e.held=u.id;e.aim.targets[0]=u.id;e.aim.taken=true;
                }
            }else extra+="，护卫全挡";
            Note($"{u.name} {s.name} → {e.Slot}{e.name} −{damage}{extra}");cue?.Invoke(u.id,e.id,s.name,damage);
            Emit(e.id,damage==0&&share.spent>0?ImpactKind.Absorbed:ImpactKind.Hit,s.name,damage,share.spent);
            if(e.hp==0)Emit(e.id,ImpactKind.Death,s.name);
        }
        public bool Act(int index,int target)
        {
            if(!Targets(index).Contains(target))return false;
            Apply(index,target);
            if(!Resolve())Advance();
            return true;
        }
        // Project only locked intents. Later allies take no new defensive action.
        public string[] Preview(int index,int target,Action<int,int,int,int,bool> branchResult=null)
        {
            if(!Targets(index).Contains(target))return Array.Empty<string>();
            var rows=new List<string>();
            var skill=Skill(Current.job,index);
            bool direct=skill.Spread>0&&skill.type!="charge";
            var odds=Enemy(target)!=null&&skill.type!="mark"?Odds(Current.id,target,skill.mod):null;
            var other=direct?Affected(index,Enemy(target)).Skip(1).FirstOrDefault():null;
            var otherOdds=other==null?null:Odds(Current.id,other.id,skill.mod);
            static IEnumerable<int> Outcomes(Impact chance){
                if(chance==null||chance.hit>0&&chance.critical<100)yield return 1;
                if(chance==null||chance.hit>0&&chance.critical>0)yield return 2;
                if(chance==null||chance.hit<100)yield return 3;
            }
            static string Result(int outcome)=>outcome==3?"失手":outcome==2?"暴击":"普通命中";
            void Project(int edge,int outcome,int secondary)
            {
                var sim=Detached();
                sim.forecastEdge=edge;
                sim.branch=outcome;
                sim.history.Clear();
                sim.Apply(index,target,secondary);
                var fight=sim.Battle;
                var intercepted=sim.Enemy(target);
                bool deferred=skill.type=="swap"&&intercepted!=null&&intercepted.aim.taken&&!fight.order.Contains(target);
                if(!sim.Resolve())sim.Advance(projectRound:true);
                if(deferred&&sim.state==ScreenState.Combat&&!fight.window&&sim.Enemy(target)!=null&&sim.Ally(intercepted.held)!=null){
                    sim.Note("接手的攻击在下轮，单独估算此击（未计入其他新行动）");
                    if(fight.seed==0)fight.seed=1;
                    sim.NextRound();
                    foreach(int id in fight.order.TakeWhile(id=>id!=target)){
                        if(sim.Ally(id) is Person person)sim.Guard(person).cover=0;
                    }
                    sim.EnemyTurn(intercepted);
                }
                branchResult?.Invoke(outcome,secondary,edge,other?.id??0,sim.state==ScreenState.Combat&&fight.window);
                string label=Result(outcome);
                if(other!=null)label="主目标"+label+" · 副目标"+Result(secondary);
                bool allMiss=outcome==3&&(secondary==0||secondary==3);
                rows.Add(direct?label+(allMiss?"":edge<0?" · 最低伤害":" · 最高伤害"):"后续攻击优先按"+label+"估算");
                rows.AddRange(sim.history.AsEnumerable().Reverse());
            }
            if(other==null){
                if(odds!=null)rows.Add(odds.Odds);
            }else{
                rows.Add("主目标 "+Enemy(target).Slot+NameOf(target)+" "+odds.Odds);
                rows.Add("副目标 "+other.Slot+other.name+" "+otherOdds.Odds);
            }
            if(skill.type=="charge"){
                var locked=Crew.Where(v=>Status(v.id).releaseAt>0&&Status(v.id).locked==target).Select(v=>v.name).ToArray();
                if(locked.Length>0)rows.Add(string.Join("、",locked)+" 已锁定此目标。提前击杀或缠斗未解将中断蓄力。");
            }
            var secondaryOutcomes=other==null?new[]{0}:Outcomes(otherOdds).ToArray();
            foreach(int primary in Outcomes(direct?odds:null)){
                foreach(int secondary in secondaryOutcomes){
                    // Hit rolls are independent, but both strikes share one damage roll.
                    bool range=direct&&(primary!=3||secondary is 1 or 2);
                    Project(-1,primary,secondary);
                    if(range)Project(1,primary,secondary);
                }
            }
            return rows.ToArray();
        }
        void Apply(int index,int target,int secondaryBranch=0)
        {
            var u=Current;var s=Skill(u.job,index);var f=Guard(u);var v=Ally(target);
            BeginImpact(u.id,s.type);
            f.safe=false;
            switch(s.type){
                case "block":
                    if(u==v){
                        int before=f.guard;f.guard=Math.Min(Capacity(u),before+Parry(u));
                        Note($"{u.name} 招架 +{f.guard-before} 余甲{f.guard}");
                    }else{
                        f.cover=v.id;f.joined=++Battle.sequence;
                        Note(u.name+" 护卫 "+v.name+" 顺位"+Protectors(v.id).Count());
                    }
                    break;
                case "charge":
                    f.fx.locked=target;f.fx.releaseAt=Battle.round+1;f.fx.prepared=index;
                    Note($"{u.name} 蓄力 → {NameOf(target)} 第{f.fx.releaseAt}轮自动攻击");break;
                case "dodge":f.dodge=true;Note(u.name+" 准备躲闪");break;
                case "heal":case "first":
                    var status=Guard(v).fx;
                    if(s.type=="heal"){status.bleed=0;Note(v.name+" 止血");}
                    else{status.poison=0;Note(v.name+" 解毒");}
                    int restore=Math.Min(Math.Max(0,s.power+f.fx.boost.healing+status.boost.received),MaxLife(v)-v.hp);v.hp+=restore;
                    if(s.type=="first")f.once=true;
                    if(v!=u&&!v.escort&&Guard(v).fx.expires==0){
                        Boost(v,new Attributes{hit=5,power=2},2,1);
                        Note(v.name+" 下次攻击命中 +5%，伤害 +2");
                    }
                    if(u.level>=4&&!f.bonus&&!v.escort){Guard(v).guard=Math.Min(Capacity(v),Guard(v).guard+4);f.bonus=true;}
                    Note(u.name+" 为 "+v.name+" 恢复 "+restore+" 点生命");Emit(v.id,ImpactKind.Heal,s.name,-restore);cue?.Invoke(u.id,v.id,s.name,-restore);break;
                default:
                    int primaryBranch=branch;
                    foreach(var e in Affected(index,Enemy(target)).ToArray()){
                        if(e.id!=target)branch=secondaryBranch;
                        Strike(u,s,e);
                    }
                    branch=primaryBranch;
                    if(s.type!="mark")Consume(u);
                    if(s.Plan?.Bonus(u.level)==true)f.bonus=true;
                    break;
            }
            if(s.type is "block" or "charge" or "dodge")
                Emit(target,s.type=="block"?ImpactKind.Guard:ImpactKind.Status,s.name);
            if(s.type=="over"){f.fx.skipAt=Battle.round+1;Note(u.name+" 透支，第"+f.fx.skipAt+"轮跳过");}
            EndAction(u);
            f.cooldown[index]=s.cooldown;
        }
    }
}
