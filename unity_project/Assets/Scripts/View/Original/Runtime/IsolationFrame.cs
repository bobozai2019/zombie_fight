using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Expedition
{
    [RequireComponent(typeof(Image))]
    public class IsolationFrame : BaseMeshEffect, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public bool panel,primary,mark;
        bool over,down;
        Button button;
        Text label;
        bool Enabled=>button&&button.IsInteractable();
        public static Color Ink(string rgb){ColorUtility.TryParseHtmlString("#"+rgb,out var color);return color;}
        Color C(string c)=>Ink(c);
        protected override void Awake()
        {
            base.Awake();
            button=GetComponent<Button>();
            label=GetComponentInChildren<Text>(true);
        }
        protected override void OnDisable(){over=down=false;base.OnDisable();}
        public void OnPointerEnter(PointerEventData e){over=true;graphic.SetVerticesDirty();}
        public void OnPointerExit(PointerEventData e){over=down=false;graphic.SetVerticesDirty();}
        public void OnPointerDown(PointerEventData e){down=true;graphic.SetVerticesDirty();}
        public void OnPointerUp(PointerEventData e){down=false;graphic.SetVerticesDirty();}
        bool prev;
        static readonly Color Active=new Color32(151,112,58,255), Seat=new Color32(55,102,93,255),
            Here=new Color32(237,178,94,255), Reachable=new Color32(47,117,100,255), Party=new Color32(36,80,74,255);
        bool Selected
        {
            get
            {
                Color value=graphic.color;
                return value==Active||value==Seat||value==Here||value==Reachable||value==Party;
            }
        }
        // A map location remains marked even when it cannot be entered again.
        bool ShowSelection=>Enabled?(Selected||mark):name.StartsWith("Cell ")&&graphic.color==Here;
        void LateUpdate()
        {
            if(button&&prev!=Enabled){prev=Enabled;graphic.SetVerticesDirty();}
            if(button&&label&&!name.StartsWith("Cell ")) label.color=Enabled?(primary?C("171C1E"):C("FFF4D3")):C("A6A7B2");
        }
        public override void ModifyMesh(VertexHelper vh)
        {
            if(!IsActive())return;
            vh.Clear();
            Rect r=graphic.rectTransform.rect;
            float w=r.width,h=r.height;
            void Quad(float x,float y,float width,float height,Color color)
            {
                float x0=r.xMin+x,x1=x0+width,y1=r.yMax-y,y0=y1-height;
                int i=vh.currentVertCount;
                vh.AddVert(new Vector3(x0,y0),color,Vector2.zero);
                vh.AddVert(new Vector3(x0,y1),color,Vector2.zero);
                vh.AddVert(new Vector3(x1,y1),color,Vector2.zero);
                vh.AddVert(new Vector3(x1,y0),color,Vector2.zero);
                vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
            }
            void Box(int margin,int cut,Color color)
            {
                for(int i=0;i<cut;i+=2)
                {
                    int x=margin+cut-i;
                    Quad(x,margin+i,w-2*x,2,color);Quad(x,h-margin-i-2,w-2*x,2,color);
                }
                int top=margin+cut;
                Quad(margin,top,w-2*margin,h-2*top,color);
            }
            var ink=C("181923");var yellow=C("FFCA4B");
            bool selected=ShowSelection;
            bool map=name.StartsWith("Cell ");
            bool danger=(Enabled||map)&&graphic.color==C("733E3D");
            var face=panel?C("272A3B"):!Enabled&&!map?C("343748"):primary?down?C("EAA932"):over?C("FFDB79"):yellow:
                danger?C("512C35"):Enabled&&down?ink:Enabled&&over?C("4E5268"):selected?C("474040"):!Enabled&&map?C("272A3B"):C("393D51");
            bool compact=name.StartsWith("Action ");
            Box(0,panel||compact?6:8,ink);
            Box(2,panel||compact?4:6,danger?C("F16A4A"):Enabled&&(over||selected)?C("FFDB79"):Enabled||panel?C("797170"):C("414455"));
            Box(4,panel||compact?2:4,face);
            if(panel)
            {
                Quad(8,4,w-16,10,ink);
                for(int y=0;y<10;y+=2)
                    for(int x=18-y;x+12<w-8;x+=24) Quad(x,4+y,12,2,yellow);
                Quad(8,h-8,w-16,4,yellow);
            }
            else if(button&&!Enabled&&!map&&w>=44&&h>=36)
            {
                // Draw inside the top-right corner, above the centred label.
                // No child Graphic or extra pointer target is introduced.
                var lockInk=C("A6A7B2");
                float x=w-18;
                Quad(x,8,10,6,lockInk);
                Quad(x+2,4,6,2,lockInk);
                Quad(x+2,6,2,2,lockInk);
                Quad(x+6,6,2,2,lockInk);
                Quad(x+4,10,2,2,ink);
            }
            else if(selected)
            {
                for(int i=0;i<4;i++){
                    Quad(i%2==0?4:w-20,i<2?4:h-8,16,4,yellow);
                    Quad(i%2==0?4:w-8,i<2?4:h-20,4,16,yellow);
                }
            }
        }
    }
}
