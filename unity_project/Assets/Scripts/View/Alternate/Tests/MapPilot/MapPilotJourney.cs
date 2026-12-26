#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Expedition.Controllers;
using Expedition.Hospital;
using Expedition.Presentation.Alternate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Expedition.Tests
{
    public sealed class MapPilotJourney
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

        GameObject events,canvas;
        [UnityTearDown] public IEnumerator Stop()
        {
            if(canvas)Object.Destroy(canvas);
            if(events)Object.Destroy(events);
            yield return null;
        }

        ListMapView CreatePanel()
        {
            canvas=new GameObject("Alternate",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),
                typeof(GraphicRaycaster),typeof(ListMapView));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scale=canvas.GetComponent<CanvasScaler>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1280,720);
            scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            return canvas.GetComponent<ListMapView>();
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
            if (!EventSystem.current) events = new GameObject("Events",typeof(EventSystem));
            var panel = CreatePanel();
            panel.Bind(new HospitalSession(fixture.data,fixture));
            yield return null;
            yield return Click(panel,"Inspect 2");
            yield return Click(panel,"Inspect 1");
            using (File.Open(Path.Combine(folder,"hospital-v3.json.new"),FileMode.Create,FileAccess.Write,FileShare.None))
            {
                yield return Click(panel,"Claim 1");
                Assert.True(panel.GetComponentsInChildren<Text>().Any(t => t.text.Contains("未保存")));
                var old = new HospitalStore(folder).data.normal;
                Assert.AreEqual((1,5,false), (old.trip.bandages,old.trip.doses,old.Here.Claimed(1)));
            }
            yield return Click(panel,"Warning");
            Assert.False(panel.GetComponentsInChildren<Text>().Any(t => t.text.Contains("未保存")));
            var half = new HospitalStore(folder).data.normal;
            Assert.AreEqual((1,6,true,false), (half.trip.bandages,half.trip.doses,half.Here.Claimed(1),half.Here.Claimed(2)));
            yield return Click(panel,"Claim 2");
            var full = new HospitalStore(folder).data.normal;
            Assert.AreEqual((3,6,true,true), (full.trip.bandages,full.trip.doses,full.Here.Claimed(1),full.Here.Claimed(2)));
        }

        [UnityTest] public IEnumerator ReviewRiskBeforeConfirmation()
        {
            if(!EventSystem.current)events=new GameObject("Events",typeof(EventSystem));
            var game=HospitalCampaign.Fresh();
            game.Depart(5);
            game.Ally(1).inf=95;
            var panel=CreatePanel();
            panel.Bind(new HospitalSession(new HospitalBook{normal=game},null));
            yield return null;
            yield return Click(panel,"Walk 1");
            game.Ally(1).inf=98;
            yield return Click(panel,"Confirm");
            Assert.Zero(game.trip.steps);
            Assert.True(panel.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("98%")));
            yield return Click(panel,"Cancel");
            yield return Click(panel,"Walk 1");
            yield return Click(panel,"Confirm");
            Assert.AreEqual(1,game.trip.steps);
        }

        [UnityTest] public IEnumerator ReplacementSurvivesDelayedCanvasDestruction()
        {
            if(!EventSystem.current)events=new GameObject("Events",typeof(EventSystem));
            var game=HospitalCampaign.Fresh();
            var session=new HospitalSession(new HospitalBook{normal=game},null);
            CreatePanel().Bind(session);
            Object.Destroy(canvas);
            var next=CreatePanel();
            next.Bind(session);
            yield return null;
            yield return Click(next,"Depart");
            Assert.AreEqual(ScreenState.Map,game.state);
        }

        [UnityTest] public IEnumerator SwapAcrossPagesAndUndoAfterReplacingCanvas()
        {
            if(!EventSystem.current)events=new GameObject("Events",typeof(EventSystem));
            var game=HospitalCampaign.Fresh();
            var session=new HospitalSession(new HospitalBook{normal=game},null);
            var panel=CreatePanel();
            panel.Bind(session);
            yield return null;
            yield return Click(panel,"Member 1");
            yield return Click(panel,"Next");
            yield return Click(panel,"Member 4");
            CollectionAssert.AreEqual(new[]{4,2,3,1},game.seats);
            panel.Unbind();
            Object.Destroy(canvas);
            yield return null;
            panel=CreatePanel();
            panel.Bind(session);
            yield return null;
            yield return Click(panel,"Undo");
            yield return Click(panel,"Depart");
            CollectionAssert.AreEqual(new[]{1,2,3,4},game.trip.party.Select(x=>x.id));
            Assert.AreEqual(ScreenState.Map,game.state);
            panel.Unbind();
        }

        [UnityTest] public IEnumerator StunChoiceSurvivesRebinding()
        {
            if(!EventSystem.current)events=new GameObject("Events",typeof(EventSystem));
            var session=new HospitalSession(new HospitalBook{normal=HospitalCampaign.Fresh()},null);
            session.StartExample(1);
            var panel=CreatePanel();
            panel.Bind(session);
            yield return null;
            panel.Unbind();
            panel.Bind(session);
            yield return null;
            yield return Click(panel,"Leave");
            Assert.AreEqual(ScreenState.Map,session.Current.state);
            Assert.False(session.Current.CanSearch);
            panel.Unbind();
        }

        [UnityTest] public IEnumerator FirstVisitThroughAlternate()
        {
            folder=Path.GetFullPath("../tmp/mvc-refactor/map/"+System.Guid.NewGuid().ToString("N"));
            var fixture=new HospitalStore(Path.Combine(folder,"A"));
            var campaign=fixture.data.normal;
            Assert.True(campaign.Depart(5));
            campaign.trip.at=2;
            campaign.Here.visits=1;
            fixture.Commit();
            string file=Path.Combine(folder,"A","hospital-v3.json");
            Directory.CreateDirectory(Path.Combine(folder,"B"));
            File.Copy(file,Path.Combine(folder,"B","hospital-v3.json"));
            if(!EventSystem.current)events=new GameObject("Events",typeof(EventSystem));
            string Saved(string package)=>File.ReadAllText(Path.Combine(folder,package,"hospital-v3.json"));
            Assert.True(campaign.Inspect(3));
            string afterSearch=JsonUtility.ToJson(fixture.data);
            campaign.Rescue();
            string afterRescue=JsonUtility.ToJson(fixture.data);
            Assert.True(campaign.Travel(3,true));
            string afterTravel=JsonUtility.ToJson(fixture.data);
            var store=new HospitalStore(Path.Combine(folder,"B"));
            var controller=new MapController(new HospitalMapSession(store.data.normal,store));
            var alternate=CreatePanel();
            controller.Attach(alternate);
            yield return null;
            yield return Click(alternate,"Inspect 3");
            Assert.AreEqual(afterSearch,Saved("B"));
            controller.Attach(alternate);
            yield return null;
            yield return Click(alternate,"Rescue");
            Assert.AreEqual(afterRescue,Saved("B"));
            yield return Click(alternate,"Walk 3");
            Assert.AreEqual(afterTravel,Saved("B"));
            Assert.IsTrue(new HospitalStore(Path.Combine(folder,"B")).data.normal.Adjacent(3).Contains(18));
            controller.Detach();
        }
    }
}
#endif
