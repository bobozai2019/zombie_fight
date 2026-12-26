using System;
using System.Collections.Generic;
using System.Linq;
using static Expedition.Hospital.HospitalRules;

namespace Expedition.Hospital
{
    public enum ScreenState { Camp, Map, Combat, Report }

    [Serializable] public sealed class Person
    {
        internal Person Detached()
        {
            var copy=(Person)MemberwiseClone();
            copy.stats=stats?.Detached();
            return copy;
        }
        public string name;
        public int id,job,level=1,hp,max,inf,position,home=-1,cost=2,rank;
        public bool escort,injured,wrapped,dead,turned;
        public Attributes stats=Attributes.Base();
        public int gear;
        internal void TakeDamage(int loss) => hp = Math.Max(0, hp - loss);
        internal void Restore(int amount) => hp = Math.Min(max, hp + amount);
        internal void Die(bool infected) { dead = true; turned = infected; }
        public string Role=>((Job)job).ToString();
        public Person Copy()=> (Person)MemberwiseClone();
        public string Condition=> (inf==0?"健康":$"感染 {inf}%")+(wrapped?" · 已包扎":"");
    }

    [Serializable] public sealed class Site
    {
        internal Site Detached()
        {
            var copy=(Site)MemberwiseClone();
            copy.person=person?.Detached();
            copy.fight=fight?.Detached();
            copy.inspectedIds=(int[])inspectedIds.Clone();
            copy.claimedIds=(int[])claimedIds.Clone();
            return copy;
        }
        public int visits,cache;
        public int pointRevision=1;
        public int[] inspectedIds=Array.Empty<int>(),claimedIds=Array.Empty<int>();
        public bool Inspected(int id)=>Array.IndexOf(inspectedIds,id)>=0;
        public bool Claimed(int id)=>Array.IndexOf(claimedIds,id)>=0;
        internal void Mark(int id,bool claimed)
        {
            searched=true;
            if(!Inspected(id))inspectedIds=inspectedIds.Append(id).OrderBy(x=>x).ToArray();
            if(claimed&&!Claimed(id))claimedIds=claimedIds.Append(id).OrderBy(x=>x).ToArray();
        }
        public bool searched,escaped;
        public string mobs;
        public Person person;
        public Fight fight=new();
        // JsonUtility can restore null inline objects as empty instances.
        public bool HasPatient=>person!=null&&person.id>0;
        public bool HasEnemies=>!string.IsNullOrEmpty(mobs)||fight.foes.Count>0;
        public int EnemyCount=>(mobs?.Length??0)+fight.foes.Count+fight.pending.Count;
    }

    [Serializable] public sealed class Journey
    {
        internal Journey Detached()
        {
            var copy=(Journey)MemberwiseClone();
            copy.sites=sites?.ConvertAll(item=>item?.Detached());
            copy.party=party?.ConvertAll(item=>item?.Detached());
            copy.rewards=new(rewards);
            copy.lost=new(lost);
            return copy;
        }
        public bool westSupplies;
        internal bool Credit(PointKind kind, int count)
        {
            if (count <= 0 || kind is not (PointKind.Medicine or PointKind.Bandages)) return false;
            ref int stock = ref (kind == PointKind.Medicine ? ref doses : ref bandages);
            if (stock > int.MaxValue - count) return false;
            stock += count;
            return true;
        }

        internal bool Spend(bool wrap)
        {
            ref int stock = ref (wrap ? ref bandages : ref doses);
            if (stock <= 0) return false;
            stock--;
            if (!wrap) used++;
            return true;
        }

        public int at,from=-1,seal=-1,steps,kills,exits,bandages,doses=Bottles,rate,patient;
        public int hits,damage,used;
        public string first,goal;
        public bool held,staffed;
        public List<Site> sites=new();
        public List<Person> party=new();
        public List<Benefit> rewards=new();
        public List<string> lost=new();
    }

    [Serializable] public sealed class Score
    {
        internal Score Detached()
        {
            var copy=(Score)MemberwiseClone();
            return copy;
        }
        public int rate,damage,steps;
    }

    [Serializable] public sealed partial class HospitalCampaign
    {
        internal HospitalCampaign Detached()
        {
            var copy=(HospitalCampaign)MemberwiseClone();
            copy.seats=(int[])seats.Clone();
            copy.roster=roster?.ConvertAll(item=>item?.Detached());
            copy.rescued=new(rescued);
            copy.casualties=new(casualties);
            copy.history=new(history);
            copy.records=records?.ConvertAll(item=>item?.Detached());
            copy.trip=trip?.Detached();
            copy.cue=null;
            copy.impact=null;
            copy.roll=null;
            copy.seedSource=null;
            return copy;
        }
        public int combatRevision;
        public int version=3,nextId,wins,trips,bandages=1,kits,staff,attempt;
        public int[] seats=new int[4];
        public bool device,trained,ward,hard,success,returned,allSafe,flawless;
        public ScreenState state;
        public List<Person> roster=new();
        public List<int> rescued=new(),casualties=new();
        public List<string> history=new();
        public string message,result;
        public List<Score> records=new();
        public Journey trip=new();
        public Location[] Layout=>hard?Hard:Normal;
        public int North=>hard?11:16;
        public int South=>North+1;
        public Site Here=>trip.sites[trip.at];
        public IEnumerable<Person> Living=>trip.party.Where(u=>!u.dead);
        public IEnumerable<Person> Crew=>Living.Where(u=>!u.escort);
        public IEnumerable<Person> Escorts=>Living.Where(u=>u.escort);
        public Person Find(int id)=>roster.Find(u=>u.id==id);
        public Person Ally(int id)=>Living.FirstOrDefault(u=>u.id==id);
        public bool AtCamp=>state==ScreenState.Camp;
        public bool CanBuild=>AtCamp&&!ward&&device&&trained&&staff!=0&&bandages>=2;
        public bool EscortFailed=>hard&&trip.patient!=0&&Ally(trip.patient)==null;
        public bool NurseShortage=>AtCamp&&!ward&&trained&&!roster.Any(u=>u.job==2&&!u.injured);
        public bool NeedHelp=>AtCamp&&roster.Count(u=>!u.injured)<4;
        public bool IsLab(int i)=>i==North||i==South;
        public bool Risk(Person u)=>!u.dead&&!u.wrapped&&u.inf>0&&u.inf+trip.rate>=100;
        public void Note(string s){message=s;history.Insert(0,s);if(history.Count>55)history.RemoveAt(55);}
        Person Create(string name,int job)
        {
            int hp=Jobs[job].hp;
            return new Person{id=++nextId,name=name,job=job,hp=hp,max=hp};
        }
        public static HospitalCampaign Fresh()
        {
            var g=new HospitalCampaign{combatRevision=7};
            string[] names={"老周","阿洛","林岚","闻川","楚安"};
            for(int i=0;i<names.Length;i++){
                var p=g.Create(names[i],i%4);g.roster.Add(p);
                if(i<4)g.seats[i]=p.id;
            }
            g.Note("检验科有诊疗设备，护士站有医护求救。首次进房接走幸存者可获得额外帮助。");
            return g;
        }

        public void UpgradeCombat(){
            if(combatRevision>=7)return;
            combatRevision=7;
            foreach(var u in roster.Concat(trip.party))u.stats=Attributes.Base();
            foreach(var site in trip.sites){
                if(site.HasPatient)site.person.stats=Attributes.Base();
                var fight=site.fight;
                foreach(var e in fight.foes.Concat(fight.pending)){
                    e.stats=Attributes.Base();e.fx=new Effects();
                }
                foreach(var f in fight.defences){
                    f.fx=new Effects();
                    if(f.cover!=f.id)f.guard=0;
                    if(f.cover==f.id||f.assisted)f.cover=0;
                    if(f.cover>0)f.joined=++fight.sequence;
                }
            }
        }
        public bool ValidFormation(int[] next)
        {
            if(next==null||next.Length!=4)return false;
            for(int i=0;i<4;i++){
                int id=next[i];
                if(id==0)continue;
                if(Find(id)?.injured!=false||id==staff||Array.IndexOf(next,id)!=i)return false;
            }
            return true;
        }

        public bool SetFormation(int[] next)
        {
            if(!AtCamp||!ValidFormation(next)||seats.SequenceEqual(next))return false;
            seats=(int[])next.Clone();
            return true;
        }

        public bool ChangeGear(int id)
        {
            var person=Find(id);
            if(!AtCamp||person==null)return false;
            person.gear=(person.gear+1)%3;
            return true;
        }

        public void Assign(int index,int id)
        {
            if(!AtCamp||index<0||index>=4||id!=0&&(Find(id)?.injured!=false||staff==id))return;
            int prev=Array.IndexOf(seats,id);
            if(id!=0&&prev>=0)seats[prev]=seats[index];
            seats[index]=id;
        }
        public void Appoint(int id)
        {
            var u=Find(id);
            if(!AtCamp||id!=0&&(u==null||u.injured||u.job!=2||seats.Contains(id)))return;
            staff=id;Note(id==0?"已撤下驻岗医护。":u.name+" 已驻岗。");
        }
        public void Hire(int job)
        {
            if(job<0||job>3||!(NeedHelp||job==2&&NurseShortage))return;
            bool autoAssign=NeedHelp;
            var u=Create("新兵"+(nextId+1),job);roster.Add(u);
            int i=Array.IndexOf(seats,0);if(autoAssign&&i>=0)Assign(i,u.id);
            Note("补员 · "+u.name+"  "+u.Role);
        }
        public void BuildWard()
        {
            if(!CanBuild)return;
            bandages-=2;ward=true;Note("病房已启用。可立即治疗重伤者。");
        }
        public void Treat(int id,bool kit)
        {
            var u=Find(id);
            if(!AtCamp||!ward||u?.injured!=true)return;
            if(kit&&kits>0)kits--;
            else if(!kit&&bandages>=u.cost)bandages-=u.cost;
            else return;
            u.injured=false;u.hp=u.max;Note(u.name+" 康复，已可编队。");
        }

        public bool Depart(int rate)
        {
            if(!AtCamp||!ValidFormation(seats)||!seats.Any(i=>i!=0)||!ValidRate(rate))return false;
            trips++;
            trip=new Journey{westSupplies=true,rate=rate,bandages=bandages,staffed=staff!=0,goal=device?"补给药箱":"诊疗设备"};
            bandages=0;
            for(int i=0;i<Layout.Length;i++){
                var d=Layout[i];var site=new Site{visits=i==0?1:0,mobs=d.mobs};
                if(!hard&&wins%2==1){if(i==1)site.mobs="002";if(i==4)site.mobs="00";}
                if(d.survivor!=""&&!rescued.Contains(i)){
                    var u=Create(casualties.Contains(i)?"幸存者"+(nextId+1):d.survivor,d.job);
                    u.home=i;u.escort=true;u.inf=d.infection;u.injured=d.injured;
                    u.hp=u.injured?24:Math.Min(56,u.max);site.person=u;
                }
                trip.sites.Add(site);
            }
            for(int i=0;i<4;i++)if(seats[i]!=0){
                var u=Find(seats[i]).Copy();u.position=i+1;trip.party.Add(u);
            }
            state=ScreenState.Map;
            if(hard){trip.patient=Here.person.id;Join();}
            Note(hard?"护送温遥和设备回院门。主路 5 处求救，另有 3 个护送位。":"从院门出发。目标为检验科的"+trip.goal+"。");
            return true;
        }

        public static HospitalCampaign Challenge(int rate,HospitalCampaign old=null)
        {
            var g=Fresh();g.hard=true;g.attempt=(old?.attempt??0)+1;
            if(old!=null)g.records=new List<Score>(old.records);
            g.Depart(rate);return g;
        }

        public void ReturnHome()
        {
            if(state==ScreenState.Map&&trip.at==0)Finish(true);
        }

        void Finish(bool live)
        {
            if (state is not (ScreenState.Map or ScreenState.Combat)) return;
            returned=live&&Crew.Any();
            success=returned&&trip.held&&(!hard||Ally(trip.patient)!=null);
            if(!returned)trip.lost.AddRange(Escorts.Select(x=>x.name+"失联"));
            allSafe=success&&trip.lost.Count==0;
            flawless=allSafe&&trip.hits==0;
            state=ScreenState.Report;
            result=!returned?"小队覆没":success?"委托完成":"提前回营";
            if(hard){
                if(returned&&Ally(trip.patient)==null)result="护送失败";
                if(success)result=flawless?"无伤通关":allSafe?"全员生还":"护送完成";
                var score=records.Find(s=>s.rate==trip.rate);
                if(allSafe&&(score==null||trip.damage<score.damage||trip.damage==score.damage&&trip.steps<score.steps)){
                    records.Remove(score);
                    records.Add(new Score{rate=trip.rate,damage=trip.damage,steps=trip.steps});
                }
            }else{
                if(success){wins++;if(device)kits+=2;else device=true;}
                if(returned)bandages+=trip.bandages;
                bool discount=trip.staffed;
                foreach(var p in trip.party){
                    if(!p.escort){
                        var u=Find(p.id);
                        if(!returned||p.dead){seats[Array.IndexOf(seats,p.id)]=0;roster.Remove(u);continue;}
                        if(success&&u.level<6)u.level++;
                        u.hp=u.max=Jobs[u.job].hp+(u.level-1)*5;
                    }else if(!returned||p.dead)casualties.Add(p.home);
                    else{
                        var u=p.Copy();u.escort=u.wrapped=false;u.inf=u.position=0;
                        if(u.home==14)trained=true;
                        if(u.injured){u.cost=discount?1:2;discount=false;}else u.hp=u.max;
                        rescued.Add(u.home);roster.Add(u);
                    }
                }
            }
            Note(result+" · "+trip.steps+" 格，救回 "+(returned?Escorts.Count():0)+" 人，损失 "+trip.lost.Count+" 人。");
        }
        public void BackToCamp()
        {
            if(state!=ScreenState.Report||hard)return;
            state=ScreenState.Camp;trip=new Journey();
        }
    }
}
