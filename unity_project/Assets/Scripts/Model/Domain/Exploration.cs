using System;
using System.Linq;
using System.Collections.Generic;
namespace Expedition
{
    public partial class Session
    {
        static void PrepareRooms(Run run)
        {
            foreach(var room in run.rooms)
            {
                room.visited=room.id=="gate";
                room.enemies=room.id switch { "hall" or "lab"=>4, "d"=>2, _=>0 };
                room.cleared=room.enemies==0;
                int count=room.id switch {
                    "med"=>0, "e" or "supply"=>2,
                    "gate" or "a" or "b" or "c" or "d" or "cross"=>run.Roll(100)<40 ? 1 : 0,
                    _=>1
                };
                if(room.id=="med") room.bandages=2;
                for(int i=0;i<count;i++)
                    switch(run.Roll(3))
                    {
                        case 0: room.food++; break;
                        case 1: room.ammo++; break;
                        default: room.bandages++; break;
                    }
            }
        }

        static IEnumerable<Member> Survivors(SaveGame s) =>
            s.camp.roster.Where(m=>s.activeRun.squad.Contains(m.id) && m.hp>0 && !m.hostile);
        static string Explore(SaveGame s, Command c, List<string> events)
        {
            if (c.type==ActionType.ReturnCamp)
            {
                if (s.phase!=Phase.Failed) return "WrongPhase";
                Settle(s,events,true);
                return null;
            }
            if (s.phase!=Phase.Explore && s.phase!=Phase.Return) return "WrongPhase";
            var run=s.activeRun;
            var here=run.rooms.Find(r=>r.id==run.position);
            if(c.type==ActionType.Abandon)
            {
                if(run.abandoned || run.orderClosed) return "WrongPhase";
                run.CancelOrder();
                s.phase=Phase.Return;
                events.Add("已放弃任务，仍须返回院门");
                if(here.id=="gate") Settle(s,events,false);
                return null;
            }
            if(c.type==ActionType.UseSupply)
            {
                if(c.target!="food" && c.target!="ammo")return "InvalidTarget";
                if(!run.Consume(c.target)) return "InsufficientStock";
                events.Add(c.target=="food"?"消耗食物 1 份":"消耗弹药 1 份");
                return null;
            }
            if(c.type==ActionType.Pickup)
            {
                if(here.relics.Count==0) return "InvalidTarget";
                run.carried.AddRange(here.relics);
                here.relics.Clear();
                events.Add("已拾取遗物，携行共 "+run.carried.Count+" 件");
                return null;
            }
            if (c.type==ActionType.Bandage)
            {
                var m=Survivors(s).FirstOrDefault(x=>x.id==c.target);
                if (m==null || m.hp>=m.maxHp) return "InvalidTarget";
                if (!run.UseBandage()) return "InsufficientStock";
                m.hp=Math.Min(m.maxHp,m.hp+8);
                events.Add($"{m.job} 包扎后生命 {m.hp}");
                return null;
            }
            if (c.type==ActionType.MapSkill)
            {
                var user=Survivors(s).FirstOrDefault(x=>x.id==c.actorId && x.charges>0);
                var room=run.rooms.Find(x=>x.id==c.target && !x.hidden);
                if(user==null || room==null) return "InvalidTarget";
                switch(user.job)
                {
                    case Job.战士:
                    case Job.爆破手:
                        if(!room.locked || !here.doors.Contains(room.id) || room.id!=(user.job==Job.战士?"store":"link"))
                            return "InvalidTarget";
                        room.locked=false;
                        events.Add("已打开"+room.label);
                        break;
                    case Job.狙击手:
                        if(room.locked || room.scouted || room==here || here.doors.Contains(room.id) ||
                           !run.rooms.Any(x=>!x.locked && !x.hidden && here.doors.Contains(x.id) && x.doors.Contains(room.id)))
                            return "InvalidTarget";
                        room.scouted=true;
                        events.Add(room.cleared?"侦察未发现敌人":$"侦察发现 {room.enemies} 名敌人");
                        break;
                    case Job.护士:
                        if(room!=here || (room.id!="med" && room.label!="隐藏药库")) return "InvalidTarget";
                        var err=Explore(s,new Command{type=ActionType.Search},events);
                        if(err!=null) return err;
                        run.bandages++;
                        events.Add("加搜绷带 +1");
                        break;
                }
                user.charges--;
                return null;
            }
            if (c.type==ActionType.Search)
            {
                if (!here.cleared || here.searched) return "InvalidTarget";
                here.searched=true;
                if(here.clue)
                {
                    var secret=run.rooms.Find(r=>r.hidden && here.doors.Contains(r.id));
                    if(secret!=null) {secret.hidden=false; secret.scouted=true; events.Add("发现隐藏药库");}
                }
                run.food+=here.food;
                run.ammo+=here.ammo;
                run.bandages+=here.bandages;
                events.Add(here.food+here.ammo+here.bandages==0 ? "未找到普通物资" :
                    $"食物 +{here.food}   弹药 +{here.ammo}   绷带 +{here.bandages}");
                if(here.id=="e" && run.NeedsItem && !run.orderClosed && !run.abandoned)
                {
                    run.hasSample=true;
                    events.Add("已取"+run.specialName+"，请前往检验科");
                }
                if (here.id=="lab" && !run.abandoned && !run.IsCourier)
                {
                    var from=run.rooms.Find(r=>r.id==run.previous);
                    if (from==null || !here.doors.Remove(from.id)) return "InvalidTarget";
                    from.doors.Remove(here.id);
                    run.sealedFrom=from.id;
                    run.hasSample=true;
                    s.phase=Phase.Return;
                    events.Add("已取得"+run.specialName+"，来门封闭，请返回院门");
                }
                return null;
            }
            if (!here.doors.Contains(c.target)) return "InvalidTarget";
            if (!c.confirmed && Survivors(s).Any(m=>m.infected && m.infection>=95)) return "ConfirmationRequired";
            var next=run.rooms.Find(r=>r.id==c.target);
            here.relics.Clear();
            run.previous=here.id;
            run.position=next.id;
            if (next.hidden || next.locked) return "InvalidTarget";
            if (!next.visited)
            {
                next.visited=true;
                run.depth++;
                if(!run.fixedFixture) Layout.Visit(next,run.depth);
            }
            events.Add("进入"+next.label);
            bool turning=false;
            foreach(var m in Survivors(s).Where(x=>x.infected))
            {
                m.infection=Math.Min(100,m.infection+5);
                if(m.infection<100) continue;
                events.Add(m.job+"尸变");
                turning=true;
            }
            if (!next.cleared || turning)
            {
                var enemies=new bool[next.cleared ? 0 : next.enemies];
                if (enemies.Length==4)
                {
                    enemies[0]=true;
                    enemies[1]=next.id=="hall";
                }
                if(run.fixedFixture) Battle.Begin(s,enemies);
                else
                {
                    var names=Enumerable.Repeat("普通丧尸",enemies.Length).ToArray();
                    if(names.Length>=3) names[2]="喷吐者";
                    if(names.Length==4) names[0]="撕咬者";
                    if(names.Length>0 && next.giant) names[0]="巨型丧尸";
                    if(next.legacySlot>0 && names.Length>=next.legacySlot) names[next.legacySlot-1]="尸变"+next.legacyJob;
                    Battle.Start(s,names,next.enhanced);
                }
                if(s.phase==Phase.Failed) Losses(s);
            }
            else Arrive(s,events);
            return null;
        }
        static void AfterBattle(SaveGame s,List<string> events)
        {
            if (s.phase==Phase.Failed) return;
            var run=s.activeRun;
            var here=run.rooms.Find(r=>r.id==run.position);
            if (here.enemies>0 && !here.lootChecked)
            {
                here.lootChecked=true;
                if(run.Roll(100)<25)
                {
                    switch(run.Roll(3))
                    {
                        case 0: run.food++; events.Add("食物 +1"); break;
                        case 1: run.ammo++; events.Add("弹药 +1"); break;
                        default: run.bandages++; events.Add("绷带 +1"); break;
                    }
                }
            }
            Arrive(s,events);
        }
        static void Arrive(SaveGame s,List<string> events)
        {
            var run=s.activeRun;
            if(run.position=="gate") Settle(s,events,false);
            else if(run.position=="lab" && run.IsCourier && !run.abandoned && !run.orderClosed)
            {
                run.CloseOrder();
                events.Add(run.deliveryText);
                var lab=run.rooms.Find(r=>r.id=="lab");
                var from=run.rooms.Find(r=>r.id==run.previous);
                if(from!=null && lab.doors.Remove(from.id))
                {
                    run.sealedFrom=from.id;
                    from.doors.Remove(lab.id);
                }
                s.phase=Phase.Return;
            }
        }
        static void Settle(SaveGame s,List<string> events,bool failed,bool gmReturn=false)
        {
            var run=s.activeRun;
            if (s.settled.Contains(run.id)) throw new InvalidOperationException("Duplicate settlement");
            var camp=s.camp;
            var survivors=Survivors(s).ToArray();
            bool delivered=!failed && !gmReturn && !run.abandoned && (run.IsCourier?run.fullDelivery:run.hasSample) && survivors.Length>0;
            if (delivered)
            {
                camp.points++;
                if(run.area=="control") camp.controlWins++;
                else camp.hospitalWins++;
                if(Devices.ContainsKey(run.mission) && !camp.devices.Contains(run.mission)) camp.devices.Add(run.mission);
                if(camp.recruitUpgraded) camp.candidate=((Job)run.Roll(4)).ToString();
            }
            if (!failed && !gmReturn)
            {
                camp.equipment.AddRange(run.carried);
                camp.food+=run.food;
                camp.ammo+=run.ammo;
                camp.bandages+=run.bandages-run.issuedBandages;
            }
            if (!failed)
            {
                foreach(var m in survivors)
                {
                    if(delivered)
                    {
                        m.experience++;
                        if(m.level<6) { m.level++;m.maxHp+=5; }
                    }
                    m.hp=m.maxHp;
                    m.guard=m.maxGuard;
                    m.infection=0;
                    m.infected=false;
                }
            }
            s.lastReceipt=failed ? "全队覆没，随身物资遗失" :
                gmReturn ? $"GM 返营　{survivors.Length} 人回营，随身物资已丢弃，无奖励" :
                (run.IsCourier ? (string.IsNullOrEmpty(run.deliveryText)?"未到交付点":run.deliveryText)+(delivered?"，建设点 +1":"，未完成") :
                delivered ? run.specialName+"已交付，建设点 +1" : "任务未完成，无任务奖励")+$"　{survivors.Length} 人回营，已治疗";
            events.Add(s.lastReceipt);
            s.settled.Add(run.id);
            s.receipts.Add(new Receipt {id=run.id,message=s.lastReceipt,delivered=delivered,returned=!failed,
                points=camp.points,wins=run.area=="control"?camp.controlWins:camp.hospitalWins,food=camp.food,ammo=camp.ammo,bandages=camp.bandages,
                survivors=survivors.Select(m=>m.id).ToList(),equipment=camp.equipment.ToList()});
            camp.roster.RemoveAll(m=>m.hp<=0 || m.hostile);
            while(s.fixedFixture && camp.roster.Count<4)
            {
                var recruits=Rules.FirstTeam(s.campaignId+"-N"+ ++camp.recruits);
                var recruit=recruits.FirstOrDefault(r=>camp.roster.All(m=>m.job!=r.job)) ?? recruits[0];
                recruit.equipment.Add(recruit.Nameplate);
                camp.roster.Add(recruit);
            }
            for(int i=0;i<camp.roster.Count;i++) camp.roster[i].slot=i<4?i+1:0;
            s.activeRun=null;
            s.phase=Phase.Camp;
        }
    }
}









