using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Expedition.Tests
{
    public partial class CampTests
    {
        [TestCase(6,2,4,4,0,0)]
        [TestCase(9,0,6,2,3,6)]
        public void BossExample(int power,int remaining,int block,int balance,int damage,int infection)
        {
            Start();
            var s=S;
            var b=Battle.Start(s,new[]{"巨型丧尸"},false);
            var boss=b.fighters.Single(x=>x.Enemy);
            var nurse=b.fighters.Single(x=>!x.Enemy && x.unit.job==Job.护士);
            var warrior=b.fighters.Single(x=>!x.Enemy && x.unit.job==Job.战士);
            Assert.AreEqual("巨型丧尸",boss.name);
            nurse.defense=warrior.defense=Defense.Guard;
            nurse.unit.guard=remaining;
            warrior.unit.guard=8;
            var h=Hit.Resolve(boss,nurse,power,18,warrior,null);
            Assert.AreEqual((remaining,block,balance,damage,infection),(h.blocked,h.assisted,warrior.unit.guard,h.damage,h.infection));
            Assert.False(warrior.CanHelp);
            var second=Hit.Resolve(boss,nurse,6,18,warrior,null);
            Assert.Zero(second.assisted);
            Assert.AreEqual(balance,warrior.unit.guard);
        }

        [Test] public void VeteranTakesLeave()
        {
            var id=S.camp.roster.First().id;
            Member Veteran()=>S.camp.roster.Single(x=>x.id==id);
            for(int i=1;i<=7;i++)
            {
                var squad=S.camp.roster.Where(x=>i!=4||x.id!=id).Take(4).Select(x=>x.id).ToArray();
                Assert.AreEqual(4,squad.Length);
                Send(ActionType.StartRun,command:new Command{squad=squad});
                var s=S;
                foreach(var room in s.activeRun.rooms)room.cleared=true;
                game=new Session(s,()=>217);
                Go("lab");Send(ActionType.Search);Go("gate");
                if(i==1)
                {
                    Send(ActionType.Upgrade,"recruit");
                    Send(ActionType.AcceptCandidate,ok:false);
                }
                if(i==2)
                {
                    Checkpoint("ready-candidate");
                    var candidate=S.camp.candidate;
                    game=CampaignStore.Open(Path.Combine(folder,"ready-candidate.json"));
                    Assert.AreEqual(candidate,S.camp.candidate);
                    Send(ActionType.AcceptCandidate);
                    Send(ActionType.AcceptCandidate,ok:false);
                }
                int exp=i-(i>=4?1:0);
                int level=System.Math.Min(exp+1,6);
                Assert.AreEqual((exp,level,100+(level-1)*5),(Veteran().experience,Veteran().level,Veteran().maxHp));
                Assert.AreEqual(i-1,S.camp.points);
                Checkpoint("career-"+i);
            }
        }

        [Test] public void LossAndReserveGrowth()
        {
            var s=S;
            s.camp.candidate="护士";
            game=new Session(s,()=>217);
            Send(ActionType.AcceptCandidate);
            var reserve=S.camp.roster.Last().id;
            Start();
            Go("lab");
            Send(ActionType.Search);
            s=S;
            var fallen=s.camp.roster[0].id;
            s.camp.roster[0].hp=0;
            var before=s.camp.roster.ToDictionary(x=>x.id,x=>x.maxHp);
            game=new Session(s,()=>217);
            Go("gate");
            Checkpoint("return-reserve");
            game=CampaignStore.Open(Path.Combine(folder,"return-reserve.json"));
            Send(ActionType.ReturnCamp,ok:false);
            Assert.AreEqual(1,S.camp.points);
            Assert.AreEqual(4,S.camp.roster.Count);
            Assert.False(S.camp.roster.Any(x=>x.id==fallen));
            foreach(var m in S.camp.roster)
            {
                var gain=m.id==reserve?0:1;
                Assert.AreEqual((1+gain,gain,before[m.id]+gain*5),(m.level,m.experience,m.maxHp));
            }
        }

        [TestCase(false,94)]
        [TestCase(true,12)]
        [TestCase(true,94)]
        public void LastStepTeam(bool sample,int others)
        {
            Start();
            Go("lab");
            if(sample) Send(ActionType.Search);
            var s=S;
            var run=s.activeRun;
            run.position="hall";
            var m=s.camp.roster.First();
            foreach(var member in s.camp.roster)
            {
                member.infected=true; member.infection=others;
            }
            if(sample)m.infection=95;
            game=new Session(s,()=>217);
            Checkpoint(sample?"last-gate-team-"+others:"last-gate-empty");
            Send(ActionType.Travel,"gate");
            if(sample)
            {
                Assert.AreEqual(Phase.Battle,S.phase);
                Assert.True(R.battle.Find(m.id).Enemy);
                Assert.True(R.battle.fighters.Where(f=>!f.Enemy).All(f=>f.unit.infection==others+5));
                Clear();
                if(others==94)
                {
                    Assert.AreEqual(Phase.Failed,S.phase);
                    Send(ActionType.ReturnCamp);
                    Assert.False(S.receipts.Last().delivered);
                    Assert.Zero(S.camp.points);
                    Assert.IsEmpty(S.camp.roster);
                    return;
                }
            }
            Assert.AreEqual(Phase.Camp,S.phase);
            Assert.AreEqual(sample?1:0,S.camp.points);
            Assert.AreEqual(sample?3:4,S.camp.roster.Count);
            Assert.True(S.camp.roster.All(x=>!x.infected&&x.infection==0&&x.hp==x.maxHp&&x.level==(sample?2:1)));
            if(sample)
            {
                Send(ActionType.Recruit,command:new Command{job=m.job});
                Assert.False(S.camp.roster.Any(x=>x.id==m.id));
                Assert.AreEqual(4,S.camp.roster.Count);
            }
        }
    }
}
