using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
namespace Expedition.Tests
{
    public class TripTests
    {
        Session game;
        SaveGame State => game.Snapshot;
        Run Run => State.activeRun;
        static readonly string[] Short={"hall","a","ward","b"};
        static readonly string[] Long={"c","triage","d","er","e","office"};
        [SetUp] public void Init()
        {
            var initial=SaveGame.Create("trip");
            initial.fixedFixture=true;
            CampaignStore.FixedFixture=true;
            game=new Session(initial,()=>217);
            Start();
        }
        [TearDown] public void ResetFixture() => CampaignStore.FixedFixture=false;
        void Start()
        {
            Send(new Command{type=ActionType.StartRun,doses=2,squad=State.camp.roster.Select(m=>m.id).ToArray()});
        }
        void Send(Command c,bool accepted=true)
        {
            var s=State;
            c.expectedRevision=s.revision;
            c.commandId="step"+s.revision;
            c.runId=s.RunId;
            var reply=game.Execute(c);
            Assert.AreEqual(accepted,reply.accepted,$"{c.type} {c.target} {reply.errorCode}");
        }
        void Travel(string id,bool confirm=false,bool accept=true) =>
            Send(new Command{type=ActionType.Travel,target=id,confirmed=confirm},accept);
        void Fight()
        {
            for(int i=0;i<120 && State.phase==Phase.Battle;i++)
            {
                var b=Run.battle;
                var f=b.Actor;
                if(f.Enemy) Send(new Command{type=ActionType.ResolveAssist,actorId=f.id,hitId=b.HitId});
                else
                {
                    var move=new[]{Move.精准射击,Move.挥砍,Move.短点射,Move.手枪射击,Move.应急射击}
                        .First(m=>b.fighters.Any(t=>b.Legal(f,m,t)));
                    Send(new Command{type=ActionType.Act,actorId=f.id,move=move,
                        target=b.fighters.Where(t=>b.Legal(f,move,t)).OrderBy(t=>t.unit.hp).First().id});
                }
            }
            Assert.AreNotEqual(Phase.Battle,State.phase);
        }
        void Walk(params string[] rooms)
        {
            foreach(var id in rooms) {Travel(id,true); Fight();}
        }
        void Infect(int amount,params int[] members)
        {
            var s=State;
            foreach(int index in members)
            {
                var m=s.camp.roster[index];
                m.infection=amount;
                m.infected=true;
            }
            game=new Session(s);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FullTrip(bool fromShort)
        {
            var outbound=fromShort?Short:Long;
            var back=fromShort?Long:Short;
            foreach(var r in Run.rooms)
                foreach(var id in r.doors)
                {
                    var n=Run.rooms.Find(t=>t.id==id);
                    Assert.AreEqual(1,Math.Abs(n.x-r.x)+Math.Abs(n.y-r.y));
                    CollectionAssert.Contains(n.doors,r.id);
                }
            Travel("lab",false,false);
            Walk(outbound);
            Travel("lab");
            Assert.AreEqual(Phase.Battle,State.phase);
            Send(new Command{type=ActionType.Search},false);
            Fight();
            Assert.False(Run.hasSample);
            Send(new Command{type=ActionType.Search});
            Assert.True(Run.hasSample);
            Assert.AreEqual(outbound.Last(),Run.sealedFrom);
            Assert.AreEqual(Phase.Return,State.phase);
            string before=game.Serialize();
            Travel(Run.sealedFrom,true,false);
            Send(new Command{type=ActionType.Search},false);
            Assert.AreEqual(before,game.Serialize());
            Walk(back.Reverse().ToArray());
            Walk("gate");
            Assert.AreEqual(Phase.Camp,State.phase);
            Assert.AreEqual(1,State.camp.hospitalWins);
            Assert.AreEqual(1,State.camp.points);
            Assert.AreEqual(1,State.settled.Count);
            Assert.True(State.camp.roster.All(m=>m.hp==m.maxHp && !m.infected));
            Start();
            Assert.AreEqual("trip-R2",State.RunId);
        }
        [Test] public void BranchAndEmptyReturn()
        {
            Walk("hall","med");
            var n=Run.bandages;
            Send(new Command{type=ActionType.Search});
            Assert.AreEqual(n+2,Run.bandages);
            Travel("hall");
            Assert.AreEqual(Phase.Explore,State.phase);
            Assert.AreEqual(2,Run.depth);
            Walk("a","cross","er","d","triage","c","gate");
            Assert.AreEqual(Phase.Camp,State.phase);
            Assert.AreEqual(0,State.camp.points);
            Assert.GreaterOrEqual(State.camp.bandages,2);
        }
        [Test] public void CriticalCancelAndSuppression()
        {
            Infect(90,2);
            Travel("c");
            string before=game.Serialize();
            Travel("triage",false,false);
            Assert.AreEqual(before,game.Serialize());
            Send(new Command{type=ActionType.UseDose,target=Run.squad[2]});
            Assert.AreEqual(85,State.camp.roster[2].infection);
            Infect(7,2);
            Send(new Command{type=ActionType.UseDose,target=Run.squad[2]});
            Assert.True(State.camp.roster[2].infected);
            Assert.AreEqual(0,State.camp.roster[2].infection);
            Travel("triage");
            Assert.AreEqual(5,State.camp.roster[2].infection);
            Assert.AreEqual(0,State.camp.roster[0].infection);
        }
        [Test] public void MergedEncounter()
        {
            Infect(95,1,2);
            Travel("hall",true);
            Assert.AreEqual(6,Run.battle.fighters.Count(f=>f.Enemy));
            Assert.AreEqual(2,Run.battle.fighters.Count(f=>f.extra));
            Assert.AreEqual(8,Run.battle.fighters.Select(f=>f.id).Distinct().Count());
        }
        [Test] public void LastStepBeforeDelivery()
        {
            Walk("c");
            Infect(95,2);
            Travel("gate",true);
            Assert.AreEqual(Phase.Battle,State.phase);
            Assert.AreEqual(0,State.settled.Count);
            Assert.AreEqual(1,Run.battle.fighters.Count(f=>f.Enemy));
            Fight();
            Assert.AreEqual(Phase.Camp,State.phase);
            Assert.False(State.camp.roster.Any(m=>m.id=="trip-M3"));
        }
        [Test] public void AllTurnedNoReward()
        {
            Walk(Short);Walk("lab");
            Send(new Command{type=ActionType.Search});
            Infect(95,0,1,2,3);
            Travel("office",true);
            Assert.AreEqual(Phase.Failed,State.phase);
            Send(new Command{type=ActionType.ReturnCamp});
            Assert.AreEqual(0,State.camp.points);
            Assert.AreEqual(0,State.camp.hospitalWins);
            Assert.AreEqual(4,State.camp.roster.Count);
            Assert.False(State.camp.roster.Any(m=>m.id.StartsWith("trip-M")));
            Start();
        }
        [TestCase(4,false)]
        [TestCase(5,true)]
        public void DeathOrTurn(int health,bool turn)
        {
            var s=State;
            var m=s.camp.roster[1];
            m.hp=health;
            m.infected=true;
            m.infection=88;
            var b=Battle.Begin(s,true,true,false,false);
            var victim=b.Find(m.id);
            victim.defense=Defense.Guard;
            victim.unit.guard=2;
            b.cursor=2;
            game=new Session(s);
            Send(new Command{type=ActionType.ResolveAssist,actorId=b.Actor.id,hitId=b.HitId});
            var result=Run.battle;
            Assert.AreEqual(turn,result.Find(m.id).Enemy);
            Assert.AreEqual(turn?5:4,result.fighters.Count(f=>f.Enemy));
            CollectionAssert.DoesNotContain(result.order.Skip(result.cursor).ToArray(),m.id);
            Assert.AreEqual(turn?28:0,result.Find(m.id).unit.hp);
        }
        [TestCase(false,false)]
        [TestCase(true,true)]
        public void SevenStepReturnAtSeventy(bool useDose,bool expectedSurvival)
        {
            Walk(Short);
            Walk("lab");
            Send(new Command{type=ActionType.Search});
            var s=State;
            foreach (var m in s.camp.roster) { m.infected=false; m.infection=0; }
            s.activeRun.rooms.Find(r=>r.id=="d").cleared=true;
            game=new Session(s);
            Infect(70,2);
            if(useDose) Send(new Command{type=ActionType.UseDose,target=Run.squad[2]});
            Walk("office","e","er","d","triage");
            Assert.AreEqual(useDose?85:95,State.camp.roster[2].infection);
            Travel("c",true);
            Assert.AreEqual(useDose?Phase.Return:Phase.Battle,State.phase);
            Fight();
            Walk("gate");
            Assert.AreEqual(expectedSurvival,State.camp.roster.Any(m=>m.id=="trip-M3"));
            Assert.AreEqual(1,State.camp.points);
        }
        [Test] public void CombatDoseDoesNotSpendTurn()
        {
            Infect(7,3);
            Travel("hall");
            var actor=Run.battle.Actor;
            Send(new Command{type=ActionType.UseDose,target=Run.squad[0]},false);
            Send(new Command{type=ActionType.UseDose,target=actor.id});
            Assert.AreEqual(actor.id,Run.battle.Actor.id);
            Assert.AreEqual(2,Run.battle.Actor.unit.infection);
            Assert.AreEqual(1,Run.doses);
            Send(new Command{type=ActionType.Act,actorId=actor.id,target=actor.id,move=Move.招架});
            Send(new Command{type=ActionType.UseDose,target=actor.id},false);
        }
        [Test] public void ResumeAtAssistAndAtSettlement()
        {
            var path=Path.GetFullPath("../tmp/"+Guid.NewGuid()+".json");
            game=CampaignStore.Open(path);
            Start();
            Travel("hall");
            for(int i=0;i<2;i++)
            {
                var f=Run.battle.Actor;
                Send(new Command{type=ActionType.Act,actorId=f.id,target=f.id,move=Move.招架});
            }
            var b=Run.battle;
            var helper=b.Helpers().First().id;
            game=CampaignStore.Open(path);
            Assert.AreEqual(b.HitId,Run.battle.HitId);
            Send(new Command{type=ActionType.ResolveAssist,actorId=b.Actor.id,hitId=b.HitId,helperId=helper});
            Fight();
            Walk("a","ward","b","lab");
            Send(new Command{type=ActionType.Search});
            game=CampaignStore.Open(path);
            Assert.AreEqual("b",Run.sealedFrom);
            Send(new Command{type=ActionType.Search},false);
            Walk(Long.Reverse().ToArray());
            var c=new Command{type=ActionType.Travel,target="gate",confirmed=true};
            Send(c);
            game=CampaignStore.Open(path);
            Assert.True(game.Execute(c).accepted);
            Assert.AreEqual(1,State.camp.points);
            Assert.AreEqual(1,State.settled.Count);
        }
        [Test] public void RecoverBackupAndProtectBadFiles()
        {
            var path=Path.GetFullPath("../tmp/"+Guid.NewGuid()+".json");
            game=CampaignStore.Open(path);
            Start();
            Travel("c");
            string atC=game.Serialize();
            game=CampaignStore.Open(path);
            Assert.AreEqual(atC,game.Serialize());
            Travel("triage");
            File.WriteAllText(path,"{}");
            game=CampaignStore.Open(path);
            Assert.AreEqual(atC,game.Serialize());
            Travel("triage");
            Assert.AreEqual("triage",CampaignStore.Open(path).Snapshot.activeRun.position);
            File.WriteAllText(path,"{}");
            File.WriteAllText(path+".bak","{}");
            game=CampaignStore.Open(path);
            Send(new Command{type=ActionType.StartRun,squad=State.camp.roster.Select(m=>m.id).ToArray()},false);
            Assert.AreEqual("{}",File.ReadAllText(path));
            Assert.AreEqual("{}",File.ReadAllText(path+".bak"));
        }
    }
}


