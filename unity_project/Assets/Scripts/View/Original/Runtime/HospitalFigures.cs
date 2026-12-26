using UnityEngine;

namespace Expedition.Hospital
{
    // H3D-FIG. All figures are built facing local -Z, with the root between the boots.
    internal sealed partial class HospitalShell
    {
        static readonly int[] coats={0x49637A,0xB9542A,0xC3DBCC,0x677957};
        static readonly int[] trim={0xF8BD4A,0xFFD471,0x2B897F,0xA2BD8B};

        // A tapered segment with independent face normals keeps the facets legible at arm's length.
        void Segment(Vector3 a,Vector3 b,float start,float end,int color,float depth=1,int count=8)
        {
            var axis=(b-a).normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.z)>.88f?Vector3.up:Vector3.forward).normalized;
            var v=Vector3.Cross(axis,u)*depth;
            Vector3 Edge(int i){
                float t=(i+.5f)*(Mathf.PI*2/count);
                return u*Mathf.Cos(t)+v*Mathf.Sin(t);
            }
            void Face(Vector3 p,Vector3 q,Vector3 r,Vector3 s,bool triangle=false){
                int k=vertices.Count;
                var normal=Vector3.Cross(q-p,r-p).normalized;
                var paint=new Color32((byte)(color>>16),(byte)(color>>8),(byte)color,255);
                vertices.Add(p);vertices.Add(q);vertices.Add(r);
                if(!triangle)vertices.Add(s);
                for(int i=0;i<(triangle?3:4);i++){
                    colors.Add(paint);normals.Add(normal);surfaces.Add(new Vector2(7,0));
                }
                triangles.Add(k);triangles.Add(k+1);triangles.Add(k+2);
                if(!triangle){triangles.Add(k);triangles.Add(k+2);triangles.Add(k+3);}
            }
            for(int i=0;i<count;i++){
                var l=Edge(i);var r=Edge(i+1);
                Face(a+l*start,a+r*start,b+r*end,b+l*end);
                Face(a,a+r*start,a+l*start,a,true);
                Face(b,b+l*end,b+r*end,b,true);
            }
        }
        void Detail(float x,float y,float z,float w,float h,float d,int color)=>Box(x,y,z,w,h,d,color,7);

        public Mesh Figure(int role,bool sick,bool held=false,bool patient=false)
        {
            int job=sick?Mathf.Max(0,role-3):role;
            int coat=patient?0x75BFB9:sick?role switch {0=>0x7B6154,1=>0x925047,2=>0x817443,_=>coats[job]}:coats[job];
            int band=sick?0x973331:trim[job];
            int skin=sick?0x91A181:0xD39C77, pants=sick?0x45383A:0x25354A;
            float lean=sick?-.14f:0;
            int wound=0x721F2A;
            for(int side=-1;side<=1;side+=2){
                float x=side*(sick?.18f:.14f), z=side*(sick?.15f:.07f);
                Vector3 knee=new(x,.54f,z-.06f);
                Segment(new(x,.12f,z),knee,.088f,.11f,pants);
                Segment(knee,new(.096f*side,.94f,0),.107f,.139f,pants);
                Detail(x,.086f,z-.049f,.186f,.17f,.31f,Dark);
                Detail(x,.023f,z-.049f,.19f,.043f,.314f,Black);
                Detail(x,.518f,z-.159f,.147f,.153f,.062f,sick?coat:Steel);
            }
            Segment(new(0,.84f,0),new(0,1.04f,0),.226f,.209f,pants,.72f);
            Segment(new(0,1,0),new(0,1.38f,lean),.219f,.288f,coat,.68f);
            Segment(new(0,1.38f,lean),new(0,1.46f,lean),.288f,.17f,coat,.68f);
            Segment(new(0,.95f,0),new(0,1.03f,0),.235f,.235f,Dark,.78f);
            Detail(.111f,.997f,-.161f,.123f,.139f,.084f,Steel);
            Segment(new(0,1.41f,lean),new(0,1.57f,lean),.093f,.083f,skin);
            if(!sick&&!patient){
                Detail(0,1.243f,-.174f,.322f,.29f,.075f,Dark);
                Detail(0,1.337f,-.216f,.19f,.035f,.016f,band);
                Detail(0,1.24f,.196f,.35f,.4f,.175f,Steel);
                Detail(0,1.303f,.297f,.32f,.067f,.045f,band);
                for(int j=-1;j<=1;j++)Detail(j*.109f,1.146f,-.234f,.095f,.13f,.064f,Steel);
                if(job==2){
                    Detail(0,1.27f,-.247f,.132f,.041f,.023f,Red);
                    Detail(0,1.27f,-.247f,.041f,.132f,.023f,Red);
                }
            }
            float f=lean+(sick?-.1f:-.031f);
            Segment(new(0,1.489f,f),new(0,1.61f,f),.092f,.146f,skin,1.12f);
            Segment(new(0,1.61f,f),new(0,1.767f,f+.016f),.146f,.126f,skin,1.12f);
            if(!sick||role>=3){
                int helmet=job==2?White:job==3?coat:Steel;
                Segment(new(0,1.69f,f),new(0,1.803f,f),.171f,.111f,helmet,1.11f);
                Detail(0,1.707f,f-.127f,.295f,.036f,.175f,helmet);
                Detail(0,1.744f,f-.155f,.094f,.04f,.029f,band);
            }else{
                Segment(new(0,1.738f,f),new(.026f,1.786f,f),.144f,.098f,0x47443C);
                Detail(-.079f,1.692f,f-.118f,.068f,.137f,.041f,wound);
            }
            for(int side=-1;side<=1;side+=2){
                Detail(.061f*side,1.63f,f-.124f,.089f,.054f,.057f,sick?0x463438:Dark);
                Detail(.061f*side,1.629f,f-.154f,sick?.025f:.044f,.017f,.012f,sick?0xFFBC69:0x8EB6BE);
                Vector3 shoulder=new(.251f*side,1.356f,lean);
                Vector3 elbow=new(.344f*side,sick?1.23f:1.084f,sick?-.39f:-.063f);
                Vector3 wrist=new(.284f*side,sick?1.40f+side*.1f:1.028f,sick?-.66f:-.34f);
                if(held){elbow=new(.328f*side,1.3f,-.32f);wrist=new(.207f*side,1.48f,-.57f);}
                if(patient)wrist=new(.058f*side,1.14f,-.22f);
                Segment(shoulder,elbow,.117f,.088f,coat);
                Segment(Vector3.Lerp(shoulder,elbow,.36f),Vector3.Lerp(shoulder,elbow,.58f),.115f,.106f,band);
                Segment(elbow,wrist,.082f,.057f,sick?skin:coat);
                Segment(wrist,wrist+new Vector3(0,-.042f,-.079f),.071f,.058f,sick?skin:Dark);
                if(sick)for(int j=-1;j<=1;j++)
                    Segment(wrist+new Vector3(j*.032f,-.03f,-.05f),wrist+new Vector3(j*.046f,-.074f,-.14f),.018f,.012f,skin);
            }
            if(sick){
                Detail(0,1.596f,f-.156f,.039f,.068f,.042f,0x748165);
                Detail(.011f,1.536f,f-.123f,.136f,.082f,.05f,wound);
                for(int j=-2;j<=2;j++){
                    if(j!=1)Detail(.011f+j*.023f,1.561f,f-.152f,.019f,j==-1?.029f:.016f,.019f,0xEDDAAB);
                    if(j!=0)Detail(.011f+j*.022f,1.509f,f-.152f,.017f,.014f,.016f,0xB9A588);
                }
                Detail(.063f,1.31f,lean-.166f,.137f,.16f,.047f,wound);
                Detail(.022f,1.2f,lean-.151f,.053f,.14f,.035f,Red);
                if(role==2)Segment(new(0,1.45f,f-.063f),new(0,1.53f,f-.081f),.127f,.086f,0x9ABA40);
            }else{
                Detail(0,1.55f,f-.129f,.2f,.096f,.066f,patient?White:Steel);
                if(!patient&&!held){
                    Detail(.211f,1.026f,-.414f,.093f,.119f,.335f,Dark);
                    Detail(.211f,1.067f,-.582f,.06f,.057f,.163f,Steel);
                }
            }
            return Finish(patient?"Survivor":(sick?"Infected ":"Squad ")+role);
        }

        internal static float Barrel(int role)=>role==3?.936f:role==1?.795f:.662f;
        public Mesh Muzzle()
        {
            for(int i=0;i<7;i++){
                var rot=Quaternion.Euler(0,0,i*360f/7);
                var ray=rot*new Vector3(i%2==0?.114f:.073f,0,.12f);
                Segment(Vector3.zero,ray,.028f,.004f,0xFFAB39,1,4);
            }
            Segment(Vector3.zero,Vector3.forward*.24f,.071f,.007f,0xFFFAD4);
            return Finish("Flash");
        }

        // Local to the eye, +Z down the barrel. Left support and right trigger hand.
        public Mesh Equipment(int role,bool melee)
        {
            int sleeve=coats[role], stripe=trim[role];
            void Arm(Vector3 elbow,Vector3 wrist){
                Segment(elbow,wrist,.095f,.062f,sleeve);
                Segment(Vector3.Lerp(elbow,wrist,.64f),Vector3.Lerp(elbow,wrist,.76f),.079f,.077f,stripe);
                Segment(Vector3.Lerp(elbow,wrist,.86f),wrist,.073f,.072f,Dark);
                Segment(wrist,wrist+new Vector3(0,.031f,.084f),.065f,.061f,0x303945);
            }
            Arm(new(.33f,-.325f,.146f),new(.142f,-.19f,.352f));
            if(melee){
                Arm(new(-.34f,-.34f,.12f),new(-.192f,-.18f,.36f));
                Detail(-.19f,-.16f,.457f,.052f,.123f,.085f,Dark);
                Detail(-.212f,-.147f,.51f,.294f,.299f,.057f,Steel);
                Detail(-.212f,-.033f,.477f,.297f,.035f,.013f,stripe);
                Detail(.144f,-.16f,.434f,.043f,.21f,.053f,Dark);
                Detail(.144f,-.083f,.434f,.139f,.023f,.059f,Steel);
                Segment(new(.144f,-.083f,.434f),new(.181f,.139f,.596f),.04f,.011f,Enamel,.34f,5);
                return Finish("Blade and guard");
            }
            bool compact=role==0||role==2;
            Arm(new(-.28f,-.34f,.141f),new(.089f,-.176f,compact?.38f:.536f));
            Detail(.143f,-.177f,.423f,.059f,.138f,.084f,Black);
            Detail(.143f,-.119f,.477f,.082f,.077f,compact?.234f:.364f,Dark);
            Detail(.143f,-.093f,.476f,.075f,.044f,compact?.23f:.36f,Steel);
            Detail(.143f,-.092f,.367f,.073f,.039f,.026f,0x526476);
            for(int j=-1;j<=1;j+=2)Detail(.143f+.025f*j,-.064f,.396f,.011f,.024f,.03f,Gold);
            float tip=Barrel(role);
            Segment(new(.143f,-.098f,.563f),new(.143f,-.098f,tip),.026f,.023f,Black);
            Detail(.143f,-.069f,compact?.57f:.652f,.012f,.021f,.02f,Gold);
            for(int j=0;j<4;j++)Detail(.143f,-.115f,.441f+j*.021f,.087f,.044f,.009f,0x536676);
            if(!compact){
                Detail(.143f,-.137f,.612f,.081f,.073f,.149f,sleeve);
                Detail(.143f,-.141f,.659f,.087f,.078f,.016f,stripe);
                Detail(.143f,-.207f,.494f,.058f,.123f,.083f,Dark);
            }
            if(role==3){
                Segment(new(.143f,-.033f,.38f),new(.143f,-.033f,.605f),.052f,.042f,Black);
                Segment(new(.143f,-.033f,.373f),new(.143f,-.033f,.38f),.041f,.042f,0x416678);
                Detail(.143f,-.032f,.37f,.042f,.004f,.003f,Gold);
                Detail(.143f,-.032f,.37f,.004f,.042f,.003f,Gold);
            }
            return Finish("Weapon "+role);
        }
    }
}
