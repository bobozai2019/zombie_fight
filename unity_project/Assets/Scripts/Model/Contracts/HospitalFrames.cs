using System;
using System.Collections.Generic;

namespace Expedition.Contracts
{
    public sealed class MapPerson
    {
        public readonly int id,job,hp,max,inf,position,need;
        public readonly string name,Role,Condition;
        public readonly bool injured,wrapped,escort,risk,dose,wrap;
        public MapPerson(int id,int job,string name,string role,string condition,int hp,int max,int inf,int position,
            bool injured,bool wrapped,bool escort,bool risk,bool dose,bool wrap,int need)
        {
            this.id=id;this.job=job;this.name=name;Role=role;Condition=condition;this.hp=hp;this.max=max;
            this.inf=inf;this.position=position;this.injured=injured;this.wrapped=wrapped;this.escort=escort;
            this.risk=risk;this.dose=dose;this.wrap=wrap;this.need=need;
        }
    }

    public sealed class MapSite
    {
        public readonly int x,y,visits,doses,bandages,enemyCount;
        public readonly string title,radio;
        public readonly IReadOnlyList<string> recon;
        public readonly bool hidden,locked,lab,objective,clinic,escaped,searched,patient,sos,supplies;
        public MapSite(string title,int x,int y,int visits,bool searched,bool escaped,bool hidden,bool locked,
            bool lab,bool objective,bool clinic,bool patient,bool sos,int enemyCount,int doses,int bandages,
            bool supplies,string radio,IEnumerable<string> recon)
        {
            this.title=title;this.x=x;this.y=y;this.visits=visits;this.searched=searched;this.escaped=escaped;
            this.hidden=hidden;this.locked=locked;this.lab=lab;this.objective=objective;this.clinic=clinic;
            this.patient=patient;this.sos=sos;this.enemyCount=enemyCount;this.doses=doses;this.bandages=bandages;
            this.supplies=supplies;this.radio=radio;this.recon=new List<string>(recon).AsReadOnly();
        }
    }

    public sealed class MapDetails
    {
        public readonly bool hard,escortFailed;
        public readonly int run,steps,rate,hits,lost,escorts,distance;
        public readonly string goal,message,offer;
        public readonly (int steps,int doses,int total) estimate;
        public readonly MapPerson patient;
        public readonly IReadOnlyList<MapSite> sites;
        public readonly IReadOnlyList<(int from,int to,bool closed)> doors;
        public readonly IReadOnlyList<MapPerson> people;
        public readonly IReadOnlyList<string> rewards;

        public MapDetails(bool hard,bool escortFailed,int run,int steps,int rate,int hits,int lost,int escorts,
            int distance,string goal,string message,string offer,(int,int,int) estimate,MapPerson patient,
            IEnumerable<MapSite> sites,IEnumerable<(int,int,bool)> doors,IEnumerable<MapPerson> people,
            IEnumerable<string> rewards)
        {
            this.hard=hard;this.escortFailed=escortFailed;this.run=run;this.steps=steps;this.rate=rate;
            this.hits=hits;this.lost=lost;this.escorts=escorts;this.distance=distance;this.goal=goal;
            this.message=message;this.offer=offer;this.estimate=estimate;this.patient=patient;
            this.sites=new List<MapSite>(sites).AsReadOnly();
            this.doors=new List<(int,int,bool)>(doors).AsReadOnly();
            this.people=new List<MapPerson>(people).AsReadOnly();
            this.rewards=new List<string>(rewards).AsReadOnly();
        }
    }

    public sealed class ReportFrame
    {
        public readonly bool hard,success,returned,held;
        public readonly string message,result,goal,first;
        public readonly int steps,kills,exits,hits,damage,used,bandages,rate,patient;
        public readonly (int damage,int steps)? best;
        public readonly IReadOnlyList<(string name,int level)> crew;
        public readonly IReadOnlyList<(int id,string name,bool injured)> escorts;
        public readonly IReadOnlyList<string> lost;
        public ReportFrame(bool hard,bool success,bool returned,bool held,string message,string result,string goal,
            string first,int steps,int kills,int exits,int hits,int damage,int used,int bandages,int rate,int patient,
            (int,int)? best,IEnumerable<(string,int)> crew,IEnumerable<(int,string,bool)> escorts,IEnumerable<string> lost)
        {
            this.hard=hard;this.success=success;this.returned=returned;this.held=held;this.message=message;
            this.result=result;this.goal=goal;this.first=first;this.steps=steps;this.kills=kills;this.exits=exits;
            this.hits=hits;this.damage=damage;this.used=used;this.bandages=bandages;this.rate=rate;
            this.patient=patient;this.best=best;this.crew=new List<(string,int)>(crew).AsReadOnly();
            this.escorts=new List<(int,string,bool)>(escorts).AsReadOnly();
            this.lost=new List<string>(lost).AsReadOnly();
        }
    }
}
