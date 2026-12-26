using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Object;

namespace Expedition.Hospital
{
    // One renderer per expedition. Canvas pages borrow it until the next Draw.
    internal sealed class HospitalStageRig
    {
        readonly GameObject root;
        internal readonly Camera eye;
        internal readonly RenderTexture target;
        internal readonly Material surface;
        readonly Mesh leaf;
        readonly MeshFilter spark;
        internal void Flash(bool visible)=>spark.gameObject.SetActive(visible);
        readonly MeshFilter[] approach=new MeshFilter[4];
        readonly Dictionary<(int role,bool sick,bool held),Mesh> figures=new();
        readonly Dictionary<(int role,bool melee),Mesh> tools=new();
        readonly List<MeshFilter> people=new();
        int used;
        internal readonly MeshFilter weapon;
        readonly HospitalShell builder=new();
        readonly MeshFilter current,next;
        readonly Transform[,] hinges=new Transform[2,8];
        // Finite geometry variants live until the game view itself is disposed.
        readonly Dictionary<int,Mesh> rooms=new();
        readonly Dictionary<(Supply type,int state),Mesh> supplies=new();
        readonly Dictionary<(bool hard,int room,int id),MeshFilter> objects=new();
        readonly Dictionary<(bool hard,int room),int> orientations=new();
        readonly List<MeshFilter> displayed=new(4);
        internal int Builds {get;private set;}

        internal HospitalStageRig()
        {
            root=new GameObject("Hospital rendering");
            root.transform.position=new Vector3(0,-3000,0);
            surface=new Material(Resources.Load<Shader>("Expedition/HospitalInterior"));
            current=Part(root.transform,"Room",null);
            next=Part(root.transform,"Next room",null);
            for(int i=0;i<approach.Length;i++)approach[i]=Part(next.transform,"Approaching "+i,null);
            leaf=builder.Leaf();
            for(int n=0;n<4;n++){
                var rotation=Quaternion.Euler(0,n*90,0);
                for(int bank=0;bank<2;bank++)for(int side=0;side<2;side++){
                    var t=Part(bank==0?current.transform:next.transform,"Door",leaf).transform;
                    t.localPosition=rotation*new Vector3(side==0?-1.7f:1.7f,0,HospitalInterior.Threshold);
                    t.localRotation=rotation;
                    t.localScale=new Vector3(side==0?1:-1,1,1);
                    hinges[bank,2*n+side]=t;
                }
            }
            target=new RenderTexture(1280,640,24,RenderTextureFormat.ARGB32){name="Hospital view",filterMode=FilterMode.Bilinear};
            target.Create();
            eye=new GameObject("First person",typeof(Camera)).GetComponent<Camera>();
            eye.transform.SetParent(root.transform,false);
            eye.targetTexture=target;eye.cullingMask=1<<30;
            eye.clearFlags=CameraClearFlags.SolidColor;eye.backgroundColor=new Color(.035f,.06f,.09f);
            eye.allowHDR=false;eye.allowMSAA=false;eye.depth=-60;
            weapon=Part(eye.transform,"First person equipment",null);
            spark=Part(weapon.transform,"Muzzle",builder.Muzzle());
            eye.fieldOfView=68;eye.aspect=2;eye.nearClipPlane=.04f;eye.farClipPlane=38;
        }

        MeshFilter Part(Transform parent,string label,Mesh mesh)
        {
            var go=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            go.layer=30;go.transform.SetParent(parent,false);
            go.GetComponent<MeshRenderer>().sharedMaterial=surface;
            var filter=go.GetComponent<MeshFilter>();
            filter.sharedMesh=mesh;
            return filter;
        }

        internal Mesh Room(int id,int mask,int closed)
        {
            // HospitalShell uses only the four colour variants and the door layout.
            int key=((id&3)<<8)|(closed<<4)|mask;
            if(!rooms.TryGetValue(key,out var mesh)){
                mesh=builder.Build(id,mask,closed);
                rooms.Add(key,mesh);Builds++;
            }
            return mesh;
        }

        internal int Orientation(bool hard,int room,float heading)
        {
            if(orientations.TryGetValue((hard,room),out int n))return n;
            n=Mathf.RoundToInt(heading/90)%4;
            orientations.Add((hard,room),n);
            return n;
        }
        internal MeshFilter Place(bool hard,int room,int id,Supply type,int state,int corner)
        {
            if(!supplies.TryGetValue((type,state),out var mesh)){
                mesh=builder.SupplyMesh(type,state);
                supplies.Add((type,state),mesh);
            }
            if(!objects.TryGetValue((hard,room,id),out var model)){
                model=Part(current.transform,"Supply "+id,mesh);
                objects.Add((hard,room,id),model);
            }
            model.sharedMesh=mesh;
            var turn=Quaternion.Euler(0,corner*90,0);
            model.transform.localPosition=turn*(type==Supply.Patient?new Vector3(2.18f,0,2.21f):new Vector3(2.89f,1.166f,2.94f));
            model.transform.localRotation=turn*Quaternion.Euler(0,45,0);
            displayed.Add(model);
            model.gameObject.SetActive(true);
            return model;
        }

        Mesh Figure(int role,bool sick,bool held=false)
        {
            var key=(role,sick,held);
            if(!figures.TryGetValue(key,out var mesh))figures.Add(key,mesh=builder.Figure(role,sick,held));
            return mesh;
        }
        internal MeshFilter Person(int id,int role,bool sick,bool held,Vector3 at,float yaw)
        {
            if(used==people.Count)people.Add(Part(current.transform,"Person",null));
            var filter=people[used++];
            filter.name=(sick?"Enemy ":"Member ")+id;
            filter.sharedMesh=Figure(role,sick,held);
            filter.transform.localPosition=at;
            filter.transform.localRotation=Quaternion.Euler(0,yaw,0);
            filter.transform.localScale=Vector3.one;
            filter.gameObject.SetActive(true);
            return filter;
        }
        internal void Equip(int job,bool melee=false)
        {
            var key=(job,melee);
            if(!tools.TryGetValue(key,out var mesh))tools.Add(key,mesh=builder.Equipment(job,melee));
            spark.transform.localPosition=new Vector3(.143f,-.098f,HospitalShell.Barrel(job));
            weapon.sharedMesh=mesh;
            weapon.transform.localScale=Vector3.one;
            weapon.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            weapon.gameObject.SetActive(true);
        }
        internal void PrepareGroup(int count)
        {
            if(count>0)Figure(0,true);
        }
        void Configure(int bank,int mask)
        {
            for(int i=0;i<8;i++){
                Transform t=hinges[bank,i];
                bool visible=(mask&(1<<(i/2)))!=0;
                if(t.gameObject.activeSelf!=visible)t.gameObject.SetActive(visible);
                if(bank==0)t.localRotation=Quaternion.Euler(0,i/2*90,0);
            }
        }
        internal void Enter(int room,int mask,int closed)
        {
            HideNext();
            foreach(var model in displayed)model.gameObject.SetActive(false);
            displayed.Clear();
            for(int i=0;i<used;i++)people[i].gameObject.SetActive(false);
            used=0;
            Flash(false);
            surface.SetFloat("_Safe",room<0?1:0);
            weapon.gameObject.SetActive(false);
            current.sharedMesh=Room(room,mask,closed);
            Configure(0,mask);
            surface.SetFloat("_GunLight",0);
            Enable(true);
        }
        internal void ShowNext(Mesh mesh,int direction,int mask,int count)
        {
            var rotation=Quaternion.Euler(0,90*direction,0);
            next.transform.localPosition=rotation*Vector3.forward*HospitalInterior.End;
            next.sharedMesh=mesh;
            Configure(1,mask&~(1<<((direction+2)%4)));
            for(int i=0;i<approach.Length;i++){
                var body=approach[i];
                body.gameObject.SetActive(i<count);
                if(i>=count)continue;
                body.sharedMesh=Figure(0,true);
                body.transform.localPosition=rotation*new Vector3((i-(count-1)*.5f)*1.1f,0,1.72f);
                body.transform.localRotation=rotation;
            }
            next.gameObject.SetActive(true);
        }
        internal void HideNext()=>next.gameObject.SetActive(false);
        internal void Swing(int n,float angle)
        {
            hinges[0,2*n].localRotation=Quaternion.Euler(0,n*90-angle,0);
            hinges[0,2*n+1].localRotation=Quaternion.Euler(0,n*90+angle,0);
        }
        internal void Enable(bool enabled){if(root)root.SetActive(enabled);}
        internal void Dispose()
        {
            if(eye)eye.targetTexture=null;
            if(root)Destroy(root);
            if(target){target.Release();Destroy(target);}
            if(surface)Destroy(surface);
            if(leaf)Destroy(leaf);
            if(spark)Destroy(spark.sharedMesh);
            foreach(var mesh in figures.Values)if(mesh)Destroy(mesh);
            foreach(var mesh in tools.Values)if(mesh)Destroy(mesh);
            foreach(var mesh in rooms.Values)if(mesh)Destroy(mesh);
            foreach(var mesh in supplies.Values)if(mesh)Destroy(mesh);
        }
    }
}
