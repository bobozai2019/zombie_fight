using UnityEngine;

namespace Expedition.Hospital
{
    internal enum Supply { Case, Cache, Vial, Chart, Wrapper, Station, Patient }

    internal sealed partial class HospitalShell
    {
        // Model origin is on the trolley top. Negative Z faces the centre of the room.
        public Mesh SupplyMesh(Supply type,int state)
        {
            rotation=Quaternion.identity;
            bool open=state!=0,empty=state==2;
            switch(type){
                case Supply.Patient:return Figure(2,false,false,true);
                case Supply.Vial:
                    Bottle(0,0,0,1);
                    break;
                case Supply.Chart:
                    rotation=Quaternion.Euler(17,0,0);
                    Box(0,.313f,0,.46f,.61f,.07f,0x874535,6);
                    Box(0,.307f,-.046f,.40f,.55f,.038f,0xE7DDB6,6);
                    Box(0,.57f,-.084f,.22f,.083f,.046f,Steel,6);
                    Box(0,.61f,-.084f,.13f,.04f,.054f,Enamel,6);
                    Box(-.098f,.44f,-.07f,.124f,.042f,.015f,Red,6);
                    Box(-.098f,.44f,-.072f,.042f,.126f,.015f,Red,6);
                    for(int j=0;j<5;j++)Box(0,.33f-.05f*j,-.069f,j==4?.15f:.31f,.017f,.009f,Steel,6);
                    if(open)Box(.18f,.48f,-.076f,.092f,.06f,.018f,Gold,6);
                    rotation=Quaternion.identity;
                    Box(0,.17f,.15f,.15f,.34f,.033f,Dark,6);
                    break;
                case Supply.Wrapper:
                    rotation=Quaternion.Euler(35,-17,0);
                    Box(0,.186f,0,.53f,.33f,.06f,0xC1BBA5,6);
                    for(int j=-1;j<2;j++)for(int k=0;k<2;k++){
                        Box(j*.144f,.155f+k*.133f,-.04f,.11f,.105f,.052f,0x697D85,6);
                        Box(j*.144f,.15f+k*.133f,-.07f,.074f,.074f,.014f,Dark,6);
                    }
                    Box(-.245f,.21f,-.034f,.04f,.32f,.013f,Red,6);
                    break;
                default:
                    bool cache=type==Supply.Cache,station=type==Supply.Station;
                    int paint=empty?0x425552:cache?0x906632:station?0xE6E1C7:0x7D8052;
                    const int brass=0xE2C17A;
                    Box(0,.205f,0,.79f,.4f,.46f,paint,6);
                    Box(0,.055f,0,.83f,.081f,.49f,Dark,6);
                    Box(0,.398f,0,.83f,.048f,.49f,Steel,6);
                    for(int s=-1;s<=1;s+=2){
                        Box(.31f*s,.226f,0,.065f,.36f,.484f,Dark,6);
                        Box(.31f*s,.353f,-.252f,.092f,.164f,.034f,brass,6);
                        Box(.31f*s,.353f,-.273f,.052f,.08f,.02f,Steel,6);
                        Box(.403f*s,.27f,0,.044f,.084f,.21f,brass,6);
                    }
                    if(cache){
                        for(int k=-1;k<=1;k++)Box(0,.22f+.06f*k,-.25f,.34f,.036f,.038f,brass,6);
                        Box(0,.477f,0,.86f,.15f,.5f,paint,6);
                        for(int k=-1;k<=1;k++)Box(k*.23f,.557f,0,.045f,.026f,.48f,Steel,6);
                        break;
                    }
                    Box(0,.24f,-.243f,.292f,.273f,.032f,station?0x237C6A:0xB43224,6);
                    Box(0,.24f,-.265f,.21f,.066f,.025f,White,6);
                    Box(0,.24f,-.266f,.066f,.214f,.025f,White,6);
                    if(open){
                        Box(0,.421f,0,.74f,.023f,.415f,Black,6);
                        Box(0,.637f,.198f,.818f,.468f,.096f,paint,6);
                        Box(0,.639f,.141f,.719f,.361f,.04f,Dark,6);
                        if(!empty){
                            for(int j=-1;j<=0;j++)Box(-.082f+j*.17f,.496f,-.04f,.156f,.158f,.236f,0xECE1BE,6);
                            Bottle(.203f,.436f,-.04f,.52f);
                        }
                    }else{
                        Box(0,.488f,0,.818f,.139f,.479f,paint,6);
                        for(int s=-1;s<=1;s+=2)Box(s*.16f,.608f,0,.057f,.142f,.084f,Dark,6);
                        Box(0,.681f,0,.37f,.057f,.084f,Dark,6);
                        Box(0,.7f,0,.245f,.033f,.089f,brass,6);
                    }
                    break;
            }
            return Finish(type.ToString());
        }
        void Bottle(float x,float y,float z,float scale)
        {
            void Ring(float from,float to,float radius,int paint){
                var p=new Vector3(x,y+from*scale,z);
                var up=Vector3.up*((to-from)*scale*.5f);
                var a=Vector3.forward*(radius*scale);
                for(int i=1;i<=12;i++){
                    var b=Quaternion.Euler(0,i*30,0)*Vector3.forward*(radius*scale);
                    Quad(p+up+(a+b)*.5f,(b-a)*.5f,up,paint,6);
                    // Close both ends so the neck remains solid when viewed from above.
                    Cap(p,b,a,paint);Cap(p+up*2,a,b,paint);
                    a=b;
                }
            }
            Ring(0,.05f,.155f,Steel);
            Ring(.05f,.425f,.15f,0x1FC5BD);
            Ring(.13f,.318f,.154f,0xEEE7C6);
            Ring(.424f,.48f,.117f,0x87D8CE);
            Ring(.48f,.59f,.137f,0xD58A47);
            Ring(.582f,.613f,.14f,0xF1CF8A);
            Box(x,y+.224f*scale,z-.155f*scale,.135f*scale,.045f*scale,.02f*scale,Red,6);
            Box(x,y+.224f*scale,z-.155f*scale,.045f*scale,.135f*scale,.02f*scale,Red,6);
        }
        void Cap(Vector3 centre,Vector3 a,Vector3 b,int paint)
        {
            int start=vertices.Count;
            Quad(centre,a,b,paint,6);
            vertices[start]=centre;
            vertices[start+1]=centre+a;
            vertices[start+2]=centre+b;
            vertices[start+3]=centre;
        }
    }
}
