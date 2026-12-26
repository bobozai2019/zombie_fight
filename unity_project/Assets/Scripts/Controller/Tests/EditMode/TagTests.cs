using System.Linq;
using System.IO;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [TestCase("take")]
        [TestCase("ignore")]
        [TestCase("wipe")]
        public void MemberRelicLifecycle(string branch)
        {
            Start();
            var s=S;
            var m=s.camp.roster[0];
            var tag=m.Nameplate;
            CollectionAssert.AreEqual(new[]{tag},m.equipment);
            Assert.AreNotEqual(m.BoundKit,tag);
            m.infected=true;
            m.infection=95;
            s.activeRun.rooms.Find(x=>x.id=="hall").cleared=true;
            game=new Session(s,()=>217);
            Go("hall");
            CollectionAssert.AreEqual(new[]{tag},R.rooms.Find(x=>x.id=="hall").relics);
            Assert.IsEmpty(S.camp.roster[0].equipment);
            Checkpoint("tag-"+branch+"-drop");
            if(branch!="ignore")
            {
                Send(ActionType.Pickup);
                Send(ActionType.Pickup,ok:false);
                CollectionAssert.AreEqual(new[]{tag},R.carried);
                Assert.IsEmpty(R.rooms.Find(x=>x.id=="hall").relics);
            }
            Send(ActionType.Search);
            if(branch=="wipe")
            {
                s=S;
                foreach(var survivor in s.camp.roster.Where(x=>!x.hostile&&x.hp>0))
                {
                    survivor.infected=true;
                    survivor.infection=95;
                }
                game=new Session(s,()=>217);
                Send(ActionType.Travel,"gate");
                Assert.AreEqual(Phase.Failed,S.phase);
                Send(ActionType.ReturnCamp);
                Assert.IsEmpty(S.camp.equipment);
                Assert.AreEqual(3,S.camp.legacy.Count);
                foreach(Job job in System.Enum.GetValues(typeof(Job))) Send(ActionType.Recruit,command:new Command{job=job});
                Assert.AreEqual(4,S.camp.roster.SelectMany(x=>x.equipment).Distinct().Count());
                Assert.False(S.camp.roster.Any(x=>x.equipment.Contains(tag)));
                Start();
                var room=R.rooms.First(x=>!string.IsNullOrEmpty(x.legacyId));
                Go(room.id);
                Assert.IsEmpty(R.rooms.Single(x=>x.id==room.id).relics);
                Assert.IsEmpty(R.carried);
                Go("gate");
            }
            else
            {
                Go("lab");
                Assert.IsEmpty(R.rooms.Single(x=>x.id=="hall").relics);
                Send(ActionType.Search);
                Go("gate");
                Assert.True(S.receipts.Last().delivered);
            }
            var name="tag-"+branch+"-end";
            Checkpoint(name);
            for(int i=0;i<2;i++)
            {
                game=CampaignStore.Open(Path.Combine(folder,name+".json"));
                Send(ActionType.ReturnCamp,ok:false);
                CollectionAssert.AreEqual(branch=="take"?new[]{tag}:new string[0],S.camp.equipment);
            }
        }
    }
}
