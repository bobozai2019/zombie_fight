using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using NUnit.Framework;

namespace Expedition.Tests
{
    public class BalanceTests
    {
        static string Folder()
        {
            var dir=Path.GetFullPath("../tmp/balance-"+Guid.NewGuid());
            Directory.CreateDirectory(dir);
            return dir;
        }
        [Test] public void Distribution()
        {
            var lines=new List<string>{"wins,seed,rooms,hospitalStock,bridge,giants,encounters,shortFights,longFights,shortFood,longFood"};
            foreach(int wins in new[]{0,2,4,6})
            for(int seed=0;seed<250;seed++)
            {
                var run=new Run{rng=(uint)seed};
                for(int i=0;i<5;i++)run.Roll(100);
                var rooms=Layout.Generate(run,wins);
                var shortRoad=rooms.Where(r=>new[]{"hall","a","ward","b"}.Contains(r.id));
                var longRoad=rooms.Where(r=>new[]{"c","triage","d","er","e","office"}.Contains(r.id));
                int a=shortRoad.Count(r=>!r.cleared),b=longRoad.Count(r=>!r.cleared);
                Assert.That(a,Is.InRange(1,2));Assert.That(b,Is.InRange(1,2));
                Assert.AreEqual(2,shortRoad.Count(r=>r.corridor));
                Assert.AreEqual(2,longRoad.Count(r=>r.corridor));
                var supply=rooms.Single(r=>r.id=="supply");
                var link=rooms.FirstOrDefault(r=>r.id=="link");
                lines.Add($"{wins},{seed},{rooms.Count},{supply.label},{link?.label},{rooms.Count(r=>r.giant)},{rooms.Count(r=>!r.cleared)},{a},{b},{shortRoad.Sum(r=>r.food)},{longRoad.Sum(r=>r.food)}");
            }
            File.WriteAllLines(Path.Combine(Folder(),"layout.csv"),lines);
        }

        [Test] public void MatchedTeams()
        {
            var lines=new List<string>{"level,guard,rounds,assists,penetration,skips,firstInfection,doses,alive"};
            foreach(int level in new[]{1,4})
            foreach(bool defend in new[]{false,true})
            {
                var s=SaveGame.Create("balance");
                foreach(var m in s.camp.roster.Take(3))
                {
                    m.level=level;
                    m.hp=m.maxHp+=5*(level-1);
                }
                var run=new Run{rng=217,doses=2,id="route",position="lab",rooms=Rules.Hospital(),squad=s.camp.roster.Select(m=>m.id).ToList()};
                s.activeRun=run;
                var b=Battle.Start(s,new[]{"巨型丧尸","撕咬者","喷吐者","普通丧尸"},false);
                int controls=0,stamp=0;
                for(int i=0;i<200 && !b.Won && !b.Lost;i++)
                {
                    var f=b.Actor;
                    var c=new Command{actorId=f.id};
                    if(f.Enemy){c.type=ActionType.ResolveAssist;c.hitId=b.HitId;c.helperId=b.Helpers().FirstOrDefault()?.id;}
                    else
                    {
                        c.type=ActionType.Act;
                        if(defend && f.unit.job==Job.战士 && b.round%2==0)
                        {
                            c.move=Move.招架;
                            c.target=f.id;
                        }
                        else
                        {
                            c.move=new[]{Move.精准射击,Move.震撼弹,Move.盾击,Move.挥砍,Move.短点射,Move.手枪射击,Move.应急射击}
                                .First(m=>b.fighters.Any(t=>b.Legal(f,m,t)));
                            var t=b.fighters.Where(x=>b.Legal(f,c.move,x)).OrderBy(x=>x.unit.hp).First();
                            c.target=t.id;
                            c.secondTarget=b.fighters.FirstOrDefault(x=>b.LegalSecond(f,c.move,t,x))?.id;
                            if(c.move==Move.盾击 || c.move==Move.震撼弹)controls++;
                        }
                    }
                    Assert.IsNull(b.Step(s,c,new List<string>()));
                    if(stamp==0 && b.reports.Any(h=>h.infection>0))stamp=i+1;
                }
                var hits=b.reports.Where(h=>run.squad.Contains(h.target)).ToList();
                Assert.True(b.Won || b.Lost);
                lines.Add($"{level},{defend},{b.round},{hits.Count(h=>h.assisted>0)},{hits.Sum(h=>h.damage)},{controls},{stamp},{run.doses},{b.fighters.Count(f=>f.Alive && !f.Enemy)}");
            }
            File.WriteAllLines(Path.Combine(Folder(),"teams.csv"),lines);
        }
    }
}
