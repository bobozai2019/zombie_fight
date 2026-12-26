using System;
using System.IO;
using System.Linq;
using Expedition.Contracts;
using Expedition.Hospital;
using NUnit.Framework;
using UnityEngine;

namespace Expedition.Tests
{
    public sealed class HospitalPointTests
    {
        string root,oldFile,file;
        HospitalStore store;
        HospitalCampaign g;
        [SetUp] public void Start()
        {
            root=Path.GetFullPath("../tmp/医院第一人称探索/point-tests/"+Guid.NewGuid());
            Directory.CreateDirectory(root);
            oldFile=Path.Combine(root,"hospital-v2.json");
            file=Path.Combine(root,"hospital-v3.json");
            store=new HospitalStore(root);
            g=store.data.normal;
            Assert.True(g.Depart(5));
        }
        void Enter(int room)
        {
            g.trip.at=room;
            g.Here.visits++;
            g.Here.mobs="";
        }
        MapFrame Read()=>new HospitalMapSession(g,null).Read();
        void Reload()
        {
            store.Commit();
            store=new HospitalStore(root);
            Assert.False(store.readOnly,store.notice);
            Assert.IsEmpty(store.notice);
            g=store.data.normal;
        }

        [Test] public void UnexpectedPatientCannotRegisterItsOwnPoint()
        {
            Enter(3);
            Assert.IsFalse(g.Here.HasPatient);
            g.Here.person=g.trip.sites[2].person;
            Assert.True(g.Here.HasPatient);
            g.Here.searched=true;
            g.Here.inspectedIds=new[]{3};
            Assert.False(g.LoadPoints(false));
            string invalid=JsonUtility.ToJson(store.data);
            File.WriteAllText(file,invalid);
            var locked=new HospitalStore(root);
            Assert.True(locked.readOnly);
            locked.Commit();
            Assert.AreEqual(invalid,File.ReadAllText(file));
            g.Here.inspectedIds=Array.Empty<int>();
            Assert.False(g.LoadPoints(false));
            Assert.False(g.LoadPoints(true));
        }

        [TestCase("party")][TestCase("roster")][TestCase("otherSite")]
        [TestCase("home")][TestCase("job")][TestCase("escort")]
        public void RejectInvalidPatient(string defect)
        {
            Enter(2);
            Assert.True(g.Inspect(3));
            var person=g.Here.person;
            switch(defect){
                case "party":person.id=g.trip.party[0].id;break;
                case "roster":person.id=g.roster.First(u=>g.trip.party.All(p=>p.id!=u.id)).id;break;
                case "otherSite":person.id=g.trip.sites[14].person.id;break;
                case "home":person.home=14;break;
                case "job":person.job=99;break;
                case "escort":person.escort=false;break;
            }
            var invalid=JsonUtility.ToJson(store.data);
            File.WriteAllText(file,invalid);
            var loaded=new HospitalStore(root);
            Assert.True(loaded.readOnly,defect);
            loaded.Commit();
            Assert.AreEqual(invalid,File.ReadAllText(file));
        }

        [Test] public void PatientConflictFallsBackToValidBackup()
        {
            Enter(2);
            Assert.True(g.Inspect(3));
            int id=g.Here.person.id;
            string good=JsonUtility.ToJson(store.data);
            File.WriteAllText(file+".bak",good);
            g.Here.person.id=g.trip.party[0].id;
            File.WriteAllText(file,JsonUtility.ToJson(store.data));
            var recovered=new HospitalStore(root);
            Assert.False(recovered.readOnly);
            Assert.AreEqual(id,recovered.data.normal.Here.person.id);
            recovered.data.normal.Rescue();
            recovered.Commit();
            var next=new HospitalStore(root);
            Assert.False(next.readOnly);
            Assert.AreEqual(id,next.data.normal.Escorts.Single().id);
            Assert.False(next.data.normal.Here.HasPatient);
            Assert.AreEqual(good,File.ReadAllText(file+".bak"));
        }

        [TestCase(false,22,19)]
        [TestCase(true,17,16)]
        public void EveryRoomHasReachableDoorsAndUniqueClaims(bool hard,int rooms,int wraps)
        {
            if(hard)g=HospitalCampaign.Challenge(5);
            else g.wins=2;
            g.trip.rewards.AddRange(new[]{Benefit.Tools,Benefit.Aid});
            Assert.AreEqual(rooms,g.Layout.Length);
            var before=(g.trip.bandages,g.trip.doses);
            for(int room=0;room<rooms;room++){
                var route=g.Path(0,room);
                Assert.NotNull(route);
                Enter(room);
                var points=g.PointsAt(room).ToArray();
                var doors=g.Adjacent(room).OrderBy(n=>n).ToArray();
                Assert.IsNotEmpty(doors);
                foreach(int from in doors){
                    Assert.Contains(room,g.Adjacent(from).ToArray());
                    g.trip.from=from;
                    var frame=Read();
                    Assert.AreEqual(points.Length,frame.Points.Count());
                }
                TestContext.WriteLine($"{room} {g.Layout[room].title} | 0→{string.Join("→",route)} | {string.Join(",",doors)} | {string.Join(",",points.Select(p=>p.id+" "+p.kind+" "+p.count))}");
                Assert.AreEqual(points.Length,points.Select(p=>p.id).Distinct().Count());
                if(room==0||g.IsLab(room))Assert.IsEmpty(points);
                foreach(var p in points){
                    Assert.True(g.Inspect(p.id));Assert.False(g.Inspect(p.id));
                    Assert.AreEqual(p.Reward,g.Claim(p.id));Assert.False(g.Claim(p.id));
                }
                Assert.False(g.CanSearch);
            }
            Assert.AreEqual((wraps,2),(g.trip.bandages-before.bandages,g.trip.doses-before.doses));
            foreach(int from in new[]{g.North,g.South}){
                g.trip.seal=from;
                Assert.False(g.Adjacent(from).Contains(HospitalRules.Objective));
                var path=g.Path(HospitalRules.Objective,0);
                Assert.AreEqual(from==g.North?g.South:g.North,path.First());
            }
        }

        [Test] public void PharmacyHalfClaimAndIntel()
        {
            Enter(13);
            Assert.AreEqual((1,5),(g.trip.bandages,g.trip.doses));
            Assert.False(Read().Details.sites[13].supplies);
            Assert.True(Read().Points.All(p=>p.description==null&&p.count==0));
            g.trip.rewards.Add(Benefit.Supplies);
            Assert.AreEqual(2,Read().Details.sites[13].bandages);
            Assert.AreEqual(1,Read().Details.sites[13].doses);
            Assert.False(g.Claim(1));
            Assert.True(g.Inspect(2));Assert.True(g.Inspect(1));
            Assert.True(g.Claim(1));Assert.False(g.Claim(1));
            Assert.AreEqual((1,6),(g.trip.bandages,g.trip.doses));
            g.trip.sites[1].mobs="";
            Assert.True(g.Travel(1));
            store.data.isolation=HospitalCampaign.Challenge(7);
            Reload();
            Assert.True(store.data.isolation.hard);
            Assert.True(g.Travel(13));
            var site=Read().Details.sites[13];
            Assert.AreEqual((2,0),(site.bandages,site.doses));
            Assert.True(g.Claim(2));
            Assert.False(Read().Details.sites[13].supplies);
            Assert.AreEqual((3,6),(g.trip.bandages,g.trip.doses));
        }

        [TestCase(2)][TestCase(14)] public void PatientHistorySurvivesRemoval(int room)
        {
            Enter(room);
            if(room==2){Assert.True(g.Inspect(2));Assert.False(g.CanRescue);}
            Assert.True(g.Inspect(3));Assert.True(g.CanRescue);
            Assert.NotNull(Read().departureNotice);
            g.Rescue();Reload();
            Assert.True(g.Here.Inspected(3));Assert.False(g.Here.HasPatient);
            Assert.False(Read().Details.sites[room].sos);
            Assert.False(Read().Points.Any(p=>p.key.pointId==3));
            Assert.AreEqual(1,g.Escorts.Count());
            if(room==2){
                Assert.AreEqual(1,g.trip.bandages);
                Assert.True(g.Inspect(1));Assert.True(g.Claim(1));
                Assert.AreEqual(2,g.trip.bandages);
                Assert.False(g.history.Any(s=>s.Contains("绷带共")));
            }else Assert.AreEqual(3,g.trip.bandages);
        }

        [TestCase(false)][TestCase(true)] public void LegacyIsReadOnly(bool backup)
        {
            Enter(2);
            g.version=2;g.Here.searched=true;g.trip.westSupplies=false;
            g.trip.sites[13].searched=true;
            string raw=JsonUtility.ToJson(store.data);
            File.WriteAllText(oldFile,backup?"{bad":raw);
            File.WriteAllText(oldFile+".bak",raw);
            store=new HospitalStore(root);g=store.data.normal;
            Assert.False(store.readOnly);
            Assert.AreEqual(3,g.version);Assert.True(g.CanRescue);
            Assert.True(g.Here.Claimed(1));
            Assert.False(g.Claim(1));
            Assert.AreEqual(2,g.BandagesAt(10));Assert.Zero(g.BandagesAt(9));
            Assert.False(File.Exists(file));
            g.Rescue();Enter(13);Reload();
            Assert.False(g.Claim(1));Assert.False(g.Claim(2));
            Assert.AreEqual(raw,File.ReadAllText(oldFile+".bak"));
            Assert.AreEqual(backup?"{bad":raw,File.ReadAllText(oldFile));
        }

        [TestCase(0)][TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)]
        public void CorruptionCannotFallBackToLegacy(int error)
        {
            Enter(2);g.version=2;File.WriteAllText(oldFile,JsonUtility.ToJson(store.data));g.version=3;
            g.Inspect(3);
            switch(error){
                case 0:g.Here.pointRevision=8;break;
                case 1:g.Here.inspectedIds=new[]{3,3};break;
                case 2:g.Here.claimedIds=new[]{1};break;
                case 3:g.Here.claimedIds=new[]{3};break;
                case 4:g.Here.inspectedIds=new[]{-1};break;
            }
            string text=JsonUtility.ToJson(store.data);
            if(error==5)text=text.Replace("\"inspectedIds\":[3],","");
            File.WriteAllText(file,text);
            var locked=new HospitalStore(root);
            Assert.True(locked.readOnly);
            locked.Commit();Assert.AreEqual(text,File.ReadAllText(file));
        }

        [Test] public void FacilityAndBoxAreIndependent()
        {
            g.trip.rewards.Add(Benefit.Aid);
            Enter(21);var u=g.Ally(1);u.hp=1;
            Assert.True(g.Inspect(2));Assert.True(g.Claim(2));
            Reload();Assert.AreEqual(16,g.Ally(1).hp);
            Assert.AreEqual(1,g.trip.bandages);
            Assert.False(g.Claim(2));Assert.True(g.Inspect(1));Assert.True(g.Claim(1));
            Assert.AreEqual(2,g.trip.bandages);
        }
        [Test] public void PreviewDoesNotSeal()
        {
            Enter(16);
            var f=Read();
            Assert.AreEqual(6,f.beforeSeal);Assert.AreEqual(8,f.afterSeal);
            Assert.AreEqual(-1,g.trip.seal);
        }

        [Test] public void InterruptedUpgradeAndInvalidRegistration()
        {
            Enter(13);g.version=2;
            var v2=JsonUtility.ToJson(store.data);
            File.WriteAllText(oldFile,v2);File.WriteAllText(oldFile+".bak",v2);
            File.WriteAllText(file+".new","incomplete");
            store=new HospitalStore(root);
            Assert.False(store.readOnly);
            g=store.data.normal;
            Assert.True(g.Inspect(1));Assert.True(g.Claim(1));Reload();
            Assert.AreEqual(6,g.trip.doses);
            Assert.False(g.Claim(1));
            g.Here.inspectedIds=new[]{1,99};
            var bad=JsonUtility.ToJson(store.data);
            File.WriteAllText(file,bad);
            File.WriteAllText(file+".bak",bad);
            var locked=new HospitalStore(root);
            Assert.True(locked.readOnly);locked.Commit();
            Assert.AreEqual(bad,File.ReadAllText(file));
            Assert.AreEqual(v2,File.ReadAllText(oldFile));
            Assert.AreEqual(v2,File.ReadAllText(oldFile+".bak"));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(98)]
        [TestCase(99)]
        public void ActiveRateRecovery(int rate)
        {
            Enter(10);
            Assert.AreEqual(Controllers.WriteStatus.Written, store.Save());
            File.Copy(file, file + ".bak");
            g.trip.rate = rate;
            File.WriteAllText(file, JsonUtility.ToJson(store.data));
            var recovered = new HospitalStore(root);
            Assert.False(recovered.readOnly);
            var loaded = recovered.data.normal;
            Assert.AreEqual(rate is 1 or 98 ? rate : 5, loaded.trip.rate);
            if (rate == 98) Assert.AreEqual((2,16,16), loaded.Estimate(loaded.Here.person));
            if (rate is 1 or 98) return;
            Assert.Throws<ArgumentOutOfRangeException>(() => g.Estimate(g.Here.person));
            Assert.False(g.Travel(11, true));
            string bad = JsonUtility.ToJson(store.data);
            File.WriteAllText(file, bad);
            File.WriteAllText(file + ".bak", bad);
            Assert.True(new HospitalStore(root).readOnly);
            Assert.AreEqual(bad, File.ReadAllText(file));
        }

        [Test] public void OverflowCannotConsumePoint()
        {
            Enter(13);
            Assert.True(g.Inspect(1));
            g.trip.doses = int.MaxValue;
            Assert.False(g.Claim(1));
            Assert.False(g.Here.Claimed(1));
            Assert.AreEqual(int.MaxValue, g.trip.doses);
        }
    }
}
