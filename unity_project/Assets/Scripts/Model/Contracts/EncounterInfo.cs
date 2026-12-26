using System.Collections.Generic;
using System.Linq;

namespace Expedition.Contracts
{
    public sealed class TechniqueInfo
    {
        public readonly string name,type,tip,Value;
        public readonly int cooldown;
        public readonly bool FreeOnly,BoundOnly;

        public TechniqueInfo(string name,string type,string tip,string Value,
            int cooldown,bool FreeOnly,bool BoundOnly)
        {
            this.name=name;
            this.type=type;
            this.tip=tip;
            this.Value=Value;
            this.cooldown=cooldown;
            this.FreeOnly=FreeOnly;
            this.BoundOnly=BoundOnly;
        }

    }

    public sealed class RoleInfo
    {
        public readonly string name,veteran;
        public readonly IReadOnlyList<TechniqueInfo> skills;

        public RoleInfo(string name,string veteran,IEnumerable<TechniqueInfo> skills)
        {
            this.name=name;
            this.veteran=veteran;
            this.skills=new List<TechniqueInfo>(skills).AsReadOnly();
        }

    }

    public sealed class StatusInfo
    {
        public readonly string Label;
        public readonly int skipAt,releaseAt,locked;

        public StatusInfo(string Label,int skipAt,int releaseAt,int locked)
        {
            this.Label=Label;
            this.skipAt=skipAt;
            this.releaseAt=releaseAt;
            this.locked=locked;
        }

    }

    public sealed class CombatAlly
    {
        public readonly int id,hp,max,position,rank,job,inf,guard,capacity,cover,speed;
        public readonly string name,Role,Condition;
        public readonly bool escort,wrapped,safe,dodge;
        public readonly StatusInfo fx;
        public readonly IReadOnlyList<int> protectors;

        public CombatAlly(int id,int hp,int max,int position,
            int rank,int job,int inf,int guard,
            int capacity,int cover,int speed,string name,
            string Role,string Condition,bool escort,bool wrapped,
            bool safe,bool dodge,StatusInfo fx,IEnumerable<int> protectors)
        {
            this.id=id;
            this.hp=hp;
            this.max=max;
            this.position=position;
            this.rank=rank;
            this.job=job;
            this.inf=inf;
            this.guard=guard;
            this.capacity=capacity;
            this.cover=cover;
            this.speed=speed;
            this.name=name;
            this.Role=Role;
            this.Condition=Condition;
            this.escort=escort;
            this.wrapped=wrapped;
            this.safe=safe;
            this.dodge=dodge;
            this.fx=fx;
            this.protectors=new List<int>(protectors).AsReadOnly();
        }

    }

    public sealed class IntentInfo
    {
        public readonly string move,kind,damage;
        public readonly int infection;
        public readonly bool taken;
        public readonly IReadOnlyList<int> targets;
        public readonly IReadOnlyList<string> odds;

        public IntentInfo(string move,string kind,string damage,int infection,
            bool taken,IEnumerable<int> targets,IEnumerable<string> odds)
        {
            this.move=move;
            this.kind=kind;
            this.damage=damage;
            this.infection=infection;
            this.taken=taken;
            this.targets=new List<int>(targets).AsReadOnly();
            this.odds=new List<string>(odds).AsReadOnly();
        }

    }

    public sealed class CombatFoe
    {
        public readonly int id,hp,Max,pos,type,shield,held,weak,mark,stun,speed;
        public readonly bool extra,immune,charging;
        public readonly string name,Slot;
        public readonly StatusInfo fx;
        public readonly IntentInfo aim;
        public readonly IReadOnlyList<string> ranges;

        public CombatFoe(int id,int hp,int Max,int pos,
            int type,int shield,int held,int weak,
            int mark,int stun,int speed,bool extra,
            bool immune,bool charging,string name,string Slot,
            StatusInfo fx,IntentInfo aim,IEnumerable<string> ranges)
        {
            this.id=id;
            this.hp=hp;
            this.Max=Max;
            this.pos=pos;
            this.type=type;
            this.shield=shield;
            this.held=held;
            this.weak=weak;
            this.mark=mark;
            this.stun=stun;
            this.speed=speed;
            this.extra=extra;
            this.immune=immune;
            this.charging=charging;
            this.name=name;
            this.Slot=Slot;
            this.fx=fx;
            this.aim=aim;
            this.ranges=new List<string>(ranges).AsReadOnly();
        }

    }

    public sealed class EncounterInfo
    {
        public readonly int at,kills,hits,passages,barriers,approach;
        public readonly int? entryFrom;
        public readonly bool reverse;
        public readonly bool objective,EscortFailed;
        public readonly string title,message,patient;
        public readonly IReadOnlyList<CombatAlly> Living;
        public readonly IReadOnlyList<CombatFoe> foes;

        public EncounterInfo(int at,int kills,int hits,bool objective,
            bool EscortFailed,string title,string message,string patient,
            IEnumerable<CombatAlly> Living,IEnumerable<CombatFoe> foes,int? entryFrom=null,bool reverse=false,int passages=0,int barriers=0,int approach=0)
        {
            this.reverse=reverse;this.entryFrom=entryFrom;
            this.passages=passages;this.barriers=barriers;this.approach=approach;
            this.at=at;
            this.kills=kills;
            this.hits=hits;
            this.objective=objective;
            this.EscortFailed=EscortFailed;
            this.title=title;
            this.message=message;
            this.patient=patient;
            this.Living=new List<CombatAlly>(Living).AsReadOnly();
            this.foes=new List<CombatFoe>(foes).AsReadOnly();
        }

        public CombatAlly Ally(int id)=>Living.FirstOrDefault(x=>x.id==id);
        public CombatFoe Enemy(int id)=>foes.FirstOrDefault(x=>x.id==id);
        public CombatFoe Opponent(int id)=>foes.FirstOrDefault(x=>x.held==id&&id!=0);
        public string NameOf(int id)=>Ally(id)?.name??Enemy(id)?.name??"";
        public StatusInfo Status(int id)=>Ally(id)?.fx??Enemy(id)?.fx;
        public int Speed(int id)=>Ally(id)?.speed??Enemy(id)?.speed??0;
        public int Position(int id)=>Ally(id)?.position??Enemy(id)?.pos??0;
        public IEnumerable<CombatAlly> Protectors(int id)=>
            Ally(id)?.protectors.Select(Ally)??Enumerable.Empty<CombatAlly>();

    }

}
