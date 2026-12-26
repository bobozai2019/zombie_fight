#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Expedition.Hospital;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Expedition.Tests
{
    public sealed class OriginalMapPilotJourney
    {
        string folder;
        static IEnumerator Click(Component root,string name)
        {
            Canvas.ForceUpdateCanvases();
            var button=root.GetComponentsInChildren<Button>().Single(b=>b.name==name);
            Assert.True(button.interactable,name);
            var rect=(RectTransform)button.transform;
            var pointer=new PointerEventData(EventSystem.current){
                position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))
            };
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,name);
            var target=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreSame(button.gameObject,target,name);
            ExecuteEvents.Execute(target,pointer,ExecuteEvents.pointerClickHandler);
            yield return null;
        }

        [UnityTearDown] public IEnumerator Stop()
        {
            Expedition.Bootstrap.GameBootstrap.ProfileDirectory=null;
            var game=SceneManager.GetSceneByPath("Assets/Scenes/Expedition.unity");
            SceneManager.SetActiveScene(SceneManager.CreateScene("Test teardown"));
            if(game.isLoaded)yield return SceneManager.UnloadSceneAsync(game);
        }

        [UnityTest] public IEnumerator PharmacyWriteFailure()
        {
            folder = Path.GetFullPath("../tmp/quality-tests/" + System.Guid.NewGuid());
            var fixture = new HospitalStore(folder);
            var game = fixture.data.normal;
            Assert.True(game.Depart(5));
            game.trip.at = 13;
            game.Here.visits = 1;
            fixture.Commit();
            Expedition.Bootstrap.GameBootstrap.ProfileDirectory = folder;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Expedition.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var panel = Object.FindAnyObjectByType<HospitalDirector>();
            yield return Click(panel,"Inspect 2");
            yield return Click(panel,"放回原处");
            yield return Click(panel,"Inspect 1");
            using (File.Open(Path.Combine(folder,"hospital-v3.json.new"),FileMode.Create,FileAccess.Write,FileShare.None))
            {
                yield return Click(panel,"Claim 1");
                Assert.True(panel.GetComponentsInChildren<Text>().Any(t => t.text.Contains("未保存")));
                var old = new HospitalStore(folder).data.normal;
                Assert.AreEqual((1,5,false), (old.trip.bandages,old.trip.doses,old.Here.Claimed(1)));
            }
            yield return Click(panel,"重试保存");
            Assert.False(panel.GetComponentsInChildren<Text>().Any(t => t.text.Contains("未保存")));
            var half = new HospitalStore(folder).data.normal;
            Assert.AreEqual((1,6,true,false), (half.trip.bandages,half.trip.doses,half.Here.Claimed(1),half.Here.Claimed(2)));
            yield return Click(panel,"Inspect 2");
            yield return Click(panel,"Claim 2");
            var full = new HospitalStore(folder).data.normal;
            Assert.AreEqual((3,6,true,true), (full.trip.bandages,full.trip.doses,full.Here.Claimed(1),full.Here.Claimed(2)));
        }

        [UnityTest] public IEnumerator FirstVisitThroughOriginal()
        {
            folder=Path.GetFullPath("../tmp/fps3d/map/"+System.Guid.NewGuid().ToString("N"));
            var fixture=new HospitalStore(Path.Combine(folder,"A"));
            var campaign=fixture.data.normal;
            Assert.True(campaign.Depart(5));
            campaign.trip.at=2;
            campaign.Here.visits=1;
            fixture.Commit();
            Expedition.Bootstrap.GameBootstrap.ProfileDirectory=Path.Combine(folder,"A");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Expedition.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var original=Object.FindAnyObjectByType<HospitalDirector>();
            string Saved(string package)=>File.ReadAllText(Path.Combine(folder,package,"hospital-v3.json"));
            yield return Click(original,"Inspect 3");
            Assert.True(campaign.Inspect(3));
            Assert.AreEqual(JsonUtility.ToJson(fixture.data),Saved("A"));
            // The map behind the dialog also offers rescue once the search completes.
            var dialog=original.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Dialog");
            yield return Click(dialog,"接走 小夏");
            campaign.Rescue();
            Assert.AreEqual(JsonUtility.ToJson(fixture.data),Saved("A"));
            yield return Click(original,"Cell 候诊厅");
            yield return Click(original,"5×");
            yield return Click(original,"前进");
            float until=Time.realtimeSinceStartup+4;
            while(Time.realtimeSinceStartup<until&&Object.FindAnyObjectByType<Bootstrap.GameBootstrap>().HospitalForTests.trip.at!=3)
                yield return null;
            Assert.True(campaign.Travel(3,true));
            Assert.AreEqual(JsonUtility.ToJson(fixture.data),Saved("A"));
            Assert.True(Object.FindAnyObjectByType<Bootstrap.GameBootstrap>().HospitalForTests.Adjacent(3).Contains(18));
            Assert.True(new HospitalStore(Path.Combine(folder,"A")).data.normal.Adjacent(3).Contains(18));
        }
    }
}
#endif
