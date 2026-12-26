using System.Collections.Generic;
using System.Linq;
using System.IO;
using NUnit.Framework;
namespace Expedition.Tests
{
    public partial class CampTests
    {
        [Test] public void CompareFourCampStrategies()
        {
            var lines=new List<string>{"branch,trip,seed,points,wins,food,ammo,bandages,totalLevels,experience,newMembers,bankedTags"};
            foreach(string branch in new[]{"door","return","protect","lose"})
            {
                int seed=217;
                game=new Session(SaveGame.Create("compare"),()=>seed);
                for(int trip=1;trip<=3;trip++,seed++)
                {
                    Start();
                    var slot=R.squad[3];
                    if(branch!="door")
                    {
                        Go("lab");
                        Send(ActionType.Search);
                        if(branch=="protect"||branch=="lose")
                        {
                            var s=S;
                            var newcomer=s.camp.roster.Single(m=>m.id==slot);
                            newcomer.infected=true;
                            newcomer.infection=95;
                            game=new Session(s,()=>seed);
                            if(branch=="protect")Send(ActionType.UseDose,slot);
                            // Force the comparison at the last step, with no intervening attack.
                            s=S;
                            s.activeRun.position="hall";
                            game=new Session(s,()=>seed);
                        }
                    }
                    else
                    {
                        Go("hall");
                        Send(ActionType.Search);
                    }
                    Go("gate");
                    Assert.AreEqual(Phase.Camp,S.phase);
                    if(branch=="lose")
                    {
                        Assert.False(S.camp.roster.Any(m=>m.id==slot));
                        Send(ActionType.Recruit,command:new Command{job=Job.狙击手});
                    }
                    var camp=S.camp;
                    Assert.AreEqual(4,camp.roster.Count);
                    Assert.AreEqual(branch=="door"?0:trip,camp.points);
                    Assert.AreEqual(branch=="door"?0:trip*4-(branch=="lose"?trip:0),camp.roster.Sum(m=>m.experience));
                    lines.Add($"{branch},{trip},{seed},{camp.points},{camp.hospitalWins},{camp.food},{camp.ammo},{camp.bandages},{camp.roster.Sum(m=>m.level)},{camp.roster.Sum(m=>m.experience)},{camp.recruits},{camp.equipment.Count}");
                }
                Checkpoint("strategy-"+branch);
            }
            File.WriteAllLines(Path.Combine(folder,"strategies.csv"),lines);
        }
    }
}
