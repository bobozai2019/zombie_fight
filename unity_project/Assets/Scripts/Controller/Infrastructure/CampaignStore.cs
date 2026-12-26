using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Expedition
{
    public static class CampaignStore
    {
        public static string Serialize(this Session session)=>JsonUtility.ToJson(session.Snapshot);
        [Serializable] class Envelope
        {
            public string payload, checksum;
        }

        static string Hash(string value)
        {
            using var sha=SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
        static SaveGame Read(string path)
        {
            var data=JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
            if (string.IsNullOrEmpty(data?.payload) || data.checksum!=Hash(data.payload))
                throw new InvalidDataException("存档校验失败");
            var s=JsonUtility.FromJson<SaveGame>(data.payload);
            if(s.schemaVersion!=1 || s.configVersion!="hospital-1") throw new NotSupportedException("存档版本不兼容");
            if(string.IsNullOrEmpty(s.campaignId) || s.camp?.roster==null || s.processed==null ||
                s.revision!=s.processed.Count || !Enum.IsDefined(typeof(Phase),s.phase) ||
                s.camp.roster.Any(m=>m==null || string.IsNullOrEmpty(m.id) || !Enum.IsDefined(typeof(Job),m.job)) ||
                s.camp.roster.Select(m=>m.id).Distinct().Count()!=s.camp.roster.Count)
                throw new InvalidDataException("存档结构异常");
            // M5 did not yet include freight or project collections.
            s.camp.projects??=new();
            s.camp.devices??=new();
            if(s.phase!=Phase.Camp)
            {
                var run=s.activeRun;
                if(run?.rooms==null || string.IsNullOrEmpty(run.id) || run.squad==null ||
                   run.rooms.Any(r=>r==null || string.IsNullOrEmpty(r.id) || r.x<0 || r.x>4 || r.y< -1 || r.y>3 ||
                       r.doors==null || r.doors.Any(id=>!run.rooms.Any(t=>t?.id==id))) ||
                   run.rooms.Select(r=>r.id).Distinct().Count()!=run.rooms.Count ||
                   run.rooms.Select(r=>(r.x,r.y)).Distinct().Count()!=run.rooms.Count ||
                   !run.rooms.Any(r=>r.id==run.position) || !run.rooms.Any(r=>r.id=="gate") ||
                   run.squad.Count<1 || run.squad.Count>4 || run.squad.Distinct().Count()!=run.squad.Count ||
                   run.squad.Any(id=>!s.camp.roster.Any(m=>m.id==id)))
                    throw new InvalidDataException("出勤存档异常");
                if(s.phase==Phase.Battle)
                {
                    var battle=run.battle;
                    if(battle?.fighters==null || battle.order==null || battle.cursor<0 ||
                       battle.fighters.Any(f=>f?.unit==null || string.IsNullOrEmpty(f.id) || f.id!=f.unit.id ||
                           f.unit.slot<1 || f.unit.slot>4 || (!f.Enemy && (!run.squad.Contains(f.id) || f.extra))) ||
                       battle.fighters.Select(f=>f.id).Distinct().Count()!=battle.fighters.Count ||
                       battle.fighters.Where(f=>f.Alive).GroupBy(f=>(f.Enemy,f.extra,f.unit.slot)).Any(g=>g.Count()>1) ||
                       battle.Lost || battle.Won || battle.order.Distinct().Count()!=battle.order.Count ||
                       battle.order.Any(id=>battle.Find(id)==null) || battle.Actor?.Alive!=true)
                        throw new InvalidDataException("战斗存档异常");
                }
                s.activeRun.freight??=new();
                if(string.IsNullOrEmpty(s.activeRun.specialName) && s.activeRun.mission=="sample")
                    s.activeRun.specialName="医疗样本";
            }
            return s;
        }
        static FileStream Acquire(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            return new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        static string Stamp(string path)=>File.Exists(path)?Hash(File.ReadAllText(path)):null;
        static string OptionalStamp(string path)
        {
            try { return Stamp(path); }
            catch(IOException) { return "unreadable"; }
            catch(UnauthorizedAccessException) { return "unreadable"; }
        }
        static void Write(string path,SaveGame next,string backup)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string tmp=path+".tmp";
            string json=JsonUtility.ToJson(next);
            string text=JsonUtility.ToJson(new Envelope{payload=json,checksum=Hash(json)});
            using (var stream=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None))
            {
                var bytes=Encoding.UTF8.GetBytes(text);
                stream.Write(bytes,0,bytes.Length);
                stream.Flush(true);
            }
            if(Read(tmp).revision!=next.revision) throw new InvalidDataException();
            if(File.Exists(path)) File.Replace(tmp,path,backup);
            else File.Move(tmp,path);
        }

        #if UNITY_EDITOR
        public static bool FixedFixture;
        #endif
        public static Session Open(string path=null)
        {
            var initial=SaveGame.Create(Guid.NewGuid().ToString("N"));
            #if UNITY_EDITOR
            initial.fixedFixture=FixedFixture;
            #endif
            if (Application.isEditor && path==null) return new Session(initial);
            if(path==null)
            {
                var profile=Path.Combine(Application.dataPath,"..","profile.txt");
                string file="campaign.json";
                try
                {
                    if(File.Exists(profile))
                    {
                        if(!int.TryParse(File.ReadAllText(profile).Trim(),out int slot) || slot<1 || slot>999999)
                            throw new InvalidDataException("profile.txt 需要 1 到 999999 的存档号");
                        file=$"campaign-{slot}.json";
                    }
                }
                catch(Exception ex)
                {
                    return Session.Locked(initial,ex.Message);
                }
                path=Path.Combine(Application.persistentDataPath,"Expedition",file);
            }
            string backup=path+".bak";
            string gm=path+".gm";
            try
            {
                using var gate=Acquire(path);
                return OpenSlot(path,backup,gm,initial);
            }
            catch(Exception)
            {
                return Session.Locked(initial,"存档正被使用或无法读取，请重新打开游戏");
            }
        }

        static Session OpenSlot(string path,string backup,string gm,SaveGame initial)
        {
            string notice="";
            bool recovered=false, locked=false, incompatible=false;
            var mainStamp=Stamp(path);
            var backupStamp=OptionalStamp(backup);
            var gmStamp=OptionalStamp(gm);
            if(File.Exists(path) || File.Exists(backup))
            {
                try { initial=Read(path); }
                catch(NotSupportedException e) { notice=e.Message+"，已保护旧档"; locked=incompatible=true; }
                catch(Exception)
                {
                    try
                    {
                        initial=Read(backup);
                        recovered=true;
                        notice="主存档不可用，已恢复上一次备份";
                    }
                    catch(NotSupportedException e) { notice=e.Message+"，已保护原备份"; locked=incompatible=true; }
                    catch(Exception) { notice="无法恢复存档，已停止写入，请检查存档目录"; locked=true; }
                }
            }
            bool recoveryOnly=false;
            if(!incompatible && gmStamp!=null && (locked || (mainStamp==null && backupStamp==null)))
            {
                try
                {
                    Read(gm);
                    recoveryOnly=true;
                    locked=false;
                    notice="主档和自动备份不可用，请打开 GM 恢复独立备份";
                }
                catch(Exception) { locked=true;notice="存档无法恢复，已停止写入"; }
            }
            Session session=null;
            void CheckSlot(bool includeGm)
            {
                if(mainStamp!=Stamp(path) || (recovered || session.RecoveryOnly) && backupStamp!=Stamp(backup) ||
                   includeGm && gmStamp!=Stamp(gm))
                    throw new IOException("存档已在其他窗口改变，请重新打开游戏");
            }
            SaveGame LoadBackup(){
                using var gate=Acquire(path);
                CheckSlot(true);
                return Read(gm);
            }
            void SaveBackup(SaveGame current){
                if(locked) throw new InvalidOperationException();
                using var gate=Acquire(path);
                CheckSlot(true);
                // Persist the fresh campaign ID even when backup is the first operation.
                if(mainStamp==null && !recovered)
                {
                    Write(path,current,null);
                    mainStamp=Stamp(path);
                }
                Write(gm,current,null);
                gmStamp=Stamp(gm);
            }
            string Persist(SaveGame next){
                try
                {
                    using var gate=Acquire(path);
                    CheckSlot(session.RecoveryOnly);
                    string previous=session.RecoveryOnly ? path+".damaged-"+Guid.NewGuid().ToString("N") :
                        recovered ? null : backup;
                    Write(path,next,previous);
                    mainStamp=Stamp(path);
                    recovered=false;
                    return "";
                }
                catch(Exception e)
                {
                    return "存档写入失败，本次操作未生效。"+e.Message;
                }
            }
            session=Session.Open(initial,notice,locked,recoveryOnly,
                ()=>!locked && File.Exists(gm),LoadBackup,SaveBackup,Persist);
            return session;
        }
    }
}





