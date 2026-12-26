using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [TestCase(2,0)]
        [TestCase(1,3)]
        public void NaturalOrderSources(int search,int own)
        {
            var path=new[]{"hall","a","ward","b"};
            string collect=null;
            int seed=Enumerable.Range(1,5000).First(n=>{
                var trial=new Run{rng=(uint)n};
                for(int i=0;i<5;i++)trial.Roll(100);
                var rooms=Layout.Generate(trial,0);
                collect=null;
                int depth=0,fights=0,found=0;
                foreach(var id in path)
                {
                    var room=rooms.Single(x=>x.id==id);
                    Layout.Visit(room,++depth);
                    if(room.bandages==search&&room.food==0)collect=id;
                    if(room.cleared)continue;
                    fights++;
                    if(trial.Roll(100)>=25)continue;
                    if(trial.Roll(3)!=2)return false;
                    found++;
                }
                return collect!=null&&found==2-search&&fights>0&&trial.Roll(100)>=25;
            });
            var s=S;
            s.camp.bandages=own;
            game=new Session(s,()=>seed);
            Send(ActionType.StartRun,command:new Command{mission="escort",bandages=own,squad=s.camp.roster.Select(x=>x.id).ToArray()});
            s=S;
            var nurse=s.camp.roster.Single(m=>m.job==Job.护士);
            nurse.hp=18;
            game=new Session(s,()=>seed);
            int used=own==3?3:2;
            for(int i=0;i<used;i++)Send(ActionType.Bandage,nurse.id);
            Assert.AreEqual(5-used,R.contractBandages);
            Assert.AreEqual(own,R.ownBandages);
            int drops=0;
            foreach(var id in path)
            {
                int before=R.FoundBandages;
                Send(ActionType.Travel,id);Clear();
                drops+=R.FoundBandages-before;
                if(id==collect)
                {
                    var loot=R.FoundBandages;
                    Send(ActionType.Search);
                    Assert.AreEqual(search,R.FoundBandages-loot);
                }
            }
            Assert.AreEqual(2-search,drops);
            Assert.AreEqual(2,R.FoundBandages);
            string preview=R.PreviewDelivery();
            Checkpoint("natural-"+own+"-door");
            Send(ActionType.Travel,"lab");Clear();
            Assert.AreEqual(preview,R.deliveryText);
            Assert.AreEqual(12,R.food);
            Assert.AreEqual(own==3?2:0,R.ownBandages);
            Assert.Zero(R.FoundBandages);
            Checkpoint("natural-"+own+"-paid");
            game=CampaignStore.Open(Path.Combine(folder,"natural-"+own+"-paid.json"));
            Assert.AreEqual(12,R.food);
            Go("gate");
            Assert.AreEqual(1,S.camp.hospitalWins);
            Assert.AreEqual(1,S.camp.points);
            Assert.True(S.camp.roster.All(m=>m.experience==1));
            Assert.GreaterOrEqual(S.camp.bandages,own==3?2:0);
            Checkpoint("natural-"+own+"-end");
            File.WriteAllText(Path.Combine(folder,"natural-"+own+".txt"),$"seed={seed}  search={collect} +{search}  battle=+{drops}  {preview}");
        }
    }
}
