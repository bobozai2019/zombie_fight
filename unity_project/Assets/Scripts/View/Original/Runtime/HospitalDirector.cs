using Expedition.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector : MonoBehaviour
    {
        const string TextColor="FFF4D3",Gold="FFCA4B",Mint="90E5D0",Red="FF9E82",Dim="C1C1CA",Ink="181923",Panel="272A3B";
        ExpeditionView source;
        AudioSource audioOut;
        Font font;
        RectTransform canvas,page,modal;

        HospitalStageRig stageRig;
        internal HospitalStageRig StageRig()=>stageRig??=new HospitalStageRig();
        void ReleaseStage()
        {
            stageRig?.Dispose();
            stageRig=null;
        }
        IHospitalSession session;
        IViewLease viewLease;
        IResetConfirmation resetConfirmation;
        bool atCamp=>session.Stage==HospitalStage.Camp;
        bool sample=>session.IsExample;
        int selected=-1;
        int example=>session.Example;
        public void Open(ExpeditionView root,Font face,IHospitalSession session)
        {
            viewLease?.Dispose();
            viewLease=session.AttachView();
            this.session=session;
            source=root;font=face;
            if(!Application.isEditor)Application.targetFrameRate=60;
            audioOut=gameObject.AddComponent<AudioSource>();audioOut.playOnAwake=false;
            canvas=Rect(transform,"Hospital Action",0,0,1280,720);
            canvas.anchorMin=canvas.anchorMax=canvas.pivot=Vector2.one*.5f;canvas.anchoredPosition=Vector2.zero;
            Draw();
        }
        static Color C(string hex,float a=1){var c=IsolationFrame.Ink(hex);c.a=a;return c;}
        static RectTransform Rect(Transform parent,string id,float x,float y,float w,float h)
        {
            var go=new GameObject(id,typeof(RectTransform));go.layer=parent.gameObject.layer;
            var t=(RectTransform)go.transform;t.SetParent(parent,false);
            t.anchorMin=t.anchorMax=t.pivot=Vector2.up;t.anchoredPosition=new Vector2(x,-y);t.sizeDelta=new Vector2(w,h);
            return t;
        }
        static Image Fill(Transform p,float x,float y,float w,float h,string color=Ink,float alpha=1)
        {
            var img=Rect(p,"Surface",x,y,w,h).gameObject.AddComponent<Image>();
            img.color=C(color,alpha);img.raycastTarget=false;return img;
        }
        static RectTransform Box(Transform p,float x,float y,float w,float h,bool hazard=false)
        {
            var img=Fill(p,x,y,w,h,"797170");
            if(hazard)img.gameObject.AddComponent<IsolationFrame>().panel=true;
            else Fill(img.transform,1,1,w-2,h-2,Panel);
            return img.rectTransform;
        }
        Text Label(Transform p,string text,float x,float y,float w,float h,int size=18,string color=TextColor,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=false)
        {
            var a=Rect(p,"Label",x,y,w,h).gameObject.AddComponent<Text>();
            a.raycastTarget=false;a.font=font;a.fontSize=size;a.alignment=align;
            a.color=C(color);a.text=text;a.supportRichText=false;
            a.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            a.resizeTextForBestFit=true;a.resizeTextMinSize=Math.Min(13,size);a.resizeTextMaxSize=size;
            return a;
        }
        Button Btn(Transform p,string title,float x,float y,float w,float h,Action click,bool primary=false,
            bool on=true,int size=18,string id=null)
        {
            var bg=Fill(p,x,y,w,h,"393D51");bg.name=id??title;bg.raycastTarget=true;
            var btn=bg.gameObject.AddComponent<Button>();btn.targetGraphic=bg;btn.transition=Selectable.Transition.None;
            btn.navigation=new Navigation{mode=Navigation.Mode.None};btn.interactable=on;
            Label(bg.transform,title,8,2,w-16,h-4,size,primary?"171C1E":TextColor,TextAnchor.MiddleCenter,primary);
            bg.gameObject.AddComponent<IsolationFrame>().primary=primary;
            btn.onClick.AddListener(()=>{if(viewLease.Active&&!playing&&bg&&bg.isActiveAndEnabled)click();});return btn;
        }
        void Portrait(Transform p,int job,float x,float y,float size)
        {
            var tag=Fill(p,x,y,size,size,"101720");
            Fill(tag.transform,0,0,3,size,job switch {0=>"FFCA4B",1=>"FF855F",2=>"90E5D0",_=>"9BBEF8"});
            string name=session.Roles[job].name;
            string badge=size<55&&name.Length>2?name.Substring(0,2):name;
            Label(tag.transform,badge,3,0,size-4,size,Mathf.RoundToInt(size*.34f),TextColor,TextAnchor.MiddleCenter,true);
        }
        RectTransform Health(Transform p,int hp,int max,float x,float y,float w)
        {
            Fill(p,x,y,w,8);var value=Fill(p,x+1,y+1,(w-2)*Mathf.Max(0,hp)/max,6,"F16A4A");
            for(int i=1;i<8;i++)Fill(p,x+w*i/8,y,1,8,Ink,.6f);
            return value.rectTransform;
        }
        void Close()
        {
            resetConfirmation?.Cancel();
            resetConfirmation=null;
            combatPreview?.Cancel();
            combatPreview=null;
            mapConfirmation?.Cancel();
            mapConfirmation=null;
            if(!modal)return;
            closedFrame=Time.frameCount;
            modal.gameObject.SetActive(false);Destroy(modal.gameObject);modal=null;
            if(input!=null&&focusIndex>=0&&focusIndex<pointButtons.Count&&pointButtons[focusIndex])
                pointButtons[focusIndex].Select();
        }
        RectTransform Sheet(string title,int w=820,int h=520,bool locked=false)
        {
            Close();
            modal=Rect(canvas,"Dialog",0,0,1280,720);
            Fill(modal,-1500,-1200,4280,3120,"090B13",.83f).raycastTarget=true;
            var panel=Box(modal,(1280-w)/2,(720-h)/2,w,h,true);
            Label(panel,title,30,20,w-156,48,25,Gold,TextAnchor.MiddleLeft,true);
            if(!locked)Btn(panel,"关闭",w-112,24,86,40,Close);
            Fill(panel,26,75,w-52,1,"55596A");
            return panel;
        }
        void Confirm(string title,string detail,string ok,Action next)
        {
            var p=Sheet(title,688,306);
            Label(p,detail,32,82,620,121,20);
            Btn(p,"取消",32,222,160,52,Close);
            var dialog=modal;
            Btn(p,ok,415,222,242,52,()=>{
                if(!dialog||dialog!=modal)return;
                mapConfirmation=null;
                resetConfirmation=null;
                Close();
                next();
            },true);
        }
        void ListSheet(string title,string[] rows,int index=0)
        {
            var p=Sheet(title,934,620);
            int count=Math.Max(1,(rows.Length+9)/10);
            for(int i=0;i<10&&10*index+i<rows.Length;i++){
                int y=87+i*44;Fill(p,26,y,882,42,i%2==0?"323649":Panel);
                Label(p,rows[10*index+i],42,y,850,42,18);
            }
            if(rows.Length==0)Label(p,"暂无记录",42,98,800,52);
            Label(p,$"第 {index+1} / {count} 页",36,540,240,46,18,Dim);
            Btn(p,"上一页",632,540,130,46,()=>ListSheet(title,rows,index-1),false,index>0);
            Btn(p,"下一页",774,540,130,46,()=>ListSheet(title,rows,index+1),false,index+1<count);
        }
        void Switch(Action change)
        {
            if(atCamp)LeaveCamp();
            crossingRoom=savedRoom=-1;observer=viewer=turnActor=turnRound=0;
            change();
            selected=-1;
            Draw();
        }
        void MainGame()=>Switch(session.MainGame);
        void High(bool restart=false)=>Switch(()=>session.High(restart));
        void Again()=>Confirm("重新挑战隔离病区？","本趟挑战将结束，从院门重新出发。主档不受影响。","确认重开",()=>High(true));
        void Header(string title,string purpose)
        {
            Fill(page,0,0,1280,74);Fill(page,0,72,1280,2,Gold);
            Fill(page,22,18,6,37,Gold);Label(page,title,42,8,236,54,26,Gold,TextAnchor.MiddleLeft,true);
            Label(page,purpose,284,6,438,60,18);
            if(session.IsIsolation||sample){
                Btn(page,"返回主档",730,14,112,44,MainGame);
                Btn(page,session.IsIsolation?"重开":"重试",848,14,84,44,()=>{if(session.IsIsolation)Again();else StartExample(example);});
            }else Btn(page,"验证台",820,14,112,44,Lab);
            Btn(page,"行动记录",938,14,116,44,()=>ListSheet("行动记录 · 最新在前",session.History.ToArray()));
            Btn(page,"指南",1060,14,84,44,Help);
            Btn(page,"设置",1150,14,100,44,Settings);
        }
        void Draw()
        {
            if(!viewLease.Active)return;
            session.BindMap(null);
            Close();ResetCast();KeepCards();
            if(page){page.gameObject.SetActive(false);Destroy(page.gameObject);}
            if(session.Stage!=HospitalStage.Map&&session.Stage!=HospitalStage.Combat)stageRig?.Enable(false);
            page=Rect(canvas,"Hospital "+session.Stage,0,0,1280,720);
            campInput=session.BindCamp();
            combatInput=session.BindCombat();
            if(atCamp){observer=viewer=0;folded=false;}
            else LeaveCamp();
            Fill(page,-1500,-1200,4280,3120,"0A0D19");
            switch(session.Stage){
                case HospitalStage.Camp:
                    if(brief)CampPage();else WorldControls();
                    break;
                case HospitalStage.Map:
                    session.BindMap(this);
                    break;
                case HospitalStage.Combat:CombatPage();break;
                case HospitalStage.Report:ReportPage();break;
            }
            if(session.Unsaved){
                var bg=Fill(page,278,6,444,60,Ink);
                bool canRetry=session.CanRetrySave;
                Label(bg.transform,session.LastSave==SaveOutcome.ReadOnly?"存档只读，进度未保存":"未保存，退出后从上次成功存档恢复",4,0,canRetry?318:432,58,16,Red);
                if(canRetry){
                    var retry=Btn(bg.transform,"重试保存",324,6,116,46,()=>{
                        if(ticket!=null)return;
                        session.RetrySave();Draw();
                    });
                    if(input!=null)travelBlocked.Add(retry);
                }
            }else if(!string.IsNullOrEmpty(session.Notice)){
                Fill(page,0,684,1280,36);
                Label(page,session.Notice,20,684,1240,36,17,Red);
            }
        }
        void Update()
        {
            if(viewLease?.Active!=true)return;
            var keys=Keyboard.current;
            if(!playing&&session.Stage==HospitalStage.Map){
                TickTrip(keys);
                if(!modal&&(walking||ticket!=null))return;
            }
            if(!modal&&!playing&&atCamp)CampKeys(keys);
            if(!modal&&!playing&&session.Stage==HospitalStage.Combat)LookAround(keys);
            AnimateCast();
            if(keys==null||playing)return;
            if(keys.escapeKey.wasPressedThisFrame&&modal){Close();return;}
            if(!modal&&session.Stage==HospitalStage.Combat)ViewKeys(keys);
            if(keys.f8Key.wasPressedThisFrame&&!modal)Lab();
        }
    }
}
