using System;
using System.Collections.Generic;
using System.Linq;
using Expedition.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector
    {
        GameObject hudPrefab;
        int observer,doorChoice=-1,inspectAfterDraw,focusIndex=-1,walkSpeed=1;
        IWalkTicket ticket;
        bool walking,paused;
        float progress;
        Text direction,travelText,walkLabel,bearing;
        HospitalInterior interior;
        bool manual,dragLook,waitForRelease;
        Vector2 savedFeet;
        float savedHeading,crossingYaw;
        int crossingRoom=-1;
        int savedRoom=-1,savedRun=-1;
        bool savedHard;
        RectTransform marker;
        Button forward;
        readonly List<Button> pointButtons=new();
        readonly Dictionary<int,Vector2> stops=new();
        readonly List<Button> travelBlocked=new();
        readonly List<Button> speedButtons=new();
        readonly Dictionary<int,Button> routes=new();
        static int CostumeFor(int job)=>job==2?3:job==3?2:job;
        void StopTrip()
        {
            if(frame!=null&&interior&&interior.Eye&&!walking){
                savedRoom=frame.Room;savedHard=details.hard;savedRun=details.run;
                savedFeet=interior.Feet;savedHeading=interior.Heading;
            }else savedRoom=-1;
            ticket?.Cancel();ticket=null;walking=paused=manual=dragLook=false;progress=0;
            pointButtons.Clear();focusIndex=-1;
        }
        void OnApplicationFocus(bool focused)
        {
            if(!focused&&walking){paused=true;waitForRelease=true;TravelLabels();}
        }
        void OnDisable()
        {
            if(input==null)return;
            if(walking&&interior&&interior.Eye)interior.Pose(Vector2.zero,interior.Heading,0);
            StopTrip();
        }
        void OnEnable()
        {
            if(input!=null&&viewLease.Active)Draw();
        }
        // Keep the card hierarchy when travelling with the same party. Never keep a walk ticket or map binding.
        RectTransform cardRow;
        int highlighted;
        readonly List<(int id,int job,string name,bool escort,Text hp,Text condition,RectTransform bar)> cards=new();
        void KeepCards()
        {
            if(!cardRow)return;
            if(session.Stage!=HospitalStage.Map){
                cards.Clear();cardRow=null;
                return;
            }
            cardRow.SetParent(canvas,false);
        }
        void DrawCards(Transform strip)
        {
            int count=details.people.Count;
            float pitch=1248f/count;
            bool reuse=cardRow&&highlighted==observer&&cards.Count==count;
            for(int k=0;reuse&&k<count;k++){
                var u=details.people[k];var c=cards[k];
                reuse=c.id==u.id&&c.job==u.job&&c.name==u.name&&c.escort==u.escort;
            }
            if(reuse){
                cardRow.SetParent(strip,false);
                foreach(var button in cardRow.GetComponentsInChildren<Button>())button.interactable=true;
            }else{
                if(cardRow){cardRow.gameObject.SetActive(false);Destroy(cardRow.gameObject);}
                cards.Clear();highlighted=observer;
                cardRow=Rect(strip,"Party cards",0,0,1264,140);
                for(int k=0;k<count;k++){
                    var u=details.people[k];float x=8+pitch*k;
                    var card=Fill(cardRow,x,48,pitch-5,90,u.id==observer?"56492E":u.escort?"233E43":"363A4B");
                    if(u.id==observer)for(int i=0;i<4;i++){
                        Fill(card.transform,i%2==0?0:pitch-19,i<2?0:87,14,3,Gold);
                        Fill(card.transform,i%2==0?0:pitch-8,i<2?0:76,3,14,Gold);
                    }
                    Portrait(card.transform,u.job,4,8,42);
                    Label(card.transform,(u.escort?"护送 ":"")+u.name,48,4,pitch-58,26,16,u.escort?Mint:TextColor);
                    var hp=Label(card.transform,"",48,28,pitch-58,22,15,TextColor);
                    var bar=Health(card.transform,u.hp,u.max,6,53,pitch-17);
                    var condition=Label(card.transform,"",7,62,pitch-19,26,15);
                    cards.Add((u.id,u.job,u.name,u.escort,hp,condition,bar));
                    int id=u.id;bool escort=u.escort;
                    Hotspot(cardRow,"Member "+id,x,48,pitch-5,90,()=>{
                        if(input==null||ticket!=null)return;
                        if(escort)PartySheet();else{observer=id;Draw();}
                    });
                }
            }
            for(int k=0;k<count;k++){
                var u=details.people[k];var c=cards[k];
                c.hp.text=$"{u.hp}/{u.max}";
                c.bar.sizeDelta=new Vector2((pitch-19)*Mathf.Max(0,u.hp)/u.max,6);
                c.condition.text=u.Condition+(u.need>0?" · 回门需"+u.need+"瓶":"");
                c.condition.color=C(u.risk?Red:Mint);
            }
        }

        void MapPage()
        {
            var binding=input;
            Header(frame.Title+"  /  "+details.steps+" 格",(details.escortFailed?"护送失败 · 请回院门":frame.Carrying?"已取"+details.goal+" · 返回院门":"目标 · 前往检验科取得"+details.goal)+"    回程 "+details.distance+" 格");
            var team=details.people.Where(u=>!u.escort).ToArray();
            var eye=team.FirstOrDefault(u=>u.id==observer)??team.First();
            observer=eye.id;
            var viewport=Rect(page,"Exploration",8,80,960,480);
            interior=viewport.gameObject.AddComponent<HospitalInterior>();
            interior.Build(frame,eye.job,eye.position);
            interior.SetMember(eye.id);
            if(savedRoom==frame.Room&&savedRun==details.run&&savedHard==details.hard)
                interior.Pose(savedFeet,savedHeading,0);
            if(crossingRoom==frame.Room)interior.Pose(Vector2.zero,crossingYaw,0);
            crossingRoom=-1;
            EyeLabel(viewport,10,eye.name);
            bearing=Label(viewport,"",234,8,492,34,17,TextColor,TextAnchor.MiddleCenter,true);
            bearing.gameObject.AddComponent<Outline>().effectColor=C(Ink);
            routes.Clear();
            foreach(int exit in frame.Exits){
                int id=exit;
                var site=details.sites[id];
                string statusText=MapStatus(site);
                string sign=Compass[interior.wings[id]*2]+" · "+site.title;
                if(statusText.Length>0)sign+="\n"+statusText;
                var door=Btn(viewport,sign,0,0,146,46,()=>{
                    if(input!=binding||ticket!=null||modal)return;
                    focusIndex=-1;
                    interior.Pose(interior.Feet,interior.Angle(id),0);
                    doorChoice=id;
                    TravelLabels();
                },false,true,16,"Cell "+site.title);
                routes[id]=door;
                interior.Sign((RectTransform)door.transform,id);
            }
            int dockIndex=0;
            foreach(var point in frame.Points){
                int id=point.key.pointId;
                var kind=HospitalInterior.Kind(point,!details.hard&&frame.Room==1&&id==2);
                if(point.claimed&&(kind==Supply.Vial||kind==Supply.Cache))continue;
                var r=Rect(viewport,"Pick "+id,0,0,110,65);
                r.pivot=new Vector2(.5f,0);
                var dock=Fill(viewport,837-124*dockIndex++,406,110,65,Ink,.85f);
                Label(dock.transform,"房内  "+id.ToString("00"),0,1,110,23,14,Mint,TextAnchor.MiddleCenter);
                {
                    string label=kind switch {
                        Supply.Patient=>frame.PatientName+" · 求救",Supply.Vial=>"抑制剂",Supply.Chart=>"病历夹",Supply.Wrapper=>"空包装",
                        Supply.Station=>"治疗箱",Supply.Cache=>"补给箱",_=>"医疗包"
                    };
                    Label(dock.transform,point.claimed?"已领取":label,0,24,110,34,17,TextColor,TextAnchor.MiddleCenter);
                }
                if(kind==Supply.Patient&&!point.claimed){
                    var beacon=Label(viewport,frame.PatientName+" · 求救",0,0,134,26,16,Mint,TextAnchor.MiddleCenter,true);
                    beacon.raycastTarget=false;
                    beacon.gameObject.AddComponent<Outline>().effectColor=C(Ink);
                    interior.PatientLabel=beacon.rectTransform;
                }
                interior.Prop(r,point,kind,dock.rectTransform);
                if(point.claimed)continue;
                float pad=0;
                Hotspot(r,"Inspect "+point.key.pointId,-pad,-pad,r.rect.width+pad*2,r.rect.height+pad*2,
                    ()=>{if(input==binding)RequestInspection(point);});
                var pointButton=r.GetComponentInChildren<Button>();
                // ColorTint multiplies the base pixel, so a transparent Image cannot highlight.
                pointButton.image.color=Color.white;
                var colors=pointButton.colors;
                colors.disabledColor=Color.clear;
                colors.selectedColor=colors.highlightedColor=colors.pressedColor=C(Gold);
                pointButton.colors=colors;
                pointButton.gameObject.AddComponent<PickupCorners>();
                pointButtons.Add(pointButton);
            }
            interior.Pose(interior.Feet,interior.Heading,0);
            if(!hudPrefab)hudPrefab=Resources.Load<GameObject>("Expedition/ExplorationHUD");
            var chrome=Instantiate(hudPrefab,page,false).transform;
            Button Bind(Transform parent,string title,Action action)
            {
                var button=parent.Find(title).GetComponent<Button>();
                button.GetComponentInChildren<Text>().font=font;
                button.onClick.AddListener(()=>{
                    if(input==binding&&viewLease.Active&&!playing&&!modal&&button&&button.isActiveAndEnabled&&button.interactable)
                        action();
                });
                return button;
            }
            var HUD=chrome.Find("Route");
            Label(HUD,details.hard?"隔离病区":"废弃医院",14,8,164,36,19,Gold,TextAnchor.MiddleLeft,true);
            Bind(HUD,"全图",FullMap);
            MiniMap(HUD);
            direction=Label(HUD,"",14,258,268,58,16,TextColor,TextAnchor.MiddleCenter);
            travelText=Label(HUD,"",12,316,272,40,15,Gold,TextAnchor.MiddleCenter);
            forward=Bind(HUD,"前进",WalkAction);
            walkLabel=forward.GetComponentInChildren<Text>();
            Bind(HUD,"退回",Retreat);
            speedButtons.Clear();
            foreach(int factor in new[]{1,2,5}){
                var btn=Bind(HUD,factor+"×",()=>{walkSpeed=factor;TravelLabels();});
                speedButtons.Add(btn);
            }
            var strip=chrome.Find("Party");
            Label(strip,$"绷带 {frame.Bandages}    抑制剂 {frame.Doses}    每格 +{details.rate}%    护送席 {details.escorts}/4",14,4,500,38,17,TextColor);
            var here=details.sites[frame.Room];
            bool waiting=details.patient!=null;
            bool pendingLoot=frame.Points.Any(p=>p.canClaim);
            string status=here.escaped?"已脱战 · 不能调查":here.lab?"消杀已使用":frame.Room==0?"院门":frame.Points.Count==0?"无可调查项":
                pendingLoot&&waiting?"物资未领取 · 有人等候":pendingLoot?"有已查未领取物资":
                waiting?(details.escorts>=4?"有人等候 · 护送已满":"有人等候"):!frame.CanSearch?"已调查完毕":"";
            Label(strip,status,510,4,252,38,16,Mint);
            if(frame.Room==0)Btn(strip,frame.Carrying?"带队回营":"提前回营",770,4,150,38,()=>binding.Request(MapAction.Return),frame.Carrying);
            Bind(strip,"情报",Intel);
            Bind(strip,"队伍与用药",PartySheet);
            DrawCards(strip);
            travelBlocked.Clear();
            foreach(var button in page.GetComponentsInChildren<Button>())
                if(button!=forward&&button.name!="退回"&&button.name!="全图"&&!speedButtons.Contains(button)&&!pointButtons.Contains(button)&&button.interactable)
                    travelBlocked.Add(button);
            doorChoice=interior.Facing;TravelLabels();
            if(inspectAfterDraw>0){
                int id=inspectAfterDraw;inspectAfterDraw=0;
                foreach(var p in frame.Points)if(p.key.pointId==id&&p.inspected)OpenDetails(p);
            }
        }
        void RequestInspection(MapPoint point)
        {
            if(ticket==null){InspectPoint(point);return;}
            if(!walking)return;
            // Keep the trip intact until the player explicitly cancels it.
            paused=true;
            TravelLabels();
            var trip=ticket;
            var binding=input;
            Confirm("退回"+frame.Title+"检查？","当前行进已暂停。退回会取消这段路程，不计步，不增加感染。取消后可继续行进。",
                "退回并检查",()=>{
                    if(input!=binding||ticket!=trip||!walking)return;
                    Retreat();
                    InspectPoint(point);
                });
        }
        void InspectPoint(MapPoint point)
        {
            if(point.inspected){OpenDetails(point);return;}
            inspectAfterDraw=point.key.pointId;
            if(input.RequestPoint(PointAction.Inspect,point.key)!=Reply.Applied)inspectAfterDraw=0;
        }
        void OpenDetails(MapPoint point)
        {
            focusIndex=pointButtons.FindIndex(button=>button.name=="Inspect "+point.key.pointId);
            if(point.kind=="patient"){AcceptDialog();return;}
            var panel=Sheet(frame.Title+"  /  检查",650,304);
            var binding=input;
            Label(panel,point.description+(point.count>0?" × "+point.count:""),32,94,586,86,23,TextColor);
            Btn(panel,"放回原处",28,216,206,56,Close);
            if(point.canClaim)Btn(panel,point.kind=="facility"?"使用设施":"领取 "+point.description,326,216,294,56,
                ()=>binding.RequestPoint(PointAction.Claim,point.key),true,true,19,"Claim "+point.key.pointId);
        }
        void PartySheet()
        {
            var binding=input;
            var party=Sheet($"队伍  /  绷带 {frame.Bandages}    抑制剂 {frame.Doses}",834,638);
            int row=0;
            foreach(var u in details.people){
                int y=90+row++*66;
                Portrait(party,u.job,26,y,48);
                Label(party,u.name+"  "+u.hp+"/"+u.max+"   "+u.Condition+"  回程需 "+u.need+" 瓶",86,y,460,50,17,u.risk?Red:TextColor);
                Btn(party,"抑制",550,y,124,48,()=>binding.Request(MapAction.Dose,u.id),false,u.dose);
                Btn(party,"绷带",680,y,124,48,()=>binding.Request(MapAction.Wrap,u.id),false,u.wrap,18,"绷带 Wrap "+u.id);
            }
        }
        string MapStatus(MapSite d,bool compact=false)
        {
            if(d.locked)return "二胜开放";
            string enemies=d.enemyCount>0?"敌 "+d.enemyCount:"";
            if(d.lab){
                // A teammate can turn before decontamination and remain after escape.
                string lab=d.visits>0?"已消杀":"消杀 −25%";
                if(d.enemyCount==0)return lab;
                return enemies+" "+(compact&&d.visits>0?"已用":lab);
            }
            return (d.sos?"求救 ":"")+(d.enemyCount>0?enemies:
                d.objective&&!frame.Carrying?"任务物":d.supplies?"有物资":d.escaped?"脱战":"");
        }
        void FullMap()
        {
            if(walking){paused=true;TravelLabels();}
            var map=Sheet("楼层图  /  请在场景中移动",1100,590);
            Network(map,true);
        }
        void MiniMap(Transform host)
        {
            stops.Clear();Network(host,false);
            marker=Rect(host,"Step position",0,0,10,10);
            Fill(marker,0,3,10,4,Mint);Fill(marker,1,1,8,8,Mint);Fill(marker,3,0,4,10,Mint);
            marker.gameObject.SetActive(false);
            marker.anchoredPosition=stops[frame.Room]-new Vector2(5,-5);
        }
        void Network(Transform host,bool full)
        {
            var origin=details.sites[frame.Room];
            float w=full?152:76,h=full?94:52;
            Vector2 At(MapSite s)=>full?new Vector2(130+s.x*167,146+s.y*110):
                new Vector2(148+(s.x-origin.x)*92,150+(s.y-origin.y)*68);
            bool Shown(MapSite s)=>!s.hidden&&(full||Mathf.Abs(s.x-origin.x)<=1&&Mathf.Abs(s.y-origin.y)<=1);
            foreach(var (a,b,closed) in details.doors){
                var x=details.sites[a];var y=details.sites[b];
                if(!Shown(x)||!Shown(y))continue;
                var l=At(x);var r=At(y);
                var line=Fill(host,l.x,l.y,(l-r).magnitude,4,closed?"C95644":a==frame.Room||b==frame.Room?Gold:"667082");
                line.rectTransform.localEulerAngles=new Vector3(0,0,-Mathf.Atan2(r.y-l.y,r.x-l.x)*Mathf.Rad2Deg);
                if(closed)Label(host,"×",(l.x+r.x)/2-9,(l.y+r.y)/2-12,18,24,18,Red,TextAnchor.MiddleCenter,true);
            }
            for(int n=0;n<details.sites.Count;n++){
                int id=n;var s=details.sites[id];if(!Shown(s))continue;
                var pos=At(s);bool here=id==frame.Room,near=frame.Exits.Contains(id);
                string label=s.title+"\n"+(here?"所在":MapStatus(s,!full));
                var b=Fill(host,pos.x-w/2,pos.y-h/2,w,h,here?"294445":"313549");
                b.name=(full?"Plan ":"Map ")+s.title;
                Label(b.transform,label,1,0,w-2,h,full?18:14,near?Gold:TextColor,TextAnchor.MiddleCenter);
                if(here){
                    for(int edge=0;edge<2;edge++){
                        Fill(b.transform,0,edge*(h-3),w,3,Mint);
                        Fill(b.transform,edge*(w-3),0,3,h,Mint);
                    }
                }
                if(near)Fill(b.transform,0,0,w,2,Gold);
                if(!full)stops[id]=new Vector2(pos.x,-pos.y);
            }
        }
        void TravelLabels()
        {
            if(!forward||frame==null)return;
            bool valid=frame.Exits.Contains(doorChoice);
            string target=doorChoice<0?"":details.sites[doorChoice].title;
            forward.interactable=valid;
            forward.name=walkLabel.text=walking?(paused?"继续":"停步"):"前进";
            foreach(var pair in routes){
                var button=pair.Value;
                button.image.color=C(pair.Key==doorChoice?"755321":"202A39",.96f);
                button.GetComponent<IsolationFrame>().mark=pair.Key==doorChoice;
                button.image.SetVerticesDirty();
            }
            RefreshBearing();
            direction.text=doorChoice<0?"转向通道或用 WASD 走入":!valid?target+" · 仅供规划，无直通门":
                frame.Title+" → "+target+"\n"+MapStatus(details.sites[doorChoice]);
            travelText.text=walking?$"{(paused?"暂停":"行进")}  {progress:P0}   ·   {walkSpeed}×"+
                (paused&&pointButtons.Count>0?"  ·  点物件退回检查":""):
                valid&&details.sites[doorChoice].objective&&frame.beforeSeal.HasValue?$"回程 {frame.beforeSeal} 格 → 封门后 {frame.afterSeal} 格":
                frame.departureNotice??"WASD 移动   右键拖动 / Q E 转向";
            for(int i=0;i<speedButtons.Count;i++)
                {
                var btn=speedButtons[i];
                bool active=walkSpeed==(i==2?5:i+1);
                var effect=btn.GetComponent<IsolationFrame>();
                if(effect.mark!=active){effect.mark=active;btn.image.SetVerticesDirty();}
            }
        }
        void WalkAction()
        {
            if(walking){manual=false;paused=!paused;waitForRelease=paused;TravelLabels();return;}
            if(ticket!=null||!frame.Exits.Contains(doorChoice))return;
            manual=false;OfferWalk(doorChoice,false);
        }
        void OfferWalk(int target,bool recheck)
        {
            var binding=input;
            int origin=frame.Room;
            focusIndex=-1;
            var offer=binding.PrepareWalk(target);
            if(recheck&&offer.Status!=WalkStatus.ConfirmRisk){offer.Ticket?.Cancel();return;}
            if(offer.Ticket==null)return;
            doorChoice=target;
            TravelLabels();
            ticket=offer.Ticket;
            void StartStep(){
                if(ticket!=offer.Ticket)return;
                if(ticket.Begin()!=WalkStart.Started){
                    RecheckWalk(binding,origin,target);
                    return;
                }
                walking=true;paused=false;
                progress=manual?Vector2.Dot(interior.Feet,interior.Axis(target))/HospitalInterior.End:0;
                if(!manual)interior.Pose(interior.Feet,interior.Angle(target),0);
                lastPercent=-1;
                foreach(var b in travelBlocked)if(b)b.interactable=false;
                TravelLabels();
            }
            if(offer.Status==WalkStatus.Ready)StartStep();
            else Confirm("进门将发生尸变",string.Join("、",frame.AtRisk.Select(u=>u.name+" "+u.infection+"%"))+
                " 再走一步将转敌。先结算感染，再消杀。剩余抑制剂 "+frame.Doses+" 瓶。","仍然进入",StartStep);
        }
        void RecheckWalk(IMapInput previous,int origin,int target)
        {
            if(input!=null&&input!=previous&&frame.Room==origin&&frame.Exits.Contains(target))
                OfferWalk(target,true);
        }
        void Retreat()=>Retreat(true);
        void Retreat(bool reset)
        {
            ticket?.Cancel();ticket=null;walking=paused=false;progress=0;
            foreach(var b in travelBlocked)if(b)b.interactable=true;
            if(reset)interior.Pose(Vector2.zero,interior.Heading,0);
            manual=false;marker.gameObject.SetActive(false);
            marker.anchoredPosition=stops[frame.Room]-new Vector2(5,-5);
            TravelLabels();
        }
        static readonly string[] Compass={"北","东北","东","东南","南","西南","西","西北"};
        void RefreshBearing()
        {
            int octant=Mathf.RoundToInt(interior.Heading/45)%8;
            bearing.text=frame.Title+"    /    "+Compass[octant]+"    ·    "+frame.Exits.Count+" 条通道";
        }
        void LookAround(Keyboard keys)
        {
            var mouse=Mouse.current;
            float yaw=0,tilt=0;
            if(mouse!=null){
                if(mouse.rightButton.wasPressedThisFrame)
                    dragLook=RectTransformUtility.RectangleContainsScreenPoint((RectTransform)interior.transform,mouse.position.ReadValue());
                if(!mouse.rightButton.isPressed)dragLook=false;
                if(dragLook){
                    var delta=mouse.delta.ReadValue()*(230f/Mathf.Max(1,Screen.height));
                    yaw=delta.x;tilt=-delta.y;
                }
            }
            if(keys!=null){
                int turn=(keys.eKey.isPressed||keys.rightArrowKey.isPressed?1:0)-(keys.qKey.isPressed||keys.leftArrowKey.isPressed?1:0);
                yaw+=turn*Time.unscaledDeltaTime*108;
            }
            if(yaw==0&&tilt==0)return;
            if(!interior)return;
            int old=interior.Facing;
            interior.Turn(yaw,tilt);
            if(frame==null)return;
            if(!walking&&old!=interior.Facing){doorChoice=interior.Facing;TravelLabels();}
            else RefreshBearing();
        }

        void MoveInside(Vector2 next)
        {
            const float gate=HospitalInterior.Gate;
            Vector2 before=interior.Feet;
            foreach(var wing in interior.wings){
                Vector2 d=interior.Axis(wing.Key);
                float along=Vector2.Dot(next,d),side=Vector2.Dot(next,new Vector2(d.y,-d.x));
                if(along<gate||Mathf.Abs(side)>1.93f)continue;
                var entry=interior.AlongLane(wing.Key,next);
                interior.Pose(entry,interior.Heading,(entry-before).magnitude);
                manual=true;
                OfferWalk(wing.Key,false);
                return;
            }
            // Cabinet and trolley footprints occupy the corners and the blind ends.
            for(int n=0;n<4;n++){
                Vector2 d=n==0?Vector2.up:n==1?Vector2.right:n==2?Vector2.down:Vector2.left;
                float limit=(interior.Mask&(1<<n))==0?2.34f:gate-.01f;
                float excess=Vector2.Dot(next,d)-limit;
                if(excess>0)next-=d*excess;
            }
            if(Mathf.Min(Mathf.Abs(next.x),Mathf.Abs(next.y))>1.9f){
                if(Mathf.Abs(before.x)>Mathf.Abs(before.y))next.y=Mathf.Sign(next.y)*1.9f;
                else next.x=Mathf.Sign(next.x)*1.9f;
            }
            interior.Pose(next,interior.Heading,(next-before).magnitude);
        }
        void TickTrip(Keyboard keys)
        {
            if(frame==null||input==null||modal)return;
            if(closedFrame==Time.frameCount)return;
            if(ticket!=null&&!walking){Retreat();waitForRelease=true;return;}
            LookAround(keys);
            if(keys!=null){
                if(keys.escapeKey.wasPressedThisFrame&&walking){Retreat();waitForRelease=true;return;}
                if(!walking)for(int k=0;k<4;k++){
                    if(!keys[(Key)((int)Key.Digit1+k)].wasPressedThisFrame)continue;
                    var team=details.people.Where(person=>!person.escort).OrderBy(person=>CostumeFor(person.job)).ToArray();
                    var assigned=new HashSet<int>();
                    var unique=team.Select(person=>CostumeFor(person.job)).ToHashSet();
                    foreach(var member in team){
                        int slot=CostumeFor(member.job);
                        if(!assigned.Add(slot)){slot=Enumerable.Range(0,4).First(n=>!unique.Contains(n)&&!assigned.Contains(n));assigned.Add(slot);}
                        if(slot==k){observer=member.id;Draw();return;}
                    }
                }
                if((!walking||paused)&&pointButtons.Count>0){
                    if(keys.tabKey.wasPressedThisFrame){
                        int step=keys.shiftKey.isPressed?-1:1;
                        if(focusIndex<0&&step<0)focusIndex=0;
                        focusIndex=(focusIndex+step+pointButtons.Count)%pointButtons.Count;
                        pointButtons[focusIndex].Select();return;
                    }
                    if(focusIndex>=0&&UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject!=pointButtons[focusIndex].gameObject)
                        focusIndex=-1;
                    if(focusIndex>=0&&(keys.enterKey.wasPressedThisFrame||!walking&&keys.spaceKey.wasPressedThisFrame)){
                        pointButtons[focusIndex].onClick.Invoke();return;
                    }
                }
                if(keys.spaceKey.wasPressedThisFrame){WalkAction();return;}
            }
            var stepInput=keys==null?Vector2.zero:new Vector2(
                (keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0),
                (keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0));
            bool pressed=stepInput!=Vector2.zero;
            if(!pressed)waitForRelease=false;
            if(waitForRelease)return;
            if(pressed){
                Vector2 deltaMove=(stepInput.x*interior.Right+stepInput.y*interior.Forward).normalized*
                    Mathf.Min(.28f,Time.unscaledDeltaTime*3.45f*walkSpeed);
                var next=interior.Feet+deltaMove;
                if(!walking){MoveInside(next);return;}
                if(!manual||paused){manual=true;paused=false;TravelLabels();}
                var axis=interior.Axis(doorChoice);
                next=interior.AlongLane(doorChoice,next);
                float along=Vector2.Dot(next,axis);
                if(along<HospitalInterior.Gate&&Vector2.Dot(deltaMove,axis)<0){
                    Retreat(false);
                    MoveInside(next);
                    return;
                }
                progress=along/HospitalInterior.End;
                interior.Pose(next,interior.Heading,deltaMove.magnitude);
            }else{
                if(!walking||paused)return;
                if(manual){paused=true;TravelLabels();return;}
                progress=Mathf.Min(1,progress+Time.unscaledDeltaTime*walkSpeed/10);
                Vector2 axis=interior.Axis(doorChoice);
                var next=Vector2.MoveTowards(interior.Feet,axis*(progress*HospitalInterior.End),
                    Time.unscaledDeltaTime*walkSpeed*3.45f);
                interior.Pose(next,interior.Heading,(next-interior.Feet).magnitude);
            }
            if(stops.TryGetValue(doorChoice,out var end)){
                var origin=stops[frame.Room];
                var delta=end-origin;
                var inset=delta.normalized*(Mathf.Abs(delta.x)>0?44:32);
                marker.gameObject.SetActive(true);
                marker.anchoredPosition=Vector2.Lerp(origin+inset,end-inset,progress)-new Vector2(5,-5);
            }
            int percent=Mathf.RoundToInt(progress*100);
            if(percent!=lastPercent){
                lastPercent=percent;
                travelText.text=$"{(interior.Swing>0&&interior.Swing<92?"推门":progress>.52f&&details.sites[doorChoice].enemyCount>0?"发现感染者":"行进")}  {percent}%   ·   {walkSpeed}×";
            }
            if(progress<1)return;
            var arriving=ticket;ticket=null;walking=false;
            waitForRelease=true;
            var binding=input;
            int sourceRoom=frame.Room,target=doorChoice;
            crossingRoom=target;
            crossingYaw=interior.Heading;
            var result=arriving.Arrive();
            if(result==Reply.Invalid||result==Reply.Expired)crossingRoom=-1;
            if(result==Reply.Expired)RecheckWalk(binding,sourceRoom,target);
            else if(result==Reply.Invalid)Retreat();
        }
        int lastPercent=-1;
    }
}
