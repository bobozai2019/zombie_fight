using System.Collections.Generic;
using System.Linq;
using Expedition.Hospital;
using NUnit.Framework;
using UnityEngine;

namespace Expedition.Tests
{
    public partial class HospitalV2Tests
    {
        [Test] public void PreviewCannotAdvanceBattleOrRebuildOldDefences()
        {
            var g=HospitalCampaign.Fresh();
            g.Depart(5);
            g.trip.sites[1].fight.seed=8468;
            Assert.True(g.Travel(1));
            g.Guard(g.Current).cooldown=new int[7];
            g.Battle.defences.RemoveAll(f=>f.id!=g.Current.id);
            g=Reload(g);
            g.PrepareCombat();
            Assert.AreEqual(12,g.Guard(g.Current).cooldown.Length);
            Assert.AreEqual(g.Living.Count(),g.Battle.defences.Count);
            var before=JsonUtility.ToJson(g);
            var control=Reload(g);
            var target=g.Targets(0).First();
            var samples=0;
            g.roll=()=>{samples++;return 50;};
            control.roll=()=>50;
            for(int i=0;i<100;i++){
                foreach(var u in g.Living)g.Status(u.id);
                Assert.IsNotEmpty(g.Preview(0,target));
            }
            Assert.Zero(samples);
            Assert.AreEqual(before,JsonUtility.ToJson(g));
            Assert.True(g.Act(0,target));
            Assert.True(control.Act(0,target));
            Assert.AreEqual(JsonUtility.ToJson(control),JsonUtility.ToJson(g));
        }

        [Test] public void VisualRandomDoesNotChooseEncounterSeeds()
        {
            var saved=Random.state;
            try{
                string RunRoute(int draws){
                    var g=HospitalCampaign.Fresh();
                    var seeds=new Queue<int>(new[]{8468,82});
                    g.seedSource=()=>seeds.Dequeue();
                    g.Depart(5);
                    foreach(int room in new[]{1,2,3,4}){
                        for(int i=0;i<draws;i++)Random.Range(0,100);
                        Assert.True(g.Travel(room));
                        if(room==1){Assert.AreEqual(8468,g.Battle.seed);Clear(g);}
                    }
                    Assert.Zero(seeds.Count);
                    Assert.AreEqual(82,g.Battle.seed);
                    return JsonUtility.ToJson(g);
                }
                Assert.AreEqual(RunRoute(0),RunRoute(100));
            }finally{Random.state=saved;}
        }
    }
}
