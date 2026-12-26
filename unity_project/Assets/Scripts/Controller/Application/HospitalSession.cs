using System.Linq;
using System;
using System.Collections.Generic;
using Expedition.Contracts;
using Expedition.Hospital;

namespace Expedition.Controllers
{
    [Serializable]
    public class HospitalBook
    {
        public HospitalCampaign normal;
        public HospitalCampaign isolation;
        public int normalRate=HospitalRules.Standard,hardRate=HospitalRules.Isolation;
    }

    public sealed class HospitalSession : IHospitalSession, IProgressStore
    {
        readonly IProgressStore storage;
        readonly Func<string> notice;
        readonly Dictionary<HospitalCampaign,CampController> camps=new();
        public HospitalBook Book { get; }
        public HospitalCampaign Current { get; private set; }
        public int Example { get; private set; }
        public bool IsExample=>Current!=Book.normal&&Current!=Book.isolation;
        public bool IsIsolation=>Current.hard;
        public int DefaultNormal=>HospitalRules.Standard;
        public int DefaultIsolation=>HospitalRules.Isolation;
        public IReadOnlyList<RoleInfo> Roles { get; }=Array.AsReadOnly(Enumerable.Range(0,4).Select(job=>
            new RoleInfo(((Job)job).ToString(),HospitalRules.Jobs[job].veteran,
                Enumerable.Range(0,HospitalRules.SkillCount(job)).Select(i=>{
                    var s=HospitalRules.Skill(job,i);
                    return new TechniqueInfo(s.name,s.type,s.tip,s.Value,s.cooldown,s.FreeOnly,s.BoundOnly);
                }))).ToArray());
        public bool IsMain=>Current==Book.normal;
        public bool CanResumeIsolation=>Book.isolation?.state is ScreenState.Map or ScreenState.Combat;
        public HospitalStage Stage=>(HospitalStage)Current.state;
        public int NormalRate=>Book.normalRate;
        public int HardRate=>Book.hardRate;
        public string Notice=>notice?.Invoke()??"";
        public SaveOutcome LastSave { get; private set; }
        public IProgressStore Progress=>IsExample||storage==null?null:this;

        public HospitalSession(HospitalBook book,IProgressStore storage,Func<string> notice=null)
        {
            Book=book;
            Current=book.normal;
            this.storage=storage;
            this.notice=notice;
        }

        WriteStatus IProgressStore.Save()
        {
            pendingReset=null;
            if (writing) return WriteStatus.Failed;
            writing = true;
            try
            {
                var status = storage.Save();
                LastSave = Outcome(status);
                return status;
            }
            finally { writing = false; }
        }

        bool writing;
        public bool Unsaved => LastSave is SaveOutcome.Failed or SaveOutcome.ReadOnly;
        public bool CanRetrySave => !IsExample && storage != null && LastSave == SaveOutcome.Failed;
        internal static SaveOutcome Outcome(WriteStatus? status) => status switch
        {
            null => SaveOutcome.Skipped,
            WriteStatus.Written => SaveOutcome.Written,
            WriteStatus.ReadOnly => SaveOutcome.ReadOnly,
            _ => SaveOutcome.Failed
        };

        readonly MapController.Execution execution=new();
        public SaveOutcome RetrySave()
        {
            if(IsExample||storage==null)return SaveOutcome.Skipped;
            if(execution.Busy||writing||!CanRetrySave)return LastSave;
            execution.Busy=true;
            try { ((IProgressStore)this).Save(); return LastSave; }
            finally { execution.Busy=false; }
        }

        public void Commit()
        {
            if(writing || execution.Busy)return;
            if(Progress==null)
            {
                if(!Unsaved)LastSave=SaveOutcome.Skipped;
            }
            else ((IProgressStore)this).Save();
        }

        public Reply SetRates(int normal,int hard)
        {
            if(execution.Busy||writing)return Reply.Expired;
            if(!HospitalRules.ValidRate(normal)||!HospitalRules.ValidRate(hard))return Reply.Invalid;
            Book.normalRate=normal;
            Book.hardRate=hard;
            if(storage==null)LastSave=SaveOutcome.Skipped;
            else ((IProgressStore)this).Save();
            return Reply.Applied;
        }

        public ICampInput BindCamp()
        {
            if(!Current.AtCamp)return null;
            if(!camps.TryGetValue(Current,out var controller))
                camps.Add(Current,controller=new CampController(Current,Progress,()=>NormalRate));
            return controller.Bind();
        }

        MapController map;
        public void BindMap(IMapView view)
        {
            map?.Detach();
            map=null;
            if(view==null||Current.state!=ScreenState.Map)return;
            map=new MapController(new HospitalMapSession(Current,Progress),execution,LastSave);
            map.Attach(view);
        }

        internal static string VisibleHistory(string text)=>text?
            .Replace("开放维修间、备件库 · 绷带共 4 卷","开放维修间、备件库")
            .Replace("开放观察室、急救站 · 绷带共 2 卷及全队治疗","开放观察室、急救站");
        public IReadOnlyList<string> History=>Current.history.Select(VisibleHistory).ToList().AsReadOnly();

        public ReportFrame ReadReport()
        {
            if(Current.state!=ScreenState.Report)return null;
            var g=Current;
            var r=g.trip;
            var score=g.records.Find(x=>x.rate==r.rate);
            return new ReportFrame(g.hard,g.success,g.returned,r.held,g.message,g.result,r.goal,r.first,
                r.steps,r.kills,r.exits,r.hits,r.damage,r.used,r.bandages,r.rate,r.patient,
                score==null?null:(score.damage,score.steps),
                g.Crew.Select(u=>(u.name,g.Find(u.id)?.level??u.level)),
                g.Escorts.Select(u=>(u.id,u.name,u.injured)),r.lost);
        }

        public Reply FinishReport()
        {
            if(execution.Busy||writing)return Reply.Expired;
            if(Current.state!=ScreenState.Report)return Reply.Invalid;
            if(Current.hard)High(true);
            else{
                Current.BackToCamp();
                Commit();
            }
            return Reply.Applied;
        }

        CombatController combat;
        public ICombatInput BindCombat()
        {
            combat?.Detach();
            combat=Current.state==ScreenState.Combat?new CombatController(Current,Progress,execution):null;
            return combat?.Bind();
        }

        ViewLease lease;
        ResetConfirmation pendingReset;
        sealed class ViewLease : IViewLease
        {
            readonly HospitalSession owner;
            public bool Active=>owner.lease==this;
            public ViewLease(HospitalSession owner)=>this.owner=owner;
            public void Dispose()
            {
                if(owner.lease!=this)return;
                owner.lease=null;
                owner.Detach();
            }
        }
        public IViewLease AttachView()
        {
            Detach();
            return lease=new ViewLease(this);
        }

        public void Detach()
        {
            pendingReset=null;
            BindMap(null);
            combat?.Detach();
            if(camps.TryGetValue(Current,out var controller))controller.Detach();
        }

        void Switch(HospitalCampaign next,int example=0)
        {
            if(writing||execution.Busy)return;
            Detach();
            if(IsExample)camps.Remove(Current);
            Current=next;
            Example=example;
            Commit();
        }

        public void MainGame()=>Switch(Book.normal);
        sealed class ResetConfirmation : IResetConfirmation
        {
            readonly HospitalSession owner;
            readonly HospitalCampaign campaign;
            readonly HospitalStage stage;
            public ResetConfirmation(HospitalSession owner)
            {
                this.owner=owner;
                campaign=owner.Current;
                stage=owner.Stage;
            }
            public void Cancel()
            {
                if(owner.pendingReset==this)owner.pendingReset=null;
            }
            public Reply Confirm()
            {
                if(owner.writing||owner.execution.Busy||owner.pendingReset!=this)return Reply.Expired;
                Cancel();
                if(!owner.IsMain||owner.Current!=campaign||owner.Stage!=stage)return Reply.Expired;
                owner.Book.normal=HospitalCampaign.Fresh();
                owner.MainGame();
                return Reply.Applied;
            }
        }
        public IResetConfirmation RequestReset()
        {
            return pendingReset=IsMain?new ResetConfirmation(this):null;
        }
        public void High(bool restart=false)
        {
            if(writing||execution.Busy)return;
            if(restart||Book.isolation==null||Book.isolation.state==ScreenState.Report)
                Book.isolation=HospitalCampaign.Challenge(HardRate,Book.isolation);
            Switch(Book.isolation);
        }
        public void StartExample(int index)
        {
            if(index==6)High();
            else if(index>=1&&index<=9)Switch(HospitalCampaign.Example(index,NormalRate),index);
        }
    }
}

