using System.Collections.Generic;

namespace Expedition.Contracts
{
    public enum CombatResult { Hit, Miss, Absorbed, Heal, Mark, Death, Turn, Tick, Guard, Status }
    public enum Forecast { None, Hit, Critical, Miss }
    public readonly struct CombatEvent
    {
        public readonly int action,sequence,round,from,to,damage,armor;
        public readonly string skill,ability;
        public readonly CombatResult result;
        public CombatEvent(int action,int sequence,int round,int from,int to,int damage,int armor,
            string skill,string ability,CombatResult result)
        {
            this.action=action;this.sequence=sequence;this.round=round;this.from=from;this.to=to;
            this.damage=damage;this.armor=armor;this.skill=skill;this.ability=ability;this.result=result;
        }
    }

    public readonly struct OutcomeBranch
    {
        public readonly int target,secondary,edge;
        public readonly Forecast first,second;
        public readonly bool canLeave;
        public OutcomeBranch(int target,int secondary,int edge,Forecast first,Forecast second,bool canLeave)
        {
            this.target=target;this.secondary=secondary;this.edge=edge;
            this.first=first;this.second=second;this.canLeave=canLeave;
        }
    }

    public interface ICombatPreview : IConfirmation
    {
        IReadOnlyList<OutcomeBranch> Branches { get; }
        IReadOnlyList<string> Rows { get; }
        IReadOnlyList<CombatEvent> Events { get; }
    }
    public sealed class CombatFrame
    {
        public readonly EncounterInfo Encounter;
        public readonly int round,actor,doses,pendingCount;
        public readonly bool canLeave,canDose;
        public readonly IReadOnlyList<int> order;
        public readonly IReadOnlyList<(int id,string name,int hp,int armor,int infection,bool enemy)> units;
        public readonly IReadOnlyList<(int id,string name,string blocked)> skills;
        public readonly IReadOnlyList<(int source,int target,string kind,string name,int damage,int infection)> intents;
        public CombatFrame(EncounterInfo encounter,int round,int actor,int doses,int pendingCount,bool canLeave,bool canDose,IEnumerable<int> order,
            IEnumerable<(int,string,int,int,int,bool)> units,IEnumerable<(int,string,string)> skills,
            IEnumerable<(int,int,string,string,int,int)> intents)
        {
            Encounter=encounter;this.pendingCount=pendingCount;
            this.round=round;this.actor=actor;this.doses=doses;
            this.canLeave=canLeave;this.canDose=canDose;
            this.order=new List<int>(order).AsReadOnly();
            this.units=new List<(int,string,int,int,int,bool)>(units).AsReadOnly();
            this.skills=new List<(int,string,string)>(skills).AsReadOnly();
            this.intents=new List<(int,int,string,string,int,int)>(intents).AsReadOnly();
        }
    }

    public interface ICombatInput
    {
        CombatFrame Frame { get; }
        IReadOnlyList<int> Targets(int skill);
        ICombatPreview Preview(int skill,int target);
        Reply Decide(bool leave);
        Reply Dose(int id);
    }
}
