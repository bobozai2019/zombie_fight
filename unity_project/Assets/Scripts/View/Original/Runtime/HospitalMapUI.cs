using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Expedition.Contracts;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector : IMapView
    {
        IMapInput input;
        MapFrame frame;
        MapDetails details=>frame.Details;
        IConfirmation mapConfirmation;

        void IMapView.Render(MapFrame state,IMapInput binding,SaveOutcome save)
        {
            if(input!=null){Draw();return;}
            frame=state;
            input=binding;
            MapPage();
        }
        void IMapView.Detach(){StopTrip();input=null;frame=null;}
        void IMapView.LeaveMap(SaveOutcome save)=>Draw();
        void OnDestroy(){ReleaseStage();viewLease?.Dispose();}
        void IMapView.Confirm(Reply reason,int i,IConfirmation token)
        {
            void Accept()=>token.Accept();
            var risk=frame.AtRisk.Select(u=>u.name+" "+u.infection+"%").ToArray();
            if(reason==Reply.ConfirmReturn)
                Confirm("提前返回安全区？",details.hard?"本次挑战结束，人员与物资不会带回主档。":"保留物资和救回的人，委托不计成功，队员不升级。","确认回营",Accept);
            else Confirm("进门将发生尸变",string.Join("、",risk)+" 再走一步将转敌。"+
                (details.sites[i].lab?"先结算移动，来不及消杀。":"")+"可以取消移动，先包扎或用药。剩余抑制剂 "+frame.Doses+" 瓶。",
                "仍然进入",Accept);
            mapConfirmation=token;
        }
        void Intel()
        {
            var rows=new List<string>();
            foreach(var reward in details.rewards)rows.Add("首访  /  "+reward);
            foreach(var site in details.sites){
                if(site.hidden||site.locked)continue;
                var data=new List<string>();
                if(site.recon.Count>0)data.Add(string.Join("、",site.recon));
                if(site.radio!=null)data.Add(site.radio);
                if(site.supplies){
                    if(site.bandages>0)data.Add("绷带 ×"+site.bandages);
                    if(site.doses>0)data.Add("抑制剂 ×"+site.doses);
                    if(site.clinic)data.Add("全队治疗");
                }
                if(data.Count>0)rows.Add(site.title+"    "+string.Join("    ",data));
            }
            if(rows.Count==0)rows.Add("进入求救者所在房间，首次离开前接走可获得额外收益。");
            ListSheet("救援收益  /  当前情报",rows.ToArray());
        }
        void AcceptDialog()
        {
            var u=details.patient;var cost=details.estimate;
            var p=Sheet("发现幸存者  /  "+frame.Title,770,442);
            Portrait(p,u.job,40,94,100);
            Label(p,u.name+"    "+u.Role+(u.injured?"    重伤":""),164,98,550,42,24,TextColor,TextAnchor.MiddleLeft,true);
            Label(p,$"生命 {u.hp} / {u.max}    {u.Condition}    已护送 {details.escorts} / 4",164,142,552,46,19,Gold);
            Label(p,details.offer,38,210,692,42,20,Mint);
            Label(p,(details.hard&&!details.escortFailed?"完成委托":"现在直接回院门")+$"至少 {cost.steps} 格。预计本人需 {cost.doses} 瓶，全队合计 {cost.total} 瓶。\n已计入消杀与现有包扎，未计后续受击。"+(!details.hard&&!frame.Carrying?"取物后路线会改变。":""),38,254,694,76,18);
            Btn(p,"暂留原地",34,354,196,56,Close);
            var binding=input;
            Btn(p,frame.CanRescue?"接走 "+u.name:"护送已满",440,354,298,56,()=>binding.Request(MapAction.Rescue,u.id),true,frame.CanRescue);
        }
        void ReportPage()
        {
            var report=session.ReadReport();
            Header(report.hard?"隔离病区  /  战报":"行动结算",report.message);
            var p=Box(page,182,104,916,584,true);
            Label(p,report.result,38,26,850,72,36,report.success?Gold:Red,TextAnchor.MiddleLeft,true);
            var best=report.best;
            string[] rows={
                $"移动 {report.steps} 格    击杀 {report.kills} 只    脱战 {report.exits} 次    受伤 {report.hits} 次    失血 {report.damage}    用药 {report.used} 瓶",
                (report.hard?"挑战物资（不带回主档）   /   ":"带回   /   ")+(report.returned?(report.held?report.goal+"    ":"")+"绷带 ×"+report.bandages:"无"),
                "生还   /   "+(report.returned?string.Join("    ",report.crew.Select(u=>u.name+(report.hard?"":" Lv."+u.level))):"无"),
                "救援   /   "+(report.returned&&report.escorts.Any()?string.Join("   ",report.escorts.Select(u=>u.name+(u.injured?"（重伤）":""))):"无"),
                "损失   /   "+(report.lost.Count==0?"无":string.Join("、",report.lost)),
                "首次受伤   /   "+(string.IsNullOrEmpty(report.first)?"无":report.first),
                report.hard?$"额外救回 {(report.returned?report.escorts.Count(u=>u.id!=report.patient):0)} 人    每格 +{report.rate}% 最佳    "+(best==null?"尚未达成":best.Value.damage+" 伤害 · "+best.Value.steps+" 格"):
                    report.success?"委托完成。出勤生还人员提升一级，最高 Lv.6。":"委托未完成，本次不升级。"
            };
            for(int i=0;i<rows.Length;i++)Label(p,rows[i],42,104+52*i,832,50,20,i==4&&report.lost.Count>0?Red:i==3?Mint:TextColor);
            Btn(p,"查看战报",36,486,218,62,()=>ListSheet("行动记录",session.History.ToArray()));
            Btn(p,report.hard?"再次挑战":"返回安全区",542,486,334,62,()=>{if(session.FinishReport()==Reply.Applied){selected=-1;Draw();}},true);
        }
    }
}
