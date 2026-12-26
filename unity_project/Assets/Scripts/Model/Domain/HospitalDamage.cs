using System;
using System.Linq;


namespace Expedition.Hospital
{
    [Serializable] public sealed class Attributes
    {
        internal Attributes Detached()
        {
            var copy=(Attributes)MemberwiseClone();
            return copy;
        }
        public int hit, critical, multiplier, power, agility, speed, capacity, parry, vitality, pierce, healing, received, resistance;
        public static Attributes Base()=>new Attributes{hit=90,critical=10,multiplier=150};
    }

    [Serializable] public sealed class Effects
    {
        internal Effects Detached()
        {
            var copy=(Effects)MemberwiseClone();
            copy.boost=boost?.Detached();
            return copy;
        }
        public int poison, bleed, slow, sluggish, stun, skipAt, releaseAt, locked, prepared;
        public int expires, charges, lockedSpeed, speedRound;
        public Attributes boost=new();
        public bool Apply(string kind,int resistance,int sample)
        {
            if(sample<Math.Clamp(resistance,0,100))return false;
            switch(kind){
                case "中毒": poison=Math.Max(3,poison);break;
                case "流血": bleed=Math.Max(2,bleed);break;
                case "迟缓": sluggish=1;break;
                case "减速": slow=1;break;
                default:return false;
            }
            return true;
        }
        public int Tick(){
            int amount=0;
            if(poison>0){poison--;amount+=2;}
            if(bleed>0){bleed--;amount+=3;}
            return amount;
        }
        public string Label=> (poison>0?" 毒"+poison:"")+(bleed>0?" 血"+bleed:"")+
            (sluggish>0?" 迟缓":"")+(slow>0?" 减速":"")+(skipAt>0?" 跳"+skipAt:"")+
            (releaseAt>0?" 蓄"+releaseAt:"")+(stun>0?" 晕":"")+(expires>0?" 强化":"");
    }

    public sealed class Impact
    {
        public sealed class Share
        {
            public int armor,hp,spent,portion,loss,infection;
            public Share(int armor,int hp){this.armor=armor;this.hp=hp;}
        }
        public int hit,critical,multiplier,power;
        public bool missed,crit;
        public string Odds=>$"命中{hit}% 暴击{critical}% ×{multiplier/100f:0.00}";
        public static Impact Chance(Attributes stats,int difference,Attributes mod,bool dodge=false)
            =>new Impact{hit=Math.Clamp(stats.hit+mod.hit+2*difference-(dodge?50:0),0,100),
                critical=Math.Clamp(stats.critical+mod.critical,0,100),multiplier=Math.Clamp(stats.multiplier+mod.multiplier,100,500)};
        public void Resolve(int raw,int infection,Share[] participants,Func<int> sample,int pierce=0)
        {
            missed=sample()>=hit;
            if(missed)return;
            crit=sample()<critical;
            power=(Math.Max(0,raw)*(crit?multiplier:100)+50)/100;
            if(power==0)return;
            int left=power;
            int bypass=Math.Clamp(pierce,0,power);
            foreach(var p in participants){
                p.spent=Math.Min(left-bypass,Math.Max(0,p.armor));
                left-=p.spent;
            }
            for(int i=0;i<participants.Length;i++){
                var p=participants[i];
                p.portion=left/participants.Length+(i<left%participants.Length?1:0);
                p.loss=Math.Min(p.hp,p.portion);
                p.infection=infection*p.loss/power;
            }
            int total=(2*infection*participants.Sum(p=>p.loss)+power)/(2*power);
            foreach(var p in participants.OrderByDescending(p=>infection*p.loss%power).Take(total-participants.Sum(p=>p.infection)))
                p.infection++;
            foreach(var p in participants)if(p.hp<=p.loss)p.infection=0;
        }
    }
}
