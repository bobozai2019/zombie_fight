using System;
using System.Collections.Generic;
using System.Linq;
using Expedition.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Expedition.Hospital
{
    public sealed partial class HospitalDirector
    {
        int closedFrame=-1,reservePage;
        bool brief;
        Vector2 campFeet=new(0,-1.94f);
        float campHeading;
        ICampInput campInput;
        CampFrame camp=>campInput.Frame;
        readonly List<(int id,RectTransform button)> labels=new();
        internal void RefreshDesk()=>Draw();
        void SetBrief(bool open){brief=open;Draw();}
        void LeaveCamp()
        {
            brief=false;reservePage=0;
            campFeet=new Vector2(0,-1.94f);campHeading=0;
            labels.Clear();
        }
        bool CampCommand(CampAction action,int id=0,int slot=0)
        {
            if(campInput?.Request(action,id,slot)!=Reply.Applied)return false;
            selected=-1;
            Draw();
            return true;
        }
        void DepartHospital()
        {
            if(!CampCommand(CampAction.Depart))ListSheet("请先集合队员",new[]{"选择可出勤队员后再出发。"});
        }
        void ToggleMember(int id)
        {
            int slot=camp.seats.ToList().IndexOf(id);
            if(slot>=0){CampCommand(CampAction.Assign,0,slot);return;}
            slot=camp.seats.ToList().IndexOf(0);
            if(slot>=0){CampCommand(CampAction.Assign,id,slot);return;}
            var sheet=Sheet("换入 "+camp.Find(id).name+"  /  选择撤下的队员",660,226);
            for(int i=0;i<4;i++){
                int index=i;
                Btn(sheet,camp.Find(camp.seats[i]).name,28+i*152,112,144,64,()=>CampCommand(CampAction.Assign,id,index));
            }
        }

        void WorldControls()
        {
            int count=camp.seats.Count(id=>id>0);
            var room=Rect(page,"Assembly",0,74,1280,560);
            interior=room.gameObject.AddComponent<HospitalInterior>();
            interior.Camp();
            interior.Pose(campFeet,campHeading,0);
            var reserves=camp.roster.Where(m=>!m.injured&&m.id!=camp.staff&&!camp.seats.Contains(m.id)).ToList();
            int capacity=6-count;
            if(reservePage*capacity>=reserves.Count)reservePage=0;
            var team=camp.seats.Where(id=>id>0).Select(camp.Find).Concat(reserves.Skip(reservePage*capacity).Take(capacity)).ToArray();
            labels.Clear();
            for(int i=0;i<team.Length;i++){
                var u=team[i];int seat=camp.seats.ToList().IndexOf(u.id);
                float x=(i-(team.Length-1)*.5f)*.86f;
                interior.Person(u.id,u.job,false,false,new Vector3(x,0,1.21f-.115f*x*x),x*9);
                string title=(seat>=0?(seat+1)+"  ":"候补  ")+u.name;
                var button=Btn(room,title,0,0,114,36,()=>ToggleMember(u.id),seat>=0,true,16,"Roster "+u.id);
                labels.Add((u.id,(RectTransform)button.transform));
            }
            CampLabels();
            Fill(page,0,0,1280,74);
            Label(page,"安全区   /   集合室",26,10,288,52,25,Gold,TextAnchor.MiddleLeft,true);
            Label(page,"出勤  "+count+" / 4      绷带  "+camp.bandages+"      药材  "+camp.kits,316,12,342,48,18,Mint);
            if(reserves.Count>capacity)Btn(page,"轮换候补",666,14,112,44,()=>{reservePage++;Draw();});
            Btn(page,"行动指南",790,14,110,44,Help);
            if(sample)Btn(page,"返回主档",910,14,112,44,MainGame);
            else Btn(page,"验证台",912,14,102,44,Lab);
            Btn(page,"整备  Tab",1028,14,110,44,()=>SetBrief(true));
            Btn(page,$"出发 {count}/4",1144,14,120,44,DepartHospital,true,count>0,17,"出发去医院");
            Fill(page,0,634,1280,86);
            Fill(page,0,634,1280,2,Gold);
            Label(page,"WASD 移动    右键拖动 / Q E 转向    点击姓名编队    Tab 整备",24,638,742,42,17);
            Label(page,string.Join("     ",camp.seats.Select((id,i)=>(i+1)+"   "+(camp.Find(id)?.name??"空位"))),24,673,798,41,18,Mint);
            Btn(page,"全员归营",814,654,132,46,()=>{if(campInput.Arrange(0,0,0,0)==Reply.Applied)Draw();},false,count>0);
            Btn(page,"撤销  Ctrl Z",958,654,142,46,()=>CampCommand(CampAction.Undo));
            Btn(page,"名册与补员",1112,654,152,46,()=>Roster(-1));
        }
        void CampLabels()
        {
            foreach(var (id,button) in labels){
                var model=interior.Figure(id);
                var p=interior.Eye.WorldToViewportPoint(model.transform.position+Vector3.up*1.9f);
                button.gameObject.SetActive(p.z>.38f&&p.x>.045f&&p.x<.955f&&p.y>.09f&&p.y<1.08f);
                button.anchoredPosition=new Vector2(p.x*1280-57,Mathf.Min(-2,(p.y-1)*560+36));
            }
        }
        void CampKeys(Keyboard keys)
        {
            if(closedFrame==Time.frameCount)return;
            if(keys!=null){
                if(keys.tabKey.wasPressedThisFrame||brief&&keys.escapeKey.wasPressedThisFrame){SetBrief(!brief);return;}
                if(keys.ctrlKey.isPressed&&keys.zKey.wasPressedThisFrame){CampCommand(CampAction.Undo);return;}
            }
            if(brief||!interior)return;
            LookAround(keys);
            campHeading=interior.Heading;
            if(keys!=null){
                var input=new Vector2((keys.dKey.isPressed?1:0)-(keys.aKey.isPressed?1:0),(keys.wKey.isPressed?1:0)-(keys.sKey.isPressed?1:0));
                if(input!=Vector2.zero){
                    var next=campFeet+(interior.Right*input.x+interior.Forward*input.y).normalized*Mathf.Min(.15f,Time.unscaledDeltaTime*2.7f);
                    next.x=Mathf.Clamp(next.x,-2.26f,2.26f);
                    next.y=Mathf.Clamp(next.y,-2.34f,2.34f);
                    foreach(var (id,_) in labels){
                        var pos=interior.Figure(id).transform.localPosition;
                        if((next-new Vector2(pos.x,pos.z)).sqrMagnitude<.31f){next=campFeet;break;}
                    }
                    float stride=Vector2.Distance(campFeet,next);
                    campFeet=next;
                    interior.Pose(campFeet,campHeading,stride);
                }
            }
            CampLabels();
        }
    }
}
