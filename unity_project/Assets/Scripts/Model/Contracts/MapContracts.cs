using System;
using System.Collections.Generic;

namespace Expedition.Contracts
{
    public enum MapAction { Search, Rescue, Walk, Wrap, Dose, Return }
    public enum Reply { Applied, Invalid, Expired, ConfirmRisk, ConfirmReturn }
    public enum SaveOutcome { Skipped, Written, ReadOnly, Failed }

    // Immutable, one-use capability. Retaining a button across renders cannot
    // silently upgrade the action to a newer turn.
    public interface IConfirmation
    {
        Reply Accept();
        void Cancel();
    }

    public enum WalkStatus { Invalid, Expired, Ready, ConfirmRisk }
    public enum WalkStart { Expired, Started }
    public readonly struct WalkOffer
    {
        public readonly WalkStatus Status;
        public readonly IWalkTicket Ticket;
        public WalkOffer(WalkStatus status,IWalkTicket ticket=null){Status=status; Ticket=ticket;}
    }
    public interface IWalkTicket
    {
        WalkStart Begin();
        void Cancel();
        Reply Arrive();
    }
    public enum PointAction { Inspect, Claim }
    public readonly struct PointKey
    {
        public readonly bool isolation;
        public readonly int room,pointId;
        public PointKey(bool isolation,int room,int pointId)
        {this.isolation=isolation;this.room=room;this.pointId=pointId;}
    }

    public interface IMapInput
    {
        WalkOffer PrepareWalk(int to);
        Reply RequestPoint(PointAction action,PointKey key);
        Reply Request(MapAction action, int id = 0);
    }

    public readonly struct MapPoint
    {
        public readonly PointKey key;
        public readonly string kind,description;
        public readonly bool inspected,claimed,canClaim;
        public readonly int count;
        public MapPoint(PointKey key,string kind,string description,bool inspected,bool claimed,bool canClaim,int count)
        {
            this.key=key;this.kind=kind;this.description=description;
            this.inspected=inspected;this.claimed=claimed;this.canClaim=canClaim;this.count=count;
        }
    }
    public sealed class MapFrame
    {
        public readonly MapDetails Details;
        public readonly int? entryFrom,beforeSeal,afterSeal;
        public readonly string departureNotice;
        public readonly IReadOnlyList<MapPoint> Points;
        public readonly int Room, Bandages, Doses, Patient;
        public readonly bool CanSearch, CanRescue, Carrying;
        public readonly string Title, PatientName;
        public readonly IReadOnlyDictionary<int,string> RoomNames;
        public readonly IReadOnlyList<(int id,string name,int hp,int infection,bool wrap,bool dose)> Party;
        public readonly IReadOnlyList<int> Exits;
        public readonly IReadOnlyList<(int id,string name,int infection)> AtRisk;

        public MapFrame(MapDetails details,int room, int bandages, int doses, int patient, bool canSearch,
            bool canRescue, bool carrying, IEnumerable<int> exits,
            IEnumerable<(int id,string name,int infection)> atRisk,
            string title,string patientName,IDictionary<int,string> roomNames,
            IEnumerable<(int id,string name,int hp,int infection,bool wrap,bool dose)> party,int? entryFrom=null,
            IEnumerable<MapPoint> points=null,string departureNotice=null,int? beforeSeal=null,int? afterSeal=null)
        {
            Details=details;
            this.entryFrom=entryFrom;
            Points=new List<MapPoint>(points??Array.Empty<MapPoint>()).AsReadOnly();
            this.departureNotice=departureNotice;
            this.beforeSeal=beforeSeal;this.afterSeal=afterSeal;
            Title=title;
            PatientName=patientName;
            RoomNames=new System.Collections.ObjectModel.ReadOnlyDictionary<int,string>(new Dictionary<int,string>(roomNames));
            Party=new List<(int,string,int,int,bool,bool)>(party).AsReadOnly();
            Room=room;
            Bandages=bandages;
            Doses=doses;
            Patient=patient;
            CanSearch=canSearch;
            CanRescue=canRescue;
            Carrying=carrying;
            Exits=new List<int>(exits).AsReadOnly();
            AtRisk=new List<(int,string,int)>(atRisk).AsReadOnly();
        }
    }

    public interface IMapView
    {
        void Render(MapFrame state, IMapInput input, SaveOutcome save);
        void Confirm(Reply reason, int target, IConfirmation confirmation);
        void LeaveMap(SaveOutcome save);
        void Detach();
    }
}
