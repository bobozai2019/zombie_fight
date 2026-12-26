using System;
using Expedition.Contracts;
using UnityEngine;

namespace Expedition.Bootstrap
{
    [DefaultExecutionOrder(-500)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        public const string ResourceKey="Expedition/Presentation";
        IPresentation presentation;
        Controllers.HospitalSession hospital;
        public static string ProfileDirectory { get; set; }
#if UNITY_EDITOR
        public Hospital.HospitalCampaign HospitalForTests=>hospital.Current;
#endif
        void Awake()
        {
            var prefabs=Resources.LoadAll<GameObject>(ResourceKey);
            if(prefabs.Length!=1 || prefabs[0].GetComponents<IPresentation>().Length!=1)
                throw new InvalidOperationException("Expected exactly one IPresentation at "+ResourceKey);
            var folder=ProfileDirectory??System.IO.Path.Combine(Application.persistentDataPath,"Expedition",Application.isEditor?"Editor":"Player");
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // Only a GUID-named sibling of a candidate can participate in a release rehearsal.
            string rehearsal = Environment.GetEnvironmentVariable("EXPEDITION_REHEARSAL");
            if (Guid.TryParseExact(rehearsal, "N", out var id))
            {
                var package = System.IO.Directory.GetParent(Application.dataPath);
                if (!package.Name.StartsWith("Candidate-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Release rehearsal requires a candidate");
                folder = System.IO.Path.Combine(package.Parent.FullName, "Rehearsal-" + id.ToString("N"));
                StartCoroutine(Rehearse(folder));
            }
#endif
            var store=new Hospital.HospitalStore(folder);
            hospital=new Controllers.HospitalSession(store.data,store,()=>store.notice);
            presentation=Instantiate(prefabs[0]).GetComponent<IPresentation>();
            presentation.Mount(hospital);
        }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Collections.IEnumerator Rehearse(string folder)
        {
            yield return null;
            yield return null;
            bool fresh = !System.IO.File.Exists(System.IO.Path.Combine(folder, "hospital-v3.json"));
            bool valid = fresh
                ? hospital.Stage == HospitalStage.Camp && hospital.BindCamp().Request(CampAction.Depart) == Reply.Applied
                : hospital.Stage == HospitalStage.Map && hospital.CanResumeIsolation;
            valid &= hospital.Stage == HospitalStage.Map && !hospital.IsIsolation && hospital.Current.trip.at == 0;
            presentation.Unmount();
            Destroy(((MonoBehaviour)presentation).gameObject);
            hospital.High();
            presentation = Instantiate(Resources.Load<GameObject>(ResourceKey)).GetComponent<IPresentation>();
            presentation.Mount(hospital);
            yield return null;
            yield return null;
            valid &= hospital.IsIsolation && hospital.Stage == HospitalStage.Map && hospital.Current.attempt == 1;
            presentation.Unmount();
            Destroy(((MonoBehaviour)presentation).gameObject);
            hospital.MainGame();
            presentation = Instantiate(Resources.Load<GameObject>(ResourceKey)).GetComponent<IPresentation>();
            presentation.Mount(hospital);
            yield return null;
            valid &= hospital.Stage == HospitalStage.Map && hospital.LastSave == SaveOutcome.Written;
            Debug.Log("Rehearsal " + (fresh ? "fresh" : "resume") + " " + valid);
            Application.Quit(valid ? 0 : 1);
        }
#endif
        void OnDestroy()
        {
            if(presentation is MonoBehaviour root && root) presentation.Unmount();
            hospital?.Detach();
        }
    }
}
