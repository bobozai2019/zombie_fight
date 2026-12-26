using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [Test] public void CompareSameMapReturnChoices()
        {
            var csv=new List<string>{"seed,normalEncounters,steps,doses,route,originalFights,turnAt,food,ammo,bandages,warehouse,remainingSquad,delivered"};
            foreach(bool actual in new[]{false,true})
            foreach(bool longReturn in new[]{false,true})
            foreach(int dose in new[]{0,1})
            {
                game=new Session(SaveGame.Create("hospital"),()=>217);
                Start(dose);
                var shortWay=new[]{"hall","a","ward","b"};
                var longWay=new[]{"c","triage","d","er","e","office"};
                foreach(var id in (longReturn?shortWay:longWay).Append("lab"))
                {
                    Send(ActionType.Travel,id);
                    Clear();
                }
                Send(ActionType.Search);
                var s=S;
                foreach(var m in s.camp.roster)
                {
                    m.infection=m.job==Job.狙击手?70:0;
                    m.infected=m.infection>0;
                }
                var path=(longReturn?longWay:shortWay).Reverse().Append("gate").ToArray();
                var subject=s.camp.roster.Single(m=>m.job==Job.狙击手);
                Assert.True(subject.hp>0);
                if(!actual) foreach(var room in s.activeRun.rooms)room.cleared=true;
                game=new Session(s,()=>217);
                if(dose>0) Send(ActionType.UseDose,subject.id);
                int fights=0,step=0,turn=0,warehouse=0;
                foreach(string id in path)
                {
                    step++;
                    var room=R.rooms.Single(x=>x.id==id);
                    if(!room.cleared) fights++;
                    Send(ActionType.Travel,id);
                    if(S.phase==Phase.Battle && R.battle.fighters.Any(f=>f.id==subject.id&&f.Enemy)) turn=step;
                    Clear();
                    if(id=="gate") break;
                    var before=R.food+R.ammo+R.bandages;
                    Send(ActionType.Search);
                    if(id=="e") warehouse=R.food+R.ammo+R.bandages-before;
                }
                var receipt=S.receipts.Last();
                Assert.True(receipt.delivered);
                if(!actual)
                {
                    Assert.AreEqual(longReturn&&dose==0?6:0,turn);
                    Assert.AreEqual(turn>0?3:4,receipt.survivors.Count);
                }
                csv.Add($"217,{actual},{step},{dose},{string.Join(">",path)},{fights},{turn},{receipt.food},{receipt.ammo},{receipt.bandages},{warehouse},{receipt.survivors.Count},{receipt.delivered}");
            }
            File.WriteAllLines(Path.Combine(folder,"choices.csv"),csv);
        }

        [Test] public void DodgePreviewVersusRolls()
        {
            var s=SaveGame.Create("hospital");
            s.activeRun=new Run{id="p5",position="lab",rooms=Rules.Hospital(),squad=s.camp.roster.Select(x=>x.id).ToList()};
            var b=Battle.Start(s,new[]{"普通丧尸","撕咬者","喷吐者","巨型丧尸"},false);
            var target=b.fighters.Single(x=>!x.Enemy&&x.unit.job==Job.爆破手);
            var csv=new List<string>{"name,agility,preview,successOutOf100,seed217OutOf10000"};
            foreach(var foe in b.fighters.Where(x=>x.Enemy))
            {
                int expected=target.DodgeChance(foe);
                var rng=new Run{rng=217};
                int exact=0,sample=0;
                for(int i=1;i<=10100;i++)
                {
                    var roll=i<=100?i:rng.Roll(100)+1;
                    target.defense=Defense.Dodge;
                    target.unit.hp=85;
                    var hit=Hit.Resolve(foe,target,6,0,null,()=>roll);
                    Assert.AreEqual(roll<=expected,hit.dodged);
                    Assert.AreEqual(hit.dodged?0:6,hit.damage);
                    Assert.AreEqual(Defense.None,target.defense);
                    if(hit.dodged){if(i<=100)exact++;else sample++;}
                }
                Assert.AreEqual(expected,exact);
                csv.Add($"{foe.name},{foe.unit.agility},{expected},{exact},{sample}");
            }
            File.WriteAllLines(Path.Combine(folder,"dodge.csv"),csv);
        }
    }
}
