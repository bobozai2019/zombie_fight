using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using System.IO;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [Test] public void AllDepthThresholds()
        {
            var results=new List<string>{"depth,rollPairs,bonus,enhanced,both"};
            foreach(int depth in new[]{0,4,5,9,10,16})
            {
                int bonus=0,enhanced=0,both=0;
                for(int a=1;a<=100;a++)
                for(int b=1;b<=100;b++)
                {
                    var r=new Room{rewardRoll=a,buffRoll=b};
                    Layout.Visit(r,depth);
                    bonus+=r.bandages;
                    if(r.enhanced) {enhanced++;both+=r.bandages;}
                }
                int x=depth<5?10:depth<10?25:40;
                int y=depth<5?0:depth<10?25:50;
                Assert.AreEqual((100*x,100*y,x*y),(bonus,enhanced,both));
                results.Add($"{depth},10000,{bonus},{enhanced},{both}");
            }
            File.WriteAllLines(Path.Combine(folder,"depth.csv"),results);
        }

        [Test] public void EdgeEncounterCounts()
        {
            // The raw ten encounter rolls follow the two branches in the first successful layout.
            // Confirm the draw offset against the gate's two saved rolls before using the fixture.
            foreach(int seed in new[]{15239,16552,20223,31432,43247,48053,52753,57660,67661,73214,83529,90334})
            {
                var sampled=new Run{rng=(uint)seed};
                for(int i=0;i<5;i++)sampled.Roll(100);
                int link=sampled.Roll(2),store=sampled.Roll(2)==0?1:0;
                sampled.Roll(3); sampled.Roll(2);
                for(int i=0;i<6+3*link+2*store;i++)sampled.Roll(100);
                var raw=Enumerable.Range(0,10).Select(i=>sampled.Roll(100)).ToArray();
                var limits=new[]{35,20,35,20,20,35,20,35,35,35};
                Assert.True(Enumerable.Range(0,10).All(i=>(raw[i]<limits[i])==(i>=4)));
                for(int i=0;i<8+link+store;i++) sampled.Roll(100);
                var run=new Run{rng=(uint)seed};
                for(int i=0;i<5;i++) run.Roll(100);
                var rooms=Layout.Generate(run,0);
                var gate=rooms.Single(x=>x.id=="gate");
                if(gate.rewardRoll!=1+sampled.Roll(100) || gate.buffRoll!=1+sampled.Roll(100))continue;
                var shortIds=new[]{"hall","a","ward","b"};
                var longIds=new[]{"c","triage","d","er","e","office"};
                Assert.AreEqual(1,rooms.Count(x=>shortIds.Contains(x.id)&&x.enemies>0));
                Assert.AreEqual(2,rooms.Count(x=>longIds.Contains(x.id)&&x.enemies>0));
                File.WriteAllLines(Path.Combine(folder,"encounter.csv"),new[]{"seed,room,roll,threshold,enemies",
                    }.Concat(shortIds.Concat(longIds).Select((id,i)=>$"{seed},{id},{raw[i]},{limits[i]},{rooms.Single(x=>x.id==id).enemies}")));
                return;
            }
            Assert.Fail("No matching generator trace");
        }

        [Test] public void SuppressDoseDuringAllWrongPhases()
        {
            Start();
            var s=S;
            var n=s.camp.roster[2];
            n.infected=true;n.infection=96;
            var b=Battle.Begin(s,true,true);
            game=new Session(s);
            void Refuse()
            {
                var before=game.Serialize();
                Send(ActionType.UseDose,n.id,false);
                Assert.AreEqual(before,game.Serialize());
            }
            Refuse();
            var sniper=b.Actor;
            Send(ActionType.Act,sniper.id,command:new Command{actorId=sniper.id,move=Move.招架});
            Assert.AreEqual(n.id,R.battle.Actor.id);
            Send(ActionType.Act,n.id,command:new Command{actorId=n.id,move=Move.招架});
            Assert.True(R.battle.Actor.Enemy);
            Refuse();
            b.fighters[2].skip=1;
            game=new Session(s);
            Send(ActionType.Act,sniper.id,command:new Command{actorId=sniper.id,move=Move.招架});
            Assert.AreEqual(1,R.battle.Find(n.id).consecutive);
            Refuse();
            Assert.AreEqual(2,R.doses);
        }
    }
}
