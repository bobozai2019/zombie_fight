"""DD1 PvE research. Run python tool/dd1-monster-power.py [--check].
Reads only the two published research HTMLs and frozen squad IDs. No network or RNG.
Python 3.10+ and Node.js. All judgement calls in this file are modelling assumptions.
"""
from pathlib import Path
import json, math, re, sys, subprocess, statistics as st, collections, html
root=Path(__file__).resolve().parents[1]
docs=root/'docs/research'
def array(path,key):
    text=path.read_text(encoding='utf8')
    return json.JSONDecoder().raw_decode(text.split('const '+key+'=')[1].lstrip())[0]
D=array(docs/'暗黑地牢1怪物战斗因素与怪物表.html','D')
teams=array(docs/'暗黑地牢1敌队战力V4.html','input')
by={a['tid']:a for a in D}
ids={(a['tid'],k['id']) for a in D for k in a['skills']}
assert len(ids)==802==sum(len(a['skills']) for a in D)
assert len(by)==327 and len(set(a['id'] for a in D))==148
assert len({(a['id'],k['id']) for a in D for k in a['skills']})==376
assert all(len(a['stats'])==9 and None not in a['stats'] for a in D)
assert all(set(k)==set(D[0]['skills'][0]) for a in D for k in a['skills'])
def clamp(x,lo=0,hi=1): return min(hi,max(lo,x))
def prob(x): return clamp(x/100)
def hit(acc,d): return 1 if acc is None else clamp((acc-d+5)/100,.05)
def num(s,pattern,default=0):
    m=re.search(pattern,s)
    return float(m[1]) if m else default
def r(x): return round(x,5)
def cv(xs): return st.pstdev(xs)/st.mean(xs) if st.mean(xs)>0 else 0
def lv(a): return min(5,int(a['level'].split('/')[-1]))
# The central context and one-at-a-time perturbations. Avoid burying real monster differences.
variants={'标准':{},'抢杀':{'delay':-.27},'晚杀':{'delay':.27},'高抗':{'res':10},'低抗':{'res':-10},
          '暗光':{'dark':1},'标记联动':{'mark':.65},'抗压':{'stress':16},'攻坚':{'pierce':.25},
          '高闪':{'ev':8},'夜袭':{'surprise':.2},'偏好强招':{'smart':.32},'克制与燃烧':{'burn':.12,'bane':.08}}
class Context:
    def __init__(self,h,opts):
        self.h=h
        self.shot=5.5+1.5*h
        self.heal=4+h
        self.acc=85+5*h
        self.ev=5*h+opts.get('ev',0)
        self.res=20+10*h+opts.get('res',0)
        self.hp=[0,25.5,0,36,0,46.5][h]
        self.spd=[i+(h-1)/2 for i in (1,4,5,7)]
        self.stress=opts.get('stress',12)
        self.mark=opts.get('mark',.25)
        self.dark=opts.get('dark',0)
        self.opts=opts
def chance(text,c,pattern,default=100,crit=0):
    base=num(text,pattern,default)
    return (1-crit)*prob(base-c.res)+crit*prob(base+20-c.res)
def bonus_count(k):
    m=re.search(r'(\d+)% 追加(\d+)人',k['extra'])
    return float(m[1])*float(m[2])/100 if m else 0
def duration(n): return sum(.72**j for j in range(int(n)))
def split_fx(t):
    # Group stat bundles before their shared duration/probability. Commas in a bundle are ASCII.
    return [x for x in re.split('[。，]',t) if x]
def attrs(t,c,hero,contact,targets,crit):
    val=0
    for x in split_fx(t):
        selfside=x.startswith(('自身','【命中时】自身'))
        ally=x.startswith('友方')
        hostile=hero and not selfside and not ally
        if '反击（伤害' in x or '随机目标' in x: continue
        group=(contact if hostile else (1 if not hero else clamp(targets)*contact))
        if hostile: group*=targets
        if ally and not hero: group*=targets
        if '概率' in x or '减益基础率' in x:
            group*=chance(x,c,r'(?:减益概率 *|概率 *|减益基础率)(\d+)%',crit=crit) if hostile else prob(num(x,r'概率 *(\d+)%',100))
        dur=duration(num(x,r'×(\d+)回合',3))
        for key,sig,n in re.findall(r'(腐蚀技能触发率|眩晕技能成功率|使用时腐蚀持续时间|受到友方治疗|压力承受|压力|命中|伤害|暴击加成|暴击|速度|闪避|防御|[眩晕流血腐蚀疾病移动减益]+抗性) *([+-]) *(\d+(?:\.\d+)?)',x):
            if key=='压力' and not re.search(r'压力 *[+-]\d+%',x): continue
            if key=='伤害' and '对标记目标' in x: continue
            sign=1 if sig=='+' else -1
            # Positive means an increase in the burden on heroes.
            orient=(1 if key.startswith('压力') else -1) if hostile else 1
            coef={'命中':1.0,'闪避':1.0,'防御':1.0,'速度':6,'伤害':.9,'暴击':1.05,'暴击加成':1.05,'压力':.45,
                  '压力承受':.45,'受到友方治疗':.45,'腐蚀技能触发率':.4,'眩晕技能成功率':.55,'使用时腐蚀持续时间':.25}.get(key,.18)
            exposure=.25 if '对 血裔' in x else (.45 if 'HP低于' in x else 1)
            val+=orient*sign*float(n)/100*coef*group*dur*exposure*.60
    return val
def skill(a,k,c,first,reach):
    t=k['effect']; e=k['extra']; name=k['nm']; mid=a['id']; mode=k['mode']; hero=k['side']=='英雄方'
    tags=[]; ev=collections.defaultdict(float)
    n=len(k['to']) if mode=='群体' else 1+bonus_count(k)
    if mode=='预告位':
        n=1+bonus_count(a['skills'][0])
    if not hero:
        n=min(n,max(1,4-a['size'])) if k['side']=='怪物方' else 1
    N=min(n,4)
    def add(i,v,desc):
        ev[i]+=v
        tags.append(desc)
    acc=k['acc']; crit=prob((k['crit'] or 0)+(a['stealthCrit'] if a['hidden'] else 0)+2*c.dark)
    contact=hit(acc,c.ev) if hero else 1
    hitN=N*contact
    lo,hi=k['dmg']
    if mode=='反击':
        match=re.search(r'修正后 *(\d+)[–-](\d+)',e)
        if match:lo,hi=map(int,match.groups())
        elif lo is None: tags.append('独立数值缺失，直伤取下界')
    falls=re.findall(r'(\d+)[–-](\d+)',e)
    if '至4位' in e and len(falls)==4:
        lo,hi=[st.mean(map(int,arr)) for arr in zip(*falls)]
    fade=1
    if '依次降低' in e:
        percentages=list(map(int,re.findall(r'(\d+)%',e)))
        fade=1-sum(percentages[-3:])/400
    pmark=.75 if mid=='swine_prince' else c.mark
    if '解除标记' in t: pmark*=.85
    mod=1+num(t,r'对标记目标 伤害 \+(\d+)%')/100*pmark
    if name=='启示':
        # Assuming three protected heroes out of four in the prepared expedition.
        mod*=.25+.75*.1
    if hero and hi:
        base=((1-crit)*(lo+hi)/2+crit*1.5*hi)*fade*mod*(1+.12*c.dark)
        # Standardized 5% protection, small risk of a block, no excess above current life.
        hp=min(.95*base,.85*c.hp)
        add('直伤',hitN*.96*hp/c.heal,'命中·直伤'+('·按位' if fade!=1 or '至4位' in e else '')+('·标记追击' if mod>1 else ''))
        add('濒死',hitN*.96*prob(5+min(35,25*(base/c.hp)**2))*.33*1.5,'死门风险')
        add('压力',hitN*crit*3/c.stress,'暴击波及')
    if hero:
        for key in ('流血','腐蚀'):
            rows=re.findall(key+r' 每回合(\d+)点×(\d+)回合（(\d+)%）',t)
            if rows:
                dot=st.mean(int(x)*((1-crit)*prob(int(p)-c.res)*duration(int(n))+crit*prob(int(p)+20-c.res)*duration(int(n)+2)) for x,n,p in rows)
                add('持续',hitN*dot*.9/c.heal,key+'·含清除和截断')
        ss=[]; ho=0
        for x in split_fx(t):
            if not re.search(r'压力 *\+\d+(?![\d%])',x):continue
            v=num(x,r'压力 *\+(\d+)')
            if '/回合' in x:
                ho+=v*duration(num(x,r'×(\d+)回合',3))*chance(x,c,r'概率 *(\d+)%',default=100+c.res)
            else:ss.append(v*prob(num(x,r'概率 *(\d+)%',num(x,r'(\d+)% 概率压力',100))))
        if ss or ho or '压力回复' in t:
            s=(st.mean(ss) if ss else 0)+ho-num(t,r'压力回复 *(\d+)')
            s*=.25 if name=='启示' else 1
            add('压力',hitN*s*(1+.15*c.dark)*(1+.10*.75+.02)/c.stress,'压力与恐惧' if s>=0 else '减压')
        if '眩晕（' in t:
            p=num(t,r'眩晕（(\d+)%）')
            pp=lambda resist:(1-crit)*prob(p-resist)+crit*prob(p+20-resist)
            add('控制',hitN*(.85*pp(c.res)+.15*pp(c.res+50))*1.06,'眩晕·复晕·破守')
        move=re.search(r'(拉近|击退) (\d+)（移动概率 (\d+)%',t)
        if move:add('控制',hitN*chance(t,c,r'移动概率 (\d+)%',crit=crit)*(.2+.19*int(move[2])),'推拉归位')
        if '打乱' in t and '自身 打乱' not in t:
            team='队伍' in t
            add('控制',contact*(1.25 if team else .42*N)*duration(num(t,r'打乱位置 ×(\d+)',1))*chance(t,c,r'打乱[^，。]*?概率 *(\d+)%',100+c.res,crit),'洗牌与重复乱阵')
        if '随机目标' in t:
            part=t.split('攻击 随机目标')[-1]
            add('控制',hitN*chance(part,c,r'概率 *(\d+)%')*num(part,r'几率为 *(\d+)%')/100*duration(num(part,r'×(\d+)',2))*.65,'二次改靶')
        if '标记 ×' in t and not '自身 标记' in t:
            markdur=num(t,r'标记 ×(\d+)回合',5)
            fresh=prob(num(t,r'标记 ×\d+回合（概率 *(\d+)%',100)) if t.count('标记 ×')==1 else 1
            add('协作',hitN*.24*duration(markdur)*(1-c.mark)*fresh,'队友追击窗口')
        if '捕获' in t:add('控制',hitN*1.65*(.9 if '美德' in t else 1),'束缚·离队')
        if '支配英雄' in t:add('控制',hitN*prob(num(t,r'基础概率(\d+)%'))*2.4,'魅惑')
        if '疾病' in t and '疾病抗性' not in t:
            disease=num(t,r'疾病[^，。]*?概率 *(\d+)%')
            add('资源',hitN*prob(disease)*(.9 if '猩红诅咒' in t else .45),'疾病或诅咒')
        if '亮度' in t:add('资源',(1-(1-contact)**N)*num(t,r'亮度 [−-](\d+)')/50,'火光')
    v=attrs(t,c,hero,contact,N,crit)
    if v:add('修正',v,'分阵营增减益')
    selfhit=1-(1-contact)**N if '【命中时】' in t else 1
    q=re.search(r'回复生命 *(\d+)(?:–(\d+))?',t)
    if q:
        heal=(int(q[1])+int(q[2] or q[1]))/2
        add('协作',min(heal,a['stats'][0]*.45 if '自身' in t else c.shot*1.8)*selfhit*.68*(1 if '治疗不会暴击' in t else 1.025)*(N if '友方' in t else 1)/c.shot,'回复·缺口封顶')
    if '持续回复' in t:add('协作',num(t,r'持续回复 (\d+)')*duration(num(t,r'×(\d+)回合'))*.68/c.shot,'持续回复')
    if '清除流血' in t:add('协作',.26*selfhit,'净化')
    if '解除减益' in t:add('协作',.14,'解弱')
    if '吸收目标的腐蚀' in t:add('协作',-.18*contact,'转移腐蚀')
    if '吸收目标的技能效果' in t:add('协作',-.12,'承接血袋效果')
    if '守护' in t:add('协作',.32*duration(num(t,r'守护[^×]*×(\d+)',2))*.8,'反向守护' if '使用者' in t else '守护')
    if '自身 标记' in t or '友方 标记' in t:add('协作',-.14*duration(num(t,r'标记 ×(\d+)',2)),'暴露己方')
    if '友方 反击' in t:add('协作',.38*(1-num(t,r'友方 反击（伤害 -(\d+)%')/100)/.6,'赋予反击')
    if '自身 隐身' in t:add('协作',.32*duration(num(t,r'隐身 ×(\d+)',2)),'潜行')
    if '解除隐身' in t or '解除反击' in t:add('协作',-.15*selfhit,'姿态结束')
    if k['move'] or '自身 打乱' in t or '向后排移动' in e:
        steps=num(k['move'],r'(\d)',1)
        add('控制',(.16 if '弱招' in e or '退回' in e else .045)*steps*reach,'自身调位')
    if '寄生卵' in t:add('事件',contact*.55*10*(1/c.heal-1/c.shot),'寄生延迟·双方扣血')
    elif '自身 HP伤害' in t:add('事件',-num(t,r'HP伤害 (\d+)')*selfhit/c.shot,'自损')
    if '自身死亡' in t and (mid.startswith('seed_') or mid in ('corpse_crystal','bloated_corpse')):
        add('事件',-.32,'自爆免补刀')
    if '变身' in t or '状态变化' in t:
        change={'miller':.55,'cocoon':.32,'spire':.46,'baron':.65,'castellan':.1,'countess':0}
        add('事件',change.get(mid,.08)*selfhit,'阶段转换·不复制血池')
    if '召唤' in t or '召唤' in e:
        count=sum(int(n)*prob(int(p or 100)) for n,p in re.findall(r'召唤 (\d+)只[^，。]*?(?:（概率 (\d+)%）)?(?=[，。]|$)',t)) or (3 if mid=='collector' else 1)
        if mid=='brigand_cannon':count=1+num(t,r'概率 (\d+)%')/100
        if mid=='brigand_sapper':count=2+num(t,r'概率 (\d+)%')/100
        capacity={'thing':1,'cyst':1,'drowned_captain':1,'miller':2}.get(mid,max(1,4-a['size']))
        if mid.startswith('ectoplasm'):
            # Conditional availability is already included in skill weights.
            add('事件',(.9 if k['id']!='summon_big_slime' else 1.8)*.92,'空格合格·反击致死则分裂失败')
        else:add('事件',min(count,capacity)*(.55 if '尸体' in e else .66)*1.15,'有位召唤或复活')
    if mid=='cell_white' and name=='传送': add('事件',contact*2.5,'队伍被迫离场')
    if mid=='ancestor_heart' and '目标死亡' in t:add('事件',3.0,'献祭减员')
    if mid=='brigand_fuseman' and name=='开火！':add('事件',1.8,'点火条件价值')
    if mid=='wiki_fungus':add('事件',.85,'治疗封锁')
    if mid=='curtain':add('事件',.45,'破卵放怪')
    if mid=='cocoon' and name=='虚伪哭丧':add('协作',.42,'冰封守护·禁守')
    if mid=='statue_shield' and name=='飞向苍穹':add('事件',-.32,'守护空窗')
    if mid=='spire' and name=='嘈杂银河':tags.append('清标、清场、沉睡者接手')
    if '传送全队' in t:tags.append('结束波次，零威胁')
    if not tags:tags.append('交接或预告，随关联事件结算')
    return dict(ev=ev,p=contact,n=N,crit=crit,labels='、'.join(tags),v=sum(ev.values()))

def estimate(a,c,alt=False):
    mid=a['id']; keys=a['skills']; size=a['size']
    hp,dodge,prot,spd,stun,blight,bleed,weak,push=[w if alt and w is not None else f for f,w in zip(a['stats'],a['wiki']+[None]*9)]
    opts=c.opts
    base=100+5*(c.h-1)
    first=st.mean(int(spd+x>v+y) for x in range(1,9) for y in range(1,9) for v in c.spd)
    if a['zone'] not in ('极暗地牢','农庄','农庄及游荡','破盾者梦魇'):
        first*=1-opts.get('surprise',0)
    # Standardized action mix: direct, secondary DoT attacks, optional DLC fire.
    bypass=opts.get('pierce',.10)
    armor=1-min(.8,prot/100)*(1-bypass)
    fire=opts.get('burn',0)
    bane=opts.get('bane',0)*min(2,len(a['race'].split('、')))
    dot=.5*(prob(base-bleed)+prob(base-blight))
    shot=c.shot*(1+bane)*((.8-fire)*armor+.2*(.4*armor+.88*dot)+fire*(.3*armor+.78))
    hitrate=hit(c.acc,dodge)
    attacks=(hp/shot+.43)/hitrate
    budget=attacks
    # Separately valued objectives, scripted phase exits and shared pools.
    special=''; passive=0
    if mid in ('wiki_dream','cauldron_empty','pyre_empty','bulrush','cattail','ancestor_nebula'):
        budget=0
        passive={'wiki_dream':0,'cauldron_empty':.15,'pyre_empty':.12,'ancestor_nebula':.38}.get(mid,.16)
        special='过关传送，无独立威胁' if mid=='wiki_dream' else '空态或阻挡物，仅计占位'
    elif mid.startswith('pew_') or mid=='nest':
        budget*=.16 if mid!='nest' else .08
        special='可绕过，仅计选择拆除时的期望负担'
    elif mid.startswith('body_'):
        budget*=.20;passive=.25;special='血袋，可拆除或被吞食'
    elif mid.startswith('formless_'):
        budget*=.25;special='共享血池按四分之一分摊，不能当独立首领'
    elif mid=='ancestor_small':
        budget=5*(by['ancestor_flawed_D']['stats'][0]/c.shot+.43)/hit(c.acc,by['ancestor_flawed_D']['stats'][1])
        special='以五次击破瑕疵复制体代替直打'
    elif mid=='ancestor_pod':
        budget*=.18;special='过渡期，按有限攻击窗口'
    elif mid in ('cauldron_full','pyre_full','drowned_anchored'):
        passive=1.1; special='解救目标，含离队或回血代价'
    elif mid.startswith('seedling_') or mid=='sprout' or mid=='seed_grey':
        budget*=.35;passive=.25 if mid!='seed_grey' else .05
        special='生长或阻挡；灰色成熟体主动未列'
    elif mid=='curtain':
        budget=1/hitrate;passive=.45;special='破卵与治疗封锁'
    elif mid=='countess':
        budget/=3
        special='共池按三态各承担三分之一失血拆分，仅表示阶段贡献'
    elif mid=='statue_head':special='石盾破坏前后各取一半时间'
    elif mid in ('brigand_cannon','brigand_fuseman'):special='假设点火者共存，不与炮组直接相加'
    elif mid=='ancestor_flawed':passive=-.45;special='击杀推进阶段'
    elif mid=='crow':budget=min(16,budget);special='至离场最多四轮'
    if mid=='brigand_barrel': budget*=.45
    if mid=='wiki_fungus': budget*=.45
    if mid=='thing':budget*=1+.45*.45
    if mid=='cocoon':passive+=.4
    if mid=='statue_shield':passive+=.6
    if mid=='drowned_anchor':special='抛锚前，受困后的解救另列'
    if a['cat']=='常规敌人' and '农庄' in a['zone'] and a['corp']=='是':passive+=.22
    if a['corp']=='是' and budget>0:passive+=.13*(1-fire)
    if a['hidden'] and budget>0:passive+=.23*a['hidden']
    if a['cat']=='常规敌人' and a['zone']=='破盾者梦魇':
        special='仅怪物本身，开场梦魇恐惧归遭遇'
    count=a['act'] if isinstance(a['act'],int) else (1 if mid=='statue_head' else 0)
    delay=(.48 if a['cat']=='常规敌人' else (.28 if a['cat']=='召唤与部件' else 0))
    delay=max(0,delay+opts.get('delay',0)) if count and a['cat']!='首领' else delay
    rounds=max(.12,budget/4+first-.5+delay)
    if mid.startswith('formless_'):rounds*=4
    if mid=='crow':rounds=min(rounds,4)
    if mid in ('corpse_crystal','castellan') or mid.startswith('seed_'):rounds=min(rounds,1)
    if mid=='wiki_dream':rounds=0
    if mid=='ancestor_pod':rounds=min(rounds,2)
    # Successful hero counters subtract opportunities, not fixed points.
    cc=1-.115*(.85*prob(base-stun)+.15*prob(base-stun-50))-.055*prob(base-weak)
    moves=rounds*count*cc
    if count and budget>0:
        budget*=1-.04*prob(base-weak)
    starts=list(range(1,6-size))
    def legal(k,pos):
        return not k['fromPos'] or any(str(i) in k['fromPos'] for i in range(pos,pos+size))
    data=[]; normal=[]; w=[]; exposure=[]; types=[]
    for j,k in enumerate(keys):
        name=k['nm']; e=k['extra']; mode=k['mode']
        reach=st.mean(int(legal(k,pos)) for pos in starts)
        f=skill(a,k,c,first,reach)
        data.append(f)
        t='常规'; freq=None
        if mode=='反击':
            t='条件反击'
            freq=budget*{'esquire':.15,'viscount':.24,'snake_rattler':.28,'farmer':.18,'revenant':.32,'brigand_barrel':.9}.get(mid,.2)
        elif mid=='brigand_cannon':
            t='点火 / 增援'
            freq=rounds*{'cannon_boom':.38*.65,'cannon_misfire':.38*.35,'cannon_summon':.74}[k['id']]
        elif mid=='wiki_fungus':freq=1;t='禁疗光环'
        elif mid=='curtain':freq=1;t='破卵'
        elif name in ('预言','投弹'):freq=rounds;t='先预告，伤害在结算技'
        elif mode=='预告位':freq=rounds*(.8 if mid=='prophet' else .58);t='轮末结算'
        elif name=='暴怒碾压':freq=rounds*.12;t='威尔伯受击'
        elif '回合末有尸体' in e or '消耗尸体' in e:freq=rounds*.38;t='遗体触发'
        elif name=='到汝之造物主身边来':freq=2;t='四人队两次阈值'
        elif name=='惊叫弃巢':freq=.65;t='离场'
        elif mid=='thing' and name=='重返星空':
            freq=max(0,rounds-1)*(.45 if 'HP低于' in k['effect'] else .55);t='第二轮起分支'
        elif mid=='foreman' and name=='搅拌':freq=rounds*.6;t='工人同场'
        elif mid=='brigand_fuseman' and name=='开火！':freq=moves*.7;t='有炮'
        elif mid=='baron' and '卵蛋' in k['effect']:freq=1;t='幕间'
        elif k['id'] in ('kill_self','xform_to_galaxy','pod_die'):freq=1;t='阶段交接'
        elif mid=='drowned_captain' and name=='紧急集合！':freq=rounds*.48;t='轮初补锚'
        elif mid=='fanatic' and name=='正义之怒':freq=rounds*.15;t='救人后反应'
        rate=1
        if '弱招' in e:rate*=.42
        if '嗜血形态' in e and '口渴形态' not in e:rate*=.4
        elif '口渴形态' in e:rate*=.6
        if '标记目标' in k['effect']:rate*=1+c.mark
        if name in ('凶残猎食','复仇','请君入瓮！','执行裁决','媚惑歌调'):rate*=.55
        if '友方 ' in k['effect'] or k['side']=='怪物方':rate*=.8
        if '回复生命' in k['effect'] and not k['dmg'][1]:rate*=.7
        if name=='无声离席':rate*=.3
        rate*=1+opts.get('smart',0)*min(4,max(0,f['v']))
        normal.append(freq is None);w.append(rate);exposure.append(freq or 0);types.append(t)
    if mid=='brigand_fuseman':moves*=.3
    # Average across placements, then across the availability of one/two open spaces.
    for pos in starts:
        pool=[j for j,k in enumerate(keys) if normal[j] and legal(k,pos)]
        gaps=[(0,.45),(1,.35),(2,.20)] if mid.startswith('ectoplasm') else [(0,1)]
        for free,prior in gaps:
            allowed=[j for j in pool if free>={'summon_big_slime':2,'summon_slime':1,'summon_little_slime':1}.get(keys[j]['id'],0)]
            if not allowed:continue
            dup=collections.Counter(keys[j]['nm'] for j in allowed)
            norm=sum(w[j]/dup[keys[j]['nm']] for j in allowed)
            for j in allowed:
                exposure[j]+=prior*moves/len(starts)*w[j]/dup[keys[j]['nm']]/norm
    out=collections.defaultdict(float)
    out['击破']=budget
    out['场面']=passive
    details=[]
    for j,(f,x,k) in enumerate(zip(data,exposure,keys)):
        if normal[j]:
            reach=st.mean(int(legal(k,pos)) for pos in starts)
            x*=1-.18*(1-reach)*prob(base-push)
        for kind,v in f['ev'].items():out[kind]+=v*x
        details.append([k['nm'],k['id'],types[j],r(x),r(f['p']),r(f['n']),r(f['v']),r(x*f['v']),f['labels'],k['effect'],k['extra'],k['fromPos'],k['to'],k['side'],k['mode'],k['dmg'],k['acc'],k['crit'],k['move'],k['kind'],{i:r(y) for i,y in f['ev'].items()}])
    return dict(cost=sum(out.values()),parts={i:r(y) for i,y in out.items()},ex=details,first=r(first),shot=r(shot),hit=r(hitrate),turn=r(rounds),note=special)


def test_teams(full):
    # Evaluate on the 4-zone squads only; duplicate lineups and difficulty variants share folds.
    text=subprocess.check_output(['node','-e',"""let s=require('./tool/dd1-team-power.cjs').source.rows.concat(require('./tool/dd1-team-scenarios.cjs').extra.rows);process.stdout.write(JSON.stringify(s.map(r=>[r.n,r.ids])))"""],cwd=root)
    refs=dict(json.loads(text))
    assert len(refs)==len(teams)==789
    import hashlib
    squads={}
    for n,z,h,name,kind,x,y,*_ in teams:
        if kind!='四区常规': continue
        line=refs[n]
        assert all(i in by for i in line)
        assert name=='、'.join(by[i]['nm'] for i in line), 'Encounter ID mismatch'
        fam='-'.join(sorted(by[i]['id'] for i in line))
        fold=int(hashlib.sha256(fam.encode()).hexdigest(),16)%5
        key=tuple(line)
        if key not in squads:squads[key]=[fold,[],sum(full[i]['cost'] for i in line),sum(by[i]['stats'][0] for i in line),n,name,h]
        squads[key][1].append(.8*x+.2*y)
    rows=list(squads.values())
    def measure(col):
        err=[]; estimates=[]; ys=[]; labels=[]
        for j in range(5):
            train=[v for v in rows if v[0]!=j]
            # fit one scale and a common elasticity for total cost (single log-log regression).
            x=[math.log(v[col]) for v in train]; y=[math.log(st.mean(v[1])) for v in train]
            coef=st.covariance(x,y)/st.variance(x)
            bias=st.mean(y)-coef*st.mean(x)
            for v in rows:
                if v[0]!=j:continue
                target=st.mean(v[1]); pred=math.exp(bias+coef*math.log(v[col]))
                err.append(pred/target-1);ys.append(target);estimates.append(pred)
                labels.append([v[4],v[5],v[6],r(target),r(pred),r(err[-1]),j])
        return [r(st.mean(map(abs,err))),r(st.pstdev(err)),r(st.pvariance(err)),r(st.correlation(ys,estimates)),r(st.mean(err)),r(st.pstdev([math.log(1+i) for i in err]))],labels
    ref,_=measure(3); comp,labels=measure(2)
    return dict(hp=ref,power=comp,errors=sorted(labels,key=lambda v:-abs(v[5])),n=len(rows))
def run():
    fixed={a['tid']:estimate(a,Context(3,{})) for a in D}
    matches={a['tid']:estimate(a,Context(lv(a),{})) for a in D}
    def anchor(h):
        return st.median(matches[a['tid']]['cost'] for a in D if a['cat']=='常规敌人' and lv(a)==h and a['size']==1 and not a['level'].endswith('6'))
    base={h:anchor(h) for h in (1,3,5)}
    checks=test_teams(fixed)
    rows=[]
    for a in D:
        i=a['tid']; f=fixed[i]; m=matches[i]
        x=[estimate(a,Context(3,o))['cost'] for o in variants.values()]
        alt=estimate(a,Context(3,{}),True)['cost']
        row={key:a[key] for key in ('tid','id','nm','base','en','dlc','cat','where','zone','race','size','tier','level','stats','act','corp','hidden','flag','diff','src','note','stealthCrit')}
        row.update(f)
        row['lore']=a['note']; row['noteForScore']=row.pop('note')
        row.update(score=100*f['cost']/base[3],matched=100*m['cost']/base[lv(a)],mcost=m['cost'],mh=lv(a),scenes=[r(v*100/base[3]) for v in x],cv=cv(x),var=st.pvariance(x)*(100/base[3])**2,wiki=100*alt/base[3])
        rows.append(row)
    for a in rows:
        assert math.isfinite(a['cost']) and a['cost']>=0 and abs(sum(a['parts'].values())-a['cost'])<.001
        assert abs(sum(k[7] for k in a['ex'])+a['parts']['击破']+a['parts']['场面']-a['cost'])<.002
    assert len(rows)==327 and sum(len(a['ex']) for a in rows)==802
    def summary(name,arr,key='score'):
        xs=[a[key] for a in arr]; vs=[a['cv'] for a in arr if a['cost']>0]
        return [name,len(xs),r(st.mean(xs)),r(st.median(xs)),r(st.pvariance(xs)),r(st.pstdev(xs)),r(cv(xs)),r(st.median(vs)),r(sorted(vs)[math.ceil(.95*len(vs))-1]),sum(v>.15 for v in vs)]
    basic=[a for a in rows if a['cat']=='常规敌人']
    stats=[summary('全部档位',rows)]+[summary(g,[a for a in rows if a['cat']==g]) for g in dict.fromkeys(a['cat'] for a in rows)]
    for h in (1,3,5):
        for size in (1,2,3):
            sub=[a for a in basic if a['mh']==h and a['size']==size]
            if len(sub)>1:stats.append(summary(f'常规 · H{h} · {size} 格',sub))
    pairs=[];ups=[]
    for mid in sorted(set(a['id'] for a in basic)):
        seq=sorted((a for a in basic if a['id']==mid),key=lambda a:a['mh'])
        for a,b in zip(seq,seq[1:]):
            if a['mh']!=b['mh']:
                pairs.append((a['tid'],b['tid']))
                if a['score']>=b['score']:ups.append([a['nm'],b['nm'],r(a['score']),r(b['score'])])
    family=[]
    for mid in sorted(set(a['id'] for a in basic)):
        z=[a for a in basic if a['id']==mid]
        if len(z)>1:
            family.append([mid,z[0]['base'],len(z),r(cv([a['score'] for a in z])),r(cv([a['matched'] for a in z])),r(st.pvariance([a['matched'] for a in z]))])
    print('family',len(family),st.median(v[4] for v in family),sum(v[4]>.15 for v in family),sorted(family,key=lambda v:-v[4])[:5])
    print('base',base,'OOF',checks['n'],checks['hp'],checks['power'],checks['errors'][:3])
    print('sensitive',sorted([(round(a['cv'],3),a['tid']) for a in rows if a['cv']>.15],reverse=True))
    print('examples',[(a['nm'],round(a['score'],1)) for a in sorted(basic,key=lambda a:-a['score'])[:7]])
    return dict(rows=rows,stats=stats,tests=checks,variants=list(variants),base=base,down=sorted(ups),pairs=len(pairs),family=family)


template=r"""<!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>暗黑地牢 1 · 怪物强度研究</title><style>
*{box-sizing:border-box}html{scroll-padding-top:66px}body{margin:0;color:#272820;background:#f8f6ef;font:15px/1.72 "Microsoft YaHei",system-ui,sans-serif;font-variant-numeric:tabular-nums;--red:#903e2a;--line:#d7d1c0;--green:#236155}main,nav div{width:min(1380px,94vw);margin:auto}nav{background:#252e29;position:sticky;top:0;z-index:4}nav div{display:flex;align-items:center;gap:26px;overflow:auto;white-space:nowrap}nav a{color:#f6eeda;padding:12px 0;text-decoration:none}nav strong{color:#e3bc87;margin-right:auto;font-family:Georgia,serif;letter-spacing:2px}a{color:var(--red);text-underline-offset:4px}h1,h2,h3{font-family:Georgia,"Songti SC",SimSun,serif;line-height:1.32;margin:0}h1{font-size:clamp(29px,3.6vw,52px);margin:34px 0 10px}h2{font-size:26px;margin-bottom:12px}h3{font-size:20px}section{border-top:4px double #544f45;margin:32px 0;padding:20px 0 0}p{margin:9px 0}.cards,.two{display:grid;gap:14px;grid-template-columns:repeat(4,1fr);margin:16px 0}.two{grid-template-columns:1fr 1fr}.cards div,aside,.two div{background:#eeebdf;padding:14px 18px;border-left:3px solid #8e442d}.cards b{display:block;color:var(--red);font:700 32px/1.25 Georgia,serif}small,.meta{font-size:13px;color:#645f54}small{display:block}b{color:var(--red)}em{color:var(--green);font-weight:700;font-style:normal}.bar{display:flex;flex-wrap:wrap;align-items:center;gap:8px;margin:12px 0}.bar input{min-width:160px;flex:1}select,input,button{font:inherit;font-size:14px;padding:7px 10px;border:1px solid #c8bfae;background:#fffcf6;border-radius:3px;color:#323834}button,summary{cursor:pointer}button:hover,summary:hover{color:var(--red);background:#efe5d1}.scroll{overflow:auto;max-height:73vh;border:1px solid var(--line)}table{width:100%;border-collapse:separate;border-spacing:0;font-size:14px;line-height:1.55;text-align:left}td,th{padding:9px 12px;border-bottom:1px solid var(--line);vertical-align:top}th{background:#39433b;color:#f7f4e8;position:sticky;top:0;font-weight:500;white-space:nowrap;z-index:1}tr:nth-child(even){background:#f0ede4}tr:hover{background:#eae5d9}.num,.right{text-align:right;white-space:nowrap}.num{font-weight:bold}#table{min-width:1030px}#table td:first-child{min-width:170px}#table td:last-child{min-width:170px;max-width:280px}.pick{padding:0;border:none;background:none;text-align:left;font-weight:700;color:var(--red);font-size:15px}.pick:before{content:"＋ "}.pick[aria-expanded=true]:before{content:"− "}td.detail{padding:18px;border-left:4px solid #8e442d;background:#ece7d9;white-space:normal}.detail table{background:#fffdf7}.detail th{position:static;background:#645f54}.detail p{overflow-wrap:anywhere}.detail td{max-width:440px!important;min-width:0!important}.detail code{overflow-wrap:anywhere}details{margin-top:13px;border:1px solid var(--line);background:#fcfbf6;padding:0 15px 12px}summary{font-weight:bold;padding:11px 0}details:not([open]){padding-bottom:0}aside{margin:16px 0}.eq{color:#143e34;font:600 17px/1.8 Cambria,Georgia,serif;background:#e6eee7;padding:12px 18px;overflow-wrap:anywhere}.key{display:inline-block;padding:3px 9px;background:#fdfbf4;border:1px solid var(--line);margin:3px;font-size:13px}footer{padding:20px 0 55px}.warn{color:#a34325}.jump{background:#8a3827;color:white;border-color:#8a3827}#tot{margin-left:auto;color:var(--green);font-weight:bold}#factors td:first-child{width:160px;font-weight:bold;color:var(--red)}.nowrap{white-space:nowrap}
@media(max-width:850px){.cards{grid-template-columns:1fr 1fr}.two{grid-template-columns:1fr}nav div{gap:13px;font-size:13px}nav strong{display:none}.cards div{padding:8px}.cards b{font-size:24px}body{font-size:14px}td,th{font-size:13px;padding:7px}#factors td:first-child{width:92px}.bar select{max-width:47%}.scroll{max-height:68vh}.detail p{max-width:85vw}}
@media print{nav,.bar,button:not(.pick){display:none}.scroll{overflow:visible;max-height:none}#table{min-width:auto}.pick,td,th{font-size:10px;padding:3px}tr{break-inside:avoid}body,table{background:white}th{position:static;color:black;background:#eee}}
</style></head><body><nav><div><strong>DARKEST DUNGEON　I</strong><a href="#top">结论</a><a href="#ranking">全怪物表</a><a href="#model">公式与参数</a><a href="#validation">方差与验证</a><a href="#audit">因素核对</a></div></nav><main id="top">
<h1>怪物强度研究 · 本体与 DLC</h1>
<p>一个怪物让四名英雄多花多少行动？先算把它击破所需的行动，再把它活着时造成的伤害、压力、控制和协作折为等价行动。以老手单格常规怪的中位数为 100。<b>单人 PvE 研究估算，含结局剧透。</b></p>
<div class="cards" id="kpi"></div>
<p>跨档比较看 <b>固定强度 P</b>，统一对阵老手模板。比较玩家升级后是否仍有压力看 <em>同档强度 D</em>，英雄也随档位升级。两列都没有对高分封顶。机关和部件只表示附带成本，不能把共享血池、联动单位与整场首领直接相加。</p>
<div id="example" class="two"></div>
<section id="ranking"><h2>01　全部怪物与档位</h2>
<p class="meta">每行一个档位或形态。点名称查九维属性、五抗、每招的估计次数与贡献、13 组场景和来源差异。可按基础名称一次找齐不同档位。导出遵循当前筛选，重置后可下载完整表。</p>
<div class="bar"><input id="q" placeholder="例　骸骨官僚、抛锚、寄生卵、英文 ID" aria-label="检索"><select id="type" aria-label="类别"></select><select id="pack" aria-label="内容包"></select><select id="tier" aria-label="档位"></select><select id="sort" aria-label="顺序"><option value="order">图鉴顺序</option><option value="score">固定强度 ↓</option><option value="matched">同档强度 ↓</option><option value="cv">场景波动 ↓</option><option value="unit">每格强度 ↓</option><option value="gap">资料差异 ↓</option></select><button id="reset">重置</button></div>
<div class="bar"><button id="mob">只看常规怪</button><button id="boss">只看首领</button><button class="jump" id="csv">导出强度 CSV</button><button id="skills">逐招明细 CSV</button><span id="tot"></span></div>
<div class="scroll" id="sheet"><table id="table"><thead><tr><th>名称 / 类别</th><th>档位 / 体型</th><th class="right">固定 P</th><th class="right">同档 D</th><th class="right">P / 格</th><th class="right">击破</th><th class="right">技能与场面</th><th class="right">总行动 C</th><th class="right">场景 CV</th><th>主要负担 / 条件</th></tr></thead><tbody id="body"></tbody></table></div>
<p class="meta">行内行动数采用固定模板。每格值只用于比较占位效率。零成本的过关传送保留 0 分，变异系数无定义。名称后的 * 表示两份来源的基础属性有不同。</p></section>
<section id="model"><h2>02　从一次命中推到单体强度</h2>
<p>这是静态期望模型。计量单位为“英雄行动”。一个直接击杀行动和一手等价的恢复或受控损失可以相加。各招的抽取、命中、触发分别计一次，不能将技能面板总和当成一轮输出。</p>
<div class="eq">C = B + G + Σ<sub>s</sub> λ<sub>s</sub> × V<sub>s</sub>　　P = 100 × C<sub>老手</sub> / M<sub>老手</sub>　　D = 100 × C<sub>同档</sub> / M<sub>同档</sub></div>
<p><b>B</b> 是击破成本，<b>G</b> 是留尸、开场隐身、占位和解救等场面成本。<b>λ</b> 是怪物被处理前某招的预计使用次数。<b>V</b> 是每次使用的净负担，可为负数。<b>M</b> 取同档、不含六级共档的单格常规敌人中位成本。固定 P 和同档 D 均用完整精度运算。</p>
<div id="baseline"></div>
<p class="meta">模板参照既有敌队模型。英雄按十字军、强盗、修女、瘟疫医生的平均能力简化。1/3 共档取老手，5/6 和六级采用冠军模板。这里只比较相对强度，不预测真实战斗会持续几轮。</p>
<details open><summary>第一步　生命、防御和抗性换算为击破行动</summary>
<p>记 [x] 为将概率截到 0–1。q = max(5%, [(攻击者命中 − 目标闪避 + 5)/100])。基础抗性和负闪避按原值参与，最后才截概率。抗性会影响效果，不能直接加在血量上。</p>
<p class="eq">a = 1 − min(0.80, PROT/100) × (1 − 穿透份额)<br>u = 平均值( [施加率 − 流血抗性], [施加率 − 腐蚀抗性] )　〔此处均先换成小数〕<br>J = 均伤 × (1 + 特攻) × [(0.8 − f) a + 0.2 (0.4 a + 0.88 u) + f (0.3 a + 0.78)]<br>B₀ = (生命 / J + 0.43) / q　　B = B₀ × (1 − 0.04 × 弱化成功率)</p>
<p>J 为标准英雄一次命中后兑现的有效伤害。默认 80% 直伤招、20% 持续招，穿透份额 10%，f 燃烧份额与特攻默认 0。0.43 近似末击溢出。英雄施加率依次 100%、110%、120%。0.88 表示持续伤害兑现，燃烧取 0.78 的净收益代理，包含衰减和传火，不虚构燃烧抗性。特殊无敌目标绕过普通 B₀。常规留尸 +0.13，开场隐身每轮 +0.23。</p></details>
<details><summary>第二步　速度、站位、行动次数与额外触发</summary>
<p class="eq">I = 平均 Pr(怪速 + d8 &gt; 英雄速度 + d8)　　R = max(0.12, B₀ / 4 + I − 0.5 + δ)<br>λ普通 = R × 动数 × 控制修正 × 平均合法选招份额 × 失位修正</p>
<p>对每名英雄枚举 64 种骰点，平手英雄先。R 以修正特殊血池后、折算弱化前的击破量为基础。普通怪等候被集火 δ = 0.48 轮，召唤物 0.28，首领 0。控制修正 = 1 − 0.115 × 眩晕成功率 − 0.055 × 减益成功率。晕抗 85% 取原值，15% 取复晕 +50。失位修正 = 1 − 0.18 × 不覆盖的起始位比例 × 位移成功率。</p>
<p>对体型容许的所有起始位置等权，覆盖任一合法发动格即可。每个位置先筛选再归一。无资料时同名招式平分一份权重。弱招 ×0.42，口渴 / 嗜血 ×0.6 / 0.4，追击 ×(1 + 标记率)，友方支持 ×0.8，非伤害回复 ×0.7，特定捕获与前置招 ×0.55。未掌握全量 AI，故这些是情景权重。预告、反击、自动行动、阶段交接各自另计，全部 λ 可逐招查看。</p>
<p>先知的预言只决定落石人数，伤害列在轮末结算。星空怪的两条同名自动技按血量条件拆分第二轮以后的机会。大炮按每轮 38% 获得点火、其中 65% 成功建模。0 动时仍能有反击、光环、点火或事件成本。</p></details>
<details open><summary>第三步　技能净负担 V</summary>
<div class="eq">V = (直伤 + 跳伤) / 单次治疗量 + 净压力 / 单次减压量 + 控制与归位 + 属性修正 + 协作 + 资源 + 濒死 + 特殊事件</div>
<p>下表中的概率和人数已乘入各自的期望值。凡非游戏原生数值的换算比，均为显式建模假设。逐招明细可检查每项贡献。</p>
<div class="scroll"><table><thead><tr><th>计量项</th><th>计算方式</th></tr></thead><tbody>
<tr><td>实际目标</td><td>单体 1，群体按目标位计数，追加为 1 + 概率 × 人数，预告按关联招。位置衰减按各目标平均。英雄向接触数 = 人数 × q。全体假设四人存活，各位属性取队伍均值。自身或场地没有命中字段时按事件判。</td></tr>
<tr><td>直伤</td><td>接触数 × 0.96 × min(0.95 × [(1−暴率) × 均值 + 暴率 × 1.5 × 上限] × 位置与条件倍率，0.85 × 英雄均血)。0.96 和 0.95 分别代表格挡与减伤。默认标记率 25%，猪王 75%，清标消费再乘 0.85。反击优先采用修正后区间。</td></tr>
<tr><td>流血和腐蚀</td><td>每跳 × 接触数 × 0.9 × [(1−暴率) × 效果成功率 × L(n) + 暴率 × 加成后的成功率 × L(n+2)]。L(n) = 1 + 0.72 + … + 0.72ⁿ⁻¹，近似死亡、净化和战斗结束造成的截断。成功率以基础减对应抗性，暴击分支加 20 点作近似。并列档位取均值。</td></tr>
<tr><td>压力与濒死</td><td>即时压力乘触发率，恐惧另按概率与 L(n)，减压取负。默认每 12 点一手。压力风险倍率 1 + 0.10 × 0.75 + 0.02，近似折磨、美德、心脏病。暴击额外计 3 压力。濒死风险 = 非格挡接触数 × [5% + min(35%, 25% × 单击生命占比²)] × 33% × 1.5 手。</td></tr>
<tr><td>控制</td><td>晕判定一手，考虑破守与反击加 6%。推拉按 0.20 + 0.19 × 距离。单体乱阵 0.42，整队 1.25。重复洗牌乘 L(n)。捕获 1.65，美德能防时乘 0.9。魅惑 2.4。随机改靶先判状态，再乘改靶率。全部按作用范围和触发机会折算。</td></tr>
<tr><td>属性与支援</td><td>有向幅度 × 受影响人数 × 生效率 × L(n) × 兑现率 0.60 × 各属性系数。命中、闪避、防御为 1，速度每点 0.06，伤害 0.9，暴击 1.05，抗性 0.18。治疗先按缺血封顶，再取 68% 利用率。守护按 0.32 × L(n) × 0.8。分清自损、友方负面、反向保护、吸收、清除和禁疗。</td></tr>
<tr><td>场面与事件</td><td>召唤按空位、数量与上限，普通取 66% 兑现、需遗体取 55%，每只按 1.15 手。胞质体按 0、1、至少 2 可用格分别 45%、35%、20%，另扣反击阻断机会。疾病按触发概率乘 0.45，猩红诅咒乘 0.9。减光每 50 点折一手，强制重走 2.5 手，推进波次不计攻击。</td></tr>
</tbody></table></div>
</details>
<details><summary>第四步　哪些因素适合单算，哪些必须随遭遇结算</summary>
<p><b>身份和数据字段</b> 用于选择参数、关联事件和确定分组。没有为名字、所属 DLC 或技能总数额外加分。近远程在通用英雄没有专项抗性时使用相同系数。实际开场站位、优先攻击对象、连招限制、技能冷却和疾病抗性若未列，均不能从技能名反推出真实分布。独立数据缺失的绅士反击仅保留触发机会，伤害用零下界，见该行。</p>
<p><b>共享和依赖</b>　血肉把共用生命的击破量按四分之一分摊，部位在全池持续期间出手。伯爵夫人按三态各承担三分之一生命估计。先祖初相改计五次击破瑕疵复制体，黑暗之心按四人队走到两次献祭。空锅与虚无仅计阻挡，满锅和火刑架另计解救。石盾存亡各取一半时长，花园守卫平均一动。金刚石畸变常规行动未知，只计场面。</p>
<p><b>遭遇外项</b>　完整遭遇成本还要加 E = 梦魇恐惧实际跳数 × 20 / 减压量 + 拖延增援的额外行动 + 任务代价 + 额外波次 + 其他交互 − 重复计量。基础表设 E = 0，避免把同一场梦魇的恐惧加给每条蛇。场景可改变初始亮度、突袭、克制等。未建连续进本、战役复活成本、完整无尽模式或逐帧脚本，不将这些全队外项伪装成常数。单体表无法直接还原每一种编队。</p>
<p><b>证据层次</b>　数值、技能 ID、目标位、范围来自图鉴。触发机会、处理成本、兑现率、站位先验和部分阶段是模型假设。玩家状态只以平均风险计价，战斗中的具体走位、换技、技能顺序及连锁死亡没有逐次模拟。</p></details>
</section>
<section id="validation"><h2>03　全量代入与方差检查</h2>
<p>区分三种波动。同一个怪换条件后的稳定性、同一种怪升级后对同级队伍的相对难度、不同怪本来就有的强弱差距。下表均用总体方差，CV = 总体标准差 ÷ 均值，均值为零时不计算 CV。把所有分数强行缩到 100 附近也能降低方差，却会破坏阵容比较。</p>
<div id="validationText"></div>
<details open><summary>按类别、档位与体型检查原始离散度</summary>
<p class="meta">前五个数值列为各组固定 P 的横向比较。末三列针对每只怪在 13 组输入中的 CV。每组少于 2 条时不单列该分组，但仍计入全体和所属分类。H5 的统计含六级。</p>
<div class="scroll"><table><thead><tr><th>分组</th><th>档数</th><th>均值</th><th>中位</th><th>方差</th><th>标准差</th><th>组内 CV</th><th>场景 CV 中位</th><th>场景 CV P95</th><th>超 15%</th></tr></thead><tbody id="vg"></tbody></table></div>
<p>场景依次为标准、早杀与晚杀（等候轮数 ±0.27）、英雄抗性 ±10、暗光（攻击 +12%、暴击 +2 点、压力 +15%）、标记率 65%、减压 16、穿透 25%、闪避 +8、合格场所敌人被突袭机会 20%、选招权重乘 1 + 0.32 × 截在 0–4 的招式成本、燃烧份额 12% 与每类型特攻 8%。是敏感性试验，不能解读成置信区间。另替换有对照的 Wiki 九维基础值，保持同一锚点。</p>
</details>
<details><summary>54 个多档常规怪 · 同一家族跨档检查</summary><p id="familyStats"></p><div class="scroll"><table><thead><tr><th>家族</th><th>档数</th><th>P 的跨档 CV</th><th>D 的跨档 CV</th><th>D 的方差（分²）</th><th>各档 D</th></tr></thead><tbody id="family"></tbody></table></div></details>
<details open><summary>按阵容分组的五折交叉验证</summary>
<p>从<a href="暗黑地牢1敌队战力V4.html">敌队战力 V4</a>的 789 条记录中取 562 条四区常规阵容，按有序档位 ID 去重后 490 组。用同一套分组比较“仅生命”和“完整单体成本”。每组用固定老手模板，目标是 V4 推荐顺序 80% 加随机顺序 20% 的行动成本。训练折只拟合比例和指数，预测成本 = exp(b) × (队内单体成本之和)ᵏ。相同基础怪组合的所有难度和站位固定在同一折。</p>
<div class="scroll"><table><thead><tr><th>输入</th><th>绝对相对误差均值</th><th>相对误差标准差</th><th>相对误差方差</th><th>相关系数</th><th>偏差均值</th></tr></thead><tbody id="oof"></tbody></table></div>
<p>相对误差 = 预测 / 参照 − 1。第一轮完整模型平均绝对相对误差 9.89%，检查残差后补了<a href="https://darkestdungeon.wiki.gg/wiki/Ectoplasm">胞质体召唤的空位要求</a>等条件。第二轮沿用同一批记录，属于开发期复核。V4 和本表部分属性同源，V4 也简化了技能。该比较不能证明真实战斗误差，更没有覆盖首领和特殊目标的实测难度。</p>
<details><summary>查看全部 490 组预测与参照，按绝对误差降序</summary><div class="scroll"><table><thead><tr><th>编号</th><th>阵容</th><th>档</th><th>V4</th><th>折外预测</th><th>相对误差</th><th>折号</th></tr></thead><tbody id="err"></tbody></table></div></details></details>
</section><section id="audit"><h2>04　推导前的因素清单与复核</h2><p>先将 57 项战斗因素归入下列 18 组，再由三名复核者分别检查属性、技能和特殊脚本，合并缺口后才计算。每类因素应进入数值、条件、场景或数据边界之一。以资料内可见字段为核对范围。</p>
<table id="factors"><tbody>@@FACTORS@@</tbody></table>
<details><summary>核对记录与异常输入</summary><table><tbody>@@NOTES@@</tbody></table></details>
<p class="meta">原始数据取自<a href="暗黑地牢1怪物战斗因素与怪物表.html">分档怪物表</a>与<a href="https://positivenut.com/dd1/cn/monsters/">Positivenut</a>。公开机制对照 <a href="https://darkestdungeon.wiki.gg/wiki/Combat_Mechanics_%28Darkest_Dungeon%29">命中和速度</a>、<a href="https://darkestdungeon.wiki.gg/wiki/Status_effects">状态</a>、<a href="https://darkestdungeon.wiki.gg/wiki/Stun_%28Darkest_Dungeon%29">眩晕</a>。完整权重和计算过程见<a href="../../tool/dd1-monster-power.py">复算脚本</a>。项目根目录运行 <code>python tool/dd1-monster-power.py --check</code> 可核对当前表。需 Python 3.10+、Node.js 和仓库原有两份数据文件及编队脚本。</p>
</section><footer><a href="#top">回到文首 ↑</a>　研究数据已内嵌，可离线查看与导出。</footer></main>
<script>
const O=@@DATA@@;
const $=id=>document.getElementById(id),esc=x=>String(x??'—').replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;'),f=(x,n=2)=>Number(x).toFixed(n),pct=x=>f(x*100,2)+'%',uniq=a=>[...new Set(a)],R=O.rows,order=a=>a.order,cell=x=>'<td>'+esc(x)+'</td>',tr=arr=>'<tr>'+arr.map(cell).join('')+'</tr>',label=a=>a.nm+' · '+a.tier;
const family=O.family.slice().sort((a,b)=>b[4]-a[4]),get=tid=>R.find(a=>a.tid===tid),med=xs=>{let a=xs.slice().sort((x,y)=>x-y);return (a[Math.floor(a.length/2)]+a[Math.floor((a.length-1)/2)])/2},risk=R.filter(a=>a.cv>.15);
$('kpi').innerHTML=[['148 / 327','基础单位 / 分档形态'],['802','逐条计入或关联结算的技能记录'],[pct(med(family.map(a=>a[4]))),'多档常规怪的同档强度 CV 中位数'],[pct(O.tests.power[0]),'四区编队对照 · 平均绝对相对误差']].map(([n,t])=>'<div><b>'+n+'</b>'+t+'</div>').join('');
const crab=get('fishman_crabby_B'),wine=R.filter(a=>a.id=='skeleton_courtier');
$('example').innerHTML='<div><h3>骸骨官僚 · 逐档比较</h3><p>固定 P 为 '+wine.map(a=>f(a.score,1)).join(' → ')+'。改用同档英雄后，D 为 '+wine.map(a=>f(a.matched,1)).join(' → ')+'。这说明英雄同步成长后，酒杯带来的相对负担变化较小。</p></div><div><h3>巨钳粉碎者 · 老手双格</h3><p>击破 '+f(crab.parts.击破)+' 手，技能和场面另占 '+f(crab.cost-crab.parts.击破)+' 手。P = 100 × '+f(crab.cost,3)+' ÷ '+f(O.base[3],3)+' ≈ <b>'+f(crab.score,1)+'</b>。每格约 '+f(crab.score/2,1)+' 分。高防御和持续流血都计入。</p></div>';
$('baseline').innerHTML='<div class="scroll"><table><thead><tr><th>英雄模板</th><th>平均生命</th><th>均伤</th><th>命中</th><th>闪避</th><th>抗性</th><th>四人速度</th><th>一手治疗</th><th>M 基准</th></tr></thead><tbody>'+[[1,'学徒',25.5,7,90,5,30,'1 / 4 / 5 / 7',5],[3,'老手',36,10,100,15,50,'2 / 5 / 6 / 8',7],[5,'冠军',46.5,13,110,25,70,'3 / 6 / 7 / 9',9]].map(([h,...v])=>tr([...v,f(O.base[h],5)])).join('')+'</tbody></table></div>';
$('validationText').innerHTML='<aside><b>判读标准</b>　暂以场景 CV 超 15% 标为敏感。'+(R.length-3)+' 个正分档中，场景 CV 的第 95 百分位为 '+pct(O.stats[0][8])+'。超线 '+risk.length+' 档，'+risk.map(a=>label(a)+' '+pct(a.cv)).join('、')+'。3 条过关传送为零。<br>同种常规怪的 '+O.pairs+' 组相邻升档中，固定 P 上升 '+(O.pairs-O.down.length)+' 组。多档家族中最大的 D 变异系数为 '+family[0][1]+' '+pct(family[0][4])+'。不同种类和体型之间仍有明显强弱差距，尤其是首领与场物。</aside>';
$('vg').innerHTML=O.stats.map(x=>tr(x.map((v,i)=>i===0||i===1||i===9?v:i>=6?pct(v):f(v)))).join('');
$('familyStats').textContent='各家族 D 方差的中位数为 '+f(med(family.map(a=>a[5])))+' 分²。每组只有两到三个档位，低离散说明相对强度随档位变化较小，不能推断实际胜率。';
$('family').innerHTML=family.map(([id,n,count,p,d,v])=>tr([n,count,pct(p),pct(d),f(v),R.filter(a=>a.id===id).map(a=>f(a.matched,1)).join(' → ')])).join('');
$('oof').innerHTML=[['仅总生命',O.tests.hp],['完整单体成本',O.tests.power]].map(([n,v])=>tr([n,pct(v[0]),pct(v[1]),f(v[2],5),f(v[3],4),pct(v[4])])).join('');
$('err').innerHTML=O.tests.errors.map(([n,name,h,y,v,e,j])=>tr(['E'+n,name,h,f(y),f(v),pct(e),j+1])).join('');
function select(id,t,vals){$(id).innerHTML='<option value="">'+t+'</option>'+uniq(vals).map(x=>'<option>'+esc(x)+'</option>').join('')}
select('pack','全部内容包',R.map(a=>a.dlc));select('type','全部类别',R.map(a=>a.cat));select('tier','全部等级',R.map(a=>a.level));
R.forEach((a,i)=>{a.order=i;a.unit=a.score/a.size;a.gap=Math.abs(a.score-a.wiki);a.words=[a.nm,a.base,a.en,a.id,a.tid,a.race,a.where,a.tier,a.note,a.ex.map(k=>[k[0],k[1],k[8],k[9],k[10]])].join(' ').toLowerCase()});
const parts=o=>Object.entries(o).map(([s,v])=>'<span class="key">'+s+' '+f(v,3)+'</span>').join('');
let cur=[];
function render(){
 let sort=$('sort').value,kw=$('q').value.toLowerCase().trim().split(/\s+/);
 cur=R.filter(a=>kw.every(w=>a.words.includes(w))&&['type','pack','tier'].every((s,j)=>!$(s).value||$(s).value===[a.cat,a.dlc,a.level][j])).sort((a,b)=>sort==='order'?a.order-b.order:b[sort]-a[sort]);
 $('tot').textContent=uniq(cur.map(a=>a.id)).length+' 单位 / '+cur.length+' 档 / '+cur.reduce((n,a)=>n+a.ex.length,0)+' 条技能';
 $('body').innerHTML=cur.map(a=>'<tr><td><button class="pick" aria-expanded="false" data-i="'+a.order+'">'+esc(a.nm)+(a.diff.length?' *':'')+'</button><small>'+esc(a.cat+' · '+a.zone)+'</small></td><td>'+esc(a.tier)+'<small>Lv.'+a.level+' · '+a.size+' 格</small></td><td class="num"><b>'+f(a.score,1)+'</b></td><td class="num"><em>'+f(a.matched,1)+'</em></td>'+[a.unit,a.parts.击破,a.cost-a.parts.击破,a.cost].map((v,i)=>'<td class="right">'+f(v,i?2:1)+'</td>').join('')+'<td class="right '+(a.cv>.15?'warn':'')+'">'+(a.cost?pct(a.cv):'—')+'</td><td>'+esc(a.noteForScore||a.ex.slice().sort((x,y)=>y[7]-x[7])[0]?.[0]||'无独立招式')+'</td></tr>').join('')||'<tr><td colspan="10">无匹配记录，可重置筛选。</td></tr>';
 $('sheet').scrollTop=0;
}
function show(a){
 const s=a.stats;
 return '<tr><td class="detail" colspan="10"><h3>'+esc(label(a))+'　'+esc(a.en)+'</h3><p>'+esc(a.tid)+'　'+esc(a.race)+'　'+esc(a.dlc)+' · '+esc(a.where)+'　<a target="_blank" rel="noreferrer" href="'+esc(a.src)+'">原条目 ↗</a></p><p>'+esc(a.lore)+' <b>'+esc(a.noteForScore||'')+'</b></p><p>生命 '+s[0]+'　闪避 '+s[1]+'　防御 '+s[2]+'%　速度 '+s[3]+'　行动 '+a.act+'　五抗（晕 / 腐 / 流 / 减 / 移） '+s.slice(4).join(' / ')+'　留尸 '+a.corp+'　隐身 '+a.hidden+' 轮　隐身暴击加值 '+a.stealthCrit+'%</p>'+
 '<p>先于单名英雄的平均概率 '+pct(a.first)+'　英雄命中率 '+pct(a.hit)+'　命中后有效均伤 '+f(a.shot)+'　估计暴露 '+f(a.turn)+' 轮　同档总成本 '+f(a.mcost)+' 手</p>'+parts(a.parts)+
 '<p>固定 C = '+f(a.cost,4)+'，固定 P = '+f(a.score,2)+'。每行贡献为 λ × V，合计再加击破和场面。负值代表降低英雄负担。下表按固定老手模板计算。</p>'+
 (a.ex.length?'<table><thead><tr><th>招式与对象</th><th>触发</th><th>预计次数 λ</th><th>命中 / 人数</th><th>每次 V</th><th>贡献</th><th>每次效果与依据</th></tr></thead><tbody>'+a.ex.map(k=>'<tr><td><b>'+esc(k[0])+'</b><small>'+esc(k[19]+' · '+k[14])+'<br>'+esc((k[11]||'—')+' → '+k[13]+' '+k[12])+'</small><small>直伤 '+(k[15][0]==null?'—':k[15].join('–'))+'　命中 '+(k[16]??'—')+'　暴击 '+(k[17]??'—')+'</small></td><td>'+k[2]+'</td><td>'+f(k[3],3)+'</td><td>'+pct(k[4])+' / '+f(k[5])+'</td><td>'+f(k[6],3)+'</td><td><b>'+f(k[7],3)+'</b></td><td>'+esc(k[8])+'<small>'+esc([k[9],k[10],k[18]].join(' '))+'</small>'+parts(k[20])+'</td></tr>').join('')+'</tbody></table>':'<p>未列独立技能，检查场面和击破项。</p>')+
 '<p>场景方差 '+f(a.var)+' 分²　'+O.variants.map((n,i)=>'<span class="key">'+n+' '+f(a.scenes[i],1)+'</span>').join('')+'</p><p class="meta">'+esc(a.flag)+'　'+esc(a.diff.join('，'))+'　仅将可比项换成 Wiki 数据后 P = '+f(a.wiki,2)+'。其余项和基准保持不变。</p></td></tr>'
}
$('body').onclick=e=>{let b=e.target.closest('.pick');if(!b)return;let row=b.closest('tr'),open=b.getAttribute('aria-expanded')==='true';if(open)row.nextElementSibling.remove();else row.insertAdjacentHTML('afterend',show(R[+b.dataset.i]));b.setAttribute('aria-expanded',!open)};
const controls=['q','type','pack','tier','sort'];controls.forEach(x=>$(x).oninput=render);
function reset(cat=''){controls.forEach(x=>$(x).value='');$('sort').value='order';$('type').value=cat;render()}
$('reset').onclick=()=>reset();$('mob').onclick=()=>reset('常规敌人');$('boss').onclick=()=>reset('首领');
function save(name,rows){let csv=rows.map(row=>row.map(x=>'"'+String(x??'').replaceAll('"','""')+'"').join(',')).join('\r\n');let a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['\ufeff',csv],{type:'text/csv;charset=utf-8'}));a.download=name+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),2000)}
$('csv').onclick=()=>save('一代怪物强度',[['档位ID','基础ID','单位','类别','内容包','档位','等级','体型','生命','闪避','防御','速度','晕抗','腐抗','流抗','减抗','移抗','行动','留尸','隐身','固定P','同档D','每格P','固定成本','同档成本','场景CV','方差','Wiki替换P','计分条件','成本分解',...O.variants],...cur.map(a=>[a.tid,a.id,a.nm,a.cat,a.dlc,a.tier,a.level,a.size,...a.stats,a.act,a.corp,a.hidden,a.score,a.matched,a.unit,a.cost,a.mcost,a.cost?a.cv:'',a.var,a.wiki,a.noteForScore,JSON.stringify(a.parts),...a.scenes])]);
$('skills').onclick=()=>save('一代逐招强度',[['档位ID','单位','招名','技能ID','触发','λ','命中','人数','V','贡献','标签','原效果','附注','启动位','目标位','阵营','范围','直伤','基础命中','暴击','位移','方式','每招成本分解'],...cur.flatMap(a=>a.ex.map(k=>[a.tid,a.nm,...k.slice(0,20),JSON.stringify(k[20])]))]);
render();
</script></body></html>"""

def build(out):
    audit=(docs/'暗黑地牢1单体强度因素核对.md').read_text(encoding='utf8')
    def table(group):
        return ''.join('<tr>'+''.join('<td>'+html.escape(z.strip())+'</td>' for z in l.split('|')[1:-1])+'</tr>' for l in group.splitlines() if l.startswith('| F'))
    content=template.replace('@@FACTORS@@',table(audit.split('## 第二轮')[0])).replace('@@NOTES@@',table(audit.split('## 第二轮')[1]))
    return content.replace('@@DATA@@',json.dumps(out,separators=(',',':'),ensure_ascii=False,allow_nan=False).replace('<','\\u003c'))
def regression(out):
    row={a['tid']:a for a in out['rows']}
    assert len(out['family'])==54 and out['pairs']==94
    assert all(k[3]>=0 and 0<=k[4]<=1 and 0<k[5]<=4 for a in row.values() for k in a['ex'])
    assert all(len(a['scenes'])==len(variants) and abs(a['score']-a['scenes'][0])<.0001 for a in row.values())
    assert all(a['id']=='wiki_dream' for a in row.values() if a['cost']==0)
    assert row['ancestor_nebula_D']['parts']['击破']==0
    assert row['brigand_cannon_A']['act']==0 and row['brigand_cannon_A']['parts']['直伤']>0
    assert row['fishman_crabby_B']['parts']['持续']>row['fishman_crabby_B']['parts']['直伤']
    assert row['skeleton_courtier_A']['ex'][0][4]==.825
    assert row['prophet_A']['ex'][1][5]==1.5
    assert row['prophet_A']['ex'][0][7]==0
    assert row['brigand_cannon_A']['ex'][1][7]<0
    assert row['spider_webber_A']['parts']['控制']>0
    assert all(len(a['ex'])==len(by[i]['skills']) for i,a in row.items())
    assert out['tests']['power'][2]<out['tests']['hp'][2]
if __name__=='__main__':
    report=run()
    regression(report)
    result=build(report)
    path=docs/'暗黑地牢1怪物强度.html'
    if '--check' in sys.argv:
        assert path.read_text(encoding='utf8')==result, 'Published report needs refresh'
        print('CHECK OK')
    else:
        path.write_text(result,encoding='utf8')
        print(path)
