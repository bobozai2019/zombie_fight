using System;
using System.Linq;
using System.Collections.Generic;

namespace Expedition
{
    public enum Move { 应急射击, 挥砍, 短点射, 手枪射击, 包扎, 急救, 精准射击, 侧臂射击, 招架, 躲闪, 抓挠, 撕咬, 扑抓, 盾击, 拖拽, 破片弹, 震撼弹, 弱点标记, 前进, 后退, 喷吐, 蓄力猛砸, 本能护卫, 感染液, 锁定扑击, 引爆 }
    public enum Defense { None, Guard, Dodge }

    [Serializable] public class Fighter
    {
        internal Fighter Detached()
        {
            var copy=(Fighter)MemberwiseClone();
            copy.aims=new(aims);
            copy.unit=unit?.Detached();
            return copy;
        }
        public string id, name, aim;
        public List<string> aims = new();
        public bool charging, usedMark, usedFlash, marked, weakened;
        public int shield, consecutive, shieldCooldown, pullCooldown, grenadeCooldown, flashCooldown, markCooldown;
        public string guardian, guardTarget;
        public int serial, skip, cooldown, healCooldown;
        public Defense defense;
        public bool helped, usedAid, healed, extra;
        public Move intent;
        public bool planned;
        public Member unit;
        public bool Alive => unit.hp > 0;
        public bool Enemy => unit.hostile;
        public int GuardAvailable => defense == Defense.Guard ? unit.guard : 0;
        public int Block => string.IsNullOrEmpty(guardTarget) ? GuardAvailable : 0;
        public bool CanHelp => Alive && !Enemy && GuardAvailable > 0 && !helped;
        public void ClearDefense()
        {
            defense=Defense.None;
            guardTarget=null;
        }
        public int DodgeChance(Fighter attacker) => Math.Clamp(50 + 5*(unit.agility-attacker.unit.agility),10,85);
    }

    [Serializable] public class Hit
    {
        internal Hit Detached()
        {
            var copy=(Hit)MemberwiseClone();
            return copy;
        }
        public string source, target, helper;
        public int power, baseInfection, blocked, assisted, damage, infection, roll;
        public bool dodged, killed, turned;
        public static Hit Resolve(Fighter attacker, Fighter victim, int power, int infection, Fighter helper, Func<int> roll)
        {
            if (power <= 0) throw new ArgumentOutOfRangeException(nameof(power));
            var hit = new Hit {source=attacker.id,target=victim.id,power=power,baseInfection=infection};
            var m = victim.unit;
            if (victim.defense == Defense.Dodge)
            {
                victim.ClearDefense();
                hit.roll = roll();
                hit.dodged = hit.roll <= victim.DodgeChance(attacker);
                if (hit.dodged) return hit;
            }
            else
            {
                hit.blocked = Math.Min(power,victim.Block);
                m.guard -= hit.blocked;
                if (m.guard == 0) victim.ClearDefense();
                if (helper != null && helper != victim && helper.CanHelp && power > hit.blocked &&
                    (string.IsNullOrEmpty(helper.guardTarget) || helper.guardTarget==victim.id))
                {
                    hit.helper = helper.id;
                    hit.assisted = Math.Min(6, Math.Min(helper.GuardAvailable,power-hit.blocked));
                    bool specialty = helper.unit.job == Job.战士 && helper.unit.level >= 4;
                    helper.unit.guard -= specialty ? (hit.assisted+1)/2 : hit.assisted;
                    helper.helped = true;
                    if (helper.unit.guard == 0) helper.ClearDefense();
                }
            }
            if(victim.Enemy && victim.shield>0)
            {
                hit.blocked=Math.Min(power,victim.shield);
                victim.shield=0;
            }
            hit.damage = power-hit.blocked-hit.assisted;
            m.hp = Math.Max(0,m.hp-hit.damage);
            hit.killed = m.hp == 0;
            if (!hit.killed && !victim.Enemy)
            {
                hit.infection = (2*infection*hit.damage + power)/(2*power);
                m.infection = Math.Min(100,m.infection+hit.infection);
                m.infected |= m.infection > 0;
                hit.turned = m.infection == 100;
            }
            return hit;
        }
    }

    [Serializable] public class Battle
    {
        internal Battle Detached()
        {
            var copy=(Battle)MemberwiseClone();
            copy.fighters=fighters?.ConvertAll(item=>item?.Detached());
            copy.order=new(order);
            copy.reports=reports?.ConvertAll(item=>item?.Detached());
            return copy;
        }
        public List<Fighter> fighters = new();
        public List<string> order = new();
        public List<Hit> reports = new();
        public int round, cursor, subHit;
        public Fighter Find(string id) => fighters.Find(f => f.id == id);
        public Fighter Actor => cursor < order.Count ? Find(order[cursor]) : null;
        public bool Lost => !fighters.Any(f => f.Alive && !f.Enemy);
        public bool Won => !Lost && !fighters.Any(f => f.Alive && f.Enemy);
        public string HitId => Actor?.Enemy == true ? $"{round}/{cursor}/{Actor.id}/{subHit}" : "";
        public static Battle Begin(SaveGame s, params bool[] biters)
        {
            return Start(s, biters.Select(b=>b?"撕咬者":"普通丧尸").ToArray(),false);
        }
        public static Battle Start(SaveGame s, string[] enemies, bool enhanced)
        {
            if (enemies.Length > 4) throw new ArgumentOutOfRangeException(nameof(enemies));
            var b = new Battle();
            foreach (var id in s.activeRun.squad)
            {
                var m = s.camp.roster.Find(x => x.id == id);
                if (m.hp <= 0 || m.hostile) continue;
                var fighter=new Fighter {id=id,name=m.job.ToString(),serial=m.slot,unit=m};
                b.fighters.Add(fighter);
                if (m.infection>=100) b.Turn(fighter);
            }
            for(int i=0;i<enemies.Length;i++)
            {
                var room=s.activeRun.rooms.Find(r=>r.id==s.activeRun.position);
                var id = room?.legacySlot==i+1 ? room.legacyId : $"{s.RunId}-{s.activeRun.position}-E{i+1}";
                var m = new Member {id=id,slot=i+1,hostile=true};
                SetEnemy(m,enemies[i],enhanced);
                b.fighters.Add(new Fighter {id=id,serial=5+i,name=enemies[i],unit=m});
            }
            s.activeRun.battle = b;
            s.phase = b.Lost ? Phase.Failed : Phase.Battle;
            if (!b.Lost) b.NextRound();
            return b;
        }
        static void SetEnemy(Member m,string name,bool enhanced)
        {
            (m.maxHp,m.speed,m.agility)=name switch {
                "尸变战士"=>(36,5,4), "尸变护士"=>(24,6,6), "尸变狙击手"=>(22,8,8), "尸变爆破手"=>(28,5,5),
                "普通丧尸"=>(18,4,4), "撕咬者"=>(22,7,7), "喷吐者"=>(16,5,5), "巨型丧尸"=>(54,3,2),
                _=>throw new ArgumentException(name)
            };
            if(enhanced && !name.StartsWith("尸变")) m.maxHp=(5*m.maxHp+2)/4;
            m.hp=m.maxHp;
        }
        void NextRound()
        {
            round++;
            cursor = 0;
            order = fighters.Where(f=>f.Alive).OrderByDescending(f=>f.unit.speed)
                .ThenBy(f=>f.Enemy).ThenBy(f=>f.serial).Select(f=>f.id).ToList();
            foreach (var f in fighters.Where(f=>f.Alive))
            {
                f.unit.guard = f.unit.maxGuard;
                f.helped = false;
                if (f.Enemy && !f.planned) Plan(f);
            }
            Actor?.ClearDefense();
        }
        public static bool IsCharge(Move m)=>m is Move.蓄力猛砸 or Move.锁定扑击 or Move.引爆;
        static bool InRange(Fighter f,Fighter t)
        {
            if(!f.Alive || t==null || !t.Alive) return false;
            if(f.intent is Move.本能护卫 or Move.感染液) return t.Enemy && t!=f;
            if(t.Enemy) return false;
            return f.intent switch {
                Move.抓挠=>t.unit.slot<=2,
                Move.撕咬 or Move.蓄力猛砸=>f.unit.slot<=2 && t.unit.slot<=2,
                Move.喷吐=>f.unit.slot>=3 && t.unit.slot>=2,
                Move.锁定扑击=>t.unit.slot>=3,
                _=>true
            };
        }
        void Recheck()
        {
            foreach(var e in fighters.Where(x=>x.Enemy))
            {
                e.aims.RemoveAll(id=>!InRange(e,Find(id)));
                e.aim=e.aims.FirstOrDefault()??"";
            }
        }
        void Plan(Fighter f)
        {
            if(f.charging) return;
            f.planned=true;
            f.aims.Clear();
            f.intent=f.cooldown>0 ? Move.扑抓 : f.name switch {
                "普通丧尸"=>Move.抓挠, "撕咬者"=>Move.撕咬, "喷吐者"=>Move.喷吐, "巨型丧尸"=>Move.蓄力猛砸,
                "尸变战士"=>Move.本能护卫,"尸变护士"=>Move.感染液,"尸变狙击手"=>Move.锁定扑击,"尸变爆破手"=>Move.引爆,
                _=>Move.扑抓
            };
            var targets=fighters.Where(t=>InRange(f,t)).OrderBy(t=>t.unit.hp).ThenBy(t=>t.serial);
            Fighter target=f.intent==Move.感染液 ?
                targets.Where(t=>t.unit.hp<t.unit.maxHp).OrderByDescending(t=>t.unit.maxHp-t.unit.hp).ThenBy(t=>t.serial).FirstOrDefault() :
                targets.FirstOrDefault();
            if(target==null)
            {
                f.intent=Move.扑抓;
                target=targets.FirstOrDefault();
            }
            if(f.intent==Move.引爆) f.aims.AddRange(targets.OrderBy(t=>t.serial).Select(t=>t.id));
            else if(target!=null) f.aims.Add(target.id);
            f.aim=f.aims.FirstOrDefault()??"";
        }
        public static (int power,int infection) Preview(Fighter f) => Preview(f,f.aim);
        public static (int power,int infection) Preview(Fighter f,string targetId)
        {
            var v=Stats(f.intent);
            return (f.weakened && targetId==f.aim && v.power>0?Math.Max(1,v.power-4):v.power,v.infection);
        }
        public static (int power,int infection) Stats(Move move) => move switch {
            Move.盾击=>(8,0), Move.拖拽=>(6,0), Move.破片弹=>(9,0), Move.震撼弹=>(5,0),
            Move.喷吐=>(8,12), Move.蓄力猛砸=>(16,6), Move.锁定扑击=>(14,12), Move.引爆=>(12,16),
            Move.挥砍 => (14,0), Move.手枪射击 => (8,0), Move.精准射击 => (18,0),
            Move.短点射 or Move.侧臂射击 => (10,0), Move.撕咬 => (6,18),
            Move.抓挠 => (6,3), Move.扑抓 => (5,4), Move.应急射击 => (5,0), _ => (0,0)
        };
        public bool Legal(Fighter f, Move move, Fighter t)
        {
            if (f == null || f != Actor || !f.Alive || f.Enemy || t == null || !t.Alive) return false;
            var m = f.unit;
            int a = m.slot, b = t.unit.slot;
            if (!t.Enemy) return move switch {
                Move.招架 => f==t || (t.defense!=Defense.Dodge && !f.helped && m.guard>0),
                Move.躲闪 => f == t,
                Move.前进 => f==t && a>1, Move.后退 => f==t && a<4,
                Move.包扎 => m.job==Job.护士 && t.unit.hp<t.unit.maxHp && a>=2 && f.healCooldown==0,
                Move.急救 => m.job==Job.护士 && t.unit.hp<t.unit.maxHp && a>=3 && !f.usedAid,
                _ => false
            };
            return move switch {
                Move.应急射击 => true,
                Move.盾击 => m.job==Job.战士 && a<=2 && b<=2 && f.shieldCooldown==0,
                Move.拖拽 => m.job==Job.战士 && a<=2 && b>=3 && f.pullCooldown==0,
                Move.破片弹 => m.job==Job.爆破手 && a>=2 && f.grenadeCooldown==0,
                Move.震撼弹 => m.job==Job.爆破手 && a>=2 && b>=2 && f.flashCooldown==0,
                Move.弱点标记 => m.job==Job.狙击手 && a>=2 && f.markCooldown==0,
                Move.挥砍 => m.job==Job.战士 && a<=2 && b<=2,
                Move.短点射 => m.job==Job.爆破手 && a>=2 && b<=3,
                Move.手枪射击 => m.job==Job.护士 && b<=3,
                Move.精准射击 => m.job==Job.狙击手 && a>=3 && b>=2 && f.cooldown==0,
                Move.侧臂射击 => m.job==Job.狙击手 && a<=3 && b<=2,
                _ => false
            };
        }
        public bool LegalSecond(Fighter f,Move move,Fighter first,Fighter second)
        {
            if(first==second || !Legal(f,move,first) || !Legal(f,move,second)) return false;
            if(move==Move.破片弹) return (first.unit.slot<=2)==(second.unit.slot<=2);
            return move==Move.震撼弹 && f.unit.level>=4 && !f.usedFlash;
        }
        Fighter AssistTarget()
        {
            var f = Actor;
            if (f == null || !f.Enemy || (IsCharge(f.intent) && !f.charging)) return null;
            var t = Find(f.aim);
            return t!=null && !t.Enemy && InRange(f,t) && t.defense!=Defense.Dodge && t.Block<Preview(f).power ? t : null;
        }
        public Fighter DirectedHelper()
        {
            var t=AssistTarget();
            if(t==null)return null;
            return fighters.Where(h=>h!=t && h.CanHelp && h.guardTarget==t.id).OrderBy(h=>h.unit.slot).FirstOrDefault();
        }
        public IEnumerable<Fighter> Helpers()
        {
            var t=AssistTarget();
            if(t==null || DirectedHelper()!=null)return Enumerable.Empty<Fighter>();
            return fighters.Where(h=>h!=t && h.CanHelp && string.IsNullOrEmpty(h.guardTarget));
        }
        public string Step(SaveGame s,Command c,List<string> events)
        {
            var f = Actor;
            if (f == null || f.id != c.actorId || Won || Lost) return "InvalidTarget";
            Fighter t, helper = null;
            var move = c.move;
            if (f.Enemy)
            {
                if (c.type!=ActionType.ResolveAssist || c.hitId!=HitId) return "WrongPhase";
                helper=DirectedHelper();
                if (!string.IsNullOrEmpty(c.helperId))
                {
                    helper = Helpers().FirstOrDefault(h=>h.id==c.helperId);
                    if (helper == null) return "InvalidTarget";
                }
                move = f.intent;
                t = Find(f.aim);
            }
            else
            {
                t = Find(c.target);
                if (c.type!=ActionType.Act || !Legal(f,move,t)) return "InvalidTarget";
            }
            var second=Find(c.secondTarget);
            if(!string.IsNullOrEmpty(c.secondTarget) && !LegalSecond(f,move,t,second)) return "InvalidTarget";
            if(subHit==0) Tick(f);
            f.consecutive=0;
            events.Add($"{f.name} · {move}");
            bool windup=f.Enemy && IsCharge(move) && !f.charging && t!=null;
            if(windup)
            {
                f.charging=true;
                events.Add("蓄力中");
            }
            else if (t == null || !t.Alive || (f.Enemy && !InRange(f,t))) events.Add("目标失效");
            else if (move is Move.前进 or Move.后退) Shift(f,move==Move.前进?-1:1);
            else if (move==Move.本能护卫) {t.shield=8;t.guardian=f.id;}
            else if (move==Move.感染液) t.unit.hp=Math.Min(t.unit.hp+10,t.unit.maxHp);
            else if (move==Move.弱点标记)
            {
                t.marked=true;
                if(!f.usedMark && f.unit.level>=4) t.weakened=true;
                f.usedMark=true;
                f.markCooldown=2;
            }
            else if (move==Move.招架)
            {
                f.defense=Defense.Guard;
                f.guardTarget=f==t?null:t.id;
                events.Add(f==t?"自身招架":$"协防 {t.name}");
            }
            else if (move==Move.躲闪) { f.ClearDefense();f.defense=Defense.Dodge; }
            else if (move==Move.包扎 || move==Move.急救)
            {
                t.unit.hp=Math.Min(t.unit.maxHp,t.unit.hp+(move==Move.包扎?12:20));
                if (!f.healed && f.unit.level>=4) t.unit.guard=Math.Min(t.unit.maxGuard,t.unit.guard+4);
                f.healed=true;
                if (move==Move.包扎) f.healCooldown=1;
                else f.usedAid=true;
            }
            else
            {
                Strike(s,f,t,move,helper,events);
                if(second!=null) Strike(s,f,second,move,null,events);
                switch(move)
                {
                    case Move.精准射击: f.cooldown=1;break;
                    case Move.盾击: f.shieldCooldown=2;break;
                    case Move.拖拽: f.pullCooldown=2;break;
                    case Move.破片弹: f.grenadeCooldown=2;break;
                    case Move.震撼弹: f.flashCooldown=3;f.usedFlash=true;break;
                }
            }
            if (f.Enemy && !windup)
            {
                if(move==Move.引爆 && f.charging)
                {
                    if(t!=null) f.aims.Remove(t.id);
                    if(f.aims.Count>0 && !Lost)
                    {
                        f.aim=f.aims[0];
                        subHit++;
                        Sync(s);
                        return null;
                    }
                    f.unit.hp=0;
                    events.Add("引爆者死亡");
                }
                f.cooldown=Math.Max(f.cooldown,Cooldown(move));
                f.charging=false;
                f.aims.Clear();
                f.aim="";
                if(f.Alive && !Lost) Plan(f);
            }
            subHit=0;
            Sync(s);
            if (Won || Lost)
            {
                events.Add(Won?"清场":"全队覆没");
                cursor=order.Count;
                s.phase=Lost ? Phase.Failed : ((s.activeRun.hasSample && !s.activeRun.IsCourier) || s.activeRun.orderClosed || s.activeRun.abandoned) ? Phase.Return : Phase.Explore;
                if (Won) s.activeRun.rooms.Find(r=>r.id==s.activeRun.position).cleared=true;
            }
            else Advance();
            return null;
        }
        void Sync(SaveGame s)
        {
            foreach (var ally in fighters.Where(x=>s.activeRun.squad.Contains(x.id)))
                s.camp.roster[s.camp.roster.FindIndex(m=>m.id==ally.id)] = ally.unit;
        }
        static int Cooldown(Move move)=>move switch {
            Move.蓄力猛砸=>3, Move.锁定扑击 or Move.感染液=>2,
            Move.撕咬 or Move.喷吐 or Move.本能护卫=>1, _=>0
        };
        void Shift(Fighter t,int offset)
        {
            int dest=t.unit.slot+offset;
            var other=fighters.Find(x=>x.Alive && x.Enemy==t.Enemy && x.extra==t.extra && x.unit.slot==dest);
            if(other!=null) other.unit.slot=t.unit.slot;
            t.unit.slot=dest;
            Recheck();
        }
        public static void Control(Fighter t,int turns)
        {
            if(!t.Alive || (t.consecutive>0 && t.skip==0)) return;
            t.skip=Math.Min(2-t.consecutive,Math.Max(t.skip,turns));
            if(t.skip>0 && t.charging)
            {
                t.charging=false;
                t.cooldown=Cooldown(t.intent);
                t.aims.Clear();
                t.aim="";
            }
        }
        static int AttackPower(SaveGame s,Fighter f,Fighter t,Move move,int power) =>
            power+(move==Move.应急射击 && s.activeRun.calibrated==f.id?2:0)+(!f.Enemy && t.marked?6:0);

        // Read only: hovering must never spend shields, marks, a charge or an RNG draw.
        public static int PreviewDamage(SaveGame s,Fighter attacker,Move move,Fighter target)
        {
            if(attacker==null || attacker.Enemy || !attacker.Alive || target==null || !target.Enemy || !target.Alive)return 0;
            int power=Stats(move).power;
            if(power<=0)return 0;
            int raw=AttackPower(s,attacker,target,move,power);
            return Math.Clamp(raw-(target.shield>0?target.shield:target.Block),0,target.unit.hp);
        }
        void Strike(SaveGame s,Fighter f,Fighter t,Move move,Fighter helper,List<string> events)
        {
            var stats=f.Enemy?Preview(f):Stats(move);
            int power=AttackPower(s,f,t,move,stats.power);
            t.marked=false;
            f.weakened=false;
            var hit=Hit.Resolve(f,t,power,stats.infection,helper,()=>1+s.activeRun.Roll(100));
            reports.Add(hit);
            events.Add(hit.dodged ? $"{t.name} 躲闪成功" : $"{t.name} 生命 -{hit.damage}  感染 +{hit.infection}%");
            if (hit.turned) Turn(t);
            if (hit.killed || hit.turned)
            {
                t.ClearDefense();
                foreach(var ally in fighters.Where(a=>a.guardTarget==t.id)) ally.ClearDefense();
                events.Add(hit.killed ? "死亡" : "尸变");
                t.aims.Clear();
                t.aim="";
                t.charging=false;
                int pending=order.IndexOf(t.id);
                if (pending>cursor) order.RemoveAt(pending);
                Recheck();
                return;
            }
            if (move==Move.拖拽) Shift(t,-1);
            if(hit.damage>0 && move is Move.盾击 or Move.震撼弹 or Move.蓄力猛砸)
                Control(t,move==Move.蓄力猛砸?2:1);
        }
        static void Tick(Fighter f)
        {
            f.cooldown=Math.Max(0,f.cooldown-1);
            f.shieldCooldown=Math.Max(0,f.shieldCooldown-1);
            f.pullCooldown=Math.Max(0,f.pullCooldown-1);
            f.grenadeCooldown=Math.Max(0,f.grenadeCooldown-1);
            f.flashCooldown=Math.Max(0,f.flashCooldown-1);
            f.markCooldown=Math.Max(0,f.markCooldown-1);
            f.healCooldown=Math.Max(0,f.healCooldown-1);
        }
        void Advance()
        {
            do
            {
                cursor++;
                if (cursor==order.Count) NextRound();
                var next=Actor;
                next.ClearDefense();
                foreach(var ally in fighters.Where(a=>a.guardian==next.id)) ally.shield=0;
                if (next.skip==0) return;
                next.skip--;
                next.consecutive++;
                next.aims.Clear();
                next.aim="";
                Tick(next);
                if(next.Enemy) Plan(next);
            } while(true);
        }
        void Turn(Fighter f)
        {
            var m=f.unit;
            m.hostile=true;
            f.extra=true;
            f.name="尸变"+m.job;
            f.ClearDefense();
            f.skip=f.cooldown=f.healCooldown=m.guard=m.maxGuard=0;
            f.consecutive=0;
            int slot=m.slot;
            m.slot=Enumerable.Range(1,4).Where(i=>!fighters.Any(e=>e!=f && e.Alive && e.extra && e.unit.slot==i))
                .OrderBy(i=>(i<=2)!=(slot<=2)).ThenBy(i=>Math.Abs(i-slot)).ThenBy(i=>i).First();
            SetEnemy(m,f.name,false);
        }
    }
}









