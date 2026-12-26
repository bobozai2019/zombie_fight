using System;
using Expedition.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace Expedition.Presentation.Alternate
{
    // Compact interaction layout for the independent map presentation.
    public sealed partial class ListMapView : MonoBehaviour, IMapView
    {
        Font face;
        RectTransform panel;
        MapFrame frame;
        IMapInput input;
        SaveOutcome saved;
        int row;

        void ResetPanel()
        {
            if(panel)
            {
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
                panel=null;
            }
            row=0;
        }

        void Begin()
        {
            ResetPanel();
            if(!face)face=Font.CreateDynamicFontFromOSFont("Microsoft YaHei",22);
            var background=new GameObject("Routes",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            background.color=new Color32(24,25,35,255);
            panel=background.rectTransform;
            panel.SetParent(transform,false);
            panel.sizeDelta=new Vector2(660,660);
            if(session!=null&&session.Unsaved){
                bool retry=session.CanRetrySave;
                Row("Warning",retry?"未保存 · 重试保存":"真实进度未保存，退出后从上次保存处恢复",
                    retry?()=>{session.RetrySave();Refresh();}:null);
            }
        }

        void Row(string id,string caption,Action click=null)
        {
            var rect=new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(panel,false);
            rect.sizeDelta=new Vector2(612,36);
            rect.anchoredPosition=new Vector2(0,300-40*row++);
            var label=new GameObject("Caption",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            label.rectTransform.SetParent(rect,false);
            label.rectTransform.sizeDelta=rect.sizeDelta;
            label.font=face;
            label.fontSize=20;
            label.alignment=TextAnchor.MiddleCenter;
            label.text=caption;
            label.color=new Color32(255,244,211,255);
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=15;
            label.resizeTextMaxSize=20;
            label.raycastTarget=false;
            if(click==null)return;
            var image=rect.gameObject.AddComponent<Image>();
            bool primary=id is "Depart" or "Confirm" or "Done" or "Search" or "Rescue";
            image.color=primary?new Color32(255,202,75,255):new Color32(57,61,81,255);
            if(primary)label.color=new Color32(23,28,30,255);
            var button=rect.gameObject.AddComponent<Button>();
            button.targetGraphic=image;
            var lease=viewLease;
            button.onClick.AddListener(()=>{if((lease==null||lease.Active)&&button && button.isActiveAndEnabled)click();});
        }

        public void Render(MapFrame state,IMapInput binding,SaveOutcome save)
        {
            frame=state;
            input=binding;
            saved=save;
            Begin();
            Row("Room",$"{state.Title}    绷带 {state.Bandages}    抑制剂 {state.Doses}");
            if(session==null&&(save==SaveOutcome.ReadOnly || save==SaveOutcome.Failed))
                Row("Warning",save==SaveOutcome.ReadOnly?"存档只读":"未能保存");
            foreach(var point in state.Points){
                int id=point.key.pointId;
                if(!point.inspected)Row("Inspect "+id,id==3?"查看 "+state.PatientName:"检查物件 "+id,
                    ()=>binding.RequestPoint(PointAction.Inspect,point.key));
                else if(point.canClaim)Row("Claim "+id,"领取 "+point.description+" ×"+point.count,
                    ()=>binding.RequestPoint(PointAction.Claim,point.key));
                else Row("Known "+id,point.description+(point.claimed?" · 已取":""));
            }
            if(state.departureNotice!=null)Row("WarningLeave",state.departureNotice);
            if(state.CanRescue)Row("Rescue","接走 "+state.PatientName,()=>binding.Request(MapAction.Rescue,state.Patient));
            if(state.Room==0)Row("Return",state.Carrying?"带队回营":"提前回营",()=>binding.Request(MapAction.Return));
            foreach(var exit in state.Exits)
                Row("Walk "+exit,"前往 "+state.RoomNames[exit],()=>OfferWalk(exit,false));
            Row("Care","随队治疗",()=>Care(0));
        }

        void OfferWalk(int exit,bool recheck)
        {
            var binding=input;
            var state=frame;
            var offer=binding.PrepareWalk(exit);
            if(offer.Ticket==null)return;
            void FinishWalk()
            {
                if(binding!=input)return;
                if(offer.Ticket.Begin()==WalkStart.Started&&offer.Ticket.Arrive()!=Reply.Expired)return;
                if(input!=null&&input!=binding&&frame.Room==state.Room)OfferWalk(exit,true);
            }
            if(offer.Status==WalkStatus.Ready){
                if(recheck)offer.Ticket.Cancel();
                else FinishWalk();
                return;
            }
            Begin();
            Row("Risk","前往"+state.RoomNames[exit]+"将发生尸变，先结算感染再消杀 · 抑制剂 "+state.Doses+" 瓶");
            foreach(var u in state.AtRisk)Row("Risk "+u.id,u.name+" "+u.infection+"%");
            Row("Cancel","取消",()=>{offer.Ticket.Cancel();Render(state,binding,saved);});
            Row("Confirm","确认",FinishWalk);
        }

        void Care(int index)
        {
            Begin();
            var unit=frame.Party[index];
            Row("Member",$"{unit.name}    生命 {unit.hp}    感染 {unit.infection}%");
            if(unit.wrap)Row("Wrap","使用绷带",()=>input.Request(MapAction.Wrap,unit.id));
            if(unit.dose)Row("Dose","使用抑制剂",()=>input.Request(MapAction.Dose,unit.id));
            if(frame.Party.Count>1)Row("Next","下一人",()=>Care((index+1)%frame.Party.Count));
            Row("Back","返回",()=>Render(frame,input,saved));
        }

        public void Confirm(Reply reason,int target,IConfirmation confirmation)
        {
            Begin();
            Row("Risk",reason==Reply.ConfirmReturn?"提前回营将放弃本次委托":"前往"+frame.RoomNames[target]+"将发生尸变");
            if(reason==Reply.ConfirmRisk)
                foreach(var u in frame.AtRisk)Row("Risk "+u.id,u.name+"   "+u.infection+"%");
            Row("Cancel","取消",()=>{confirmation.Cancel();Render(frame,input,saved);});
            Row("Confirm","确认",()=>confirmation.Accept());
        }

        public void LeaveMap(SaveOutcome save){Detach();if(session!=null)Refresh();}
        public void Detach(){ResetPanel();input=null;frame=null;}
        void OnDestroy(){viewLease?.Dispose();if(face)Destroy(face);}
    }
}

