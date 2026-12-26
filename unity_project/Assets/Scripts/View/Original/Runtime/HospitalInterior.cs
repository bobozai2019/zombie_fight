using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Expedition.Contracts;

namespace Expedition.Hospital
{
    public sealed class HospitalInterior : MonoBehaviour
    {
        public const float Gate=3.12f, End=13.35f, Threshold=End*.5f, HalfLane=1.59f;
        static readonly Vector2[] axes={Vector2.up,Vector2.right,Vector2.down,Vector2.left};
        public readonly Dictionary<int,int> wings=new();
        public Vector2 Feet {get;private set;}
        public float Heading {get;private set;}
        public Camera Eye {get;private set;}
        public int Facing {get;private set;}=-1;
        public int Mask {get;private set;}
        public int Sealed {get;private set;}
        public Vector2 Forward=>new(Mathf.Sin(Heading*Mathf.Deg2Rad),Mathf.Cos(Heading*Mathf.Deg2Rad));
        public Vector2 Right=>new(Forward.y,-Forward.x);
        public Vector2 Axis(int id)=>axes[wings[id]];
        public float Angle(int id)=>wings[id]*90;
        public Vector2 AlongLane(int id,Vector2 position)
        {
            Vector2 d=Axis(id),side=new(d.y,-d.x);
            float along=Mathf.Clamp(Vector2.Dot(position,d),0,End);
            float width=Mathf.Lerp(1.31f,HalfLane,Mathf.InverseLerp(1.95f,3.3f,Mathf.Abs(along-Threshold)));
            width*=Mathf.Clamp01((End-along)/2.4f);
            return d*along+side*Mathf.Clamp(Vector2.Dot(position,side),-width,width);
        }
        HospitalStageRig rig;
        Material surface=>rig.surface;
        public int MeshBuilds=>rig.Builds;
        readonly (Mesh mesh,int mask,int count)[] prepared=new (Mesh,int,int)[4];
        int warmed,enteredFrame;
        MapFrame map;
        int beyond=-1;
        public float Swing {get;private set;}
        public int Beyond=>beyond;
        public int Room {get;private set;}
        public int Entry {get;private set;}
        public bool Isolation {get;private set;}
        public int Viewer {get;private set;}
        public MeshFilter Equipment=>rig.weapon;
        public float FlashUntil {get;private set;}
        public float Pitch=>pitch;
        public int FigureCount=>figures.Count;
        readonly Dictionary<int,MeshFilter> figures=new();
        public MeshFilter Figure(int id)=>figures.TryGetValue(id,out var figure)?figure:null;
        internal MeshFilter Person(int id,int role,bool hostile,bool held,Vector3 feet,float yaw)
        {
            var model=rig.Person(id,role,hostile,held,feet,yaw);
            figures.Add(id,model);
            return model;
        }
        public int VisibleGroup {get;private set;}
        public float GunLight=>surface?surface.GetFloat(Flash):0;
        static readonly int Flash=Shader.PropertyToID("_GunLight");
        float stance,pitch,pace;
        readonly Dictionary<int,MeshFilter> models=new();
        public MeshFilter Model(int id)=>models.TryGetValue(id,out var model)?model:null;
        readonly List<(RectTransform item,int corner,MeshFilter model,RectTransform dock)> props=new();
        readonly List<Rect> taken=new(8);
        readonly Rect[] projected=new Rect[4];
        readonly List<(RectTransform rect,int id,Text text,string title,string back,string left,string right)> signs=new();

        static int Direction(MapSite from,MapSite to)
        {
            if(from.x!=to.x)return to.x>from.x?1:3;
            return to.y<from.y?0:2;
        }
        public void Build(MapFrame frame,int job,int position)
        {
            map=frame;
            stance=Mathf.Clamp((2.5f-position)/1.5f,-1,1)*.115f;
            Entry=frame.entryFrom??-1;Isolation=frame.Details.hard;
            var sites=frame.Details.sites;
            var here=sites[frame.Room];
            int first=-1;
            foreach(int id in frame.Exits){
                int n=Direction(here,sites[id]);
                wings.Add(id,n);
                Mask|=1<<n;
                if(first<0||first==frame.entryFrom)first=id;
            }
            foreach(var edge in frame.Details.doors)
                if(edge.closed&&(edge.from==frame.Room||edge.to==frame.Room))
                    Sealed|=1<<Direction(here,sites[edge.from==frame.Room?edge.to:edge.from]);
            if(frame.entryFrom is int prev&&prev>=0&&prev<sites.Count){
                var ahead=Direction(sites[prev],here);
                foreach(var edge in wings)if(edge.Value==ahead)first=edge.Key;
            }
            if(first>=0){
                int n=wings[first];
                Heading=n*90+((Mask&(1<<((n+1)%4)))!=0?38:(Mask&(1<<((n+3)%4)))!=0?-38:0);
            }
            Construct(frame.Room);
            rig.Equip(job);
        }
        internal void SetMember(int id)=>Viewer=id;
        public void Camp()
        {
            Construct(-1);
        }
        public void Fight(EncounterInfo info,float heading)
        {
            Mask=info.passages;Sealed=info.barriers;Heading=heading;
            Construct(info.at);
        }
        public void Observe(int id,int job,Vector2 feet,float heading,bool melee=false)
        {
            Viewer=id;
            foreach(var item in figures)item.Value.gameObject.SetActive(item.Key!=id);
            rig.Equip(job,melee);
            pitch=0;
            Pose(feet,heading,0);
        }
        void Construct(int room)
        {
            Room=room;enteredFrame=Time.frameCount;
            rig=GetComponentInParent<HospitalDirector>().StageRig();
            rig.Enter(room,Mask,Sealed);
            Eye=rig.eye;
            var size=((RectTransform)transform).sizeDelta;
            Eye.aspect=size.x/size.y;
            Eye.fieldOfView=map!=null?74:room<0?64:69;
            var image=gameObject.AddComponent<RawImage>();
            image.texture=rig.target;image.raycastTarget=false;
            if(!GetComponent<RectMask2D>())gameObject.AddComponent<RectMask2D>();
            Pose(Vector2.zero,Heading,0);
        }
        void Prepare(int id)
        {
            int n=wings[id];
            if(prepared[n].mesh)return;
            int mask=0,closed=0;
            var sites=map.Details.sites;
            foreach(var edge in map.Details.doors){
                if(edge.from!=id&&edge.to!=id)continue;
                int other=edge.from==id?edge.to:edge.from;
                int bit=1<<Direction(sites[id],sites[other]);
                if(edge.closed)closed|=bit;else mask|=bit;
            }
            int count=Mathf.Min(4,sites[id].enemyCount);
            rig.PrepareGroup(count);
            prepared[n]=(rig.Room(id,mask,closed),mask,count);
        }
        void Join(int id)
        {
            if(id==beyond)return;
            if(beyond>=0)rig.Swing(wings[beyond],0);
            beyond=id;
            if(id<0){VisibleGroup=0;rig.HideNext();return;}
            Prepare(id);
            int n=wings[id];
            var slot=prepared[n];
            VisibleGroup=slot.count;
            rig.ShowNext(slot.mesh,n,slot.mask,slot.count);
        }
        void Passage()
        {
            int id=-1;
            float distance=0;
            foreach(var wing in wings){
                float d=Vector2.Dot(Feet,axes[wing.Value]);
                if(d>=Gate-.001f){distance=d;id=wing.Key;break;}
            }
            Join(id);
            float angle=92*Mathf.SmoothStep(0,1,Mathf.InverseLerp(Threshold-1.55f,Threshold-.18f,distance));
            if(id>=0&&angle!=Swing)rig.Swing(wings[id],angle);
            Swing=angle;
            float push=Mathf.Sin(Mathf.PI*Swing/92);
            Equipment.transform.localPosition+=new Vector3(-.03f,-.08f,.05f)*push;
        }
        public void Fire()
        {
            FlashUntil=Time.unscaledTime+.115f;
            surface.SetFloat(Flash,1);
            rig.Flash(true);
        }
        void LateUpdate()
        {
            // Warm one connected room per frame, facing exit first. Keep a synchronous fallback for fast input.
            if(map!=null&&Time.frameCount!=enteredFrame&&warmed<map.Exits.Count){
                if(Facing>=0&&!prepared[wings[Facing]].mesh)Prepare(Facing);
                else{
                    while(warmed<map.Exits.Count&&prepared[wings[map.Exits[warmed]]].mesh)warmed++;
                    if(warmed<map.Exits.Count)Prepare(map.Exits[warmed++]);
                }
            }
            if(FlashUntil>0){
                float intensity=Mathf.Clamp01((FlashUntil-Time.unscaledTime)/.115f);
                surface.SetFloat(Flash,intensity);
                rig.Flash(intensity>.4f);
            }
        }
        void OnDisable()=>rig?.Enable(false);
        void OnEnable()=>rig?.Enable(true);
        public void Sign(RectTransform rect,int id)
        {
            var text=rect.GetComponentInChildren<Text>();
            string title=text.text,route=title.Substring(title.IndexOf('·'));
            signs.Add((rect,id,text,title,"身后 "+route,"左侧 "+route,"右侧 "+route));
        }
        internal static Supply Kind(MapPoint point,bool foil)=>point.kind switch {
            "patient"=>Supply.Patient,"vial"=>Supply.Vial,"facility"=>Supply.Station,
            "note"=>foil?Supply.Wrapper:Supply.Chart,
            _=>point.key.pointId==4?Supply.Cache:Supply.Case
        };
        internal RectTransform PatientLabel;
        MeshFilter patient;
        internal void Prop(RectTransform item,MapPoint point,Supply type,RectTransform dock)
        {
            int id=point.key.pointId;
            int shift=rig.Orientation(map.Details.hard,Room,Heading);
            int n=(shift+(id switch {1=>0,2=>3,3=>1,_=>2}))%4;
            int state=point.claimed?2:point.inspected&&type!=Supply.Vial&&type!=Supply.Wrapper?1:0;
            var model=rig.Place(map.Details.hard,Room,id,type,state,n);
            if(type==Supply.Patient)patient=model;
            models.Add(id,model);
            props.Add((item,n,model,dock));
        }
        // Signed distances to a clipping plane, positive inside.
        static bool ClipEdge(ref Vector3 a,ref Vector3 b,float da,float db)
        {
            if(da<0&&db<0)return false;
            if(da<0)a=Vector3.LerpUnclamped(a,b,da/(da-db));
            else if(db<0)b=Vector3.LerpUnclamped(a,b,da/(da-db));
            return true;
        }

        internal Rect ProjectBox(Transform model,Bounds bounds)
        {
            var matrix=Eye.transform.worldToLocalMatrix*model.localToWorldMatrix;
            var size=((RectTransform)transform).rect.size;
            float left=size.x,right=0,top=size.y,bottom=0;
            float slope=Mathf.Tan(Eye.fieldOfView*.5f*Mathf.Deg2Rad);
            float near=Eye.nearClipPlane,aspect=Eye.aspect;
            void Include(Vector3 p){
                float x=(.5f+.5f*p.x/(p.z*slope*aspect))*size.x;
                float y=(.5f-.5f*p.y/(p.z*slope))*size.y;
                left=Mathf.Min(left,x);right=Mathf.Max(right,x);
                top=Mathf.Min(top,y);bottom=Mathf.Max(bottom,y);
            }
            // Only clip combat bodies. Partially hidden pickups keep their fallback buttons.
            for(int i=0;i<4;i++){
                var corner=bounds.center+new Vector3((i&1)==0?-bounds.extents.x:bounds.extents.x,0,
                    (i&2)==0?-bounds.extents.z:bounds.extents.z);
                var a=matrix.MultiplyPoint3x4(corner-Vector3.up*bounds.extents.y);
                var b=matrix.MultiplyPoint3x4(corner+Vector3.up*bounds.extents.y);
                if(map!=null){
                    if(a.z<.1f||b.z<.1f)return default;
                }else if(!ClipEdge(ref a,ref b,a.z-near,b.z-near)||
                          !ClipEdge(ref a,ref b,a.z*slope-a.y,b.z*slope-b.y)||
                          !ClipEdge(ref a,ref b,a.z*slope+a.y,b.z*slope+b.y))continue;
                Include(a);Include(b);
            }
            if(left>=right||top>=bottom)return default;
            return Rect.MinMaxRect(Mathf.Max(0,left-5),Mathf.Max(0,top-5),Mathf.Min(size.x,right+5),Mathf.Min(size.y,bottom+5));
        }
        public void Turn(float yaw,float tilt=0)
        {
            pitch=Mathf.Clamp(pitch+tilt,-82,82);
            Pose(Feet,Heading+yaw,0);
        }
        public void Pose(Vector2 feet,float heading,float stride)
        {
            Feet=feet;Heading=Mathf.Repeat(heading,360);
            Facing=-1;
            float best=.66f;
            var f=Forward;
            foreach(var wing in wings){
                float dot=Vector2.Dot(f,axes[wing.Value]);
                if(dot>best){best=dot;Facing=wing.Key;}
            }
            pace+=stride*5.4f;
            float bob=stride>0?Mathf.Sin(pace):0;
            var eye=feet-Right*stance;
            Eye.transform.localPosition=new Vector3(eye.x,1.59f+bob*.025f,eye.y);
            Eye.transform.localRotation=Quaternion.Euler(pitch+2,Heading,0);
            if(map==null)return;
            Equipment.transform.localPosition=new Vector3(bob*.012f,-.01f-Mathf.Abs(bob)*.014f,0);
            Passage();
            Layout();
        }
        Vector3 Project(Vector2 p,float y)
        {
            var v=Eye.WorldToViewportPoint(Eye.transform.parent.position+new Vector3(p.x,y,p.y));
            return new Vector3(960*v.x,480*(1-v.y),v.z);
        }
        bool Occupied(Rect area)
        {
            foreach(var r in taken)if(area.Overlaps(r))return true;
            return false;
        }
        void Layout()
        {
            int l=0,r=0;
            foreach(var (rect,id,text,title,back,left,right) in signs){
                var axis=Axis(id);
                bool inLane=Vector2.Dot(Feet,axis)>Gate-.05f;
                rect.gameObject.SetActive(beyond<0||id==beyond);
                var v=Project(axis*(inLane?End+3.38f:3.42f),3.2f);
                float delta=Mathf.DeltaAngle(Heading,Angle(id));
                bool shown=v.z>.3f&&v.x>-90&&v.x<1050&&Mathf.Abs(delta)<80;
                text.text=shown?title:Mathf.Abs(delta)>112?back:delta<0?left:right;
                rect.localScale=shown?Vector3.one:Vector3.one*.88f;
                float x=shown?Mathf.Clamp(v.x,110,850):delta<0?72:888;
                float y=shown?Mathf.Clamp(v.y,74,117):170+52*(delta<0?l++:r++);
                rect.anchoredPosition=new Vector2(x-73*rect.localScale.x,-y+23*rect.localScale.x);
            }
            taken.Clear();
            for(int i=0;i<props.Count;i++){
                var (item,n,model,dock)=props[i];
                Rect box=ProjectBox(model.transform,model.sharedMesh.bounds);
                bool visible=box.width>=16&&box.height>=14&&box.xMin>=0&&box.xMax<=960&&box.yMin>=0&&box.yMax<=480&&
                    Mathf.Max(Mathf.Abs(Feet.x),Mathf.Abs(Feet.y))<3.3f;
                foreach(var other in taken)if(box.Overlaps(other))visible=false;
                if(visible)taken.Add(box);
                projected[i]=visible?box:default;
            }
            // A fallback button must never steal the click from an on-screen model.
            for(int i=0;i<props.Count;i++){
                var (item,_,model,dock)=props[i];
                Rect box=projected[i];
                bool visible=box.width>0;
                if(PatientLabel&&model==patient){
                    PatientLabel.gameObject.SetActive(visible);
                    if(visible)PatientLabel.anchoredPosition=new Vector2(Mathf.Clamp(box.center.x-67,0,826),-Mathf.Max(46,box.yMin-29));
                }
                if(dock.gameObject.activeSelf==visible)dock.gameObject.SetActive(!visible);
                if(!visible){
                    float x=837;
                    Rect slot;
                    do{
                        slot=new Rect(x,471-dock.rect.height,110,dock.rect.height);
                        if(!Occupied(slot))break;
                        x-=124;
                    }while(x>=0);
                    dock.anchoredPosition=new Vector2(slot.xMin,-slot.yMin);
                    taken.Add(slot);
                    box=slot;
                }
                item.localScale=new Vector3(box.width/item.rect.width,box.height/item.rect.height,1);
                item.anchoredPosition=new Vector2(box.center.x,-box.yMax);
            }
            if(props.Count==0)return;
            foreach(var sign in signs){
                var t=sign.rect;
                if(!t.gameObject.activeSelf)continue;
                var p=t.anchoredPosition;
                var area=new Rect(p.x,-p.y,t.rect.width*t.localScale.x,t.rect.height*t.localScale.y);
                if(Occupied(area)){
                    for(int row=0;row<6;row++){
                        area.y=51+row*53;
                        if(!Occupied(area))break;
                    }
                    t.anchoredPosition=new Vector2(p.x,-area.y);
                }
                taken.Add(area);
            }
        }
    }
}
