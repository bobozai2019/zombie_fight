using System.Collections.Generic;
using UnityEngine;

namespace Expedition.Hospital
{
    // Local XZ metres. Each wing is built facing +Z and rotated into the room graph.
    internal sealed partial class HospitalShell
    {
        readonly List<Vector3> vertices=new(), normals=new();
        readonly List<Color32> colors=new();
        readonly List<Vector2> surfaces=new();
        readonly List<int> triangles=new();
        const int Steel=0x364456,Dark=0x182131,Black=0x0B1521,Enamel=0xA7B7B4,
            Green=0x478080,Gold=0xFFC24A,Red=0xAC3836,White=0xDDEEE5;
        Quaternion rotation=Quaternion.identity;
        void Quad(Vector3 p,Vector3 u,Vector3 v,int hex,int kind)
        {
            int index=vertices.Count;
            var normal=Vector3.Cross(u,v).normalized;
            var color=new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);
            for(int k=0;k<4;k++){
                vertices.Add(p+(k==1||k==2?u:-u)+(k>=2?v:-v));
                colors.Add(color);normals.Add(normal);surfaces.Add(new Vector2(kind,0));
            }
            triangles.Add(index);triangles.Add(index+1);triangles.Add(index+2);
            triangles.Add(index);triangles.Add(index+2);triangles.Add(index+3);
        }
        void Box(float x,float y,float z,float w,float h,float d,int color,int kind=0)
        {
            var p=rotation*new Vector3(x,y,z);
            var u=rotation*Vector3.right*(w*.5f);
            var v=rotation*Vector3.up*(h*.5f);
            var f=rotation*Vector3.forward*(d*.5f);
            Quad(p+f,u,v,color,kind);Quad(p-f,-u,v,color,kind);
            Quad(p+u,-f,v,color,kind);Quad(p-u,f,v,color,kind);
            Quad(p+v,u,-f,color,kind);Quad(p-v,u,f,color,kind);
        }
        void Floor(float z,float w,float depth)
        {
            Box(0,-.06f,z,w,.12f,depth,0x718087,1);
            Box(0,3.68f,z,w,.16f,depth,0x687780,3);
        }
        void Light(float z)
        {
            Box(0,3.54f,z,1.62f,.12f,.72f,Dark);
            Box(0,3.469f,z,1.45f,.035f,.59f,0x809FA2);
            for(int j=-1;j<=1;j++)Box(0,3.44f,z+j*.166f,1.36f,.04f,.108f,0xCCFFF7,5);
        }
        void Cross(float x,float y,float z)
        {
            Box(x,y,z,.62f,.62f,.058f,0x933537);
            Box(x,y,z-.04f,.39f,.13f,.02f,White);
            Box(x,y,z-.04f,.13f,.39f,.02f,White);
        }
        void Barrier(float z)
        {
            Box(0,1.8f,z,4.4f,3.6f,.12f,Steel);
            Box(0,1.48f,z-.09f,3.66f,2.96f,.13f,Dark);
            foreach(int s in new[]{-1,1}){
                float x=.824f*s;
                Box(x,1.41f,z-.18f,1.62f,2.82f,.1f,0x69828B);
                Box(x,1.92f,z-.26f,.87f,1.03f,.08f,Dark);
                Box(x,1.92f,z-.31f,.70f,.87f,.04f,0x163240);
                Box(x,2.2f,z-.34f,.67f,.038f,.02f,0x608187);
                Box(x,1.02f,z-.26f,1.6f,.15f,.07f,Steel);
                Box(.19f*s,1.17f,z-.33f,.07f,.46f,.12f,Enamel);
                Box(x,.22f,z-.25f,1.56f,.39f,.04f,Steel);
            }
            Box(0,3.09f,z-.2f,1.1f,.11f,.18f,0xFF5844,5);
            for(int j=0;j<2;j++)Box(0,.93f+j*.62f,z-.43f,3.68f,.29f,.08f,Gold,4);
        }
        void Wall(float x,float width)
        {
            Box(x,1.8f,3.68f,width,3.6f,.16f,0xBDC8BC,2);
            Box(x,.64f,3.58f,width,1.28f,.066f,Green,2);
            Box(x,.11f,3.515f,width,.22f,.08f,Steel);
            Box(x,1.28f,3.51f,width,.105f,.10f,Dark);
            Box(x,1.34f,3.49f,width,.034f,.06f,Enamel);
            Box(x,3.48f,3.5f,width,.24f,.23f,Steel);
        }
        void DeadEnd(int style)
        {
            Wall(0,7.2f);
            Box(0,2.12f,3.5f,3.86f,1.39f,.12f,Dark);
            for(int i=-1;i<=1;i++){
                float x=i*1.221f;
                Box(x,2.12f,3.4f,1.145f,1.22f,.08f,0x1C3545);
                for(int t=0;t<5;t++)Box(x,2.63f-t*.118f,3.328f,1.15f,.083f,.048f,0x5A7378);
                if(style%2==0){
                    Box(x,.55f,3.08f,1.18f,.13f,.63f,0x446478);
                    Box(x,.84f,3.34f,1.18f,.6f,.14f,0x547789);
                    for(int s=-1;s<=1;s+=2)Box(x+s*.46f,.25f,3.1f,.07f,.5f,.47f,Steel);
                }else{
                    Box(x,.53f,3.11f,1.21f,1.06f,.7f,0x628A84);
                    Box(x,1.09f,3.06f,1.23f,.09f,.84f,Enamel);
                    for(int j=0;j<3;j++){
                        Box(x,.23f+.31f*j,2.74f,1.13f,.28f,.05f,0x85A39B);
                        Box(x,.28f+.31f*j,2.69f,.31f,.038f,.07f,Steel);
                    }
                }
            }
            Cross(2.5f,2.25f,3.5f);
        }
        void Wing(bool closed,int style)
        {
            int paint=(style%4) switch {0=>0xE8B644,1=>0x57C7C0,2=>0xF49A75,_=>0xA7B9FF};
            Wall(-2.87f,1.46f);Wall(2.87f,1.46f);
            Box(0,3.33f,3.62f,4.36f,.54f,.32f,Steel);
            Box(0,3.27f,3.42f,2.54f,.39f,.1f,Dark);
            Box(0,3.025f,3.41f,2.54f,.055f,.1f,closed?Red:paint,5);
            Cross(2.85f,2.11f,3.47f);
            for(int s=-1;s<=1;s+=2){
                Box(s*2.09f,1.53f,3.58f,.23f,3.06f,.44f,Steel);
                Box(s*2.09f,1.54f,3.348f,.09f,2.98f,.04f,Enamel);
                Box(s*2.09f,.66f,3.3f,.22f,1.1f,.073f,Gold,4);
                Box(s*2.09f,2.74f,3.29f,.12f,.34f,.06f,closed?0xFC5042:0x7EFFCE,5);
            }
            if(closed){Barrier(3.76f);return;}
            const float end=HospitalInterior.Threshold, length=end-3.6f, center=end-length*.5f;
            Floor(center,4.32f,length);
            for(int s=-1;s<=1;s+=2){
                Box(s*2.24f,1.8f,center,.16f,3.6f,length,0x9CAFAF,2);
                Box(s*2.15f,.64f,center,.08f,1.28f,length,Green,2);
                Box(s*2.06f,1.21f,center,.13f,.11f,length,Enamel);
                Box(s*2.08f,.11f,center,.14f,.22f,length,Dark);
                Box(s*1.92f,3.47f,center,.26f,.22f,length,Steel);
                Box(s*2.05f,1.96f,5.1f,.16f,1.32f,1.68f,Dark);
                Box(s*1.96f,1.96f,5.1f,.03f,1.14f,1.54f,0x1B303C);
                for(int j=0;j<5;j++)Box(s*1.93f,2.46f-.115f*j,5.1f,.04f,.065f,1.56f,Steel);
                Box(s*1.53f,.009f,center,.075f,.012f,length,0xDBB15F);
                Box(s*1.94f,1.52f,end-.08f,.45f,3.04f,.16f,Steel);
                Box(s*1.75f,1.51f,end-.16f,.08f,3.02f,.03f,Enamel);
            }
            Light(4.72f);
            Box(0,3.26f,end-.08f,4.32f,.68f,.16f,Steel);
            Box(0,3.1f,end-.18f,1.38f,.085f,.054f,0x94FFD9,5);
            for(int s=-1;s<=1;s+=2)
                Box(1.94f*s,2.2f,3.55f,.053f,1.42f,.36f,paint);
            Box(0,.008f,(end+1.66f)*.5f,.13f,.01f,end-1.66f,paint);
            for(int j=0;j<6;j++)Box(0,.018f,2.28f+j*.1f,.94f-.15f*j,.01f,.116f,paint);
        }
        // Hinge at local origin. The same leaf is mirrored for the opposite jamb.
        public Mesh Leaf()
        {
            rotation=Quaternion.identity;
            Box(.85f,1.47f,0,1.70f,2.91f,.095f,0x67838A);
            Box(.85f,.57f,0,1.61f,1.05f,.12f,Steel);
            Box(.85f,.23f,0,1.59f,.32f,.135f,0x74858A);
            Box(.85f,2.02f,0,1.03f,1.05f,.13f,Dark);
            Box(.85f,2.02f,0,.87f,.91f,.15f,0x173848);
            Box(.85f,2.31f,0,.84f,.053f,.16f,0x52727C);
            Box(1.60f,1.48f,0,.06f,2.88f,.13f,Dark);
            Box(.85f,1.21f,0,1.38f,.16f,.23f,Dark);
            Box(.85f,1.21f,0,1.27f,.10f,.26f,Gold,4);
            return Finish("Swing door");
        }
        public Mesh Build(int room,int open,int closed)
        {
            Floor(0,7.2f,7.2f);Light(0);
            for(int n=0;n<4;n++){
                rotation=Quaternion.Euler(0,n*90,0);
                if(((open|closed)&(1<<n))!=0)Wing((closed&(1<<n))!=0,room+n);
                else DeadEnd(room+n);
                // Painted steel trolley, recessed wheels and medicine drawers at each corner.
                for(int a=-1;a<=1;a+=2)for(int b=-1;b<=1;b+=2)
                    Box(2.89f+.4f*a,.055f,2.94f+.34f*b,.13f,.11f,.13f,Dark);
                Box(2.89f,.59f,2.94f,1.02f,1,.91f,Steel);
                Box(2.89f,1.12f,2.94f,1.12f,.09f,1.02f,Enamel);
                for(int j=0;j<3;j++){
                    Box(2.89f,.31f+.3f*j,2.46f,.94f,.27f,.05f,0x72908D);
                    Box(2.89f,.36f+.3f*j,2.41f,.32f,.043f,.07f,Dark);
                }
                Box(2.36f,.61f,2.95f,.06f,.48f,.14f,White);
                Box(2.36f,.61f,2.95f,.06f,.14f,.48f,White);
            }
            return Finish("Hospital junction");
        }
        Mesh Finish(string title)
        {
            var mesh=new Mesh{name=title};
            mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetNormals(normals);
            mesh.SetUVs(0,surfaces);mesh.SetTriangles(triangles,0);
            vertices.Clear();colors.Clear();normals.Clear();surfaces.Clear();triangles.Clear();
            rotation=Quaternion.identity;
            return mesh;
        }
    }
}
