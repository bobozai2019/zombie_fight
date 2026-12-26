using UnityEngine;
using UnityEngine.UI;

namespace Expedition.Hospital
{
    // Keep the entire button clickable while tinting only its four corners.
    public sealed class PickupCorners : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive())return;
            mesh.Clear();
            Rect r=graphic.rectTransform.rect;
            void Bar(float x,float y,float w,float h)
            {
                int first=mesh.currentVertCount;
                mesh.AddVert(new Vector3(x,y),Color.white,Vector2.zero);
                mesh.AddVert(new Vector3(x,y+h),Color.white,Vector2.zero);
                mesh.AddVert(new Vector3(x+w,y+h),Color.white,Vector2.zero);
                mesh.AddVert(new Vector3(x+w,y),Color.white,Vector2.zero);
                mesh.AddTriangle(first,first+1,first+2);
                mesh.AddTriangle(first,first+2,first+3);
            }
            for(int i=0;i<4;i++){
                Bar(i%2==0?r.xMin:r.xMax-16,i<2?r.yMin:r.yMax-3,16,3);
                Bar(i%2==0?r.xMin:r.xMax-3,i<2?r.yMin:r.yMax-12,3,12);
            }
        }
    }
}
