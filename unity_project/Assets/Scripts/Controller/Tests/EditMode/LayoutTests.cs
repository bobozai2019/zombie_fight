using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Expedition.Tests
{
    public class LayoutTests
    {
        [TestCase(0)]
        [TestCase(2)]
        [TestCase(4)]
        [TestCase(6)]
        public void ThousandMaps(int wins)
        {
            var kinds=new HashSet<string>();
            var unique=new HashSet<string>();
            for(int i=0;i<250;i++)
            {
                var session=new Session(SaveGame.Create("map"),()=>i);
                var s=session.Snapshot;
                s.camp.hospitalWins=wins;
                session=new Session(s,()=>i);
                var run=session.Execute(new Command {commandId="go", squad=s.camp.roster.Select(m=>m.id).ToArray()}).snapshot.activeRun;
                var map=run.rooms;
                Assert.That(map.Count,Is.InRange(15,17));
                var lab=map.Single(r=>r.id=="lab");
                Assert.AreEqual(2,lab.doors.Count);
                foreach(var r in map)
                {
                    kinds.Add(r.label);
                    foreach(var id in r.doors)
                    {
                        var to=map.Single(x=>x.id==id);
                        Assert.AreEqual(1,System.Math.Abs(r.x-to.x)+System.Math.Abs(r.y-to.y));
                        CollectionAssert.Contains(to.doors,r.id);
                    }
                }
                unique.Add(string.Join(",",map.Select(r=>r.x+"/"+r.y)));
                foreach(var from in lab.doors)
                {
                    var seen=new HashSet<string>{"lab"};
                    var queue=new Queue<Room>();
                    queue.Enqueue(lab);
                    while(queue.Count>0)
                    {
                        var room=queue.Dequeue();
                        foreach(var id in room.doors)
                        {
                            var to=map.Single(x=>x.id==id);
                            if(to.hidden || to.locked || (room==lab && id==from) || !seen.Add(id)) continue;
                            queue.Enqueue(to);
                        }
                    }
                    Assert.True(seen.Contains("gate"),$"seed {i} door {from}");
                }
            }
            Assert.Greater(unique.Count,10);
            Assert.AreEqual(wins>=2,kinds.Contains("住院楼器械室"));
            Assert.AreEqual(wins>=4,kinds.Contains("连廊天桥"));
            Assert.AreEqual(wins>=6,kinds.Contains("隐藏药库"));
        }
        [Test] public void FirstVisitRolls()
        {
            foreach(int d in new[]{4,5,10})
            {
                var r=new Room{rewardRoll=11,buffRoll=25};
                Layout.Visit(r,d);
                Assert.AreEqual(d>4,r.enhanced);
                Assert.AreEqual(d>4?1:0,r.bandages);
            }
        }
    }
}
