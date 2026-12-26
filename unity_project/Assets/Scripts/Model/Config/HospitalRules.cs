using System.Linq;
namespace Expedition.Hospital
{
    public enum Benefit { None, Tools, Aid, Recon, Supplies, Radio, Bandages, Care }
    public sealed class Location
    {
        public readonly string title, mobs, survivor;
        public readonly int x,y,bandages,doses,job,infection;
        public readonly bool injured;
        public readonly Benefit reward;
        public Location(string name,int col,int row,string enemies,int loot,int medicine,
            string person="",int role=0,int inf=0,bool wound=false,Benefit bonus=Benefit.None)
        {
            title=name;x=col;y=row;mobs=enemies;bandages=loot;doses=medicine;
            survivor=person;job=role;infection=inf;injured=wound;reward=bonus;
        }
    }

    public enum SkillEffect { Damage, StunSurvivor }
    public enum SkillTarget { Enemy, EnemyAndWeakest }

    // Slot 2 of job 1 remains the persisted cooldown index.
    public sealed class SkillPlan
    {
        public const string FlashId = "demolition.flash";
        public readonly string Id;
        public readonly int BonusLevel;
        public readonly SkillTarget Target;
        public readonly System.Collections.Generic.IReadOnlyList<SkillEffect> Effects;

        public SkillPlan(string id, int level, SkillTarget target, params SkillEffect[] effects)
        {
            if (id != FlashId || level < 1 || level > 6 || target != SkillTarget.EnemyAndWeakest ||
                effects == null || !effects.SequenceEqual(new[] { SkillEffect.Damage, SkillEffect.StunSurvivor }))
                throw new System.ArgumentException("Invalid skill reference, target or effect order", nameof(id));
            Id = id;
            BonusLevel = level;
            Target = target;
            Effects = System.Array.AsReadOnly((SkillEffect[])effects.Clone());
        }

        public bool Bonus(int level) => Target == SkillTarget.EnemyAndWeakest && level >= BonusLevel;
    }

    public sealed class Technique
    {
        public readonly string name,type,tip;
        public readonly SkillPlan Plan;
        public readonly int power,cooldown;
        public readonly Attributes mod=new();
        public readonly Technique reference;
        public readonly int percent=100;
        public Technique(Technique basic,int percent,bool charge)
            :this(HospitalRules.BasicOwner(basic),basic,percent,charge){}
        public Technique(int job,Technique basic,int percent,bool charge)
        {
            if(job<0||HospitalRules.BasicOwner(basic)!=job)
                throw new System.ArgumentException("参照必须是本职业的普通单体攻击",nameof(basic));
            if(percent<=0||(charge?percent<=200:percent>=150))
                throw new System.ArgumentException("跨轮倍率无效",nameof(percent));
            reference=basic;this.percent=percent;
            name=charge?"蓄力强攻":"透支强攻";type=charge?"charge":"over";
            tip=charge?"下轮":"下轮跳过";FreeOnly=true;
            power=(basic.power*percent+50)/100;
        }
        public int Spread=>type is "mark" or "heal" or "first" or "block" or "dodge"?0:HospitalRules.AttackSpread(power);
        public string Value=>Spread>0?$"{power-Spread}–{power+Spread}":power>0?power.ToString():"";
        public readonly bool FreeOnly;
        public bool BoundOnly=>type is "close" or "push";
        public Technique(string n,int p,int cd,string kind,string help,bool freeOnly=false,SkillPlan plan=null)
        {
            if (plan != null && (kind != "stun" || !freeOnly || p <= 0 || cd < 0))
                throw new System.ArgumentException("Invalid damage, cooldown or condition", nameof(plan));
            Plan = plan;
            name=n;power=p;cooldown=cd;type=kind;tip=help;FreeOnly=freeOnly;
            if(kind=="aim"){mod.hit=5;mod.critical=5;mod.multiplier=20;}
            if(kind=="pierce")mod.pierce=100;
            if(kind=="blast")mod.hit=-5;}
    }

    // GD-001–005 v2.0. Stable index numbers are also the save file's room identifiers.
    public static class HospitalRules
    {
        public static bool ValidRate(int rate) => rate >= 1 && rate <= 98;
        public static int AttackSpread(int power)=>power<=0?0:System.Math.Max(1,power/6);
        public const int Objective=5, Standard=5, Isolation=7, Bottles=5, Dose=10, Decon=25;
        public static readonly (int hp,int guard,int speed,int agility,string veteran)[] Jobs={
            (100,12,5,4,"首轮招架额外加甲 3"),
            (85,9,6,6,"首次震撼可多选一只"),
            (65,8,7,7,"首次治疗额外恢复 4 点护甲"),
            (70,7,9,9,"首次标记削弱下一击 4 点"),
        };
        public static readonly (string name,int hp,int speed,int agility,string move,int damage,int infection,int cd)[] Foes={
            ("普通尸",22,4,4,"抓挠",9,6,0),
            ("撕咬者",26,7,7,"撕咬",10,22,1),
            ("喷吐者",20,5,5,"喷吐",10,14,1),
            ("尸变战士",36,5,4,"护卫",0,0,1),
            ("尸变爆破手",28,5,5,"引爆",12,16,0),
            ("尸变护士",24,6,6,"治疗",0,0,1),
            ("尸变狙击手",22,8,8,"扑击",14,12,2),
        };
        static readonly Technique[] Skills={
            new("挥砍",14,0,"hit","近战",true),
            new("盾击",8,2,"stun","眩晕"),
            new("盾压",10,0,"pin","牵制自由敌人",true),
            new("短点射",10,0,"hit","射击",true),
            new("破片弹",9,2,"blast","再炸最低血敌",true),
            new("震撼弹",5,3,"stun","眩晕",true,
                new SkillPlan(SkillPlan.FlashId, 4, SkillTarget.EnemyAndWeakest,
                    SkillEffect.Damage, SkillEffect.StunSurvivor)),
            new("手枪射击",8,0,"pistol","射击"),
            new("包扎",12,1,"heal","治疗止血",true),
            new("急救",20,0,"first","解毒一次",true),
            new("精准射击",18,1,"aim","射击",true),
            new("侧臂射击",10,0,"hit","射击"),
            new("弱点标记",6,2,"mark","下次命中加伤",true),
            new("应急射击",5,0,"hit","单手"),
            new("招架",0,0,"block","自己加甲或护卫"),
            new("躲闪",0,0,"dodge","下次受击"),
            new("推开射击",5,0,"push","脱身并免抓"),
            new("贴身反击",12,0,"close","自己的对手"),
            new("断颈钳",18,0,"close","自己的对手"),
            new("解围射击",6,0,"cut","解缠不接击",true),
            new("破甲射击",12,0,"pierce","穿透护甲",true),
        };
        static readonly Technique[] Rescue=new[]{10,7,5,10}.Select(n=>new Technique("援击",n,0,"swap","接下接触攻击",true)).ToArray();
        static readonly Technique[] Basics={Skills[0],Skills[3],Skills[6],Skills[10]};
        // Validate against the original three skills per job, independently of the special loadout.
        internal static int BasicOwner(Technique skill){
            if(skill==null||skill.power<=0||skill.reference!=null||skill.type is not ("hit" or "pistol"))return -1;
            int slot=System.Array.IndexOf(Skills,skill);
            return slot>=0&&slot<Jobs.Length*3?slot/3:-1;
        }
        static readonly Technique[] Charges=Basics.Select((s,job)=>new Technique(job,s,220,true)).ToArray();
        static readonly Technique[] Overs=Basics.Select((s,job)=>new Technique(job,s,140,false)).ToArray();
        public static int SpecialStart(int job)=>job>=2?10:9;
        public static int SkillCount(int job)=>SpecialStart(job)+2;
        public static Technique Skill(int job,int i)=>i switch{
            <3=>Skills[3*job+i],<6=>Skills[9+i],6=>Rescue[job],7=>Skills[15],
            8=>Skills[job==0?17:16],9 when job>=2=>Skills[16+job],
            _ when i==SpecialStart(job)=>Charges[job],
            _ when i==SpecialStart(job)+1=>Overs[job],
            _=>throw new System.ArgumentOutOfRangeException(nameof(i))
        };
        public static readonly string[] Rewards={"无","开放维修间、备件库","开放观察室、急救站",
            "显示各房间敌人数量与种类","标出剩余物资","标出求救者位置、职业和感染","立即获得 2 卷绷带","全队恢复 12 生命"};
        public static readonly Location[] Normal={
            new("院门",0,1,"",0,0),
            new("北走道",1,1,"00",0,0),
            new("门诊室",2,1,"",1,0,"小夏",1,35,true,Benefit.Tools),
            new("候诊厅",3,1,"",0,0),
            new("留观室",4,1,"012",1,0),
            new("检验科",5,2,"1022",1,0),
            new("冷库",4,3,"",0,1,"温遥",3,84,true,Benefit.Radio),
            new("南走道",3,3,"002",2,0,"唐桥",0,0,false,Benefit.Recon),
            new("配电室",2,3,"",1,0),
            new("西走道",1,3,"01",2,0),
            new("仓库",0,3,"",0,0,"许墨",2,55,false,Benefit.Supplies),
            new("急诊廊",0,2,"",0,0),
            new("连廊",2,2,"10",0,0),
            new("药房",1,0,"",2,1),
            new("护士站",3,0,"00",0,0,"叶宁",2,0,false,Benefit.Bandages),
            new("器械室",2,0,"1122",3,0,"周齐",3,68,true,Benefit.Aid),
            new("北检验科",5,1,"",0,0),
            new("南检验科",5,3,"",0,0),
            new("维修间",3,2,"01",1,0),
            new("备件库",4,2,"",3,0),
            new("观察室",4,0,"002",1,0),
            new("急救站",5,0,"",1,0),
        };
        public static readonly Location[] Hard={
            new("院门",0,1,"",0,0,"温遥",3,64,true,Benefit.None),
            new("分诊厅",1,1,"012",0,0,"唐桥",0,0,false,Benefit.Recon),
            new("清创室",1,0,"",1,0),
            new("隔离廊",2,0,"1122",1,0,"小夏",1,78,true,Benefit.Tools),
            new("手术室",3,0,"1142",2,0),
            new("检验科",4,1,"1462",1,0,"叶宁",2,90,true,Benefit.Bandages),
            new("消洗间",3,2,"",1,0),
            new("输液厅",2,2,"1166",2,0,"周齐",3,78,true,Benefit.Aid),
            new("担架间",1,2,"",0,0,"吴禾",2,0,false,Benefit.Care),
            new("药房",0,0,"",2,1),
            new("冷库",3,3,"",0,1),
            new("北检验科",4,0,"",0,0),
            new("南检验科",4,2,"",0,0),
            new("维修间",2,1,"012",1,0),
            new("备件库",3,1,"",3,0),
            new("观察室",2,3,"102",1,0),
            new("急救站",1,3,"",1,0),
        };
        public static readonly (int,int)[] HospitalDoors={
            (0,1),(1,2),(2,3),(3,4),(4,16),(16,5),(5,17),(17,6),(6,7),(7,8),(8,9),(9,10),(10,11),(11,0),
            (1,13),(3,14),(2,12),(12,8)
        };
        public static readonly (int,int)[] IsolationDoors={
            (0,1),(1,2),(2,3),(3,4),(4,11),(11,5),(5,12),(12,6),(6,7),(7,8),(8,1),(2,9),(6,10)
        };
    }
}
