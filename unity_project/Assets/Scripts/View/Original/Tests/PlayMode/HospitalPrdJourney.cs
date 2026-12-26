#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Expedition.Hospital;

namespace Expedition.Tests
{
    public partial class HospitalV2Journey
    {
        void Redraw()=>app.SendMessage("RefreshDesk");
        string VisibleText()=>string.Join("\n",app.GetComponentsInChildren<Text>().Select(t=>t.text));
        void Record(string name,string detail)
        {
            Directory.CreateDirectory(Expedition.Bootstrap.GameBootstrap.ProfileDirectory);
            File.AppendAllText(Path.Combine(Expedition.Bootstrap.GameBootstrap.ProfileDirectory,name+".txt"),detail+"\n");
        }
        [UnityTest] public IEnumerator T02_RecallAndUndo()
        {
            var g=TestCampaign;
            yield return Click("全员归营");
            Assert.True(g.seats.All(i=>i==0));
            Assert.False(app.GetComponentsInChildren<Button>().Single(b=>b.name=="出发去医院").interactable);
            Assert.AreEqual(0,g.trips);Assert.AreEqual(1,g.bandages);
            if(VisibleText().Contains("请先集合"))yield return Click("关闭");
            yield return null;
            var kb=InputSystem.AddDevice<Keyboard>();
            bool injected=false;
            void Press(){
                if(injected||InputState.currentUpdateType!=InputUpdateType.Dynamic)return;
                kb.MakeCurrent();
                InputState.Change(kb,new KeyboardState(Key.LeftCtrl,Key.Z));
                injected=kb.ctrlKey.isPressed&&kb.zKey.wasPressedThisFrame;
            }
            try{
                InputSystem.onAfterUpdate+=Press;
                yield return null;yield return null;
                Assert.True(injected,"Ctrl+Z was not delivered");
                CollectionAssert.AreEqual(new[]{1,2,3,4},g.seats);
            }finally{InputSystem.onAfterUpdate-=Press;InputSystem.RemoveDevice(kb);}
        }
        [UnityTest] public IEnumerator T05_EarlyReturn()
        {
            yield return Click("出发去医院");var g=TestCampaign;
            foreach(int i in new[]{1,2,3,14,3,2,1,0}){
                Assert.True(g.Travel(i));
                while(g.state==ScreenState.Combat){
                    int skill=new[]{0,1,3}.First(k=>g.Blocked(k)==""&&HospitalRules.Skill(g.Current.job,k).type=="hit");
                    Assert.True(g.Act(skill,g.Targets(skill).OrderBy(x=>g.Enemy(x).hp).First()));
                }
                if(i==14){HospitalTripActions.Collect(g);g.Rescue();}
            }
            Redraw();yield return null;
            yield return Click("提前回营");yield return Click("取消");
            Assert.AreEqual(ScreenState.Map,g.state);Assert.AreEqual(0,g.trip.at);
            yield return Click("提前回营");yield return Click("确认回营");
            Assert.True(g.trained&&g.returned&&!g.device);Assert.AreEqual(3,g.bandages);
            Assert.True(g.roster.Any(u=>u.name=="叶宁"));Assert.True(g.roster.All(u=>u.level==1));Assert.AreEqual(0,g.wins);
        }
        [UnityTest] public IEnumerator T19_RateAndResume()
        {
            yield return Click("整备  Tab");yield return Click("高难");yield return Click("设置");
            yield return Click("+1",1);yield return Click("保存设置");
            Assert.AreEqual(7,TestCampaign.trip.rate);yield return Click("返回主档");
            if(!VisibleText().Contains("继续隔离病区"))yield return Click("整备  Tab");
            yield return Click("继续隔离");Assert.AreEqual(7,TestCampaign.trip.rate);
            yield return Click("重开");yield return Click("确认重开");
            Assert.AreEqual(8,TestCampaign.trip.rate);
            foreach(var (damage,steps) in new[]{(10,16),(10,14),(11,12),(10,14)}){
                var g=TestCampaign;g.trip.held=true;g.trip.hits=1;g.trip.damage=damage;g.trip.steps=steps;
                g.ReturnHome();Redraw();yield return null;
                StringAssert.Contains("10 伤害 · "+(steps==16?16:14)+" 格",VisibleText());
                yield return Click("再次挑战");
            }
        }
        [UnityTest] public IEnumerator T27_RouteDoses()
        {
            yield return Click("出发去医院");var g=TestCampaign;
            Assert.True(g.Travel(11));Assert.True(g.Travel(10));HospitalTripActions.Collect(g);g.Rescue();
            g.Escorts.Single().inf=95;Redraw();yield return null;
            StringAssert.Contains("回门需1瓶",VisibleText());
            yield return Click("队伍与用药");yield return Click("绷带");StringAssert.DoesNotContain("回门需",VisibleText());
        }
        [UnityTest] public IEnumerator R7_Gear()
        {
            yield return Click("整备  Tab");yield return Click("名册与补员");
            yield return Click("换装 · 无");
            Assert.AreEqual(1,TestCampaign.Find(1).gear);
            yield return Click("瞄具 命中");
            Assert.AreEqual(2,TestCampaign.Find(1).gear);
            yield return Click("关闭");yield return Load();
            Assert.AreEqual(2,TestCampaign.Find(1).gear);
        }
        [UnityTest] public IEnumerator T24_NurseButton()
        {
            // Reopen the camp in its post-loss state, as after a failed trip.
            var fixture=new HospitalStore(Expedition.Bootstrap.GameBootstrap.ProfileDirectory);
            var crew=fixture.data.normal;
            crew.trained=true;crew.Assign(2,0);crew.roster.RemoveAll(u=>u.job==2);
            fixture.Commit();yield return Load();
            var g=TestCampaign;
            Assert.True(g.NurseShortage);Assert.False(g.NeedHelp);
            yield return Click("整备  Tab");
            yield return Click("名册与补员");yield return Click("免费补招护士");
            Assert.AreEqual(1,g.roster.Count(u=>u.job==2));
            Assert.False(VisibleText().Contains("免费补招护士"));
            yield return Click("关闭");
        }
        [UnityTest] public IEnumerator T31_Escorts()
        {
            yield return Click("整备  Tab");yield return Click("高难");
            var g=TestCampaign;g.Escorts.Single().inf=93;
            Assert.True(g.Travel(1,true));Assert.Null(g.Ally(g.trip.patient));
            foreach(int room in new[]{1,8,7,3}){
                g.trip.at=room;g.state=ScreenState.Map;g.Here.mobs="";g.Here.fight=new Fight();
                g.Here.visits=1;HospitalTripActions.Collect(g);g.Rescue();
            }
            Assert.AreEqual(4,g.Escorts.Count());Redraw();yield return null;
            StringAssert.Contains("护送失败",VisibleText());StringAssert.Contains("护送席 4/4",VisibleText());
            Record("T31",VisibleText());yield return Click("重开");yield return Click("确认重开");
            yield return Click("提前回营");Record("T31",VisibleText());StringAssert.Contains("不会带回主档",VisibleText());yield return Click("确认回营");
            Assert.False(TestCampaign.success);yield return Click("返回主档");
            Assert.AreEqual(5,TestCampaign.roster.Count);Assert.AreEqual(1,TestCampaign.bandages);
        }
        [UnityTest] public IEnumerator RescuePreviewAndConfirm()
        {
            yield return Click("验证台");yield return Click("08    抢救室");
            var g=TestCampaign;g.roll=()=>50;var e=g.Battle.foes.Single();
            Assert.AreEqual(1,e.held);
            Assert.True(Space.Figure(e.id).gameObject.activeSelf);
            yield return CaptureBattle("Engaged",1);
            yield return Click("View 1");
            Assert.AreEqual(1,Space.Viewer);
            Assert.That(Vector3.Distance(Space.Figure(1).transform.position,Space.Figure(e.id).transform.position),Is.InRange(.9f,1.2f));
            Assert.AreEqual(4,g.Current.id);
            yield return CaptureBattle("Grab",1);
            yield return Click("View 4");
            yield return Click("Action 侧臂射击");yield return Click("Target "+e.id);
            StringAssert.Contains("老周尸变",VisibleText());
            yield return Click("取消");Assert.AreEqual(26,e.hp);
            yield return Click("Action 援击");yield return Click("Target "+e.id);
            StringAssert.Contains("闻川",VisibleText());
            yield return Click("确认行动");yield return new WaitForSecondsRealtime(1.1f);
            yield return CaptureBattle("Transferred",1);
            StringAssert.Contains("抢救室 205",VisibleText());
            Assert.AreEqual(4,e.held);Assert.AreEqual(30,g.Ally(4).hp);
            Assert.AreEqual(1,g.Current.id);
            Assert.AreEqual(1,Space.Viewer);
            yield return Click("View 4");
            Assert.AreEqual(4,Space.Viewer);
            yield return Click("View 1");
            yield return Click("Action 挥砍");yield return Click("Target "+e.id);yield return Click("确认行动");
            Assert.AreEqual(2,e.hp);
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.True(g.Act(7,e.id));Redraw();yield return null;
            Assert.False(g.Battle.foes.Any(foe=>foe.held!=0));
        }

        [UnityTest] public IEnumerator R7_ChargePreview()
        {
            yield return Click("验证台");yield return Click("09    补给争夺");
            var g=TestCampaign;
            yield return Click("Action 蓄力强攻");
            StringAssert.Contains("甲0",VisibleText());
            yield return CaptureBattle("R7Boss",2);
            yield return Click("Target "+g.Battle.foes.First().id);
            StringAssert.Contains("自动攻击",VisibleText());
            yield return Click("确认行动");
            Assert.AreEqual(2,g.Status(4).releaseAt);
            StringAssert.Contains("蓄力锁定 闻川",VisibleText());
            yield return Click("查看敌方意图");
            StringAssert.Contains("护卫顺序",VisibleText());
        }

        static float AimError(HospitalInterior view,int target)
        {
            var direction=view.Figure(target).transform.position-view.Eye.transform.position;
            return Vector3.Angle(Vector3.ProjectOnPlane(view.Eye.transform.forward,Vector3.up),
                Vector3.ProjectOnPlane(direction,Vector3.up));
        }

        [UnityTest] public IEnumerator Review3DBlastKeepsChosenTargetOnMiss()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;
            Assert.True(g.Travel(1,true));
            var chosen=g.Battle.foes.First();
            var secondary=g.Battle.foes.Last();
            g.Battle.order=new(){2,1,chosen.id,secondary.id};
            Redraw();yield return null;
            yield return Click("Action 破片弹");
            yield return Click("Target "+chosen.id);
            int hp=chosen.hp,otherHp=secondary.hp,roll=0;
            g.roll=()=>roll++==0?99:50;
            yield return Click("确认行动");
            Assert.AreEqual(hp,chosen.hp);
            Assert.Less(secondary.hp,otherHp);
            Assert.AreEqual(2,Space.Viewer);
            Assert.Less(AimError(Space,chosen.id),1f,"镜头应追随点选的主目标");
        }

        [UnityTest] public IEnumerator Review3DEscortHitKeepsAttackerInView()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            var patient=new Person{id=++g.nextId,name="护送测试",hp=56,max=85,position=1,escort=true};
            g.trip.party.Add(patient);
            g.trip.sites[1].fight.seed=8468;
            Assert.True(g.Travel(1,true));
            var enemy=g.Battle.foes.First();
            enemy.aim.targets.Clear();enemy.aim.targets.Add(patient.id);
            g.Battle.order=new(){4,enemy.id,1};
            g.roll=()=>50;
            Redraw();yield return null;
            yield return Click("Action 招架");
            Space.Turn(180);
            yield return Click("Target 4");
            yield return Click("确认行动");
            Assert.Less(patient.hp,56);
            Assert.AreEqual(4,Space.Viewer);
            Assert.Less(AimError(Space,enemy.id),1f,"护送者不能接管视角，仍需看见攻击者");
        }

        [UnityTest] public IEnumerator Review3DSelectionPreservesLook()
        {
            yield return Click("验证台");yield return Click("05    检验科");
            int actor=TestCampaign.Current.id;
            Space.Turn(34,18);
            var view=Space.Eye.transform.rotation;
            foreach(string name in new[]{"Action 应急射击","收起","展开技能"}){
                yield return Click(name);
                Assert.AreEqual(actor,Space.Viewer);
                Assert.Less(Quaternion.Angle(view,Space.Eye.transform.rotation),.1f,name);
            }
            yield return Click("View 1");
            Assert.AreEqual(1,Space.Viewer);
            Assert.AreEqual(0,Space.Pitch);
            Assert.AreEqual(actor,TestCampaign.Current.id);
        }

        [UnityTest] public IEnumerator Review3DVisibleTorsoWithHeadAboveFrame()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;
            g.trip.sites[1].mobs="0";
            Assert.True(g.Travel(1,true));Redraw();yield return null;
            var enemy=g.Battle.foes.Single();
            yield return Click("Action 应急射击");
            var body=Space.Figure(enemy.id).transform;
            var eye=Space.Eye;
            var d=body.position-eye.transform.position;
            Space.Turn(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg-Space.Heading,42);
            yield return null;yield return null;
            var v=eye.WorldToViewportPoint(body.TransformPoint(0,.98f,0));
            Assert.Greater(eye.WorldToViewportPoint(body.TransformPoint(0,1.82f,-.225f)).y,1.18f);
            Assert.True(new Rect(0,0,1,1).Contains((Vector2)v));
            var clip=(RectTransform)Space.transform;
            var pixel=clip.TransformPoint(clip.rect.xMin+clip.rect.width*v.x,clip.rect.yMin+clip.rect.height*v.y,0);
            var data=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,pixel)};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);
            Assert.IsNotEmpty(hits,"头部离开画面后可见的躯干仍可点选");
            var target=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.NotNull(target);Assert.AreEqual("Enemy "+enemy.id,target.name);
            ExecuteEvents.Execute(target,data,ExecuteEvents.pointerClickHandler);
            yield return null;
            StringAssert.Contains("确认行动",VisibleText());
            yield return Click("取消");
            Space.Turn(180,-42);
            yield return null;yield return null;
            Assert.False(app.GetComponentsInChildren<Button>().Any(b=>b.name=="Enemy "+enemy.id));
        }

        [UnityTest] public IEnumerator Review3DNearPlaneDoesNotHideVisibleLegs()
        {
            yield return Click("验证台");yield return Click("08    抢救室");
            var g=TestCampaign;
            yield return Click("View 1");
            yield return Click("Action 侧臂射击");
            var enemy=g.Battle.foes.Single();
            var body=Space.Figure(enemy.id).transform;
            Space.Turn(0,75);
            yield return null;yield return null;
            var eye=Space.Eye;
            Assert.Less(eye.WorldToViewportPoint(body.TransformPoint(0,1.8f,-.34f)).z,eye.nearClipPlane);
            var lower=eye.WorldToViewportPoint(body.TransformPoint(0,.18f,0));
            Assert.Greater(lower.z,eye.nearClipPlane);
            Assert.True(new Rect(0,0,1,1).Contains((Vector2)lower));
            yield return Click("Enemy "+enemy.id);
            StringAssert.Contains("确认行动",VisibleText());
            yield return Click("取消");
            Assert.AreEqual(4,g.Current.id);
        }

        [UnityTest] public IEnumerator Review3DGroupFeedbackRemainsDistinct()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            for(int i=0;i<4;i++)
                g.trip.party.Add(new Person{id=++g.nextId,name="护送"+i,hp=56,max=85,position=i+1,rank=i,escort=true});
            g.trip.sites[1].fight.seed=8468;
            g.trip.sites[1].mobs="40";
            Assert.True(g.Travel(1,true));
            var boom=g.Battle.foes.First(e=>e.type==4);
            boom.charging=true;boom.aim.kind="harm";boom.aim.move="引爆";
            Assert.AreEqual(8,boom.aim.targets.Count);
            var names=boom.aim.targets.Select(id=>g.Ally(id).name).ToArray();
            g.Battle.order=new(){4,boom.id,1};g.roll=()=>50;
            Redraw();yield return null;
            yield return Click("Action 招架");yield return Click("Target 4");yield return Click("确认行动");
            float deadline=Time.realtimeSinceStartup+2;
            Text[] results;
            do{
                yield return null;
                results=app.GetComponentsInChildren<Text>().Where(x=>x.text=="引爆"||x.text.StartsWith("引爆 −")).ToArray();
            }while(results.Length!=8&&Time.realtimeSinceStartup<deadline);
            Assert.AreEqual(8,results.Length);
            Canvas.ForceUpdateCanvases();
            var areas=new List<Rect>();
            foreach(var label in results){
                var corners=new Vector3[4];label.rectTransform.GetWorldCorners(corners);
                var area=Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
                Assert.False(areas.Any(a=>a.Overlaps(area)),"引爆的逐人结果不能互相遮挡");
                areas.Add(area);
            }
            CollectionAssert.AreEquivalent(names,results.Select(x=>x.transform.parent.GetComponentsInChildren<Text>().Single(t=>t!=x).text));
            yield return new WaitForSecondsRealtime(.7f);
            Assert.AreEqual(1,g.Current.id);
        }

        [UnityTest] public IEnumerator R8_TwoEnemyTurnsStaySeparate(){
            yield return Click("出发去医院");var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;g.trip.sites[1].mobs="0";
            Assert.True(g.Travel(1));g.roll=()=>50;
            var e=g.Battle.foes.Single();e.hp=100;
            g.Battle.order=new(){4,e.id};
            foreach(var v in g.Crew)if(v.id!=4)g.Status(v.id).skipAt=2;
            Redraw();yield return null;
            yield return Click("Action 透支强攻");yield return Click("Target "+e.id);yield return Click("确认行动");
            Assert.AreEqual(3,g.Battle.round);
            var seen=new HashSet<Text>();float end=Time.realtimeSinceStartup+3;
            do{
                var hits=app.GetComponentsInChildren<Text>().Where(x=>x.text.StartsWith("抓挠 −")).ToArray();
                Assert.LessOrEqual(hits.Length,1);
                foreach(var hit in hits)seen.Add(hit);
                yield return null;
            }while(Time.realtimeSinceStartup<end&&seen.Count<2);
            Assert.AreEqual(2,seen.Count);
            yield return new WaitForSecondsRealtime(.5f);
        }

        [UnityTest] public IEnumerator T30_MixedResults()
        {
            yield return Click("出发去医院");var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;g.trip.sites[1].mobs="43";g.Ally(2).hp=66;g.Travel(1);g.roll=()=>50;
            var boom=g.Battle.foes.First();boom.mark=6;boom.shield=8;
            boom.charging=true;boom.aim.kind="harm";boom.aim.move="引爆";
            Assert.AreEqual(3,boom.aim.targets.First());
            Assert.True(g.Act(4,4));Assert.True(g.Act(5,3));Assert.True(g.Act(4,1));
            Redraw();yield return null;
            Record("T30",VisibleText());
            StringAssert.Contains("标6 盾8",VisibleText());
            yield return Click("查看敌方意图");Record("T30",VisibleText());
            StringAssert.Contains("标记 +6 护卫 8",VisibleText());
            foreach(int id in boom.aim.targets)
                StringAssert.Contains("→ "+g.NameOf(id)+" "+g.Odds(boom.id,id,boom.aim.mod).Odds,VisibleText());
            yield return Click("关闭");
            yield return Click("Action 招架");yield return Click("Target 1");yield return Click("确认行动");
            var labels=new HashSet<string>();
            float end=Time.realtimeSinceStartup+1.5f;
            do{
                foreach(var label in app.GetComponentsInChildren<Text>())if(label.text.Contains("闪避")||label.text.Contains("引爆"))labels.Add(label.text);
                yield return null;
            }while(Time.realtimeSinceStartup<end);
            Record("T30",string.Join(" / ",labels));
            Assert.AreEqual(65,g.Ally(3).hp);Assert.AreEqual(66-boom.aim.damage,g.Ally(2).hp);
            CollectionAssert.Contains(labels,"引爆 −"+boom.aim.damage);CollectionAssert.Contains(labels,"闪避");
            CollectionAssert.DoesNotContain(labels,"闪避 −12");
        }

        IEnumerator CaptureBattle(string scene,int expected)
        {
            var canvas=app.GetComponentInParent<Canvas>().rootCanvas;
            var scaler=canvas.GetComponent<CanvasScaler>();var camera=new GameObject("PRD camera").AddComponent<Camera>();
            var original=canvas.renderMode;var prior=canvas.worldCamera;float factor=canvas.scaleFactor;
            scaler.enabled=false;
            try{
                foreach(int width in new[]{1280,1920}){
                    var rt=RenderTexture.GetTemporary(width,width*9/16,24);
                    try{
                        camera.targetTexture=rt;camera.orthographic=true;
                        canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.scaleFactor=width/1280f;
                        foreach(var label in app.GetComponentsInChildren<Text>()){
                            label.cachedTextGenerator.Invalidate();label.SetAllDirty();
                        }
                        Canvas.ForceUpdateCanvases();
                        yield return null;
                        yield return null;Canvas.ForceUpdateCanvases();
                        var targets=app.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Target ")).ToArray();
                        Assert.AreEqual(expected,targets.Length);
                        Assert.AreEqual(width,canvas.pixelRect.width,1);
                        foreach(var btn in targets){
                            var t=(RectTransform)btn.transform;
                            var p=RectTransformUtility.WorldToScreenPoint(camera,t.TransformPoint(t.rect.center));
                            Assert.True(canvas.pixelRect.Contains(p));
                            Assert.AreEqual(1,targets.Count(other=>RectTransformUtility.RectangleContainsScreenPoint((RectTransform)other.transform,p,camera)));
                        }
                        Directory.CreateDirectory(Expedition.Bootstrap.GameBootstrap.ProfileDirectory);
                        var prev=RenderTexture.active;
                        var frame=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                        try{
                            RenderTexture.active=rt;
                            frame.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                            File.WriteAllBytes(Path.Combine(Expedition.Bootstrap.GameBootstrap.ProfileDirectory,scene+"-"+width+".png"),frame.EncodeToPNG());
                        }finally{RenderTexture.active=prev;UnityEngine.Object.Destroy(frame);}
                        int clipped=app.GetComponentsInChildren<Text>().Count(t=>t.preferredWidth>t.rectTransform.rect.width+2&&t.preferredHeight>t.rectTransform.rect.height+2);
                        Record(scene,width+" targets="+targets.Length+" potential text overflow="+clipped);
                    }finally{camera.targetTexture=null;RenderTexture.ReleaseTemporary(rt);}
                }
            }finally{
                canvas.renderMode=original;canvas.worldCamera=prior;canvas.scaleFactor=factor;scaler.enabled=true;
                UnityEngine.Object.Destroy(camera.gameObject);
            }
            yield return null;yield return null;
        }

        [UnityTest] public IEnumerator FieldOfViewChangesWithoutMoving()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.at=13;g.Here.visits=1;g.trip.from=1;
            Redraw();yield return null;
            var eyes=new HashSet<Vector3>();
            var hands=new HashSet<Mesh>();
            var file=Path.Combine(Expedition.Bootstrap.GameBootstrap.ProfileDirectory,"hospital-v3.json");
            string original=File.ReadAllText(file);
            foreach(int id in new[]{1,2,3,4}){
                yield return Click("Member "+id);
                var room=app.GetComponentInChildren<HospitalInterior>();
                eyes.Add(app.GetComponentInChildren<HospitalInterior>().Eye.transform.localPosition);
                hands.Add(room.Equipment.sharedMesh);
                StringAssert.Contains(g.Ally(id).name+"  /  第一人称",VisibleText());
                yield return Click("Inspect 1");yield return Click("放回原处");
                if(id==1)original=File.ReadAllText(file);
                Assert.AreEqual(original,File.ReadAllText(file));
                Assert.Zero(g.trip.steps);
            }
            Assert.AreEqual(4,eyes.Count);
            Assert.AreEqual(4,hands.Count);
        }

        [UnityTest] public IEnumerator Ward205Views()
        {
            yield return Click("出发去医院");
            var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;g.trip.sites[1].mobs="0022";g.roll=()=>50;
            Assert.True(g.Travel(1,true));
            var foes=g.Battle.foes.OrderBy(e=>e.pos).ToArray();
            Assert.AreEqual(4,foes.Length);
            Redraw();yield return null;
            int actor=g.Current.id;
            Assert.AreEqual(actor,Space.Viewer);
            var positions=new HashSet<Vector3>();
            foreach(var u in g.Crew){
                yield return Click("View "+u.id);
                Assert.AreEqual(u.id,Space.Viewer);
                Assert.AreEqual(actor,g.Current.id);
                Assert.False(Space.Figure(u.id).gameObject.activeSelf);
                positions.Add(Space.Eye.transform.localPosition);
                Space.Turn(720);
                Assert.That(Space.Heading,Is.EqualTo(90).Within(.1f));
            }
            Assert.AreEqual(4,positions.Count);
            foreach(var e in foes)Assert.Greater(Space.Figure(e.id).sharedMesh.vertexCount,100);
            yield return Click("行动者");
            Assert.AreEqual(actor,Space.Viewer);
            yield return Click("View "+(actor==1?2:1));
            yield return Click("Action 应急射击");
            yield return Click("Target "+foes[0].id);
            yield return Click("确认行动");
            Assert.AreEqual(actor,Space.Viewer);
            yield return new WaitForSecondsRealtime(2);
        }
        [UnityTest] public IEnumerator T18_StackedRows()
        {
            yield return Click("出发去医院");var g=TestCampaign;
            g.trip.sites[1].fight.seed=8468;g.trip.sites[1].mobs="0022";g.roll=()=>50;
            for(int i=0;i<8;i++)g.trip.party.Add(new Person{id=++g.nextId,name="测试"+i,
                hp=56,max=85,position=i<4?i+1:3+i%2,rank=i%4,escort=true,inf=i<4?95:0});
            Assert.True(g.Travel(1,true));Assert.AreEqual(8,g.Battle.foes.Count);
            var pair=g.Battle.foes.Where(e=>e.pos==2).OrderBy(e=>e.extra).ToArray();
            Redraw();yield return null;yield return Click("Action 应急射击");
            yield return CaptureBattle("T18",8);
            foreach(var enemy in g.Battle.foes){
                yield return Click("Callout "+enemy.id);
                StringAssert.Contains((enemy.pos+(enemy.extra?4:0)).ToString("00")+enemy.name,VisibleText());
                yield return Click("取消");
            }
            foreach(var enemy in g.Battle.foes.Where(x=>x.extra&&x.pos>=2)){
                yield return Click("Target "+enemy.id);
                Assert.That(VisibleText(),Does.Contain((enemy.pos+4).ToString("00")+enemy.name));
                yield return Click("取消");
            }
            yield return Click("行动者");
            var front=g.Battle.foes.Where(x=>!x.extra).OrderBy(x=>x.pos).ToArray();
            for(int i=0;i<4;i++)front[i].held=4-i;
            Redraw();yield return null;yield return Click("Action 应急射击");
            foreach(var member in g.Crew)
                Assert.Greater(Vector3.Distance(Space.Figure(member.id).transform.position,Space.Figure(front[4-member.id].id).transform.position),.9f);
            yield return CaptureBattle("FourPairs",8);
            var escorts=g.Escorts.ToArray();
            for(int i=0;i<4;i++)front[i].held=escorts[i].id;
            Redraw();yield return null;
            foreach(var enemy in front)foreach(var member in g.Crew)
                Assert.Greater(Vector3.Distance(Space.Figure(member.id).transform.position,Space.Figure(enemy.id).transform.position),.6f);
            foreach(var enemy in front)enemy.held=0;
            var reserve=g.Battle.foes.Single(x=>x.extra&&x.pos==3);
            reserve.held=4;Redraw();yield return null;
            Assert.True(Space.Figure(reserve.id).gameObject.activeSelf);
            yield return Click("View 4");
            Assert.AreEqual(4,Space.Viewer);
            reserve.held=0;
            Redraw();yield return null;yield return Click("Action 应急射击");
            var slot=(RectTransform)app.GetComponentsInChildren<Button>().Single(b=>b.name=="Target "+pair[1].id).transform;
            var second=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,slot.TransformPoint(slot.rect.center))};
            yield return Click("Target "+pair[1].id);yield return Click("确认行动");
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(second,hits);
            Assert.IsNotEmpty(hits);Assert.AreEqual("Surface",hits[0].gameObject.name);
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,second,ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(22,pair[0].hp);Assert.AreEqual(30,pair[1].hp);
            Assert.True(app.GetComponentsInChildren<Image>().Last(i=>i.raycastTarget).name=="Surface");
            yield return new WaitForSecondsRealtime(.7f);
            Assert.True(g.Act(4,3));
            g.Battle.foes.RemoveAll(e=>e.pos==1);
            pair[0].hp=19;
            Assert.True(g.Act(1,pair[1].id));Assert.AreEqual(10,pair[0].hp);Assert.AreEqual(21,pair[1].hp);
        }
    }
}
#endif
