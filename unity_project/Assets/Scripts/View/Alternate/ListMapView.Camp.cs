using System;
using System.Linq;
using Expedition.Contracts;

namespace Expedition.Presentation.Alternate
{
    public sealed partial class ListMapView
    {
        IHospitalSession session;
        IViewLease viewLease;

        public void Bind(IHospitalSession value)
        {
            viewLease?.Dispose();
            viewLease=null;
            session=value;
            viewLease=value.AttachView();
            Refresh();
        }

        public void Unbind()
        {
            viewLease?.Dispose();
            viewLease=null;
            session=null;
            Detach();
        }

        void Refresh()
        {
            switch(session.Stage){
                case HospitalStage.Camp: Roster(0);break;
                case HospitalStage.Map: session.BindMap(this);break;
                case HospitalStage.Report:
                    Begin();
                    Row("Done","行动结算",()=>{session.FinishReport();Refresh();});
                    break;
                case HospitalStage.Combat:Battle(0);break;
            }
        }

        void Roster(int page,int picked=0)
        {
            var binding=session.BindCamp();
            var state=binding.Frame;
            int pages=Math.Max(1,(state.roster.Count+1)/2);
            page=Math.Min(page,pages-1);
            Begin();
            Row("Team","出勤    "+string.Join("    ",state.seats.Select(id=>state.Find(id)?.name??"空位")));
            Row("Page",$"名册    {page+1} / {pages}    "+(picked==0?"选择队员":state.Find(picked).name+" 换位"));
            foreach(var member in state.roster.Skip(page*2).Take(2)){
                bool eligible=!member.injured&&member.id!=state.staff;
                Row("Member "+member.id,member.name+"    "+member.Role+"    Lv."+member.level+
                    (eligible?"":member.injured?"    重伤":"    驻岗"),eligible?()=>Choose(member.id):null);
                Row("Gear "+member.id,"更换装备    "+member.gear,()=>Run(CampAction.ChangeGear,member.id));
            }
            if(page>0)Row("Previous","上一页",()=>Roster(page-1,picked));
            if(page+1<pages)Row("Next","下一页",()=>Roster(page+1,picked));
            Row("Undo","撤销编队",()=>Run(CampAction.Undo));
            Row("Depart","出发去医院",()=>Run(CampAction.Depart));

            void Run(CampAction action,int id=0)
            {
                var result=binding.Request(action,id);
                if(result==Reply.Applied)Refresh();
            }
            void Choose(int id)
            {
                if(picked==0){Roster(page,id);return;}
                if(picked==id){Roster(page);return;}
                int[] next=state.seats.ToArray();
                int a=Array.IndexOf(next,picked),b=Array.IndexOf(next,id);
                if(a>=0)next[a]=id;
                if(b>=0)next[b]=picked;
                if(binding.Arrange(next)!=Reply.Expired)Roster(page);
            }
        }
    }
}
