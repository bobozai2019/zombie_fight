using System;
using System.Linq;
using static Expedition.Hospital.HospitalRules;

namespace Expedition.Hospital
{
    public sealed partial class HospitalCampaign
    {
        // Isolated training positions use the same commands as a normal departure.
        public static HospitalCampaign Example(int number,int rate=Standard)
        {
            var g=Fresh();g.Depart(rate);
            var r=g.trip;
            void PickUp(int room)
            {
                r.at=room;g.Here.visits=2;g.Here.searched=true;g.Here.mobs="";g.ImportSearched(room);g.Join();
            }
            if(number==9){
                r.at=1;r.from=0;r.steps=1;g.Here.visits=1;g.Here.mobs="01";
                g.Battle.seed=8468;g.EnterBattle();
                foreach(var foe in g.Battle.foes){
                    foe.boss=foe.type==0;foe.elite=!foe.boss;foe.hp=foe.Max;
                    foe.name=foe.boss?"巨尸":"精英";foe.fx.boost.resistance=foe.boss?50:25;foe.aim=g.Plan(foe);
                }
                g.Note("争夺北走道补给。巨尸半血后伤害 +2，存活时无法全晕脱战。");
                g.Here.cache=2;return g;
            }
            if(number is 7 or 8){
                r.party.RemoveAll(u=>u.job is 1 or 2);
                r.at=1;r.from=0;r.steps=1;g.Here.visits=1;g.Here.mobs="1";
                g.Battle.seed=82;g.EnterBattle();
                var z=g.Ally(1);z.hp=53;z.inf=number==7?16:78;
                var w=g.Ally(4);w.hp=40;w.inf=12;
                g.Guard(w).cooldown[0]=g.Guard(z).cooldown[1]=1;
                var e=g.Battle.foes.Single();e.held=z.id;e.aim=g.Plan(e);
                g.Note("抢救室 205 · 比较侧臂射击和援击，观察老周的下一手。");
                return g;
            }
            if(number==4){
                foreach(var u in r.party)g.Lose(u,false);
                g.Finish(false);g.BackToCamp();g.Note("队伍覆没，楚安仍在待命。打开名册补员。");return g;
            }
            if(number==5){
                foreach(int i in new[]{1,2,3,4,13,14,g.North}){r.sites[i].visits=1;r.sites[i].mobs="";}
                r.sites[13].searched=true;g.ImportSearched(13);r.bandages+=g.Layout[13].bandages;r.doses++;
                PickUp(14);r.at=Objective;r.from=g.North;r.steps=10;g.Here.visits=1;g.EnterBattle();return g;
            }
            r.held=true;r.seal=g.North;r.sites[g.North].visits=r.sites[g.South].visits=1;r.steps=9;
            var goal=r.sites[Objective];goal.mobs="";goal.visits=1;goal.searched=true;g.ImportSearched(Objective);
            if(number==3){
                PickUp(14);PickUp(2);r.bandages=5;g.Finish(true);g.BackToCamp();
                g.Note("安排叶宁驻岗，建病房后治疗小夏。");return g;
            }
            PickUp(6);
            if(number==2){
                r.at=11;r.from=10;g.Here.visits=1;r.steps=13;r.doses=1;
                g.Escorts.First().inf=100-rate;g.Note("离院门一格。可以给温遥包扎，也可以注射抑制剂。");return g;
            }
            r.at=7;r.from=6;g.Here.visits=2;g.Battle.seed=8468;g.EnterBattle();
            g.roll=()=>50;
            foreach(var (skill,pos) in new[]{(0,3),(0,3),(2,2),(1,1)}){
                var target=g.Battle.foes.Find(x=>x.pos==pos);
                if(target==null)g.Act(4,g.Current.id);
                else g.Act(skill,target.id);
            }
            g.roll=null;
            return g;
        }
    }
}
