using System;
using System.Collections.Generic;
using System.Linq;

namespace Expedition
{
    [Serializable] public class Freight
    {
        internal Freight Detached()
        {
            var copy=(Freight)MemberwiseClone();
            return copy;
        }
        public string runId,item,rewardItem;
        public int needed,issued,remaining,fullReward;
        public Allocation Allocate(int found,int owned)
        {
            if(needed<=0 || remaining<0 || fullReward<0 || found<0 || owned<0)
                throw new ArgumentException("货单数量异常");
            int entrusted=Math.Min(needed,remaining);
            int loot=Math.Min(needed-entrusted,found);
            int own=Math.Min(needed-entrusted-loot,owned);
            int total=entrusted+loot+own;
            return new Allocation{contract=entrusted,found=loot,owned=own,missing=needed-total,
                reward=(int)((long)fullReward*total/needed)};
        }
    }
    [Serializable] public class Allocation
    {
        public int contract,found,owned,missing,reward;
        public int Delivered=>contract+found+owned;
    }
    public partial class Run
    {
        public bool orderClosed,fullDelivery;
        public string specialName,deliveryText,calibrated;
        public List<Freight> freight=new();
        public int ownBandages,issuedBandages,ownFood,ownAmmo;
        public int Total(string item)=>(freight?.FirstOrDefault(f=>f.item==item)?.remaining??0)+
            (item=="food"?food:item=="ammo"?ammo:item=="bandage"?bandages:0);
        public bool Consume(string item)
        {
            if(item!="food" && item!="ammo") return false;
            var line=freight.FirstOrDefault(f=>f.item==item);
            if(line!=null && line.remaining>0) {line.remaining--;return true;}
            if(item=="food" && food>0) {if(food==ownFood) ownFood--;food--;return true;}
            if(item=="ammo" && ammo>0) {if(ammo==ownAmmo) ownAmmo--;ammo--;return true;}
            return false;
        }
        Allocation Allocate(Freight line)=>line.item switch {
            "food"=>line.Allocate(food-ownFood,ownFood),
            "ammo"=>line.Allocate(ammo-ownAmmo,ownAmmo),
            "bandage"=>line.Allocate(FoundBandages,ownBandages),
            _=>throw new ArgumentException(line.item)
        };
        public bool IsCourier=>mission is "escort" or "mixed" or "special" or "freight";
        public bool NeedsItem=>mission is "mixed" or "special";
        public int contractBandages=>freight?.FirstOrDefault(f=>f.item=="bandage")?.remaining??0;
        public int FoundBandages=>bandages-ownBandages-issuedBandages;
        public string PreviewDelivery()
        {
            if(orderClosed || abandoned) return deliveryText;
            if(!IsCourier) return hasSample?"已取得"+specialName+"，请返回院门":"在检验科搜索"+specialName;
            if(NeedsItem && !hasSample) return "缺少"+specialName+"，交付不足，保留自有物资，食物 +0";
            if(mission=="special") return specialName+"齐备，食物 +12";
            return string.Join("\n",freight.Select(line=>{
                var a=Allocate(line);
                string name=line.item=="bandage"?"绷带":line.item=="ammo"?"弹药":"食物";
                return $"{name} {a.Delivered}/{line.needed}　委托 {a.contract} + 搜获 {a.found} + 自带 {a.owned}　缺 {a.missing}　食物 +{a.reward}";
            }));
        }
        public bool UseBandage()
        {
            if(contractBandages>0) {freight.Single(f=>f.item=="bandage").remaining--;return true;}
            if(bandages<=0) return false;
            if(issuedBandages>0) issuedBandages--;
            else if(FoundBandages==0) ownBandages--;
            bandages--;
            return true;
        }
        public void CloseOrder()
        {
            if(!IsCourier || orderClosed || abandoned) return;
            deliveryText=PreviewDelivery();
            if(!NeedsItem || hasSample)
            {
                fullDelivery=true;
                if(mission=="special") food+=12;
                else
                {
                    int reward=0;
                    foreach(var line in freight)
                    {
                        var a=Allocate(line);
                        int personal=a.found+a.owned;
                        if(line.item=="food"){food-=personal;ownFood-=a.owned;}
                        else if(line.item=="ammo"){ammo-=personal;ownAmmo-=a.owned;}
                        else {bandages-=personal;ownBandages-=a.owned;}
                        reward+=a.reward;
                        fullDelivery &= a.missing==0;
                    }
                    food+=reward;
                }
            }
            hasSample=false;
            foreach(var line in freight) line.remaining=0;
            orderClosed=true;
        }
        public void CancelOrder()
        {
            abandoned=true;
            hasSample=false;
            foreach(var f in freight) f.remaining=0;
            deliveryText="任务已放弃，请返回院门";
        }
    }
    public partial class Session
    {
        public static readonly Dictionary<string,string> Devices=new(){
            {"dorm","折叠铺位"},{"lab","检测设备"},{"workshop","校准工具"},{"transport","路况电台"}
        };
        static string AssignOrder(SaveGame s,Command c)
        {
            var camp=s.camp;
            var run=s.activeRun;
            run.mission=string.IsNullOrEmpty(c.mission)?"sample":c.mission;
            run.specialName="医疗样本";
            run.ownBandages=c.bandages;
            run.ownFood=c.food;
            run.ownAmmo=c.ammo;
            if(run.IsCourier)
            {
                run.specialName=run.NeedsItem?"密封检材":"";
                if(run.mission!="special")
                    foreach(var item in run.mission=="freight"?new[]{"bandage","food","ammo"}:new[]{"bandage"})
                        run.freight.Add(new Freight {runId=run.id,item=item,needed=5,issued=5,remaining=5,
                        rewardItem="food",fullReward=12});
            }
            else if(run.mission!="sample")
            {
                if(!Devices.TryGetValue(run.mission,out var name) || !camp.ProjectsOpen ||
                    camp.devices.Contains(run.mission)) return "InvalidTarget";
                run.specialName=name;
            }
            if(!string.IsNullOrEmpty(c.actorId))
            {
                if(!camp.projects.Contains("workshop") || !run.squad.Contains(c.actorId)) return "InvalidTarget";
                run.calibrated=c.actorId;
            }
            if(c.extraBandage)
            {
                if(!camp.projects.Contains("lab")) return "InvalidTarget";
                run.issuedBandages=1;
                run.bandages++;
            }
            return null;
        }
        static string BuildProject(Camp camp,string id,List<string> events)
        {
            if(string.IsNullOrEmpty(id) || !camp.ProjectsOpen || !Devices.ContainsKey(id) ||
                !camp.devices.Contains(id) || camp.projects.Contains(id)) return "InvalidTarget";
            if(camp.points<1) return "InsufficientStock";
            camp.points--;
            camp.projects.Add(id);
            events.Add("建设完成，建设点 -1");
            return null;
        }
    }
}


