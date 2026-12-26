using Expedition.Contracts;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector
    {
        void Pick(int skill){selected=skill;RefreshCombatControls();}
        void RefreshCombatControls()
        {
            // UI-only changes keep the current observer's aim. Actor changes still use Focus.
            float heading=interior.Heading,pitch=interior.Pitch;
            int id=interior.Viewer;
            Draw();
            if(!interior||interior.Viewer!=id)return;
            interior.Turn(heading-interior.Heading,pitch-interior.Pitch);
            AnimateCast();
        }
        EncounterInfo encounter=>combatInput.Frame.Encounter;
        CombatAlly active=>encounter.Ally(combatInput.Frame.actor);
        TechniqueInfo Skill(int job,int index)=>session.Roles[job].skills[index];
        int SkillCount(int job)=>session.Roles[job].skills.Count;
        string Blocked(int index)=>index<0||index>=combatInput.Frame.skills.Count?"等待":combatInput.Frame.skills[index].blocked;
        static string EnemyStatus(CombatFoe e,bool compact)
        {
            var tags=new List<string>();
            if(e.stun>0)tags.Add(compact?"晕":"眩晕，跳过");
            if(e.immune)tags.Add(compact?"免":"控制保护");
            if(e.charging)tags.Add(compact?"蓄":"蓄力完成");
            if(e.mark>0)tags.Add((compact?"标":"标记 +")+e.mark);
            if(e.shield>0)tags.Add((compact?"盾":"护卫 ")+e.shield);
            if(e.weak>0)tags.Add((compact?"弱":"减伤 ")+e.weak);
            return string.Join(" ",tags);
        }
        void IntentDetails()
        {
            var rows=new List<string>();
            foreach(var e in encounter.foes){
                var a=e.aim;
                string status=EnemyStatus(e,false)+e.fx.Label+(e.held==0?" 自由":" 缠住"+encounter.NameOf(e.held))+(a.taken?" 已接手":"");
                string title=$"{Number(e)} {e.name}   {status}";
                if(e.fx.skipAt>0){
                    rows.Add(title+$" 第{e.fx.skipAt}轮透支跳过");
                    continue;
                }
                if(a.kind=="aid"){
                    rows.Add(title+" "+a.move+" 8 → "+(a.targets.Count==0?"落空":encounter.NameOf(a.targets[0])));
                    continue;
                }
                var targets=a.targets.Where(id=>encounter.Ally(id)!=null).ToArray();
                string attack=$"{title} {a.move} 伤害 {a.damage} 感染 +{a.infection}%";
                if(targets.Length==0)rows.Add(attack+" → 落空");
                foreach(int id in targets)
                    rows.Add(attack+" → "+encounter.NameOf(id)+" "+a.odds[Array.IndexOf(a.targets.ToArray(),id)]);
            }
            foreach(var v in encounter.Living){
                var fx=encounter.Status(v.id);
                rows.Add($"{v.name} 生命{v.hp} 护甲{v.guard} 感染{v.inf}% {fx.Label} 护卫顺序 "+
                    string.Join("→",encounter.Protectors(v.id).Select(x=>x.name))+(fx.releaseAt>0?" → "+encounter.NameOf(fx.locked):""));
            }
            ListSheet("敌方意图  /  已锁伤害（浮动范围）· 未计防御",rows.ToArray());
        }
        ICombatInput combatInput;
        ICombatPreview combatPreview;
        void PreviewAction(int id)
        {
            if(playing||modal)return;
            var preview=combatInput?.Preview(selected,id);
            if(preview!=null)ShowProjection(id,preview,0);
        }
        void ShowProjection(int id,ICombatPreview preview,int offset)
        {
            var rows=preview.Rows;
            combatPreview=null;
            var p=Sheet(active.name+" · "+Skill(active.job,selected).name+" → "+(encounter.Enemy(id) is CombatFoe foe?Number(foe):"")+encounter.NameOf(id),960,630);
            Label(p,"仅列本次攻击可能的结果。后续攻击优先按同类结果估算，队友只执行已定行动。",30,82,900,36,17,Mint);
            combatPreview=preview;
            const int size=10;
            for(int i=0;i<size&&i+offset<rows.Count;i++){
                string row=rows[i+offset];
                Label(p,row,34,126+39*i,894,38,19,
                    row.Contains("阵亡")||row.Contains("尸变")?Red:row.EndsWith("伤害")?Gold:TextColor);
            }
            Btn(p,"取消",30,542,120,58,Close);
            if(rows.Count>size){
                Btn(p,"上一页",184,542,118,58,()=>ShowProjection(id,preview,offset-size),false,offset>0);
                Btn(p,"下一页",314,542,118,58,()=>ShowProjection(id,preview,offset+size),false,offset+size<rows.Count);
                Label(p,$"{offset/size+1} / {(rows.Count+size-1)/size}",456,542,140,58);
            }
            Btn(p,"确认行动",684,542,244,58,()=>Play(preview),true);
        }
        void Play(ICombatPreview preview)
        {
            if(playing||preview!=combatPreview||preview.Accept()!=Reply.Applied)return;
            Close();
            var actions=preview.Events.Where(x=>x.result is CombatResult.Hit or CombatResult.Miss
                or CombatResult.Heal or CombatResult.Absorbed or CombatResult.Mark).ToList();
            selected=-1;
            if(actions.Count==0)Draw();
            else StartCoroutine(ShowTurns(actions));
        }
        IEnumerator ShowTurns(IReadOnlyList<CombatEvent> actions)
        {
            playing=true;
            var screen=Fill(page,0,0,1280,720,"000000",0);screen.raycastTarget=true;
            foreach(var group in actions.GroupBy(x=>(x.action,x.from))){
                var shooter=BodyFor(group.Key.from);
                if(shooter==null)continue;
                // Affected emits the selected target first, even if only a secondary target is hit.
                var primary=group.First();
                var move=primary.ability;
                var actor=encounter.Ally(primary.from);
                var victimAlly=encounter.Ally(primary.to);
                bool gun=actor!=null&&(move.Contains("射")||move.Contains("手枪")||move.Contains("狙击")||
                    (actor.job!=0&&move is "蓄力强攻" or "透支强攻" or "援击"));
                bool blade=actor!=null&&!gun&&actor.job==0;
                var eyes=actor??(victimAlly?.escort==false?victimAlly:encounter.Ally(interior.Viewer)??active);
                Focus(eyes,actor==null?eyes?.job==0:blade,actor!=null?primary.to:primary.from);
                shooter.hurt=false;shooter.since=Time.unscaledTime;
                if(actor!=null)yield return WeaponMotion(blade,gun,true);
                else yield return new WaitForSecondsRealtime(.14f);
                if(gun)interior.Fire();
                var impact=group.OrderByDescending(x=>x.result!=CombatResult.Miss).First();
                int sound=impact.result==CombatResult.Miss?3:impact.damage==0?2:gun?0:1;
                audioOut.PlayOneShot(source.sounds[sound],.58f);
                // Party members outside the first-person view can project onto the same edge.
                bool listResults=group.Count()>1||victimAlly?.escort==true;
                var messages=Rect(page,"Impact results",0,0,StageWidth,720);
                int row=0;
                foreach(var action in group){
                    var victim=BodyFor(action.to);
                    if(victim==null)continue;
                    if(action.damage>0){victim.hurt=true;victim.since=Time.unscaledTime;}
                    var result=(action.result==CombatResult.Miss?"闪避":action.ability)+
                        (action.damage==0?"":action.damage<0?" +"+(-action.damage):" −"+action.damage);
                    string color=action.damage>0?Red:Mint;
                    if(listResults){
                        var line=Fill(messages,StageWidth-251,194+row++*49,238,45,Ink,.94f).transform;
                        var foe=encounter.Enemy(action.to);
                        string who=(foe==null?"":Number(foe)+" ")+encounter.NameOf(action.to);
                        Label(line,who,8,0,103,45,17,TextColor);
                        Label(line,result,112,0,118,45,19,color,TextAnchor.MiddleCenter,true);
                    }else{
                        var point=ScreenAnchor(victim);
                        var text=Label(messages,result,point.x-78,point.y-45,156,46,22,color,TextAnchor.MiddleCenter,true);
                        text.gameObject.AddComponent<Outline>().effectColor=C(Ink);
                    }
                }
                if(actor!=null)yield return WeaponMotion(blade,gun,false);
                else yield return new WaitForSecondsRealtime(.24f);
                if(row>1)yield return new WaitForSecondsRealtime(.4f);
                Destroy(messages.gameObject);
            }
            playing=false;Draw();
        }

        IEnumerator WeaponMotion(bool blade,bool gun,bool windup)
        {
            var hand=interior.Equipment.transform;
            // Keep the line of fire visible even at peak recoil.
            var gunOffset=new Vector3(-.035f,-.018f,0)*hand.localScale.x;
            const float yaw=-2.5f;
            float start=Time.unscaledTime,duration=windup?.14f:.24f;
            while(Time.unscaledTime-start<duration){
                float t=Mathf.SmoothStep(0,1,(Time.unscaledTime-start)/duration);
                float aim=windup?t:1-t;
                float kick=windup?0:Mathf.Sin(Mathf.Sqrt(t)*Mathf.PI);
                hand.localPosition=gun?gunOffset*aim+new Vector3(0,.023f,-.055f)*kick:
                    new Vector3(-.104f,.053f,.128f)*aim;
                hand.localRotation=gun?Quaternion.Euler(-kick*5,yaw*aim,0):
                    Quaternion.Euler(-aim*8,(blade?-29:8)*aim,aim*18);
                yield return null;
            }
            if(!windup)hand.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            else if(gun)hand.SetLocalPositionAndRotation(gunOffset,Quaternion.Euler(0,yaw,0));
        }

        string WardTitle=>sample&&example is 7 or 8&&encounter.at==1?"抢救室 205":encounter.title;
        void CombatPage()
        {
            var b=combatInput.Frame;
            Header(WardTitle+"  /  第 "+b.round+" 轮",
                (encounter.EscortFailed?"护送失败 · 温遥已失去    ":"")+$"击杀 {encounter.kills}    受伤 {encounter.hits} 次    护送 {encounter.Living.Count(x=>x.escort)} 人    抑制剂 {b.doses}");
            var order=b.order.Where(id=>encounter.Position(id)>0).ToArray();
            Fill(page,0,74,1280,52,Ink,.90f);
            Label(page,"行动顺序",20,78,100,44,17,Gold);
            float width=1128f/Math.Max(8,order.Length);
            for(int i=0;i<order.Length;i++){
                int id=order[i];var e=encounter.Enemy(id);
                Fill(page,122+width*i,80,width-4,40,i==0?"6A5430":Panel);
                string speed=e?.stun>0?"晕":encounter.Status(id).skipAt>0?"跳":encounter.Status(id).releaseAt>0||e?.charging==true?"蓄":encounter.Speed(id).ToString();
                Label(page,(e==null?encounter.NameOf(id):Number(e)+" "+e.name)+(order.Length>10?"\n":" · ")+speed,124+width*i,80,width-8,40,16,
                    i==0?Gold:e==null?Mint:Red,TextAnchor.MiddleCenter);
            }
            if(!b.canLeave&&(selected<0||Blocked(selected)!=""))
                selected=Enumerable.Range(0,SkillCount(active.job)).First(i=>Blocked(i)=="");
            var u=active;
            var tech=b.canLeave?null:Skill(u.job,selected);
            var legal=b.canLeave?new HashSet<int>():combatInput.Targets(selected).ToHashSet();
            DrawWard(legal,tech);
            if(!encounter.Living.Any(x=>x.escort)){
                Fill(page,0,624,1280,36,Ink);
                Label(page,encounter.message,18,624,1244,34,17,TextColor,TextAnchor.MiddleCenter);
            }
            if(b.canLeave){
                Fill(page,0,470,1280,148,Ink);
                Label(page,"全体敌人同时眩晕",30,480,650,50,26,Gold,TextAnchor.MiddleLeft,true);
                Label(page,"无损脱战会保留本房敌人，不能搜索或取得任务物。",30,542,720,52);
                Btn(page,"继续清场",756,507,212,76,()=>{if(combatInput?.Decide(false)==Reply.Applied){selected=-1;Draw();}});
                Btn(page,"全队无损脱战",978,507,270,76,()=>{if(combatInput?.Decide(true)==Reply.Applied){selected=-1;Draw();}},true);
                return;
            }
            if(folded){
                Btn(page,"展开技能",1124,192,142,46,()=>{folded=false;RefreshCombatControls();});
                return;
            }
            var rail=Box(page,960,180,320,444,true);
            Portrait(rail,u.job,10,18,38);
            Label(rail,u.name+"  /  "+u.Role,60,16,158,40,18,Gold,TextAnchor.MiddleLeft,true);
            Btn(rail,"收起",230,18,80,36,()=>{folded=true;RefreshCombatControls();},false,true,15);
            string help=encounter.patient!=null?"求救 · "+encounter.patient+"，清场后可接走":
                encounter.objective?"清场后自动取物并封来门":"选技能后点亮框目标预演";
            if(b.pendingCount>0)help+=" · 候场 "+b.pendingCount;
            Label(rail,help,10,54,300,28,16,encounter.patient!=null?Mint:Dim);
            Btn(rail,"查看敌方意图",10,392,146,42,IntentDetails,false,true,16);
            Btn(rail,"抑制剂 ×"+b.doses,162,392,146,42,()=>{if(combatInput?.Dose(u.id)==Reply.Applied){selected=-1;RefreshCombatControls();}},false,b.canDose,16);
            bool bound=encounter.Opponent(u.id)!=null;
            var slots=Enumerable.Range(0,SkillCount(u.job)).Where(i=>bound?!Skill(u.job,i).FreeOnly:!Skill(u.job,i).BoundOnly).ToArray();
            int step=268/((slots.Length+1)/2);
            for(int i=0;i<slots.Length;i++){
                int index=slots[i];var s=Skill(u.job,index);string block=Blocked(index);
                string desc=block!=""?block:s.type switch{
                    "charge"=>"下轮 "+s.Value,"over"=>"跳轮 "+s.Value,
                    "swap"=>"接手 "+s.Value,"block"=>"加甲或护卫","blast"=>"双目标 "+s.Value,
                    "mark"=>"下击 +"+s.Value,"push"=>"免抓 "+s.Value,"pin"=>"牵制 "+s.Value,
                    "pierce"=>"穿甲 "+s.Value,"cut"=>"解缠 "+s.Value,"close"=>"贴身 "+s.Value,
                    _=>s.tip+" "+s.Value};
                Btn(rail,s.name+"\n"+desc,10+i%2*152,86+i/2*step,147,step-4,()=>Pick(index),index==selected,block=="",15,"Action "+s.name);
            }
            Label(rail,tech.name+"  ·  冷却 "+tech.cooldown,12,354,296,34,16,Gold,TextAnchor.MiddleCenter);

        }
    }
}
