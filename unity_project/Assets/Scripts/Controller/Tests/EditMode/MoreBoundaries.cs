using System.Linq;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [TestCase(4,30,31,"普通丧尸",18)]
        [TestCase(5,30,31,"普通丧尸",23)]
        [TestCase(4,30,30,"巨型丧尸",54)]
        [TestCase(4,80,31,"巨型丧尸",54)]
        public void ThresholdsInCombat(int depth,int region,int roll,string expected,int hp)
        {
            Start();
            var s=S;
            var run=s.activeRun;
            var hall=run.rooms.Single(x=>x.id=="hall");
            hall.enemies=2;hall.cleared=false;
            hall.rewardRoll=11;hall.buffRoll=25;hall.bandages=0;
            hall.giant=Layout.IsGiant(roll,region);
            run.depth=depth-1;
            var member=s.camp.roster[0];
            member.infection=12;member.infected=true;
            game=new Session(s,()=>217);
            Send(ActionType.Travel,"hall");
            var foes=R.battle.fighters.Where(x=>x.Enemy).ToArray();
            Assert.AreEqual(2,foes.Length);
            var first=foes.Single(x=>x.unit.slot==1);
            Assert.AreEqual((expected,hp),(first.name,first.unit.hp));
            Assert.AreEqual("普通丧尸",foes.Single(x=>x.unit.slot==2).name);
            Assert.AreEqual(17,R.battle.Find(member.id).unit.infection);
            Assert.AreEqual(depth==5?1:0,R.rooms.Single(x=>x.id=="hall").bandages);
        }

        [Test] public void ConsecutiveGiantHits()
        {
            var id=S.camp.roster.First().id;
            Send(ActionType.StartRun,command:new Command{squad=new[]{id,"","",""}});
            var s=S;
            var b=Battle.Start(s,new[]{"巨型丧尸","巨型丧尸"},false);
            var hero=b.Find(id);
            var giants=b.fighters.Where(x=>x.Enemy).OrderBy(x=>x.serial).ToArray();
            void Step()
            {
                var f=b.Actor;
                var cmd=new Command{actorId=f.id,target=f.id,hitId=b.HitId,move=Move.招架,
                    type=f.Enemy?ActionType.ResolveAssist:ActionType.Act};
                Assert.IsNull(b.Step(s,cmd,new System.Collections.Generic.List<string>()));
            }
            giants[0].charging=true;
            Step();
            Assert.AreSame(giants[0],b.Actor);
            Step();
            Assert.AreEqual((96,2),(hero.unit.hp,hero.skip));
            Step();
            Assert.AreEqual((1,1),(hero.consecutive,hero.skip));
            Step();
            Assert.AreSame(giants[1],b.Actor);
            int before=hero.unit.hp;
            Step();
            Assert.AreEqual(before-16,hero.unit.hp);
            Assert.AreEqual((2,0),(hero.consecutive,hero.skip));
            Step();Step();
            Assert.AreSame(hero,b.Actor);
            Assert.Zero(hero.skip);
            Step();
            Assert.AreEqual(Defense.Guard,hero.defense);
        }
    }
}
