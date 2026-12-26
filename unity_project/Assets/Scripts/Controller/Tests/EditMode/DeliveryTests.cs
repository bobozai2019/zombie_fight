using System.Linq;
using System.IO;
using System;
using NUnit.Framework;
namespace Expedition.Tests
{
    public class DeliveryTests
    {
        [TestCase(5,0,0,5,0,0,12)]
        [TestCase(3,0,0,3,0,0,7)]
        [TestCase(3,2,0,3,2,0,12)]
        [TestCase(2,2,3,2,2,1,12)]
        [TestCase(0,0,0,0,0,0,0)]
        public void Sources(int left,int loot,int carry,int expected,int found,int own,int reward)
        {
            var line=new Freight{needed=5,remaining=left,fullReward=12};
            var result=line.Allocate(loot,carry);
            Assert.AreEqual(expected,result.contract);
            Assert.AreEqual(found,result.found);
            Assert.AreEqual(own,result.owned);
            Assert.AreEqual(reward,result.reward);
        }

        [TestCase("escort",false,12)]
        [TestCase("mixed",true,12)]
        [TestCase("mixed",false,0)]
        [TestCase("special",true,12)]
        [TestCase("special",false,0)]
        public void DeliveryOnce(string mission,bool item,int reward)
        {
            var run=new Run{mission=mission,hasSample=item,specialName="密封检材",bandages=2};
            if(mission!="special")
                run.freight.Add(new Freight{item="bandage",remaining=5,needed=5,fullReward=12});
            if(mission!="special")
            {
                Assert.True(run.UseBandage());
                Assert.True(run.UseBandage());
                Assert.AreEqual(2,run.bandages);
                Assert.AreEqual(3,run.contractBandages);
            }
            string preview=run.PreviewDelivery();
            run.CloseOrder();
            run.CloseOrder();
            Assert.AreEqual(0,run.contractBandages);
            Assert.AreEqual(preview,run.deliveryText);
            Assert.AreEqual(reward,run.food);
            Assert.AreEqual(reward>0,run.fullDelivery);
            Assert.False(run.hasSample);
            Assert.AreEqual(mission=="special" || reward==0 ? 2 : 0,run.bandages);
        }

        [Test] public void AbandonReturnsOnlyPersonal()
        {
            var run=new Run{mission="mixed",hasSample=true,bandages=1,ownBandages=1};
            run.freight.Add(new Freight{item="bandage",remaining=3,needed=5,fullReward=12});
            run.CancelOrder();
            run.CloseOrder();
            Assert.AreEqual(0,run.food);
            Assert.AreEqual(1,run.bandages);
            Assert.AreEqual(0,run.contractBandages);
            Assert.False(run.hasSample);
        }
    }
}
