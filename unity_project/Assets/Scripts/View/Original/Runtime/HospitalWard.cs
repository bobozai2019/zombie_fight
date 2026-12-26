using System;
using System.Collections.Generic;
using System.Linq;
using Expedition.Contracts;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector
    {
        // Number keys retain each role even after another member falls.
        static int Costume(CombatAlly a)=>a.job switch {2=>3,3=>2,1=>1,_=>0};
        static string Number(CombatFoe e)=>(e.pos+(e.extra?4:0)).ToString("00");
        sealed class Body
        {
            internal int id;
            internal MeshFilter model;
            internal Vector3 origin;
            internal Quaternion rotation;
            internal RectTransform tag,hit;
            internal float since=-1;
            internal bool hurt,rear;
        }
        readonly List<Body> cast=new();
        int viewer,turnActor,turnRound;
        float battleHeading;
        bool folded,playing;
        float StageWidth=>folded?1280:960;
        CombatAlly[] crew=Array.Empty<CombatAlly>();
        Text eyeText;
        void ResetCast()
        {
            cast.Clear();
            if(session.Stage==HospitalStage.Combat)return;
            viewer=turnActor=turnRound=0;
            crew=Array.Empty<CombatAlly>();
        }
        // Only the view is overridden. A manual camera never changes the acting unit.
        void FollowTurn()
        {
            var frame=combatInput.Frame;
            int actor=active?.id??0;
            if(actor!=turnActor||frame.round!=turnRound||viewer!=0&&!crew.Any(a=>a.id==viewer)){
                turnActor=actor;
                turnRound=frame.round;
                viewer=actor!=0?actor:crew.FirstOrDefault()?.id??0;
            }
            if(viewer!=0)observer=viewer;
        }
        void Look(int id)
        {
            if(playing||modal||!viewLease.Active)return;
            if(!crew.Any(a=>a.id==id))return;
            viewer=observer=id;Draw();
        }
        // Keep the job key when someone falls. Duplicate jobs take unused keys.
        int ViewSlot(int index)
        {
            int role=Costume(crew[index]);
            if(Array.FindIndex(crew,a=>Costume(a)==role)==index)return role;
            int duplicate=index-crew.Take(index).Select(Costume).Distinct().Count();
            return Enumerable.Range(0,4).Except(crew.Select(Costume)).ElementAt(duplicate);
        }
        void ViewKeys(Keyboard keys)
        {
            if(keys.escapeKey.wasPressedThisFrame){Look(active?.id??crew.FirstOrDefault()?.id??0);return;}
            for(int key=0;key<4;key++)
                if(keys[(Key)((int)Key.Digit1+key)].wasPressedThisFrame)
                    for(int i=0;i<crew.Length;i++)if(ViewSlot(i)==key){Look(crew[i].id);return;}
        }
        Body BodyFor(int id)=>cast.FirstOrDefault(b=>b.id==id);
        void Place(int id,int role,bool enemy,bool held,Vector3 pos,float yaw)
        {
            var model=interior.Person(id,role,enemy,held,pos,yaw);
            cast.Add(new Body{id=id,model=model,origin=pos,rotation=model.transform.localRotation});
        }
        void Focus(CombatAlly ally,bool melee,int target=0)
        {
            if(ally==null)return;
            var body=BodyFor(ally.id);
            if(body==null)return;
            var foe=encounter.Opponent(ally.id);
            var aim=BodyFor(target);
            float yaw=battleHeading;
            if(aim!=null&&aim!=body){
                var toward=aim.origin-body.origin;
                yaw=Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg;
            }
            interior.Observe(ally.id,ally.job,new Vector2(body.origin.x,body.origin.z),yaw,melee);
            if(foe!=null)interior.Equipment.transform.localScale=Vector3.one*.72f;
            else interior.Equipment.transform.localScale=Vector3.one;
            eyeText.text=ally.name+"  /  "+(foe==null?"第一人称":"被"+Number(foe)+"抓住");
        }
        Vector2 ScreenAnchor(Body body)
        {
            if(body.id==interior.Viewer)return new Vector2(StageWidth*.5f,529);
            Vector3 v=interior.Eye.WorldToViewportPoint(body.model.transform.position+Vector3.up*1.34f);
            return new Vector2(Mathf.Clamp(v.x*StageWidth,90,StageWidth-90),Mathf.Clamp(624-v.y*444,245,565));
        }
        readonly List<Rect> occupiedTags=new(8);
        void AnimateCast()
        {
            if(cast.Count==0||!interior)return;
            float now=Time.unscaledTime;
            occupiedTags.Clear();
            occupiedTags.Add(new Rect(8,6,224,43));
            foreach(var b in cast){
                float phase=(now-b.since)/.31f;
                float pulse=phase<1?Mathf.Sin(Mathf.PI*phase):0;
                var t=b.model.transform;
                float sway=Mathf.Sin(now*2.1f+b.id)*1.15f;
                t.localRotation=b.rotation*Quaternion.Euler((b.hurt?12:-12)*pulse,0,sway);
                t.localPosition=b.origin+b.rotation*Vector3.forward*(b.hurt?.15f:-.24f)*pulse;
                if(b.tag==null)continue;
                var pos=interior.Eye.WorldToViewportPoint(t.TransformPoint(0,1.82f,-.225f));
                bool shown=!playing&&pos.z>.3f&&pos.x>.005f&&pos.x<.995f&&pos.y>-.1f&&pos.y<1.18f;
                b.tag.gameObject.SetActive(shown);
                if(b.hit){
                    // Ignore extended arms so that two adjacent targets keep separate body hits.
                    var bounds=b.model.sharedMesh.bounds;
                    var core=new Bounds(new Vector3(0,bounds.center.y,-.13f),new Vector3(.47f,bounds.size.y,.42f));
                    var hit=playing?default:interior.ProjectBox(t,core);
                    bool visible=hit.width>0&&hit.height>0;
                    b.hit.gameObject.SetActive(visible);
                    if(visible){
                        b.hit.sizeDelta=hit.size;
                        b.hit.anchoredPosition=new Vector2(hit.xMin,-hit.yMin);
                    }
                }
                if(!shown)continue;
                float x=pos.x*StageWidth,y=(1-pos.y)*444;
                float width=b.tag.rect.width;
                var slot=new Rect(Mathf.Clamp(x-width/2,3,StageWidth-width-3),Mathf.Clamp(y-(b.rear?65:31),4,407),width,25);
                // Raise reserve labels first. At the ceiling use the next clear row below.
                bool Fits(Rect r){
                    foreach(var other in occupiedTags)if(other.Overlaps(r))return false;
                    return true;
                }
                if(!Fits(slot)){
                    float start=slot.y;
                    for(int step=1;step<=16;step++){
                        slot.y=start-30*step;
                        if(slot.y>=4&&Fits(slot))break;
                        slot.y=start+30*step;
                        if(slot.y<=413&&Fits(slot))break;
                    }
                }
                occupiedTags.Add(slot);
                b.tag.anchoredPosition=new Vector2(slot.x,-slot.y);
            }
        }
        RectTransform Hotspot(Transform p,string name,float x,float y,float w,float h,Action click)
        {
            var image=Fill(p,x,y,w,h,"FFFFFF",0);image.name=name;image.raycastTarget=true;
            var button=image.gameObject.AddComponent<Button>();button.targetGraphic=image;
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            var colors=button.colors;colors.normalColor=colors.selectedColor=Color.clear;
            colors.pressedColor=colors.highlightedColor=new Color(1,.9f,.45f,.14f);colors.fadeDuration=0;
            button.colors=colors;
            button.onClick.AddListener(()=>{if(viewLease.Active&&!playing&&!modal&&image&&image.isActiveAndEnabled)click();});
            return image.rectTransform;
        }
        void Badge(float x,float y,string text,float w,bool gold)
        {
            var tag=Fill(page,x-w/2,y,w,24,Ink,.94f);
            Label(tag.transform,text,2,0,w-4,24,16,gold?Gold:TextColor,TextAnchor.MiddleCenter,true);
        }
        void EyeLabel(Transform host,float y,string name,CombatFoe attacker=null)
        {
            var tag=Fill(host,12,y,216,34,Ink,.94f);
            Fill(tag.transform,0,0,4,34,attacker==null?Gold:Red);
            eyeText=Label(tag.transform,name+"  /  "+(attacker==null?"第一人称":"被"+Number(attacker)+"抓住"),14,0,198,34,17,
                attacker==null?Gold:Red,TextAnchor.MiddleLeft,true);
        }
        void DrawWard(HashSet<int> legal,TechniqueInfo tech)
        {
            crew=encounter.Living.Where(a=>!a.escort).OrderBy(Costume).ThenBy(a=>a.position).ToArray();
            FollowTurn();
            var focus=crew.FirstOrDefault(a=>a.id==viewer)??crew.FirstOrDefault();
            var escorts=encounter.Living.Where(a=>a.escort).ToArray();
            var clip=Rect(page,"Contact",0,180,StageWidth,444);
            interior=clip.gameObject.AddComponent<HospitalInterior>();
            battleHeading=encounter.approach*90;
            interior.Fight(encounter,battleHeading);
            var facing=Quaternion.Euler(0,battleHeading,0);
            for(int i=0;i<crew.Length;i++){
                var a=crew[i];
                var pos=facing*new Vector3((i-(crew.Length-1)*.5f)*.91f,0,-.59f);
                Place(a.id,a.job,false,encounter.Opponent(a.id)!=null,pos,battleHeading+180);
            }
            for(int i=0;i<escorts.Length;i++){
                var a=escorts[i];
                Place(a.id,a.job,false,encounter.Opponent(a.id)!=null,
                    facing*new Vector3((i-(escorts.Length-1)*.5f)*.88f,0,-2.33f),battleHeading+180);
            }
            var targets=Rect(clip,"Bodies",0,0,StageWidth,444);
            var tags=Rect(clip,"Callouts",0,0,StageWidth,444);
            foreach(bool rear in new[]{false,true}){
                var row=encounter.foes.Where(e=>e.extra==rear).OrderBy(e=>e.pos).ToArray();
                for(int i=0;i<row.Length;i++){
                    var e=row[i];var partner=BodyFor(e.held);
                    float lateral=(i-(row.Length-1)*.5f)*1.12f;
                    var at=partner!=null?partner.origin+facing*Vector3.forward*1.06f:
                        facing*new Vector3(lateral+(rear?.4f:0),0,rear?2.27f:1.48f);
                    Place(e.id,e.type,true,partner!=null,at,battleHeading);
                    var body=cast[^1];
                    if(e.Max>=100)body.model.transform.localScale=Vector3.one*1.26f;
                    var tag=Fill(tags,0,0,partner!=null?126:46,25,Ink,.92f);
                    string label=Number(e)+(partner!=null?" × "+encounter.NameOf(e.held):"");
                    Label(tag.transform,label,1,0,tag.rectTransform.rect.width-2,25,16,legal.Contains(e.id)?Gold:Red,TextAnchor.MiddleCenter,true);
                    body.tag=tag.rectTransform;
                    body.rear=rear&&partner==null;
                    if(legal.Contains(e.id)){
                        body.hit=Hotspot(targets,"Enemy "+e.id,0,0,1,1,()=>PreviewAction(e.id));
                        if(body.rear)body.hit.SetAsFirstSibling();
                        Hotspot(body.tag,"Callout "+e.id,0,0,body.tag.rect.width,25,()=>PreviewAction(e.id));
                    }
                }
            }
            EyeLabel(page,190,focus?.name??"",encounter.Opponent(viewer));
            Focus(focus,focus?.job==0);
            savedRoom=encounter.at;
            savedHeading=crossingRoom==encounter.at?crossingYaw:battleHeading;
            savedFeet=Vector2.zero;
            Cards(legal,tech,escorts);
            AnimateCast();
        }
        void Cards(HashSet<int> legal,TechniqueInfo tech,CombatAlly[] escorts)
        {
            var enemies=encounter.foes.OrderBy(e=>e.extra).ThenBy(e=>e.pos).ToArray();
            Fill(page,0,126,1280,54,Ink);
            float w=1280f/Math.Max(4,enemies.Length);
            float left=(1280-enemies.Length*w)/2;
            for(int i=0;i<enemies.Length;i++){
                var e=enemies[i];var aim=e.aim;bool hit=legal.Contains(e.id);
                float x=left+w*i;
                string target=aim.targets.Count>1?"全队":aim.targets.Count==0?"落空":encounter.NameOf(aim.targets[0]);
                if(aim.targets.Count==1&&encounter.Enemy(aim.targets[0]) is CombatFoe recipient)
                    target=Number(recipient)+" "+target;
                string intent=e.fx.skipAt>0?"透支跳过":e.stun>0?"眩晕":aim.move+"→"+target;
                string range=hit&&tech.type!="mark"?" −"+e.ranges[selected]:"";
                string locked=string.Join("、",crew.Where(a=>a.fx.releaseAt>0&&a.fx.locked==e.id).Select(a=>a.name));
                var card=Fill(page,x+2,127,w-4,52,hit?Mint:"56576A");
                Fill(card.transform,2,2,w-8,48,Panel);
                Label(card.transform,Number(e)+" "+e.name+" "+e.hp+range,4,0,w-12,22,enemies.Length>6?14:17,hit?Gold:TextColor,TextAnchor.MiddleCenter,true);
                Fill(card.transform,2,24,(w-8)*e.hp/e.Max,3,"F16A4A");
                Label(card.transform,EnemyStatus(e,true)+e.fx.Label+" "+intent+(aim.taken?" 已接":""),4,27,w-12,24,16,Red,TextAnchor.MiddleCenter);
                if(locked!="")Badge(x+w/2,181,"蓄力锁定 "+locked,w-8,true);
                if(hit)Hotspot(page,"Target "+e.id,x+2,127,w-4,52,()=>PreviewAction(e.id));
            }
            for(int i=0;i<escorts.Length;i++){
                var a=escorts[i];float step=1280f/escorts.Length,x=i*step;
                bool hit=legal.Contains(a.id);
                Fill(page,x,624,step-2,36,hit?"395953":Ink);
                Label(page,"护送 "+a.name+" "+a.hp+" 感"+a.inf+"%",x+2,624,step-6,36,16,hit?Mint:Dim,TextAnchor.MiddleCenter);
                if(hit)Hotspot(page,"Target "+a.id,x,624,step-2,36,()=>PreviewAction(a.id));
            }
            Fill(page,0,660,1280,57,Ink);
            Btn(page,"行动者",8,666,96,44,()=>Look(active?.id??0),viewer==active?.id);
            float width=1168f/Math.Max(1,crew.Length);
            for(int i=0;i<crew.Length;i++){
                var a=crew[i];float x=108+i*width;bool hit=legal.Contains(a.id);
                var foe=encounter.Opponent(a.id);
                string link=foe!=null?"缠 "+Number(foe):a.safe?"免抓":"自由";
                string state=a.dodge?"躲闪":a.cover>0?"护"+(encounter.Protectors(a.cover).ToList().IndexOf(a)+1)+encounter.NameOf(a.cover):"";
                state+=a.fx.Label+(a.inf>0?" 感"+a.inf+"%":"")+(a.wrapped?" 已包扎":"");
                var card=Fill(page,x+2,662,width-4,53,hit?Mint:a==active?Gold:"55596A");
                Fill(card.transform,2,2,width-8,49,Panel);
                Fill(card.transform,2,2,75,49,viewer==a.id?"85622D":Ink);
                Portrait(card.transform,a.job,5,4,45);
                Label(card.transform,(ViewSlot(i)+1).ToString(),50,6,24,40,18,Gold,TextAnchor.MiddleCenter,true);
                Hotspot(page,"View "+a.id,x+4,664,hit?75:width-8,49,()=>Look(a.id));
                Label(card.transform,a.name+"  "+a.hp+"/"+a.max+"  甲"+a.guard,84,1,width-94,24,17,a==active?Gold:TextColor);
                Fill(card.transform,82,25,(width-92)*a.hp/a.max,3,"F16A4A");
                Label(card.transform,link+"  "+state,84,28,width-94,23,16,foe==null?Mint:Gold);
                if(hit)Hotspot(page,"Target "+a.id,x+80,662,width-84,53,()=>PreviewAction(a.id));
            }
        }
    }
}
