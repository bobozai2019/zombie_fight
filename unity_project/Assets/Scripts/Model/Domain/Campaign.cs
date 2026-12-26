using System;
using System.Linq;
using System.Collections.Generic;

namespace Expedition
{
    public enum Phase { Camp, Explore, Battle, Return, Failed }
    public enum Job { 战士, 爆破手, 护士, 狙击手 }

    [Serializable] public class Member
    {
        internal Member Detached()
        {
            var copy=(Member)MemberwiseClone();
            copy.equipment=new(equipment);
            return copy;
        }
        public string id;
        public Job job;
        public int number;
        // One-based visual identity within the profession. Zero denotes an old
        // save or a new recruit. Never derive an assigned uniform from active slots.
        public int uniform;
        public int TravelLook => uniform==2 && (int)job<2 ? (int)job+4 : (int)job;
        public string Name => "队员 "+number.ToString("D2");
        public string BoundKit => id+"-starter";
        public string Nameplate => id+"-tag";
        public int level = 1, experience, hp, maxHp, guard, maxGuard, speed, agility, infection, slot, charges;
        public bool infected, hostile;
        public List<string> equipment = new();
    }

    [Serializable] public class Camp
    {
        internal Camp Detached()
        {
            var copy=(Camp)MemberwiseClone();
            copy.roster=roster?.ConvertAll(item=>item?.Detached());
            copy.projects=new(projects);
            copy.devices=new(devices);
            copy.controlPreview=controlPreview?.Detached();
            copy.preview=preview?.Detached();
            copy.equipment=new(equipment);
            copy.legacy=legacy?.ConvertAll(item=>item?.Detached());
            return copy;
        }
        public List<Member> roster = new();
        public void AssignUniforms()
        {
            // Keep the old roster order on migration, including allies already
            // lost during a run. A replacement may reuse a vacated uniform.
            foreach(var m in roster){
                // A cloned recruit can arrive with the original's uniform.
                if(m.uniform>0 && roster.Find(a=>a.job==m.job&&a.uniform==m.uniform)==m)continue;
                int next=1;
                while(roster.Exists(a=>a.job==m.job&&a.uniform==next))next++;
                m.uniform=next;
            }
        }
        public int stock, points, hospitalWins, food, ammo, bandages, recruits;
        public bool clinicUpgraded,recruitUpgraded,trainingUpgraded,intelUpgraded;
        public List<string> projects=new(), devices=new();
        public bool ProjectsOpen=>clinicUpgraded && trainingUpgraded && intelUpgraded && recruitUpgraded;
        public int controlWins;
        public Run controlPreview;
        public int Capacity=>projects?.Contains("dorm")==true?10:recruitUpgraded?8:6;
        public string candidate;
        public Run preview;
        public List<string> equipment=new();
        public List<Legacy> legacy=new();
    }

    [Serializable] public class Room
    {
        internal Room Detached()
        {
            var copy=(Room)MemberwiseClone();
            copy.relics=new(relics);
            copy.doors=new(doors);
            return copy;
        }
        public string id, label, legacyId, legacyName;
        public int legacySlot;
        public Job legacyJob;
        public List<string> relics=new();
        public int x, y;
        public List<string> doors = new();
        public bool cleared, searched, visited, lootChecked;
        public bool hidden, locked, clue, scouted, giant, enhanced, corridor;
        public int firstDepth, rewardRoll, buffRoll;
        public int enemies, food, ammo, bandages;
    }

    [Serializable] public partial class Run
    {
        internal Run Detached()
        {
            var copy=(Run)MemberwiseClone();
            copy.squad=new(squad);
            copy.rooms=rooms?.ConvertAll(item=>item?.Detached());
            copy.carried=new(carried);
            copy.battle=battle?.Detached();
            copy.freight=freight?.ConvertAll(item=>item?.Detached());
            return copy;
        }
        public string id, area = "hospital", mission = "sample", position = "gate";
        public int seed, draws, doses;
        public uint rng;
        public List<string> squad = new();
        public List<Room> rooms = new();
        public bool hasSample, fixedFixture, abandoned;
        public List<string> carried=new();
        public int food, ammo, bandages, depth;
        public string previous, sealedFrom;
        public Battle battle;
        public int Roll(int limit)
        {
            if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
            rng = unchecked(1664525u * rng + 1013904223u);
            draws++;
            return (int)(((ulong)rng * (uint)limit) >> 32);
        }
    }

    [Serializable] public class SaveGame
    {
        internal SaveGame Detached()
        {
            var copy=(SaveGame)MemberwiseClone();
            copy.camp=camp?.Detached();
            copy.activeRun=activeRun?.Detached();
            copy.processed=new(processed);
            copy.commandDigests=commandDigests==null?new():new(commandDigests);
            copy.receipts=receipts?.ConvertAll(item=>item?.Detached());
            copy.settled=new(settled);
            return copy;
        }
        public bool fixedFixture;
        public string lastReceipt;
        public int schemaVersion = 1, revision, runs;
        public string campaignId, configVersion = "hospital-1";
        public Camp camp = new();
        public Phase phase;
        public Run activeRun;
        public List<string> processed = new();
        public List<string> commandDigests = new();
        public List<Receipt> receipts=new();
        public List<string> settled = new();
        public string RunId => phase == Phase.Camp ? "" : activeRun.id;
        public static SaveGame Create(string id)
        {
            var team=Rules.FirstTeam(id);
            foreach(var member in team) member.equipment.Add(member.Nameplate);
            return new SaveGame {campaignId=id,camp=new Camp {roster=team}};
        }
    }

    public enum ActionType { StartRun, UseDose, Act, ResolveAssist, Travel, Search, Bandage, ReturnCamp, MapSkill, Upgrade, Recruit, AcceptCandidate, DeclineCandidate, Pickup, Abandon, BuildProject, UseSupply }
    public class Command
    {
        public string commandId, runId, target;
        public int expectedRevision, doses, fromStock, food, ammo, bandages;
        public Job job;
        public ActionType type;
        public string actorId, helperId, hitId, secondTarget;
        public Move move;
        public string area,mission;
        public bool confirmed,extraBandage;
        public string[] squad;

        internal string Digest()
        {
            using var bytes=new System.IO.MemoryStream();
            using var writer=new System.IO.BinaryWriter(bytes);
            void Text(string text){writer.Write(text!=null);if(text!=null)writer.Write(text);}
            Text(runId);Text(target);Text(actorId);Text(helperId);Text(hitId);Text(secondTarget);
            Text(area);Text(mission);
            writer.Write(expectedRevision);writer.Write(doses);writer.Write(fromStock);
            writer.Write(food);writer.Write(ammo);writer.Write(bandages);
            writer.Write((int)job);writer.Write((int)type);writer.Write((int)move);
            writer.Write(confirmed);writer.Write(extraBandage);
            writer.Write(squad?.Length??-1);
            if(squad!=null)foreach(var id in squad)Text(id);
            writer.Flush();
            using var sha=System.Security.Cryptography.SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(bytes.ToArray()));
        }
    }
    public record ResultData
    {
        public bool accepted;
        public int revision;
        public SaveGame snapshot;
        public string[] events;
        public string errorCode;
    }

    public partial class Session
    {
        SaveGame state;
        readonly Func<int> seedSource;
        internal Func<SaveGame,bool> persist;
        public string Notice { get; internal set; }

        public Session(SaveGame initial, Func<int> seedSource = null)
        {
            state = Copy(initial);
            state.camp.AssignUniforms();
            // JsonUtility restores battle units as separate copies of members.
            if(state.activeRun?.battle?.fighters!=null)
                foreach(var f in state.activeRun.battle.fighters){
                    var origin=state.camp.roster.Find(m=>m.id==f.id);
                    if(origin!=null&&f.unit!=null)f.unit.uniform=origin.uniform;
                }
            // M5 saves predate the second region. Keep its forecast stable across reloads.
            if (state.phase==Phase.Camp && state.camp.intelUpgraded && !state.fixedFixture &&
                !(state.camp.controlPreview?.rooms?.Count>=15))
                state.camp.controlPreview=CreateRun(state,unchecked(state.revision*397 ^ 217),"control");
            this.seedSource = seedSource ?? (() => Guid.NewGuid().GetHashCode());
        }
        static SaveGame Copy(SaveGame value) => value.Detached();
        public SaveGame Snapshot => Copy(state);
        public static Session Locked(SaveGame initial,string reason) =>
            new Session(initial){Notice=reason,ReadOnly=true,persist=_=>false};

        public static Session Open(SaveGame initial,string notice,bool locked,bool recoveryOnly,
            Func<bool> hasBackup,Func<SaveGame> loadBackup,Action<SaveGame> saveBackup,
            Func<SaveGame,string> write)
        {
            var session=new Session(initial){
                Notice=notice,ReadOnly=locked,RecoveryOnly=recoveryOnly,
                hasBackup=hasBackup,loadBackup=loadBackup,saveBackup=saveBackup
            };
            session.persist=next=>{
                if(locked)return false;
                session.Notice=write(next);
                return string.IsNullOrEmpty(session.Notice);
            };
            return session;
        }

        public ResultData Execute(Command c)
        {
            ResultData Reply(string error, params string[] events) => new() {
                accepted = error == null, revision = state.revision, snapshot = Snapshot, events = events, errorCode = error
            };
            if (string.IsNullOrWhiteSpace(c?.commandId)) return Reply("InvalidTarget");
            if (RecoveryOnly) return Reply("SaveFailed");
            int index=state.processed.IndexOf(c.commandId);
            if(index>=0)
            {
                // Older saves contain only IDs. Never execute an already committed ID.
                string digest=index<state.commandDigests.Count?state.commandDigests[index]:null;
                return Reply(string.IsNullOrEmpty(digest)||digest==c.Digest()?null:"CommandMismatch");
            }
            if (c.expectedRevision != state.revision) return Reply("StaleRevision");
            if ((c.runId ?? "") != state.RunId) return Reply("InvalidTarget");
            var next = Snapshot;
            var events = new List<string>();
            var error = Apply(next, c, events);
            if (error != null) return Reply(error);
            if (!Commit(next,c.commandId,c.Digest())) return Reply("SaveFailed");
            return Reply(null, events.ToArray());
        }

        bool Commit(SaveGame next,string commandId,string digest="gm")
        {
            next.camp.AssignUniforms();
            if(next.phase==Phase.Camp && next.camp.intelUpgraded && !next.fixedFixture &&
               !(next.camp.preview?.rooms?.Count>=15)) next.camp.preview=CreateRun(next,seedSource());
            if(next.phase==Phase.Camp && next.camp.intelUpgraded && !next.fixedFixture &&
               !(next.camp.controlPreview?.rooms?.Count>=15)) next.camp.controlPreview=CreateRun(next,seedSource(),"control");
            next.revision++;
            while(next.commandDigests.Count<next.processed.Count)next.commandDigests.Add("");
            next.commandDigests.Add(digest);
            next.processed.Add(commandId);
            if (persist!=null && !persist(next)) return false;
            state = next;
            return true;
        }

        static Run CreateRun(SaveGame s,int seed,string area="hospital")
        {
            var run=new Run {area=area,id=s.campaignId+"-R"+(s.runs+1), seed=seed,rng=unchecked((uint)seed), fixedFixture=s.fixedFixture};
            if(s.fixedFixture)
            {
                run.rooms=Rules.Hospital();
                PrepareRooms(run);
            }
            else
            {
                for(int warm=0;warm<5;warm++) run.Roll(100);
                run.rooms=Layout.Generate(run,area=="control"?s.camp.controlWins:s.camp.hospitalWins,area=="control"?80:30);
                PlaceLegacy(s.camp,run);
            }
            return run;
        }

        string Apply(SaveGame s, Command c, List<string> events)
        {
            var camp = s.camp;
            switch (c.type)
            {
                case ActionType.BuildProject:
                    if(s.phase!=Phase.Camp) return "WrongPhase";
                    return BuildProject(camp,c.target,events);
                case ActionType.Upgrade:
                case ActionType.Recruit:
                case ActionType.AcceptCandidate:
                case ActionType.DeclineCandidate:
                    return CampAction(s,c,events);
                case ActionType.StartRun:
                    if (s.phase != Phase.Camp) return "WrongPhase";
                    if (c.squad == null || c.squad.Length != 4) return "InvalidTarget";
                    var ids = c.squad.Where(id => !string.IsNullOrEmpty(id)).ToList();
                    if (ids.Count == 0 || ids.Distinct().Count() != ids.Count ||
                        ids.Any(id => !camp.roster.Any(m => m.id == id && m.hp > 0 && !m.hostile)))
                        return "InvalidTarget";
                    if (c.doses < 0 || c.fromStock < 0 || c.doses > (camp.clinicUpgraded ? 5 : 2)
                        || c.fromStock > camp.stock || c.fromStock > 5 - c.doses) return "InsufficientStock";
                    if(c.food<0 || c.ammo<0 || c.bandages<0 || c.food>camp.food || c.ammo>camp.ammo || c.bandages>camp.bandages)
                        return "InsufficientStock";
                    camp.stock -= c.fromStock;
                    camp.food-=c.food;
                    camp.ammo-=c.ammo;
                    camp.bandages-=c.bandages;
                    camp.candidate="";
                    foreach (var m in camp.roster) m.slot = Array.IndexOf(c.squad, m.id) + 1;
                    foreach (var member in camp.roster) member.charges=member.slot>0?1:0;
                    string area=string.IsNullOrEmpty(c.area)?"hospital":c.area;
                    if(area!="hospital" && area!="control") return "InvalidTarget";
                    var preview=area=="hospital"?camp.preview:camp.controlPreview;
                    s.activeRun=!s.fixedFixture && preview?.rooms?.Count>=15 ? preview : CreateRun(s,seedSource(),area);
                    s.activeRun.id=s.campaignId+"-R"+(s.runs+1);
                    var run=s.activeRun;
                    s.runs++;
                    run.squad=ids;
                    run.doses=c.doses+c.fromStock;
                    run.food=c.food;
                    run.ammo=c.ammo;
                    run.bandages=c.bandages;
                    if(area=="hospital") camp.preview=null;
                    else camp.controlPreview=null;
                    var issue=AssignOrder(s,c);
                    if(issue!=null) return issue;
                    s.phase = Phase.Explore;
                    events.Add("已抵达院门");
                    return null;
                case ActionType.Abandon:
                case ActionType.UseSupply:
                case ActionType.Pickup:
                case ActionType.MapSkill:
                case ActionType.Travel:
                case ActionType.Search:
                case ActionType.Bandage:
                case ActionType.ReturnCamp:
                    return Explore(s,c,events);
                case ActionType.Act:
                case ActionType.ResolveAssist:
                    if (s.phase != Phase.Battle) return "WrongPhase";
                    var result=s.activeRun.battle.Step(s,c,events);
                    if(result==null)
                    {
                        Losses(s);
                        if(s.phase!=Phase.Battle) AfterBattle(s,events);
                    }
                    return result;
                case ActionType.UseDose:
                    if (s.phase == Phase.Battle)
                    {
                        var actor = s.activeRun.battle.Actor;
                        if (actor == null || actor.Enemy || actor.id != c.target) return "WrongPhase";
                    }
                    else if (s.phase != Phase.Explore && s.phase != Phase.Return) return "WrongPhase";
                    var target = camp.roster.Find(m => m.id == c.target);
                    if (target == null || !s.activeRun.squad.Contains(c.target) || target.hostile ||
                        target.hp <= 0 || target.infection < 1 || target.infection >= 100) return "InvalidTarget";
                    if (s.activeRun.doses <= 0) return "InsufficientStock";
                    s.activeRun.doses--;
                    target.infection = Math.Max(0, target.infection - 10);
                    target.infected = true;
                    if (s.phase == Phase.Battle) s.activeRun.battle.Actor.unit = target;
                    events.Add($"{target.job} 使用抑制剂，感染 {target.infection}%");
                    return null;
                default: return "InvalidTarget";
            }
        }
    }
}













