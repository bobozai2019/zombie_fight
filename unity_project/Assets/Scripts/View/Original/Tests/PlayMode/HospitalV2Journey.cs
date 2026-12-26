#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Expedition.Hospital;

namespace Expedition.Tests
{
    // Validate the default saved scene through the actual Canvas raycasters.
    public partial class HospitalV2Journey
    {
        HospitalDirector app;
        HospitalCampaign TestCampaign=>UnityEngine.Object.FindAnyObjectByType<Bootstrap.GameBootstrap>().HospitalForTests;
        [UnitySetUp] public IEnumerator Start()
        {
            Expedition.Bootstrap.GameBootstrap.ProfileDirectory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../tmp/fps3d/profiles",Guid.NewGuid().ToString("N")));
            yield return Load();
        }
        [UnityTearDown] public IEnumerator Stop()
        {
            Expedition.Bootstrap.GameBootstrap.ProfileDirectory=null;
            var game=SceneManager.GetSceneByPath("Assets/Scenes/Expedition.unity");
            SceneManager.SetActiveScene(SceneManager.CreateScene("Test teardown"));
            if(game.isLoaded)yield return SceneManager.UnloadSceneAsync(game);
        }
        IEnumerator Load()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Expedition.unity",new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;app=UnityEngine.Object.FindAnyObjectByType<HospitalDirector>();
            Assert.IsNotNull(app);
        }
        IEnumerator Click(string title,int nth=0)
        {
            Canvas.ForceUpdateCanvases();
            var btn=app.GetComponentsInChildren<Button>().Where(b=>b.interactable&&b.name.Contains(title)).Skip(nth).FirstOrDefault();
            Assert.IsNotNull(btn,title);
            var rect=(RectTransform)btn.transform;
            var data=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);
            Assert.IsNotEmpty(hits,title);
            var target=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreEqual(btn.gameObject,target,title);
            ExecuteEvents.Execute(target,data,ExecuteEvents.pointerClickHandler);
            yield return null;
        }
        HospitalInterior Space=>app.GetComponentInChildren<HospitalInterior>();
        [UnityTest] public IEnumerator WalkSwapAndDepart()
        {
            var g=TestCampaign;
            Assert.False(Space.Eye.orthographic);
            Assert.AreEqual(5,Space.FigureCount);
            yield return CaptureBattle("Camp",0);
            yield return Click("Roster 1");
            Assert.Zero(g.seats[0]);
            yield return Click("Roster 5");
            Assert.AreEqual(5,g.seats[0]);
            yield return Click("出发去医院");
            Assert.True(g.Crew.Any(p=>p.id==5));
        }
        [UnityTest] public IEnumerator CampCameraDeskAndRecall()
        {
            var before=Space.Eye.transform.localPosition;
            Space.Turn(450,120);
            Assert.AreEqual(90,Space.Heading);
            Assert.AreEqual(82,Space.Pitch);
            Assert.AreEqual(before,Space.Eye.transform.localPosition);
            yield return Click("整备  Tab");
            Assert.IsNull(Space);
            yield return Click("返回集合室");
            Assert.IsNotNull(Space);
            yield return Click("全员归营");
            Assert.True(TestCampaign.seats.All(i=>i==0));
            yield return Click("撤销");
            CollectionAssert.AreEqual(new[]{1,2,3,4},TestCampaign.seats);
        }
        IEnumerator AdvanceTo(string name)
        {
            int steps=TestCampaign.trip.steps;
            yield return Click("Cell "+name);
            yield return Click("5×");
            yield return Click("前进");
            float deadline=Time.realtimeSinceStartup+5;
            while(steps==TestCampaign.trip.steps&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(steps+1,TestCampaign.trip.steps);
            yield return null;
        }

        [UnityTest] public IEnumerator SupplyModels()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.rewards.Add(Benefit.Aid);
            g.trip.at=13;g.trip.from=1;g.Here.visits=1;g.Here.mobs="";
            Redraw();yield return null;
            HospitalInterior Hall()=>app.GetComponentInChildren<HospitalInterior>();
            var eye=Hall().Eye;
            IEnumerator Detail(int id,string name){
                var h=Hall();
                var model=h.Model(id);
                Assert.AreEqual(name,model.sharedMesh.name);
                Assert.Greater(model.sharedMesh.bounds.size.z,.05f);
                var p=model.transform.localPosition;
                var axis=new Vector2(p.x,p.z).normalized;
                h.Pose(axis*1.94f,Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg,0);
                yield return CaptureBattle(name,0);
                var anchor=(RectTransform)h.transform.Find("Pick "+id);
                Vector3 projected=h.Eye.WorldToViewportPoint(model.transform.TransformPoint(model.sharedMesh.bounds.center));
                var hit=anchor.anchoredPosition;
                Assert.That(Mathf.Abs(hit.x-projected.x*960),Is.LessThan(45));
                Assert.IsNull(anchor.GetComponent<RawImage>());
            }
            yield return CaptureBattle("Shelf",0);
            // From the doorway, aim at each mesh without using the UI button position.
            foreach(int id in new[]{1,2}){
                var h=Hall();
                var model=h.Model(id);
                var v=h.Eye.WorldToViewportPoint(model.transform.TransformPoint(model.sharedMesh.bounds.center));
                Vector3 screen=h.transform.TransformPoint(new Vector3(960*v.x,-480*(1-v.y),0));
                var click=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,screen)};
                var hits=new List<RaycastResult>();
                EventSystem.current.RaycastAll(click,hits);
                Assert.IsNotEmpty(hits);
                Assert.AreEqual("Inspect "+id,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject)?.name);
            }
            yield return Detail(1,"Vial");yield return Detail(2,"Case");
            var bag=Hall().Model(2);
            var closed=bag.sharedMesh;
            var origin=bag.transform.localPosition;
            yield return Click("Inspect 2");yield return Click("放回原处");
            Assert.AreNotSame(closed,Hall().Model(2).sharedMesh);
            yield return CaptureBattle("Opened",0);
            yield return Click("Inspect 2");yield return Click("Claim 2");
            yield return CaptureBattle("Looted",0);
            g.trip.at=1;g.trip.from=0;g.Here.visits=1;g.Here.mobs="";g.Here.cache=2;
            Redraw();yield return null;
            yield return Detail(1,"Chart");yield return Detail(2,"Wrapper");yield return Detail(4,"Cache");
            g.trip.at=g.South+4;g.trip.from=g.South+3;g.Here.visits=1;g.Here.mobs="";
            Redraw();yield return null;
            yield return Detail(2,"Station");
            Assert.False(bag.gameObject.activeSelf);
            g.trip.at=13;g.trip.from=1;Redraw();yield return null;
            Assert.AreSame(bag,Hall().Model(2));
            Assert.AreEqual(origin,bag.transform.localPosition);
            Assert.True(bag.gameObject.activeSelf);
            Assert.AreNotSame(closed,bag.sharedMesh);
            Assert.AreSame(eye,Hall().Eye);
        }

        [UnityTest] public IEnumerator PassageCost()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            var hall=app.GetComponentInChildren<HospitalInterior>();
            yield return Click("Cell 北走道");
            for(int n=0;n<8;n++)yield return null;
            var eye=hall.Eye;
            var row=app.GetComponentsInChildren<Button>().Single(b=>b.name=="Member 2");
            var target=eye.targetTexture;
            int warmed=hall.MeshBuilds;
            var watch=new System.Diagnostics.Stopwatch();
            var ms=new double[24];var intervals=new double[24];var bytes=new long[24];
            for(int i=-2;i<ms.Length;i++){
                hall.Pose(Vector2.right*3.1f,90,0);
                yield return null;
                long before=System.GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();
                hall.Pose(Vector2.right*3.15f,90,.05f);
                watch.Stop();
                if(i>=0){
                    bytes[i]=System.GC.GetAllocatedBytesForCurrentThread()-before;
                    ms[i]=watch.Elapsed.TotalMilliseconds;
                }
                Assert.AreEqual(1,hall.Beyond);
                yield return null;
                if(i>=0)intervals[i]=Time.unscaledDeltaTime*1000;
            }
            Assert.AreEqual(warmed,hall.MeshBuilds,"crossing a warmed threshold rebuilt geometry");
            System.Array.Sort(ms);System.Array.Sort(intervals);
            TestContext.WriteLine($"Gate CPU median={ms[12]:F3} max={ms[23]:F3} ms; allocated={bytes.Average():F0} B; frame median={intervals[12]:F3} max={intervals[23]:F3} ms");
            hall.Pose(Vector2.zero,90,0);
            Assert.Zero(g.trip.steps);
            g.trip.sites[1].mobs="";
            yield return Click("5×");
            yield return Click("前进");
            double until=Time.realtimeSinceStartupAsDouble+5;
            while(g.trip.steps==0&&Time.realtimeSinceStartupAsDouble<until)yield return null;
            Assert.AreEqual(1,g.trip.steps);
            yield return null;
            TestContext.WriteLine($"Arrival frame={Time.unscaledDeltaTime*1000:F3} ms");
            var next=app.GetComponentInChildren<HospitalInterior>();
            Assert.AreSame(eye,next.Eye);
            Assert.AreSame(target,next.Eye.targetTexture);
            Assert.AreEqual(1,next.Room);
            Assert.AreSame(row,app.GetComponentsInChildren<Button>().Single(b=>b.name=="Member 2"));
            Assert.True(row.interactable);
            yield return Click("Member 2");
            Assert.AreSame(eye,app.GetComponentInChildren<HospitalInterior>().Eye);
        }

        [UnityTest] public IEnumerator PushDoor()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;g.roll=()=>50;
            yield return Click("Cell 北走道");
            var hall=app.GetComponentInChildren<HospitalInterior>();
            yield return Click("前进");
            float until=Time.realtimeSinceStartup+8;
            while(hall.Swing<35&&Time.realtimeSinceStartup<until)yield return null;
            yield return Click("停步");
            Assert.That(hall.Swing,Is.InRange(34f,89f));
            Assert.AreEqual(1,hall.Beyond);Assert.Zero(g.trip.steps);
            yield return CaptureBattle("Push",0);
            yield return Click("退回");
            Assert.AreEqual(-1,hall.Beyond);Assert.Zero(hall.Swing);Assert.Zero(g.trip.steps);
            yield return Click("5×");yield return Click("前进");
            until=Time.realtimeSinceStartup+4;
            while(hall.Feet.x<9&&Time.realtimeSinceStartup<until)yield return null;
            yield return Click("停步");
            Assert.AreEqual(92,hall.Swing);
            Assert.AreEqual(2,hall.VisibleGroup);
            yield return CaptureBattle("Threat",0);
            yield return Click("继续");
            until=Time.realtimeSinceStartup+3;
            while(g.trip.steps==0&&Time.realtimeSinceStartup<until)yield return null;
            yield return null;
            Assert.AreEqual(ScreenState.Combat,g.state);Assert.AreEqual(1,g.trip.steps);
            var scene=app.GetComponentInChildren<HospitalInterior>();
            Assert.AreEqual(1,scene.Room);Assert.AreEqual(90,scene.Heading,.2f);
            Assert.AreSame(hall.Eye,scene.Eye);
            yield return CaptureBattle("Contact",app.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Target ")));
            yield return ClearThroughCanvas();
            var after=app.GetComponentInChildren<HospitalInterior>();
            Assert.AreEqual(1,after.Room);Assert.AreEqual(90,after.Heading,.2f);
            Assert.AreSame(scene.Eye,after.Eye);
            Assert.AreEqual(1,g.trip.steps);
            yield return CaptureBattle("Clear",0);
        }

        static void RecordWorld(HospitalInterior room,string label)
        {
            var rt=room.Eye.targetTexture;
            var previous=RenderTexture.active;
            var view=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try{
                RenderTexture.active=rt;
                view.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                File.WriteAllBytes(Path.Combine(Bootstrap.GameBootstrap.ProfileDirectory,label+"-1280.png"),view.EncodeToPNG());
            }finally{RenderTexture.active=previous;UnityEngine.Object.Destroy(view);}
        }
        [UnityTest] public IEnumerator TimedEntryAndGun()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;g.roll=()=>50;
            yield return Click("Cell 北走道");
            yield return Click("1×");
            var start=Time.realtimeSinceStartup;
            yield return Click("前进");
            while(g.trip.steps==0&&Time.realtimeSinceStartup-start<12)yield return null;
            float elapsed=Time.realtimeSinceStartup-start;
            Record("Walk",elapsed.ToString("F3"));
            Assert.That(elapsed,Is.InRange(9.5f,10.5f));
            Assert.AreEqual(1,g.trip.steps);
            yield return null;
            int firstActor=g.Current.id;
            Assert.AreEqual(firstActor,Space.Viewer);
            Assert.False(Space.Figure(firstActor).gameObject.activeSelf);
            Assert.NotNull(Space.Equipment.sharedMesh);
            yield return CaptureBattle("DoorBattle",app.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Target ")));
            yield return Click("Action 应急射击");
            int id=g.Battle.foes[0].id;
            var room=app.GetComponentInChildren<HospitalInterior>();
            yield return Click("Target "+id);yield return Click("取消");
            Assert.Zero(room.FlashUntil);
            yield return Click("Target "+id);yield return Click("确认行动");
            start=Time.realtimeSinceStartup;
            while(room&&room.FlashUntil==0&&Time.realtimeSinceStartup-start<1)yield return null;
            Assert.True(room&&room.FlashUntil>0);
            Assert.AreEqual(firstActor,room.Viewer);
            Assert.Greater(app.GetComponentInChildren<HospitalInterior>().GunLight,0);
            Assert.True(room.Equipment.transform.Find("Muzzle").gameObject.activeInHierarchy);
            yield return null;
            if(room)RecordWorld(room,"Attack");
            yield return new WaitForSecondsRealtime(.2f);
            Assert.True(!room||room.FlashUntil<Time.unscaledTime);
            if(room)Assert.Zero(app.GetComponentInChildren<HospitalInterior>().GunLight);
            float deadline=Time.realtimeSinceStartup+6;
            while(room&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreNotEqual(firstActor,g.Current.id);
            int nextActor=g.Current.id;
            Assert.AreEqual(nextActor,Space.Viewer);
            yield return Load();
            Assert.AreEqual(nextActor,Space.Viewer);
        }
        [UnityTest] public IEnumerator ReviewRetryWhilePaused()
        {
            var blocker=Path.Combine(Bootstrap.GameBootstrap.ProfileDirectory,"hospital-v3.json.new");
            Directory.CreateDirectory(blocker);
            yield return Click("出发去医院");
            Directory.Move(blocker,blocker+".retired");
            Button Retry()=>app.GetComponentsInChildren<Button>().Single(b=>b.name=="重试保存");
            Assert.True(Retry().interactable);
            yield return Click("Cell 北走道");
            yield return Click("前进");
            Assert.False(Retry().interactable);
            yield return Click("停步");
            Assert.False(Retry().interactable);
            yield return Click("退回");
            yield return Click("重试保存");
            StringAssert.DoesNotContain("未保存",VisibleText());
            Assert.Zero(TestCampaign.trip.steps);
        }

        [UnityTest] public IEnumerator ReviewReenableDuringWalk()
        {
            yield return Click("出发去医院");
            yield return Click("Cell 北走道");
            yield return Click("前进");
            yield return Click("停步");
            app.gameObject.SetActive(false);
            yield return null;
            app.gameObject.SetActive(true);
            yield return null;
            Assert.AreEqual(Vector2.zero,app.GetComponentInChildren<HospitalInterior>().Feet);
            Assert.Zero(TestCampaign.trip.steps);
            yield return Click("Cell 北走道");
            yield return Click("前进");
            yield return Click("退回");
        }

        [UnityTest] public IEnumerator ReviewRiskOnArrival()
        {
            yield return Click("出发去医院");
            yield return Click("Cell 北走道");
            yield return Click("5×");
            yield return Click("前进");
            var g=TestCampaign;
            g.Ally(1).inf=95;
            float until=Time.realtimeSinceStartup+6;
            while(Time.realtimeSinceStartup<until&&!VisibleText().Contains("仍然进入"))yield return null;
            StringAssert.Contains("仍然进入",VisibleText());
            StringAssert.Contains("95%",VisibleText());
            yield return null; // Let the newly created dialog complete its first Canvas pass.
            yield return Click("取消");
            Assert.Zero(g.trip.steps);
            yield return Click("前进");
            yield return Click("仍然进入");
            yield return Click("退回");
        }

        IEnumerator PauseByLabCase()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.at=5;g.trip.from=g.North;g.trip.seal=g.North;g.trip.held=true;
            g.Here.visits=1;g.Here.mobs="";g.trip.bandages=20;
            Redraw();yield return null;
            yield return Click("Member 4");
            yield return Click("Cell 南检验科");
            yield return Click("1×");
            yield return Click("前进");
            yield return new WaitForSecondsRealtime(5.35f);
            yield return Click("停步");
            StringAssert.Contains("暂停",VisibleText());
        }

        IEnumerator ClickVisibleLabCase()
        {
            Canvas.ForceUpdateCanvases();
            var hall=app.GetComponentInChildren<HospitalInterior>();
            Assert.AreEqual("Case",hall.Model(1).sharedMesh.name);
            var box=(RectTransform)hall.transform.Find("Pick 1");
            // Raycast on the projected case or its room shortcut when the case is out of sight.
            var p=box.TransformPoint(box.rect.center+Vector2.down*box.rect.height*.14f);
            var data=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,p)};
            var hits=new List<RaycastResult>();
            EventSystem.current.RaycastAll(data,hits);
            Assert.IsNotEmpty(hits);
            var target=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreEqual("Inspect 1",target?.name,hits[0].gameObject.name);
            ExecuteEvents.Execute(target,data,ExecuteEvents.pointerClickHandler);
            yield return null;
        }

        [UnityTest] public IEnumerator LabCasePausedKeyboard()
        {
            yield return PauseByLabCase();
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try{
                yield return Press(keyboard,Key.Tab);
                yield return Press(keyboard,Key.Enter);
                yield return Click("取消");
                yield return Press(keyboard,Key.Space);
                StringAssert.Contains("行进",VisibleText());
                yield return ClickVisibleLabCase();
                yield return Click("退回并检查");
                yield return Click("放回原处");
                Assert.True(TestCampaign.Here.Inspected(1));
                Assert.False(TestCampaign.Here.Claimed(1));
                Assert.AreEqual(20,TestCampaign.trip.bandages);
                yield return ClickVisibleLabCase();
                yield return Click("Claim 1");
                Assert.AreEqual(21,TestCampaign.trip.bandages);
            }finally{InputSystem.RemoveDevice(keyboard);}
        }

        [UnityTest] public IEnumerator LabCaseAfterRetreat()
        {
            yield return PauseByLabCase();
            yield return Click("退回");
            yield return ClickVisibleLabCase();
            yield return Click("Claim 1");
            Assert.AreEqual(21,TestCampaign.trip.bandages);
            Assert.Zero(TestCampaign.trip.steps);
        }

        [UnityTest] public IEnumerator LabCaseDuringPause()
        {
            yield return PauseByLabCase();
            var g=TestCampaign;
            var room=app.GetComponentInChildren<HospitalInterior>();
            var zoom=app.GetComponentInChildren<HospitalInterior>().Feet;
            yield return ClickVisibleLabCase();
            StringAssert.Contains("退回并检查",VisibleText());
            yield return CaptureBattle("PausedCase",0);
            yield return Click("取消");
            Assert.AreEqual(zoom,app.GetComponentInChildren<HospitalInterior>().Feet);
            Assert.False(g.Here.Inspected(1));
            yield return ClickVisibleLabCase();
            yield return Click("退回并检查");
            Assert.True(g.Here.Inspected(1));
            Assert.AreEqual(20,g.trip.bandages);
            yield return CaptureBattle("OpenCase",0);
            yield return Click("Claim 1");
            Assert.AreEqual(21,g.trip.bandages);
            Assert.AreEqual(5,g.trip.at);
            Assert.Zero(g.trip.steps);
            Assert.Zero(g.trip.sites[g.South].visits);
            yield return Load();
            Assert.AreEqual(21,TestCampaign.trip.bandages);
            Assert.True(TestCampaign.Here.Claimed(1));
            Assert.False(app.GetComponentsInChildren<Button>().Any(b=>b.name=="Inspect 1"));
        }

        [UnityTest] public IEnumerator WalkAndTurn()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;g.trip.sites[1].mobs="";
            var hall=app.GetComponentInChildren<HospitalInterior>();
            var keyboard=InputSystem.AddDevice<Keyboard>();
            Key held=Key.None;
            void Hold(){
                if(held==Key.None||InputState.currentUpdateType!=InputUpdateType.Dynamic)return;
                keyboard.MakeCurrent();
                InputState.Change(keyboard,new KeyboardState(held));
            }
            InputSystem.onAfterUpdate+=Hold;
            try{
                float yaw=hall.Heading;
                yield return Press(keyboard,Key.E);
                Assert.AreNotEqual(yaw,hall.Heading);
                yield return Click("Cell 北走道");
                yield return Press(keyboard,Key.D);
                Assert.Less(hall.Feet.y,0);
                yield return Press(keyboard,Key.A);
                held=Key.W;
                float until=Time.realtimeSinceStartup+6;
                while(hall.Feet.x<4&&Time.realtimeSinceStartup<until)yield return null;
                Assert.GreaterOrEqual(hall.Feet.x,4);
                held=Key.S;
                until=Time.realtimeSinceStartup+4;
                while(hall.Feet.x>2&&Time.realtimeSinceStartup<until)yield return null;
                Assert.LessOrEqual(hall.Feet.x,2);Assert.Zero(g.trip.steps);
                held=Key.W;
                until=Time.realtimeSinceStartup+10;
                while(g.trip.at==0&&Time.realtimeSinceStartup<until)yield return null;
                yield return null;
                Assert.AreEqual(1,g.trip.at);Assert.AreEqual(1,g.trip.steps);
                Assert.AreEqual(Vector2.zero,app.GetComponentInChildren<HospitalInterior>().Feet);
            }finally{InputSystem.onAfterUpdate-=Hold;InputSystem.RemoveDevice(keyboard);}
        }

        static IEnumerator DragCamera(float angle)
        {
            var mouse=InputSystem.AddDevice<Mouse>();
            bool injected=false;
            void Drag(){
                if(injected||InputState.currentUpdateType!=InputUpdateType.Dynamic)return;
                mouse.MakeCurrent();
                var state=new MouseState{
                    position=new Vector2(.4f*Screen.width,.5f*Screen.height),
                    delta=new Vector2(angle*Screen.height/230,0)
                };
                InputState.Change(mouse,state.WithButton(MouseButton.Right));
                injected=true;
            }
            InputSystem.onAfterUpdate+=Drag;
            try{yield return null;yield return null;Assert.True(injected);}
            finally{InputSystem.onAfterUpdate-=Drag;InputSystem.RemoveDevice(mouse);}
        }

        [UnityTest] public IEnumerator SpatialHospital()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            Assert.False(app.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("Map ")));
            yield return CaptureBattle("Junction",0);
            g.trip.at=3;g.trip.from=2;g.Here.mobs="";g.Here.visits=1;g.trip.rewards.Add(Benefit.Tools);Redraw();
            yield return null;
            var hall=app.GetComponentInChildren<HospitalInterior>();
            yield return Click("Cell 护士站");
            yield return DragCamera(38);
            Assert.AreEqual(38,hall.Heading,.2f);
            yield return CaptureBattle("Fork",0);
            yield return DragCamera(180);
            Assert.AreEqual(218,hall.Heading,.2f);
            Assert.AreEqual(Vector2.zero,hall.Feet);
            Assert.Zero(g.trip.steps);
            yield return CaptureBattle("Turn",0);
        }

        [UnityTest] public IEnumerator ReviewMapSignals()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.at=4;g.Here.visits=1;g.Here.mobs="";
            Redraw();yield return null;
            yield return Click("Cell "+g.Layout[g.North].title);
            StringAssert.Contains("消杀 −25%",VisibleText());
            g.trip.sites[g.North].visits=1;
            Redraw();yield return null;
            yield return Click("Cell "+g.Layout[g.North].title);
            StringAssert.Contains("已消杀",VisibleText());
        }

        [UnityTest] public IEnumerator ReviewDangerAfterLabEscape()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.at=4;g.Here.visits=1;g.Here.mobs="";
            g.Ally(1).inf=95;
            Assert.True(g.Travel(g.North,true));
            Assert.AreEqual(ScreenState.Combat,g.state);
            Assert.AreEqual(1,g.Here.EnemyCount);
            // Isolate the exit decision from random combat turns.
            g.Battle.window=true;
            g.StunDecision(true);
            Assert.True(g.Here.escaped);
            Assert.True(g.Travel(4));
            Redraw();yield return null;
            string title=g.Layout[g.North].title;
            string Caption(string prefix)=>app.GetComponentsInChildren<Image>()
                .Single(b=>b.name==prefix+title).GetComponentInChildren<Text>().text;
            StringAssert.Contains("敌 1",Caption("Cell "));
            yield return Click("Cell "+title);
            var route=app.GetComponentsInChildren<Text>().Single(t=>t.text.StartsWith(g.Layout[4].title+" → "+title));
            StringAssert.Contains("敌 1",route.text);
            StringAssert.Contains("已消杀",route.text);
            yield return Click("全图");
            StringAssert.Contains("敌 1",Caption("Plan "));
            StringAssert.Contains("已消杀",Caption("Plan "));
        }

        [UnityTest] public IEnumerator ReviewCacheHitAreas()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.at=1;g.Here.visits=1;g.Here.mobs="";g.Here.cache=2;
            foreach(int from in new[]{0,2}){
                g.trip.from=from;
                Redraw();yield return null;
                Canvas.ForceUpdateCanvases();
                Rect Bounds(int id){
                    var button=app.GetComponentsInChildren<Button>().Single(b=>b.name=="Inspect "+id);
                    var corners=new Vector3[4];
                    ((RectTransform)button.transform).GetWorldCorners(corners);
                    return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
                }
                var note=Bounds(1);var cache=Bounds(4);
                Assert.False(note.Overlaps(cache),$"from={from} note={note} cache={cache}");
                yield return Click("Inspect 1");
                yield return Click("放回原处");
                yield return Click("Inspect 4");
                yield return Click("放回原处");
            }
        }

        [UnityTest] public IEnumerator ReviewWaitingAtCapacity()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.at=2;g.Here.visits=1;
            foreach(var site in g.trip.sites.Where(s=>s!=g.Here&&s.HasPatient).Take(4)){
                g.trip.party.Add(site.person);site.person=null;
            }
            Assert.AreEqual(4,g.Escorts.Count());
            foreach(var p in g.PointsAt(2))Assert.True(g.Inspect(p.id));
            Redraw();yield return null;
            StringAssert.Contains("未领取",VisibleText());
            StringAssert.Contains("有人等候",VisibleText());
            Assert.True(g.Claim(1));
            Redraw();yield return null;
            StringAssert.Contains("有人等候",VisibleText());
            StringAssert.Contains("护送已满",VisibleText());
            StringAssert.DoesNotContain("已调查完毕",VisibleText());
        }

        [UnityTest] public IEnumerator RepeatedRetreatAndSpeeds()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            var view=app.GetComponentInChildren<HospitalInterior>();
            yield return Click("Cell 北走道");
            int controls=app.GetComponentsInChildren<Button>().Length;
            using var alloc=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory,"GC Allocated In Frame",120);
            var began=Time.realtimeSinceStartup;
            int first=Time.frameCount;
            for(int i=0;i<30;i++){
                yield return Click("前进");
                if(i==0){
                    yield return Click("2×");
                    var scale=app.GetComponentInChildren<HospitalInterior>().Feet;
                    yield return Click("5×");
                    Assert.GreaterOrEqual(app.GetComponentInChildren<HospitalInterior>().Feet.magnitude,scale.magnitude);
                    app.SendMessage("OnApplicationFocus",false);
                    var frozen=app.GetComponentInChildren<HospitalInterior>().Feet;
                    yield return null;
                    Assert.AreEqual(frozen,app.GetComponentInChildren<HospitalInterior>().Feet);
                    yield return Click("继续");
                }
                yield return Click("退回");
                Assert.AreEqual(Vector2.zero,app.GetComponentInChildren<HospitalInterior>().Feet);
                Assert.Zero(g.trip.steps);
                Assert.AreEqual(controls,app.GetComponentsInChildren<Button>().Length);
                Assert.AreSame(view,app.GetComponentInChildren<HospitalInterior>());
            }
            TestContext.WriteLine($"Retreat 30 frames={Time.frameCount-first} seconds={Time.realtimeSinceStartup-began:F3} GC last frame={alloc.LastValue}");
            g.trip.sites[1].mobs="";
            foreach(int speed in new[]{2,5}){
                if(speed==5){yield return null;yield return Click("Cell 院门");}
                yield return Click(speed+"×");
                var start=Time.realtimeSinceStartup;
                int steps=g.trip.steps;
                yield return Click("前进");
                while(g.trip.steps==steps&&Time.realtimeSinceStartup-start<7)yield return null;
                float elapsed=Time.realtimeSinceStartup-start;
                TestContext.WriteLine($"{speed}× {elapsed:F3}s");
                Assert.That(elapsed,Is.EqualTo(10f/speed).Within(.5f));
                Assert.AreEqual(steps+1,g.trip.steps);
            }
        }
        [UnityTest] public IEnumerator EveryDoorAndHotspot()
        {
            yield return Click("出发去医院");
            foreach(bool hard in new[]{false,true}){
                if(hard){
                    var fresh=new HospitalStore(Bootstrap.GameBootstrap.ProfileDirectory);
                    fresh.data.normal=HospitalCampaign.Fresh();fresh.Commit();
                    yield return Load();
                    yield return Click("整备  Tab");yield return Click("高难");
                }
                var g=TestCampaign;
                Assert.AreEqual(hard,g.hard);
                g.wins=2;
                g.trip.rewards.AddRange(new[]{Benefit.Tools,Benefit.Aid});
                int count=0;
                foreach(var site in g.trip.sites)site.mobs="";
                for(int id=0;id<g.Layout.Length;id++){
                    g.trip.at=id;g.Here.visits=1;
                    foreach(int from in g.Adjacent(id)){
                        g.trip.from=from;Redraw();yield return null;
                        var room=app.GetComponentsInChildren<HospitalInterior>().Single();
                        Assert.AreEqual((hard,id,from),(room.Isolation,room.Room,room.Entry));
                        var buttons=app.GetComponentsInChildren<Button>();
                        foreach(int dest in g.Adjacent(id))
                            Assert.True(buttons.Any(b=>b.name=="Cell "+g.Layout[dest].title&&b.interactable),$"{hard}/{id}→{dest}");
                        Canvas.ForceUpdateCanvases();
                        foreach(var point in g.PointsAt(id)){
                            var button=buttons.Single(b=>b.name=="Inspect "+point.id);
                            var rect=(RectTransform)button.transform;
                            GameObject Hit(float f){
                                var pos=rect.rect.center+Vector2.right*rect.rect.width*f;
                                var data=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(pos))};
                                var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);
                                return hits.Count==0?null:ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                            }
                            Assert.AreSame(button.gameObject,Hit(0));
                            Assert.AreSame(button.gameObject,Hit(.47f));
                            Assert.AreNotSame(button.gameObject,Hit(.57f));
                        }
                        if(hard&&id==1&&from==0||!hard&&id==21||hard&&id==9)
                            yield return CaptureBattle("Entry"+id,0);
                        count++;
                    }
                }
                TestContext.WriteLine($"hard={hard} directed entries={count}");
            }
        }

        static IEnumerator Press(Keyboard keyboard,Key key){

            bool injected=false;
            void Inject(){
                if(injected||InputState.currentUpdateType!=InputUpdateType.Dynamic)return;
                keyboard.MakeCurrent();InputState.Change(keyboard,new KeyboardState(key));
                injected=keyboard[key].wasPressedThisFrame;
            }
            InputSystem.onAfterUpdate+=Inject;
            try{yield return null;yield return null;Assert.True(injected,key.ToString());}
            finally{InputSystem.onAfterUpdate-=Inject;}
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;yield return null;
        }

        [UnityTest] public IEnumerator LabCameraKeys()
        {
            yield return Click("验证台");yield return Click("05    检验科");
            var g=TestCampaign;
            int actor=g.Current.id;
            int Targets()=>app.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Target "));
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try{
                foreach(var (key,id) in new[]{(Key.Digit1,1),(Key.Digit2,2),(Key.Digit3,4),(Key.Digit4,3)}){
                    yield return Press(keyboard,key);
                    Assert.AreEqual(actor,g.Current.id);
                    Assert.AreEqual(id,Space.Viewer,key.ToString());
                    if(id==1||id==4)yield return CaptureBattle("LabView"+id,Targets());
                }
                yield return Press(keyboard,Key.Escape);
                Assert.AreEqual(actor,Space.Viewer);
                Assert.AreEqual(actor,g.Current.id);
            }finally{InputSystem.RemoveDevice(keyboard);}
        }

        [UnityTest] public IEnumerator KeyboardInspectAndResume()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;g.trip.at=13;g.trip.from=1;g.Here.visits=1;
            Redraw();yield return null;
            app.gameObject.SetActive(false);
            app.gameObject.SetActive(true);
            yield return null;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try{
                var file=Path.Combine(Bootstrap.GameBootstrap.ProfileDirectory,"hospital-v3.json");
                var saved=File.ReadAllText(file);
                var button=app.GetComponentsInChildren<Button>().Single(b=>b.name=="Inspect 1");
                ExecuteEvents.Execute(button.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerEnterHandler);
                Assert.Greater(button.image.canvasRenderer.GetColor().a,0);
                yield return Press(keyboard,Key.Tab);
                Assert.AreSame(button.gameObject,EventSystem.current.currentSelectedGameObject);
                Assert.False(g.Here.Inspected(1));Assert.AreEqual(saved,File.ReadAllText(file));
                yield return Press(keyboard,Key.Enter);
                Assert.True(g.Here.Inspected(1));Assert.False(g.Here.Claimed(1));
                yield return Press(keyboard,Key.Escape);
                Assert.AreEqual("Inspect 1",EventSystem.current.currentSelectedGameObject.name);
                saved=File.ReadAllText(file);
                yield return Press(keyboard,Key.Space);
                Assert.AreEqual(saved,File.ReadAllText(file));
                yield return Click("Claim 1");
                Assert.AreEqual(6,g.trip.doses);Assert.Zero(g.trip.steps);
                Assert.False(app.GetComponentsInChildren<Button>().Any(b=>b.name=="Inspect 1"));
            }finally{InputSystem.RemoveDevice(keyboard);}
        }

        [UnityTest] public IEnumerator NorthWingJourney()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            foreach(var site in g.trip.sites)site.fight.seed=8468;
            g.roll=()=>50;
            yield return Click("Cell 北走道");
            yield return Click("1×");
            yield return Click("前进");
            yield return new WaitForSecondsRealtime(4.95f);
            yield return Click("停步");
            var view=app.GetComponentInChildren<HospitalInterior>();
            var halfway=app.GetComponentInChildren<HospitalInterior>().Feet;
            Assert.That(halfway.magnitude,Is.InRange(6.2f,7.25f));
            yield return CaptureBattle("Halfway",0);
            Assert.AreEqual(halfway,app.GetComponentInChildren<HospitalInterior>().Feet);
            yield return Click("退回");
            Assert.Zero(g.trip.steps);
            Assert.Zero(g.trip.at);
            yield return AdvanceTo("北走道");
            Assert.AreEqual(2,g.Battle.foes.Count);
            yield return ClearThroughCanvas();
            yield return CaptureBattle("North",0);
            yield return Click("Inspect 1");yield return Click("放回原处");
            yield return Click("Inspect 2");yield return Click("放回原处");
            yield return AdvanceTo("药房");
            yield return CaptureBattle("Pharmacy",0);
            int wraps=g.trip.bandages,doses=g.trip.doses;
            yield return Click("Inspect 2");yield return Click("放回原处");
            yield return Click("Inspect 1");yield return Click("Claim 1");
            Assert.AreEqual((wraps,doses+1),(g.trip.bandages,g.trip.doses));
            yield return AdvanceTo("北走道");yield return Load();
            g=TestCampaign;g.roll=()=>50;
            yield return AdvanceTo("药房");
            Assert.AreEqual((wraps,doses+1),(g.trip.bandages,g.trip.doses));
            yield return Click("Inspect 2");yield return Click("Claim 2");
            Assert.AreEqual((wraps+2,doses+1),(g.trip.bandages,g.trip.doses));
            yield return CaptureBattle("Empty",0);
            yield return AdvanceTo("北走道");yield return AdvanceTo("门诊室");
            yield return CaptureBattle("Clinic",0);
            var patient=Space.Model(3);
            Assert.IsNotNull(patient);
            var pos=patient.transform.localPosition;
            Space.Pose(Vector2.zero,Mathf.Atan2(pos.x,pos.z)*Mathf.Rad2Deg,0);
            yield return CaptureBattle("Patient",0);
            yield return Click("Inspect 2");yield return Click("放回原处");
            Assert.False(g.CanRescue);
            yield return Click("Inspect 3");yield return Click("暂留原地");
            yield return Click("Cell 候诊厅");
            Assert.That(VisibleText(),Does.Contain("失去首访"));
            yield return Click("Inspect 3");yield return Click("接走 小夏");
            Assert.False(g.Here.Claimed(1));
            yield return AdvanceTo("候诊厅");
            Assert.That(g.Adjacent(3),Does.Contain(18));
            yield return AdvanceTo("护士站");
            Assert.AreEqual(1,g.Escorts.Count());
            yield return ClearThroughCanvas();
            yield return Click("Inspect 3");yield return Click("接走 叶宁");
            foreach(var name in new[]{"候诊厅","门诊室","北走道","院门"}){
                var risk=g.Living.FirstOrDefault(g.Risk);
                if(risk!=null){yield return Click("队伍与用药");yield return Click("Wrap "+risk.id);}
                yield return AdvanceTo(name);
            }
            Assert.AreEqual(12,g.trip.steps);
            Assert.AreEqual(2,g.Escorts.Count());
            yield return Click("提前回营");yield return Click("确认回营");
            Assert.AreEqual(ScreenState.Report,g.state);
        }
        IEnumerator ClearThroughCanvas()
        {
            var g=TestCampaign;
            int turns=0;
            while(g.state==ScreenState.Combat){
                Assert.Less(++turns,50);
                if(g.Battle.window){yield return Click("继续清场");continue;}
                int skill=new[]{8,0,1,3}.First(i=>g.Blocked(i)==""&&HospitalRules.Skill(g.Current.job,i).type is "hit" or "aim" or "pistol" or "close");
                int target=g.Targets(skill).OrderBy(id=>g.Enemy(id).hp).First();
                yield return Click("Action "+HospitalRules.Skill(g.Current.job,skill).name);
                yield return Click("Target "+target);
                yield return Click("确认行动");
                float until=Time.realtimeSinceStartup+8;
                while(app.GetComponentsInChildren<Image>().Any(x=>x.raycastTarget&&x.rectTransform.sizeDelta==new Vector2(1280,720))&&Time.realtimeSinceStartup<until)
                    yield return null;
                yield return null;
            }
            Assert.AreEqual(ScreenState.Map,g.state);
        }

        [UnityTest] public IEnumerator HandoffAndResume()
        {
            yield return Click("出发去医院");yield return AdvanceTo("北走道");
            Assert.AreEqual(ScreenState.Combat,TestCampaign.state);
            TestCampaign.roll=()=>50;yield return Click("查看敌方意图");yield return Click("关闭");
            yield return Click("Action 应急射击");
            yield return Click("Target "+TestCampaign.Battle.foes[0].id);yield return Click("确认行动");
            yield return new WaitForSecondsRealtime(.65f);
            int remaining=TestCampaign.Battle.foes[0].hp;
            Assert.That(remaining,Is.InRange(16,18));
            yield return Load();
            Assert.AreEqual(ScreenState.Combat,TestCampaign.state);
            Assert.AreEqual(remaining,TestCampaign.Battle.foes[0].hp);
            yield return Click("验证台");yield return Click("01    全体");yield return Click("全队无损脱战");
            Assert.IsFalse(TestCampaign.CanSearch);
            yield return Click("返回主档");Assert.AreEqual(remaining,TestCampaign.Battle.foes[0].hp);
            yield return Click("验证台");yield return Click("02    院门");
            yield return Click("Cell 院门");yield return Click("前进");yield return Click("取消");
            yield return Click("队伍与用药");yield return Click("绷带");yield return AdvanceTo("院门");yield return Click("带队回营");
            Assert.IsTrue(TestCampaign.success);
            yield return Click("返回主档");Assert.AreEqual(remaining,TestCampaign.Battle.foes[0].hp);
        }
        [UnityTest] public IEnumerator HighAndClinic()
        {
            yield return Click("整备  Tab");yield return Click("高难");yield return Click("队伍与用药");yield return Click("绷带");Assert.True(TestCampaign.Escorts.Single().wrapped);
            yield return AdvanceTo("分诊厅");Assert.AreEqual(ScreenState.Combat,TestCampaign.state);
            yield return Click("返回主档");yield return Click("整备  Tab");yield return Click("继续隔离");
            Assert.True(TestCampaign.Escorts.Single().wrapped);yield return Click("返回主档");
            yield return Click("验证台");yield return Click("03    回营");
            Assert.AreEqual(6,Space.FigureCount,"重伤的小夏不能参与集合");
            yield return Click("整备  Tab");yield return Click("安排驻岗");
            yield return Click("叶宁");Assert.AreNotEqual(0,TestCampaign.staff);
            yield return Click("建成病房");yield return Click("治疗伤员");
            yield return Click("绷带治疗");Assert.IsFalse(TestCampaign.roster.Single(x=>x.name=="小夏").injured);
            yield return Click("关闭");yield return Click("返回集合室");
            Assert.AreEqual(6,Space.FigureCount,"康复的小夏可以参与集合");
            Assert.True(TestCampaign.ward);
            yield return Click("返回主档");Assert.IsFalse(TestCampaign.ward);
        }
    }
}
#endif
