using System;

namespace Expedition.Hospital
{
    public enum ImpactKind { Hit, Miss, Absorbed, Heal, Mark, Death, Turn, Tick, Guard, Status }
    public readonly struct ImpactEvent
    {
        public readonly int action,round,source,target,amount,armor;
        public readonly string skill,label;
        public readonly ImpactKind kind;
        public ImpactEvent(int action,int round,int source,int target,string skill,string label,
            ImpactKind kind,int amount,int armor)
        {
            this.action=action;this.round=round;this.source=source;this.target=target;
            this.skill=skill;this.label=label;this.kind=kind;this.amount=amount;this.armor=armor;
        }
    }

    public sealed partial class HospitalCampaign
    {
        [NonSerialized] System.Collections.Generic.List<ImpactEvent> impact;

        // Observers receive a closed batch. They cannot reenter the action during damage resolution.
        public bool Act(int index, int target, out System.Collections.Generic.IReadOnlyList<ImpactEvent> batch)
        {
            batch = Array.Empty<ImpactEvent>();
            if (impact != null) return false;
            impact = new System.Collections.Generic.List<ImpactEvent>();
            try
            {
                if (!Act(index, target)) return false;
                batch = impact.AsReadOnly();
                return true;
            }
            finally { impact = null; }
        }
        [NonSerialized] int actionNumber,actingId;
        [NonSerialized] string actingSkill;

        void BeginImpact(int source,string skill)
        {
            actionNumber++;
            actingId=source;
            actingSkill=skill;
        }
        void Emit(int target,ImpactKind kind,string label,int amount=0,int armor=0)
        {
            impact?.Add(new ImpactEvent(actionNumber,Battle.round,actingId,target,actingSkill,label,kind,amount,armor));
        }
    }
}
