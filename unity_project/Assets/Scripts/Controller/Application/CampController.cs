using System;
using System.Collections.Generic;
using System.Linq;
using Expedition.Contracts;
using Expedition.Hospital;

namespace Expedition.Controllers
{
    public sealed class CampController
    {
        readonly HospitalCampaign game;
        readonly IProgressStore store;
        readonly Func<int> normalRate;
        readonly List<int[]> undo=new();
        Binding current;
        public SaveOutcome LastSave { get; private set; }

        public CampController(HospitalCampaign game,IProgressStore store,Func<int> normalRate)
        {
            this.game=game;
            this.store=store;
            this.normalRate=normalRate;
        }

        public ICampInput Bind()=>current=game.AtCamp?new Binding(this):null;
        public void Detach()=>current=null;

        sealed class Binding : ICampInput
        {
            readonly CampController owner;
            public CampFrame Frame { get; }
            public IReadOnlyList<int> Seats=>Frame.seats;
            public Binding(CampController owner)
            {
                this.owner=owner;
                var g=owner.game;
                Frame=new CampFrame(g.roster.Select(m=>new CampMember(m.id,m.job,m.name,m.Role,m.hp,m.max,
                    m.level,m.cost,m.gear,m.injured)),g.seats,g.staff,g.wins,g.bandages,g.kits,g.device,
                    g.ward,g.trained,g.NurseShortage,g.NeedHelp,g.CanBuild,g.message);
            }

            bool Active=>owner.current==this && owner.game.AtCamp && Seats.SequenceEqual(owner.game.seats);
            public Reply Arrange(params int[] seats)
            {
                if(!Active)return Reply.Expired;
                return owner.ApplyFormation(seats,false);
            }

            public Reply Request(CampAction action,int id,int slot)
            {
                if(!Active)return Reply.Expired;
                var game=owner.game;
                switch(action){
                    case CampAction.Assign:
                        if(slot<0||slot>=Seats.Count)return Reply.Invalid;
                        var next=Seats.ToArray();
                        int index=Array.IndexOf(next,id);
                        if(index>=0&&id!=0)next[index]=next[slot];
                        next[slot]=id;
                        return Arrange(next);
                    case CampAction.Undo:
                        if(owner.undo.Count==0)return Reply.Invalid;
                        return owner.ApplyFormation(owner.undo[^1],true);
                    case CampAction.ChangeGear:
                        if(!game.ChangeGear(id))return Reply.Invalid;
                        break;
                    case CampAction.Appoint:
                        int staff=game.staff;
                        game.Appoint(id);
                        if(game.staff==staff)return Reply.Invalid;
                        break;
                    case CampAction.Hire:
                        int count=game.roster.Count;
                        game.Hire(id);
                        if(count==game.roster.Count)return Reply.Invalid;
                        if(!Seats.SequenceEqual(game.seats))owner.undo.Clear();
                        break;
                    case CampAction.BuildWard:
                        if(!game.CanBuild)return Reply.Invalid;
                        game.BuildWard();
                        break;
                    case CampAction.Treat:
                    case CampAction.TreatWithKit:
                        var member=game.Find(id);
                        if(member?.injured!=true)return Reply.Invalid;
                        game.Treat(id,action==CampAction.TreatWithKit);
                        if(member.injured)return Reply.Invalid;
                        break;
                    case CampAction.Depart:
                        if(!game.Depart(owner.normalRate()))return Reply.Invalid;
                        owner.undo.Clear();
                        break;
                    default:return Reply.Invalid;
                }
                return owner.Save();
            }
        }

        Reply ApplyFormation(int[] next,bool reverting)
        {
            var old=game.seats;
            if(!game.SetFormation(next))return Reply.Invalid;
            if(reverting)undo.RemoveAt(undo.Count-1);
            else{
                undo.Add((int[])old.Clone());
                if(undo.Count>48)undo.RemoveAt(0);
            }
            return Save();
        }

        Reply Save()
        {
            current=null;
            LastSave=HospitalMapSession.SaveTo(store);
            return Reply.Applied;
        }
    }
}
