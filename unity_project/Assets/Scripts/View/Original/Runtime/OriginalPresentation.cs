using Expedition.Contracts;
using UnityEngine;

namespace Expedition
{
    public sealed class OriginalPresentation : MonoBehaviour, IPresentation
    {
        public ExpeditionView root;
        public void Mount(IHospitalSession hospital)=>root.Initialize(hospital);
        public void Unmount()
        {
            if(root)root.gameObject.SetActive(false);
        }
    }
}
