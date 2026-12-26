using Expedition.Contracts;
using System;
using System.Linq;
using UnityEngine;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector
    {
        static string Post(CampFrame c,CampMember u)
        {
            int i=Array.IndexOf(c.seats.ToArray(),u.id);
            return u.injured?"重伤":u.id==c.staff?"驻岗":i<0?"待命":(i+1)+" 位";
        }
        void CampPage()
        {
            Header(sample?"验证局 · 安全区":"安全区  /  医院行动",$"成功 {camp.wins} 次    名册 {camp.roster.Count} 人    绷带 {camp.bandages}    药材 {camp.kits}");
            Label(page,"出勤编队",34,94,200,42,27,TextColor,TextAnchor.MiddleLeft,true);
            Label(page,"护卫按加入先后结算，攻击不限位置",232,99,570,38,17,Dim);
            Btn(page,"返回集合室  Tab",838,94,204,44,()=>SetBrief(false));
            Btn(page,"名册与补员",1054,94,194,44,()=>Roster(-1));
            for(int i=0;i<4;i++){
                int slot=i;
                var p=Box(page,30+i*306,150,298,208);
                var u=camp.Find(camp.seats[i]);
                Label(p,"0"+(i+1)+"  /  "+"出勤",14,6,146,32,16,Gold);
                if(u!=null){
                    Portrait(p,u.job,12,44,86);
                    Label(p,u.name,110,37,166,37,24,TextColor,TextAnchor.MiddleLeft,true);
                    Label(p,u.Role+"   Lv."+u.level,110,72,172,30,17,Mint);
                    Health(p,u.hp,u.max,110,107,164);Label(p,$"{u.hp} / {u.max} HP",110,118,166,26,15);
                    Btn(p,"技能",196,6,92,34,()=>Abilities(u),false,true,15);
                }else Label(p,"空位",30,52,220,72,24,Dim,TextAnchor.MiddleCenter);
                Btn(p,u==null?"选择队员":"换人 / 调位",14,150,270,46,()=>Roster(slot));
            }
            var clinic=Box(page,30,376,590,261,true);
            Label(clinic,camp.ward?"病房  /  已启用":"病房  /  待建设",26,21,366,44,22,Gold,TextAnchor.MiddleLeft,true);
            Label(clinic,camp.device?"已带回诊疗设备":"缺少设备 · 在检验科清场自动取得",28,70,530,34,18,camp.device?Mint:TextColor);
            Label(clinic,camp.NurseShortage?"缺护士 · 可在名册与补员免费补招":camp.trained?"护士站医护已救回":"需救回护士站医护 · 首次出勤可前往",28,106,530,34,18,camp.trained?Mint:TextColor);
            Label(clinic,camp.staff>0?"驻岗  "+camp.Find(camp.staff).name+" · 首名重伤者少用 1 卷绷带":"安排未出勤的护士驻岗，建房消耗 2 卷绷带",28,142,530,34,17,Dim);
            Btn(clinic,"安排驻岗",24,187,192,48,Station);
            if(camp.ward)Btn(clinic,"治疗伤员  /  "+camp.roster.Count(u=>u.injured),228,187,338,48,()=>Roster(-2),true,camp.roster.Any(u=>u.injured));
            else Btn(clinic,"建成病房  ·  绷带 ×2",228,187,338,48,()=>{CampCommand(CampAction.BuildWard);},true,camp.CanBuild);
            var trip=Box(page,638,376,610,261);
            Label(trip,"废弃医院",24,14,256,46,25,TextColor,TextAnchor.MiddleLeft,true);
            Label(trip,"每步 +"+session.NormalRate+"%    抑制剂 ×5",300,18,286,38,18,Gold,TextAnchor.MiddleRight);
            Label(trip,"带回"+(camp.device?"补给药箱，获得 2 份药材":"诊疗设备，解锁病房建设")+"。有余力再救人。",24,66,560,42);
            Label(trip,camp.wins>=2?"器械室已开放":"再成功 "+(2-camp.wins)+" 次开放器械室",24,109,550,32,17,Mint);
            Btn(trip,session.CanResumeIsolation?"继续隔离病区":"高难 · 隔离病区",
                22,170,226,60,()=>High());
            Btn(trip,"出发去医院",260,170,326,60,DepartHospital,true,camp.seats.Any(id=>id>0),22);
            Label(page,camp.message,34,653,1200,44,18,Mint);
        }
        void Roster(int slot,int n=0)
        {
            bool clinic=slot==-2;
            var available=camp.roster.Where(u=>!clinic||u.injured).ToList();
            n=Math.Min(n,Math.Max(0,(available.Count-1)/6));
            var p=Sheet(clinic?$"病房  /  重伤 {available.Count} 人     绷带 {camp.bandages}    药材 {camp.kits}":
                slot<0?"安全区名册  /  补员与治疗":$"安排第 {slot+1} 位  /  选择已出勤的人可交换站位",960,652);
            var list=available.Skip(n*6).Take(6).ToArray();
            if(clinic&&list.Length==0)Label(p,"伤员均已康复。可以返回安全区调整出勤编队。",32,110,894,72,21,Mint);
            for(int i=0;i<list.Length;i++){
                var u=list[i];int y=88+i*66;
                Fill(p,26,y,908,62,"323649");Portrait(p,u.job,38,y+4,52);
                Label(p,u.name+"   "+u.Role+"   Lv."+u.level,104,y,312,62,19);
                Label(p,Post(camp,u),422,y,96,62,18,u.injured?Red:Mint);
                if(u.injured){
                    Btn(p,"绷带治疗 ×"+u.cost,526,y+8,190,46,()=>{CampCommand(CampAction.Treat,u.id);Roster(slot,n);},false,camp.ward&&camp.bandages>=u.cost);
                    Btn(p,"药材治疗 ×1",726,y+8,194,46,()=>{CampCommand(CampAction.TreatWithKit,u.id);Roster(slot,n);},false,camp.ward&&camp.kits>0);
                }else{
                    Btn(p,new[]{"换装 · 无","瞄具 命中+5%","甲片 上限+4"}[u.gear],524,y+8,194,46,()=>{
                        CampCommand(CampAction.ChangeGear,u.id);Roster(slot,n);
                    });
                    if(slot>=0)Btn(p,"编入队伍",726,y+8,194,46,()=>{CampCommand(CampAction.Assign,u.id,slot);},false,u.id!=camp.staff);
                    else Btn(p,"技能详情",726,y+8,194,46,()=>Abilities(u));
                }
            }
            Btn(p,"上一页",26,490,106,46,()=>Roster(slot,n-1),false,n>0);
            Btn(p,"下一页",140,490,106,46,()=>Roster(slot,n+1),false,available.Count>6*(n+1));
            if(clinic)return;
            if(slot>=0)Btn(p,"留空该位",730,490,200,46,()=>{CampCommand(CampAction.Assign,0,slot);});
            if(camp.NeedHelp){
                Label(p,"健康人员不足四人，可补员",28,556,256,52,17,Gold);
                for(int j=0;j<4;j++){int job=j;Btn(p,"招募 "+session.Roles[j].name,300+j*158,556,150,52,()=>{CampCommand(CampAction.Hire,job);Roster(slot,n);});}
            }else if(camp.NurseShortage){
                Label(p,"护士站已交接，可补招一名后备护士驻岗。",28,556,610,52,17,Gold);
                Btn(p,"免费补招护士",670,556,246,52,()=>{CampCommand(CampAction.Hire,2);Roster(slot,n);});
            }else Label(p,"可出勤人员充足。重伤者需要建好病房后治疗。",30,562,890,42,17,Dim);
        }
        void Abilities(CampMember u)
        {
            var rows=Enumerable.Range(0,SkillCount(u.job)).Select(i=>Skill(u.job,i)).Select(s=>
                $"{s.name}    {(s.FreeOnly?"自由":s.BoundOnly?"缠斗":"通用")}    {s.tip}  {s.Value}    冷却 {s.cooldown}").ToList();
            rows.Add("Lv.4  "+session.Roles[u.job].veteran);ListSheet(u.name+"  /  "+u.Role,rows.ToArray());
        }
        void Station()
        {
            var p=Sheet("驻岗医护  /  需先从出勤位撤下",760,510);
            int i=0;
            foreach(var u in camp.roster.Where(x=>x.job==2&&!x.injured&&!camp.seats.Contains(x.id)).Take(10)){
                Btn(p,u.name+"   Lv."+u.level,30+i%2*350,94+i/2*57,336,52,()=>{CampCommand(CampAction.Appoint,u.id);},u.id==camp.staff);i++;
            }
            if(i==0)Label(p,camp.NurseShortage?"请到名册与补员免费补招护士。":"暂无可驻岗的护士。救回叶宁，或让队伍里的护士留守。",30,124,690,90,20);
            Btn(p,"撤下驻岗护士",30,426,256,52,()=>{CampCommand(CampAction.Appoint);},false,camp.staff>0);
        }
        void Settings()
        {
            var p=Sheet("区域感染设置",788,474);
            Label(p,"只影响下一趟出发。感染者每步增加 1 至 98 个百分点。",30,91,720,48);
            int[] values={session.NormalRate,session.HardRate};
            for(int i=0;i<2;i++){
                int k=i,y=156+i*70;
                Label(p,i==0?"废弃医院":"隔离病区",34,y,220,52,20);
                var display=Label(p,values[i]+"%",350,y,106,52,23,Gold,TextAnchor.MiddleCenter);
                foreach(int offset in new[]{-5,-1,1,5}){
                    int x=offset switch{-5=>192,-1=>272,1=>464,_=>544};
                    Btn(p,(offset>0?"+":"")+offset,x,y,76,50,()=>{values[k]=Math.Clamp(values[k]+offset,1,98);display.text=values[k]+"%";});
                }
            }
            void Rates(int normal,int hard){session.SetRates(normal,hard);Draw();}
            Btn(p,"恢复默认",30,316,180,54,()=>Rates(session.DefaultNormal,session.DefaultIsolation));
            Btn(p,"保存设置",524,316,232,54,()=>Rates(values[0],values[1]),true);
            if(session.IsMain)Btn(p,"重置主档",30,392,180,46,()=>{
                IResetConfirmation ticket=null;
                Confirm("清空主档？","将重置安全区、普通医院和当前队伍。隔离病区记录不受影响。","确认重置",()=>{
                    if(ticket?.Confirm()==Reply.Applied)Switch(()=>{});
                });
                resetConfirmation=ticket=session.RequestReset();
            });
        }
        void StartExample(int index){Switch(()=>session.StartExample(index));}
        void Lab()
        {
            var p=Sheet("验证台  /  各局面独立于主档",740,666);
            string[] captions={"全体眩晕 · 离开或继续清场","院门前一格 · 抑制剂或绷带","回营开病房 · 安排叶宁驻岗","小队覆没 · 招募补员","检验科实战 · 保护叶宁","高难 · 隔离病区","抢救室 205 · 老周感染 16%","抢救室 205 · 老周感染 78%","补给争夺 · 精英与巨尸"};
            for(int i=0;i<captions.Length;i++){
                int n=i+1;Btn(p,"0"+n+"    "+captions[i],30,82+i*55,680,49,()=>{if(n==6)High();else StartExample(n);},n==6);
            }
            Btn(p,"区域感染设置",30,588,274,52,Settings);
            Btn(p,"返回主档",448,588,262,52,MainGame);
        }
        void Help()=>ListSheet("行动指南",new[]{
            "集合室用 WASD 走动，右键拖动环顾。Tab 进出整备，点击队员可编入或撤下。",
            "整备里换人和调位。全员归营清空出勤位，Ctrl+Z 撤销编队。",
            "初次出发可走北走道、门诊室、候诊厅，绕去护士站接叶宁，再前往检验科。",
            "WASD 移动，右键拖动或 Q/E 转头。走近自动推门，松键停步，Esc 退回。抵达有敌人的房间自动接战。",
            "选技能，再点敌人查看预演，确认后出招。检验科清场自动取得任务物并封来门，绕另一边回院门。",
            "检查本人后可接走，物资分开领取。首次进房离开前接走有额外帮助，回来仍能接人。最多护送四人。",
            "绷带恢复 8 生命并停止移动恶化。被命中失效，完全挡下也算。闪避和落空保留。",
            "抑制剂降低 10 个百分点。北、南检验科首次各减 25。感染者最低 1%，100% 尸变。",
            "先结算移动再消杀。出发前看清感染增量，提前回院门会保留救到的人和物资。",
            "战斗自动切到行动者的第一人称。点头像或按 1–4 观察队友，Esc 回行动者。换视角不换行动者。",
            "被抓时看近身缠斗。点下方队员查看各自视角，解围后恢复持械视角。",
            "速度每轮 ±1。选技能和目标后预览再确认。敌方卡显示攻击意图，队员卡标出缠斗对象。",
            "所有攻击均浮动。敌人选招时锁定伤害。群攻共用一次浮动，各目标分别计算防御。",
            "扑抓受伤或盾压可缠斗。推开后到本人下次确认前免抓。缠斗中可反击或招架。",
            "援击命中存活敌人可接一次抓挠、扑抓或撕咬。解围只解缠，预告仍打原人。",
            "招架点自己加甲，点队友护卫下次单体命中。先耗甲，再按加入顺序均分余伤。",
            "护卫只接一次单体命中，最晚本人下次行动前结束。群攻只扣自身甲，躲闪降低 50 点命中。",
            "毒每次扣 2，共 3 次。流血每次扣 3，共 2 次。行动前绕甲结算，跳过仍扣，同类刷新。",
            "战斗包扎止血，急救解毒，均不清感染。治疗队友可强化下一击，伤害 +2、命中 +5%。",
            "迟缓降低 2 敏捷，影响双方命中。减速只降低下轮速度 2。破片致流血，盾压减速。",
            "蓄力下轮自动出击。被抓未解或目标已死可重选，眩晕中断。透支失手也会跳过下轮。",
            "护送人员不攻击。普通战全晕可离开，重返续战。巨尸存活时不能全晕脱战。",
            "回营后安排未出勤护士驻岗。救回护士站医护、取得设备后用 2 卷绷带建病房。",
            "高难需同时带回温遥和设备。试局与挑战不改主档，F8 可打开验证台。"});
    }
}
