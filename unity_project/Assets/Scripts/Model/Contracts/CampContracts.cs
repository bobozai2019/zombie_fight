using System.Collections.Generic;

namespace Expedition.Contracts
{
    public enum CampAction { Assign, Undo, ChangeGear, Hire, BuildWard, Appoint, Treat, TreatWithKit, Depart }

    public interface ICampInput
    {
        CampFrame Frame { get; }
        IReadOnlyList<int> Seats { get; }
        Reply Arrange(params int[] seats);
        Reply Request(CampAction action,int id=0,int slot=0);
    }

    public sealed class CampMember
    {
        public readonly int id,job,hp,max,level,cost,gear;
        public readonly bool injured;
        public readonly string name,Role;
        public CampMember(int id,int job,string name,string role,int hp,int max,int level,int cost,int gear,bool injured)
        {
            this.id=id;this.job=job;this.name=name;Role=role;this.hp=hp;this.max=max;
            this.level=level;this.cost=cost;this.gear=gear;this.injured=injured;
        }
    }

    public sealed class CampFrame
    {
        public readonly IReadOnlyList<CampMember> roster;
        public readonly IReadOnlyList<int> seats;
        public readonly int staff,wins,bandages,kits;
        public readonly bool device,ward,trained,NurseShortage,NeedHelp,CanBuild;
        public readonly string message;
        public CampFrame(IEnumerable<CampMember> members,IEnumerable<int> seats,int staff,int wins,int bandages,
            int kits,bool device,bool ward,bool trained,bool shortage,bool needHelp,bool canBuild,string message)
        {
            roster=new List<CampMember>(members).AsReadOnly();
            this.seats=new List<int>(seats).AsReadOnly();
            this.staff=staff;this.wins=wins;this.bandages=bandages;this.kits=kits;
            this.device=device;this.ward=ward;this.trained=trained;NurseShortage=shortage;
            NeedHelp=needHelp;CanBuild=canBuild;this.message=message;
        }
        public CampMember Find(int id)
        {
            foreach(var member in roster)if(member.id==id)return member;
            return null;
        }
    }
}
