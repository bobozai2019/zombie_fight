using UnityEngine;

namespace Expedition
{
    public sealed class ExpeditionView : MonoBehaviour
    {
        public AudioClip[] sounds;
        Font font;
        internal void Initialize(Contracts.IHospitalSession hospital)
        {
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","Microsoft YaHei UI","SimHei","Arial"},32);
            gameObject.AddComponent<Hospital.HospitalDirector>().Open(this,font,hospital);
        }
        void OnDestroy(){if(font)Destroy(font);}
    }
}
