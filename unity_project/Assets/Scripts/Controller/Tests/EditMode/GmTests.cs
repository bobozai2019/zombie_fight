using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Expedition.Tests
{
    public class GmTests
    {
        static SaveGame Start()
        {
            var game=new Session(SaveGame.Create("gm"),()=>217);
            var result=game.Execute(new Command{type=ActionType.StartRun,commandId="go",
                squad=game.Snapshot.camp.roster.Select(m=>m.id).ToArray()});
            Assert.IsTrue(result.accepted);
            return result.snapshot;
        }

        [Test] public void GmRosterAndLimits()
        {
            var s=SaveGame.Create("gm");
            s.camp.trainingUpgraded=true;
            var game=new Session(s);
            var add=game.NewGmRequest(GmAction.AddMember);
            add.job=Job.护士;
            game.ApplyGm(add);
            StringAssert.StartsWith("失败",game.ApplyGm(add));
            Assert.AreEqual(5,game.Snapshot.camp.roster.Count);
            add=game.NewGmRequest(GmAction.AddMember);
            add.job=Job.护士;
            game.ApplyGm(add);
            var team=game.Snapshot.camp.roster;
            Assert.AreEqual(6,team.Select(m=>m.id).Distinct().Count());
            Assert.AreEqual((Job.护士,2,0),(team.Last().job,team.Last().level,team.Last().slot));
            Assert.Contains(team.Last().Nameplate,team.Last().equipment);
            var before=game.Serialize();
            StringAssert.StartsWith("失败",game.ApplyGm(game.NewGmRequest(GmAction.AddMember)));
            foreach(int bad in new[]{-1,100000})
            {
                var set=game.NewGmRequest(GmAction.SetResources);
                set.points=bad;
                set.food=123;
                StringAssert.StartsWith("失败",game.ApplyGm(set));
            }
            Assert.AreEqual(before,game.Serialize());
        }

        [Test] public void GmDiskBackupAndCorruption()
        {
            var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            string path=Path.Combine(dir,"campaign.json");
            try
            {
                var game=CampaignStore.Open(path);
                var original=game.Serialize();
                game.ApplyGm(game.NewGmRequest(GmAction.Backup));
                game=CampaignStore.Open(path);
                Assert.IsTrue(game.CanRestoreGm);
                GmRequest Set()
                {
                    var r=game.NewGmRequest(GmAction.SetResources);
                    r.food=80;r.points=12;r.bandages=55;r.ammo=13;
                    return r;
                }
                game.ApplyGm(Set());
                var camp=CampaignStore.Open(path).Snapshot.camp;
                Assert.AreEqual((80,12,55,13),(camp.food,camp.points,camp.bandages,camp.ammo));
                game=CampaignStore.Open(path);
                game.ApplyGm(game.NewGmRequest(GmAction.Restore));
                Assert.AreEqual(original,CampaignStore.Open(path).Serialize());
                game.ApplyGm(Set());
                game.ApplyGm(game.NewGmRequest(GmAction.Backup));
                game.ApplyGm(game.NewGmRequest(GmAction.AddMember));
                game.ApplyGm(game.NewGmRequest(GmAction.Restore));
                Assert.AreEqual(4,game.Snapshot.camp.roster.Count);
                Assert.AreEqual(12,game.Snapshot.camp.points);
                var before=game.Serialize();
                File.WriteAllText(path+".gm","{}");
                StringAssert.StartsWith("失败",game.ApplyGm(game.NewGmRequest(GmAction.Restore)));
                Assert.AreEqual(before,CampaignStore.Open(path).Serialize());
            }
            finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
        }

        [Test] public void GmBattleHealAndEvacuation()
        {
            var s=Start();
            Battle.Begin(s,false,false,false,false);
            var a=s.camp.roster[0];
            a.hp=7;a.infected=true;a.infection=95;a.guard=0;
            var b=s.activeRun.battle;
            b.Find(a.id).unit=a;
            var enemy=b.fighters.First(f=>f.Enemy);
            enemy.unit.hp=3;
            s.activeRun.food=51;s.activeRun.hasSample=true;
            var game=new Session(s);
            StringAssert.StartsWith("失败",game.ApplyGm(game.NewGmRequest(GmAction.AddMember)));
            game.ApplyGm(game.NewGmRequest(GmAction.Heal));
            var after=game.Snapshot;
            foreach(var m in new[]{after.camp.roster[0],after.activeRun.battle.Find(a.id).unit})
                Assert.AreEqual((m.maxHp,m.maxGuard,0,false),(m.hp,m.guard,m.infection,m.infected));
            Assert.AreEqual(3,after.activeRun.battle.Find(enemy.id).unit.hp);
            game.ApplyGm(game.NewGmRequest(GmAction.ReturnCamp));
            after=game.Snapshot;
            Assert.AreEqual(Phase.Camp,after.phase);
            Assert.AreEqual((0,0,0),(after.camp.food,after.camp.points,after.camp.hospitalWins));
            Assert.IsFalse(after.receipts.Single().delivered);
            Assert.AreEqual(1,after.settled.Count);
        }
    }
}
