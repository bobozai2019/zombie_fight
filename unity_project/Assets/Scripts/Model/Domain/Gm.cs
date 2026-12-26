using System;
using System.Collections.Generic;

namespace Expedition
{
    public enum GmAction { AddMember, SetResources, Heal, ReturnCamp, Backup, Restore }
    public class GmRequest
    {
        internal GmRequest() {}
        internal string commandId,runId,sessionId;
        internal int expectedRevision;
        public GmAction action;
        public Job job;
        public int food, ammo, bandages, points;
    }

    public partial class Session
    {
        SaveGame memoryBackup;
        internal Func<bool> hasBackup;
        internal Action<SaveGame> saveBackup;
        internal Func<SaveGame> loadBackup;
        string gmSessionId=Guid.NewGuid().ToString("N");
        public bool RecoveryOnly { get; internal set; }
        public bool ReadOnly { get; internal set; }
        public GmRequest NewGmRequest(GmAction action) => new() {
            commandId=Guid.NewGuid().ToString("N"), runId=state.RunId, sessionId=gmSessionId,
            expectedRevision=state.revision, action=action
        };
        public bool CanRestoreGm => hasBackup?.Invoke() ?? memoryBackup!=null;
        bool TryReadGm(out SaveGame saved, out string problem)
        {
            saved=null;
            problem="";
            if(!CanRestoreGm) return false;
            try
            {
                saved=loadBackup!=null ? loadBackup() : Copy(memoryBackup);
                if(RecoveryOnly || saved.campaignId==state.campaignId) return true;
                problem="备份属于另一存档";
            }
            catch(Exception) { problem="备份无法读取"; }
            return false;
        }
        public bool CanReadGmBackup=>TryReadGm(out _,out _);
        public string GmBackupInfo
        {
            get
            {
                if(!TryReadGm(out var s,out string problem)) return problem;
                return $"档案 {s.campaignId.Substring(0,Math.Min(8,s.campaignId.Length))} · 进度 {s.revision}";
            }
        }

        static void RecoverMember(Member m)
        {
            if(m==null || m.hp<=0 || m.hostile) return;
            m.hp=m.maxHp;
            m.guard=m.maxGuard;
            m.infection=0;
            m.infected=false;
        }

        public string ApplyGm(GmRequest request)
        {
            const string writeError="失败：无法写入存档，进度未改变";
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            if(!RecoveryOnly || request?.action!=GmAction.Restore)return "失败：正式版仅允许损坏存档恢复";
#endif
            if(request==null) return "失败：无效操作";
            if(ReadOnly) return "失败："+Notice;
            if(request.sessionId!=gmSessionId || request.expectedRevision!=state.revision ||
                request.runId!=state.RunId || state.processed.Contains(request.commandId))
                return "失败：操作已过期，请重新打开面板";
            if(RecoveryOnly && request.action!=GmAction.Restore) return "失败：请先恢复备份";
            var next=Snapshot;
            var camp=next.camp;
            var events=new List<string>();
            switch(request.action)
            {
                case GmAction.Backup:
                    try
                    {
                        if(saveBackup!=null) saveBackup(next);
                        else if(persist==null) memoryBackup=next;
                        else return writeError;
                        return saveBackup==null?"已备份本次编辑器运行进度":"已保存独立 GM 备份";
                    }
                    catch(Exception) { return "失败：备份未写入，请检查存档目录"; }
                case GmAction.Restore:
                    if(!CanRestoreGm) return "失败：没有可恢复的备份";
                    if(!TryReadGm(out next,out var error)) return "失败："+error;
                    if(persist!=null && !persist(next)) return writeError;
                    state=next;
                    RecoveryOnly=false;
                    gmSessionId=Guid.NewGuid().ToString("N");
                    return "已恢复 GM 备份";
                case GmAction.AddMember:
                    if(next.phase!=Phase.Camp) return "失败：请先返回安全区";
                    if(camp.roster.Count>=camp.Capacity) return "失败：名册已满";
                    if(!Enum.IsDefined(typeof(Job),request.job)) return "失败：职业无效";
                    Recruit(next,request.job,events);
                    break;
                case GmAction.SetResources:
                    if(next.phase!=Phase.Camp) return "失败：请先返回安全区";
                    bool Invalid(int amount,int old)=>amount<0 || (amount>99999 && amount!=old);
                    if(Invalid(request.points,camp.points)||Invalid(request.food,camp.food)||
                       Invalid(request.ammo,camp.ammo)||Invalid(request.bandages,camp.bandages))
                        return "失败：资源数量应在 0 至 99999 之间";
                    camp.points=request.points;
                    camp.food=request.food;
                    camp.ammo=request.ammo;
                    camp.bandages=request.bandages;
                    events.Add("建设点和仓库物资已更新");
                    break;
                case GmAction.Heal:
                    if(next.phase==Phase.Failed) return "失败：队伍已覆没";
                    foreach(var member in camp.roster) RecoverMember(member);
                    // Unity serializes the roster and battle copies separately.
                    if(next.phase==Phase.Battle)
                        foreach(var fighter in next.activeRun.battle.fighters)
                            if(!fighter.Enemy) RecoverMember(fighter.unit);
                    events.Add("存活队员已恢复生命和招架，感染已清除");
                    break;
                case GmAction.ReturnCamp:
                    if(next.phase==Phase.Camp) return "失败：已在安全区";
                    bool lost=next.phase==Phase.Failed;
                    if(next.phase==Phase.Battle)
                    {
                        // Register surviving turned squad members before discarding the encounter.
                        next.phase=Phase.Failed;
                        Losses(next);
                    }
                    Settle(next,events,lost,true);
                    break;
                default: return "失败：无效操作";
            }
            return Commit(next,request.commandId) ? string.Join("  ",events) : writeError;
        }
    }
}
