using System;
using System.Linq;
using Expedition.Contracts;

namespace Expedition.Presentation.Alternate
{
    public sealed partial class ListMapView
    {
        void Battle(int page)
        {
            var binding=session.BindCombat();
            var state=binding.Frame;
            Begin();
            string Name(int id)=>state.units.FirstOrDefault(u=>u.id==id).name??"—";
            Row("Round",$"第 {state.round} 轮    "+string.Join(" › ",state.order.Select(Name)));
            if(state.canLeave){
                Row("Window","敌人全体眩晕");
                Row("Leave","全队无损脱战",()=>Resolve(binding.Decide(true)));
                Row("Continue","继续清场",()=>Resolve(binding.Decide(false)));
                return;
            }
            foreach(var skill in state.skills.Skip(page*6).Take(6)){
                Row("Skill "+skill.id,skill.name+"    "+skill.blocked,
                    string.IsNullOrEmpty(skill.blocked)?()=>Targets(skill.id):null);
            }
            if(state.skills.Count>6)Row("Skills","切换技能页",()=>Battle(page==0?1:0));
            if(state.canDose)Row("Dose","抑制剂 ×"+state.doses,()=>Resolve(binding.Dose(state.actor)));
            Row("Intent","查看意图",()=>Intents(0));

            void Resolve(Reply result){if(result==Reply.Applied)Refresh();}
            void Intents(int offset)
            {
                Begin();
                foreach(var intent in state.intents.Skip(offset).Take(8))
                    Row("Intent "+intent.source,Name(intent.source)+"    "+intent.name+" → "+Name(intent.target)+
                        "    "+intent.damage+"    感染 +"+intent.infection+"%");
                if(offset>0)Row("Previous","上一页",()=>Intents(offset-8));
                if(offset+8<state.intents.Count)Row("Next","下一页",()=>Intents(offset+8));
                Row("Back","返回",()=>Battle(page));
            }
            void Targets(int skill)
            {
                Begin();
                foreach(int id in binding.Targets(skill)){
                    var u=state.units.First(x=>x.id==id);
                    Row("Target "+id,$"{u.name}    生命 {u.hp}    甲 {u.armor}    感染 {u.infection}%",
                        ()=>Show(binding.Preview(skill,id),0));
                }
                Row("Back","取消",()=>Battle(page));
            }
            void Show(ICombatPreview preview,int offset)
            {
                if(preview==null)return;
                Begin();
                foreach(var line in preview.Rows.Skip(offset).Take(7))Row("Detail",line);
                if(offset>0)Row("Previous","上一页",()=>Show(preview,offset-7));
                if(offset+7<preview.Rows.Count)Row("Next","下一页",()=>Show(preview,offset+7));
                Row("Cancel","取消",()=>{preview.Cancel();Battle(page);});
                Row("Confirm","确认行动",()=>Resolve(preview.Accept()));
            }
        }
    }
}
