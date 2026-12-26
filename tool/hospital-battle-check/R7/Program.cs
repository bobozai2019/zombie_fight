using Expedition.Hospital;
using static Expedition.Hospital.HospitalRules;
        static void Collect(HospitalCampaign g)
        {
            if(!g.SafeToInspect)return;
            foreach(var point in g.PointsAt(g.trip.at).ToArray()){
                g.Inspect(point.id);
                if(point.Reward)g.Claim(point.id);
            }
        }
if (args.Contains("skills"))
{
    Console.WriteLine("职业,技能,条件,面板,参照,比例,命中,暴击,暴伤,无甲期望伤害,20血首击击杀率,代价或用途");
    for(int j=0;j<4;j++)
    for(int k=0;k<SkillCount(j);k++)
    {
        var skill=Skill(j,k);
        var h=Impact.Chance(Attributes.Base(),Jobs[j].agility-Foes[2].agility,skill.mod);
        var basic=skill.reference?.name??"";
        bool direct=skill.Spread>0;
        double mean=0,kill=0;
        if(direct)
        {
            foreach(int delta in Enumerable.Range(-skill.Spread,2*skill.Spread+1))
            foreach(bool crit in new[]{false,true})
            {
                double chance=h.hit/100.0*(crit?h.critical:100-h.critical)/100/(2*skill.Spread+1);
                int amount=((skill.power+delta)*(crit?h.multiplier:100)+50)/100;
                mean+=amount*chance;
                if(amount>=20)kill+=chance;
            }
        }
        string restriction=skill.FreeOnly?"自由":skill.BoundOnly?"缠斗":"通用";
        string stats=direct?$"{h.hit}%,{h.critical}%,{h.multiplier}%,{mean:F2},{kill:P2}":",,,,";
        Console.WriteLine($"{(Expedition.Job)j},{skill.name},{restriction},{skill.Value},{basic},{skill.percent}%,{stats},{skill.tip} 冷却{skill.cooldown}");
    }
    return;
}
if (args.Contains("journey"))
{
    Console.WriteLine("地图,阵容,通关,成功撤回,平均掉血,尸变总数");
    foreach (bool hard in new[]{false,true})
    foreach (int replace in new[]{0,2,3,4,-1})
    {
        int won=0,escaped=0,loss=0,turned=0;
        for(int seed=1;seed<=100;seed++)
        {
            var g=HospitalCampaign.Fresh();
            if(replace>0)g.Assign(replace-1,5);
            g.hard=hard;g.Depart(hard?7:5);
            foreach(int room in hard?new[]{1,2,3,4,11,5,12,6,7,8,1,0}:new[]{1,2,3,4,16,5,17,6,7,8,9,10,11,0})
            {
                foreach(var person in g.Living.Where(g.Risk).ToArray())g.Use(person.id,false);
                g.trip.sites[room].fight.seed=seed+room*100;
                if(replace<0&&hard&&g.Ally(g.trip.patient) is Person patient){
                    while(patient.inf>35&&g.CanDose(patient))g.Use(patient.id,false);
                    if(g.CanWrap(patient))g.Use(patient.id,true);
                }
                if(!g.Travel(room,true))throw new InvalidOperationException(g.message);
                int moves=0;
                while(g.state==ScreenState.Combat)
                {
                    if(++moves>200)throw new InvalidOperationException("未能结束");
                    if(g.Battle.window){g.StunDecision(false);continue;}
                    var u=g.Current;
                    int k=new[]{8,0,1,3}.First(i=>g.Blocked(i)==""&&Skill(u.job,i).type is "hit" or "aim" or "close" or "pistol");
                    var target=g.Targets(k).OrderBy(id=>g.Enemy(id).hp).First();
                    if(replace<0&&hard&&g.Ally(g.trip.patient) is Person ward){
                        var next=g.Battle.foes.FirstOrDefault(e=>e.aim.targets.Contains(ward.id)&&e.stun==0);
                        if(u.job==2&&ward.hp<=ward.max-12&&g.Targets(2).Contains(ward.id)){
                            k=2;target=ward.id;
                        }else if(u.job==2&&ward.hp<ward.max-6&&g.Targets(1).Contains(ward.id)){
                            k=1;target=ward.id;
                        }else if(next!=null&&u.job<2&&g.Targets(1+u.job).Contains(next.id)){
                            k=1+u.job;target=next.id;
                        }else if(next!=null&&g.Targets(k).Contains(next.id))target=next.id;
                    }
                    if(!g.Act(k,target))throw new InvalidOperationException(g.message);
                }
                if(g.state==ScreenState.Report)break;
                Collect(g);
            }
            g.ReturnHome();
            if(g.success)won++;
            if(g.returned)escaped++;
            loss+=g.trip.damage;turned+=g.trip.party.Count(p=>p.turned);
        }
        Console.WriteLine($"{(hard?"隔离":"医院")},{(replace<0?"原队照护":replace==0?"原队":"战士替"+(Expedition.Job)(replace-1))},{won},{escaped},{loss/100.0},{turned}");
    }
    return;
}
if (args.Contains("two"))
{
    Console.WriteLine("场景,选招,清场,均伤,均掉血,自动释放,被抓,战终未释放,透支跳过");
    foreach (var situation in new[] { "立即出手", "安全目标", "队友护卫", "一击清场" })
        foreach (var kind in new[] { "普通", "蓄力", "透支" })
        {
            int clear = 0, total = 0, hp = 0, released = 0, bound = 0, skip = 0;
            for (int seed = 1; seed <= 300; seed++)
            {
                var g = HospitalCampaign.Fresh(); g.Depart(5); g.trip.sites[1].mobs = "1"; g.trip.sites[1].fight.seed = seed; g.Travel(1);
                var f = g.Battle; var e = f.foes[0]; var actor = g.Ally(2);
                int start = e.hp = situation == "一击清场" ? 12 : 26;
                f.order = new() { 2, 1, e.id, 4, 3 };
                e.aim.targets = new() { situation == "安全目标" ? 1 : 2 }; e.aim.damage = 6;
                int choice = kind == "普通" ? 0 : kind == "蓄力" ? 9 : 10;
                if (!g.Act(choice, e.id)) throw new Exception();
                while (g.state == ScreenState.Combat && f.round <= 2)
                {
                    var u = g.Current;
                    if (u == actor)
                    {
                        if (kind == "蓄力" && g.Opponent(2) != null) bound++;
                        if (g.Blocked(0) == "") g.Act(0, e.id); else g.Act(8, e.id);
                    }
                    else if (situation == "队友护卫" && u.id == 1 && f.round == 1) { g.Guard(u).guard = 6; g.Act(4, 2); }
                    else g.Act(4, u.id);
                }
                if (e.hp == 0) clear++;
                if (g.history.Any(r => r.Contains("蓄力强攻"))) released++;
                if (g.history.Any(r => r.Contains("透支，跳过本轮"))) skip++;
                total += start - e.hp; hp += g.trip.damage;
            }
            Console.WriteLine($"{situation},{kind},{clear},{total / 300.0:F2},{hp / 300.0:F2},{released},{bound},{(kind == "蓄力" ? 300 - released - bound : 0)},{skip}");
        }

    return;
}
Console.WriteLine("场景,策略,清场,撤回院门,平均轮,有效伤害,掉血,新增感染,尸变人数,透支跳过,蓄力释放,准备,透支清场,透支次数,目标失效,被抓打断,其他未释放");
foreach (bool boss in new[] { false, true }) foreach (string style in new[] { "抢杀", "多人护卫", "持续伤害", "缠斗", "控制", "蓄力", "分散蓄力", "透支" })
{
    int win = 0, returned = 0, rounds = 0, dmg = 0, hp = 0, inf = 0, turned = 0, skip = 0, charge = 0, used = 0, free = 0, over = 0, invalid = 0, caught = 0;
    for (int seed = 1; seed <= 100; seed++)
    {
        var g = HospitalCampaign.Fresh();
        if (boss) { g = HospitalCampaign.Example(9); g.Battle.seed = seed; }
        else { g.Depart(5); g.trip.sites[1].mobs = "012"; g.trip.sites[1].fight.seed = seed; g.Travel(1); }
        var f = g.Battle; var foes = f.foes.ToArray(); int start = foes.Sum(x => x.hp);
        var pending = new HashSet<int>();
        for (int i = 0; g.state == ScreenState.Combat && i < 120; i++)
        {
            if (f.window) { g.StunDecision(false); continue; }
            var u = g.Current; int j = u.job, s = SpecialStart(j);
            int k = new[] { 8, 0, 1, 3 }.First(z => g.Blocked(z) == "" && Skill(j, z).type is "hit" or "aim" or "close" or "pistol");
            int special = style switch { "持续伤害" when j == 1 => 1, "缠斗" when j == 0 => 2, "控制" when j < 2 => j + 1, "蓄力" or "分散蓄力" => s, "透支" => s + 1, _ => -1 };
            if (special >= 0 && g.Blocked(special) == "") k = special;
            var target = g.Targets(k).OrderBy(id => g.Enemy(id).hp).First();
            if (style == "分散蓄力" && k == s)
                target = g.Targets(k).OrderBy(id => g.Crew.Count(v => g.Status(v.id).releaseAt > 0 && g.Status(v.id).locked == id))
                    .ThenByDescending(id => g.Enemy(id).hp).First();
            if (style == "多人护卫" && j is 0 or 1 && g.Ally(3) != null && f.round == 1) { k = 4; target = 3; }
            if (k == s) used++;
            if (k == s + 1) { over++; pending.Add(u.id); }
            var previous = g.history.FirstOrDefault();
            if (!g.Act(k, target)) throw new Exception();
            foreach (var row in g.history.TakeWhile(x => !ReferenceEquals(x, previous)))
            {
                if (row.Contains("透支，跳过本轮")) { skip++; pending.Remove(g.trip.party.First(x => row.StartsWith(x.name + " ")).id); }
                if (row.Contains("蓄力强攻")) charge++;
                if (row.Contains("目标失效，蓄力中断")) invalid++;
                if (row.Contains("仍被缠住，蓄力中断")) caught++;
            }
        }
        rounds += f.round; dmg += start - foes.Sum(x => x.hp); hp += g.trip.damage; inf += g.trip.party.Sum(x => x.inf); turned += g.trip.party.Count(x => x.turned);
        if (g.state == ScreenState.Map)
        {
            win++; free += pending.Count; Collect(g); g.Travel(0, true); g.ReturnHome(); if (g.returned) returned++;
        }
    }
    Console.WriteLine($"{(boss ? "巨尸" : "普通")},{style},{win},{returned},{rounds / 100.0},{dmg / 100.0},{hp / 100.0},{inf / 100.0},{turned},{skip},{charge},{used},{free},{over},{invalid},{caught},{used - charge - invalid - caught}");
}

