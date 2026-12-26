using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Expedition.Hospital
{
    // The old campaign and validation examples never share this save file.
    public sealed class HospitalStore : Controllers.IProgressStore
    {
        readonly string path;
        [Serializable] public sealed class Book : Controllers.HospitalBook { }
        public Book data;
        public string notice="";
        public bool readOnly;
        public HospitalStore(string folder)
        {
            path=Path.Combine(folder,"hospital-v3.json");
            data=new Book{normal=HospitalCampaign.Fresh()};
            bool legacy=!File.Exists(path)&&!File.Exists(path+".bak");
            var source=legacy?Path.Combine(folder,"hospital-v2.json"):path;
            if(!File.Exists(source)&&!File.Exists(source+".bak"))return;
            if(Load(source,legacy))return;
            if(Load(source+".bak",legacy)){
                if(legacy){notice="已从旧版备份恢复，原文件保留。";return;}
                notice="本次从备份恢复，损坏的原档将保留为 .invalid 文件。";
                try{if(File.Exists(path))File.Move(path,path+"."+DateTime.UtcNow.Ticks+".invalid");}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){readOnly=true;}
            }else{readOnly=true;notice="无法读取存档及备份。当前只读，未覆盖本地数据。";}
        }
        static bool Valid(HospitalCampaign g,bool hard,bool legacy)
        {
            if(g==null||g.version!=(legacy?2:3)||g.hard!=hard||g.seats?.Length!=4||
               !Enum.IsDefined(typeof(ScreenState),g.state)||g.roster==null||
               g.roster.Any(u=>u==null||u.id<=0||u.job<0||u.job>3)||
               g.roster.Select(u=>u.id).Distinct().Count()!=g.roster.Count||
               g.seats.Any(id=>id!=0&&g.Find(id)==null)||
               (g.staff!=0&&g.Find(g.staff)?.job!=2))return false;
            if(g.AtCamp)return !hard;
            var t=g.trip;
            if(t?.sites?.Count!=g.Layout.Length||!HospitalRules.ValidRate(t.rate)||t.at<0||t.at>=t.sites.Count||
               t.sites.Any(s=>s?.fight?.foes==null||s.fight.pending==null||s.fight.order==null)||
               t.party==null||t.party.Any(u=>u==null||u.inf<0||u.inf>100||!u.dead&&u.inf==100||u.id<=0||u.job<0||u.job>3)||
               t.party.Select(u=>u.id).Distinct().Count()!=t.party.Count||
               g.Crew.Any(u=>g.Find(u.id)==null)||
               (hard&&!t.party.Any(u=>u.escort&&u.id==t.patient)))return false;
            if(g.state==ScreenState.Report)return true;
            if(!g.Crew.Any())return false;
            return g.state!=ScreenState.Combat||g.Battle.window||
                   (g.Current!=null&&!g.Current.escort);
        }
        bool Load(string file,bool legacy)
        {
            try{
                if(!File.Exists(file))return false;
                var text=File.ReadAllText(file);
                var obj=JsonUtility.FromJson<Book>(text);
                if(!Valid(obj?.normal,false,legacy)||
                    !HospitalRules.ValidRate(obj.normalRate)||!HospitalRules.ValidRate(obj.hardRate))return false;
                // JsonUtility materializes the unused inline challenge as an empty campaign.
                var c=obj.isolation;
                if(c!=null&&!c.hard&&c.attempt==0&&c.AtCamp&&c.nextId==0)obj.isolation=null;
                else if(c!=null&&!Valid(c,true,legacy))return false;
                if(!legacy){
                    int sites=(obj.normal.trip?.sites?.Count??0)+(obj.isolation?.trip?.sites?.Count??0);
                    foreach(string field in new[]{"pointRevision","inspectedIds","claimedIds"}){
                        string value=field=="pointRevision"?"1":"\\[";
                        if(System.Text.RegularExpressions.Regex.Matches(text,"\""+field+"\"\\s*:\\s*"+value).Count!=sites)return false;
                    }
                }
                if(!obj.normal.LoadPoints(legacy)||obj.isolation?.LoadPoints(legacy)==false)return false;
                obj.normal.UpgradeCombat();obj.isolation?.UpgradeCombat();
                obj.normal.PrepareCombat();obj.isolation?.PrepareCombat();
                data=obj;return true;
            }catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException){return false;}
        }
        public void Commit()=>Save();
        public Controllers.WriteStatus Save()
        {
            if(readOnly)return Controllers.WriteStatus.ReadOnly;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path+".new",JsonUtility.ToJson(data));
                if(File.Exists(path))File.Replace(path+".new",path,path+".bak");
                else File.Move(path+".new",path);
                notice="";
                return Controllers.WriteStatus.Written;
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
                notice="存档写入失败，请检查本机空间和目录权限。";
                return Controllers.WriteStatus.Failed;
            }
        }
    }
}
