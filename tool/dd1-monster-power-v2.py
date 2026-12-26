"""Reproduce DD1 fixed-scale study. python tool/dd1-monster-power-v2.py [--check]
Requires Python 3.10+ and Node. Uses the published V1 evaluator as a frozen comparator.
"""
from pathlib import Path
import collections, copy, functools, hashlib, json, math, random, re, runpy, statistics as st, subprocess, sys
v1=runpy.run_path(str(Path(__file__).with_name('dd1-monster-power.py')))
root,docs,D,teams,by,Context,variants,clamp,prob,hit,num,r,cv=[
    v1[k] for k in 'root docs D teams by Context variants clamp prob hit num r cv'.split()]
variants={**variants,'联合不利':dict(dark=1,res=-10,delay=.27,smart=.32,mark=.65),
          '联合有利':dict(ev=8,pierce=.25,res=10,delay=-.27,stress=16)}
def sample(hp=30,lo=6,hi=10,fx=''):
    a=copy.deepcopy(D[0])
    a.update(tid='standard',id='standard',stats=[hp,10,0,5,50,50,50,50,50],size=1,
             cat='标尺',zone='实验',act=1,hidden=0,stealthCrit=0,corp='否',race='实验')
    k=a['skills'][0]
    k.update(id='basic',nm='标准攻击',kind='近战',fromPos='12',to='12',side='英雄方',
             mode='单体',acc=90,crit=5,dmg=[lo,hi],move='',effect=fx,extra='',tag=[])
    a['skills']=[k]
    return a

def skill(a,k,c,first,reach,rounds):
    mid=a['id']
    revised=dict(k)
    # One gate for conditional buffs. PROT already changes physical survival.
    t=k['effect'].replace('，减益基础率',',减益基础率')
    if mid=='thing':
        t=re.sub(r'防御\+\d+%:HP低于\d+%, *','',t)
        t=re.sub(r':HP低于\d+%','',t)
    revised['effect']=t
    revised['crit']=(-2*c.dark if k['crit'] is None else
                     k['crit']+a['stealthCrit']*min(1,a['hidden']/max(.01,rounds)))
    f=v1['skill'](dict(a,hidden=0),revised,c,first,reach)
    ev=f['ev']
    if k['side']=='英雄方':
        # Only the death-door term depends on remaining life. Other roles have equal treatment price.
        health=[47,33,34,30]
        ranks=[int(i) for i in k['to']]
        pressure=st.mean(36/health[i-1] for i in ranks)
        if '濒死' in ev: ev['濒死']*=pressure
        # Sensitivity to type-specific cover. Neutral against the fixed party.
        cover=c.opts.get('cover',{}).get(k['kind'],0)
        for key in list(ev):
            if key in ('直伤','持续','压力','控制','濒死','资源'):
                ev[key]*=1-cover
        f['labels']+='、目标位'+k['to']
    if k['move']:
        step=num(k['move'],r'(\d)',1)
        ev['控制']-=(.16 if '弱招' in k['extra'] or '退回' in k['extra'] else .045)*step*reach
        f['labels']=f['labels'].replace('自身调位','移动后重算下次可用招')
    if '寄生卵' in t:
        ev['事件']+=f['p']*.55*(num(t,r'HP伤害 (\d+)')-10)*(1/c.heal-1/c.shot)
    if k['id']=='sapper_guard':
        ev['事件']=prob(num(t,r'概率 (\d+)%'))*.66*1.15
    if mid=='esquire' and k['mode']=='反击' and not k['dmg'][1]:
        trigger=next((s for s in a['skills'] if '自身 反击（' in s['effect']),None)
        if trigger:
            scale=1-num(trigger['effect'],r'反击（伤害 -(\d+)')/100
            ev['直伤']=st.mean(trigger['dmg'])*scale*hit(trigger['acc'],c.ev)*.95*.96/c.heal
            f['labels']='推算下界替代值，按启动技均伤与伤害减幅估计，不含独立暴击'
    if getattr(c,'truncate',False) and '持续' in ev:
        # Re-evaluate original survival-weighted tick count with an explicit remaining combat window.
        n=num(t,r'点×(\d+)回合',3)
        horizon=.5+rounds/2+(.0 if c.opts.get('solo') else .5)
        ev['持续']*=sum(.72**j*clamp(horizon-j) for j in range(int(n)))/v1['duration'](n)
        f['labels']+='、按剩余交战时间截断'
    f['v']=sum(ev.values())
    return f

@functools.lru_cache(maxsize=None)
def expected_hits(hp,shot):
    # Discrete renewal equation for uniform 7..13 base rolls scaled by the expected attack mix.
    dmg=[max(1,math.floor(x*shot/10+.5)) for x in range(7,14)]
    t=[0.]
    for i in range(1,int(hp)+1):
        t.append(1+sum(t[max(0,i-d)] for d in dmg)/7)
    return t[-1]

def durability(stats,c,race,iteration):
    hp,dodge,prot,_,_,blight,bleed,_,_=stats
    opts=c.opts
    base=100+5*(c.h-1)
    armor=1-min(.8,prot/100)*(1-opts.get('pierce',.10))
    fire=opts.get('burn',0)
    bane=opts.get('bane',0)*min(2,len(race.split('、')))
    dot=.5*(prob(base-bleed)+prob(base-blight))
    shot=c.shot*(1+bane)*((.8-fire)*armor+.2*(.4*armor+.88*dot)+fire*(.3*armor+.78))
    if iteration>=5 and opts.get('solo'):shot=c.shot*(1-prot/100)
    q=hit(c.acc,dodge)
    return shot,q,(expected_hits(hp,shot) if iteration>=3 else hp/shot+.43)/q

def schedule(keys,normal,w,starts,legal,mid,moves,exposure):
    # Probability mass over (rank, preparation state) for each successive action.
    locations={(i,0):1/len(starts) for i in starts}
    if mid=='crocodile': locations={(4,0):1.}
    gaps=[(0,.45),(1,.35),(2,.20)] if mid.startswith('ectoplasm') else [(0,1)]
    for turn in range(math.ceil(moves)):
        after=collections.defaultdict(float)
        for (pos,stage),mass in locations.items():
            pool=[j for j,k in enumerate(keys) if normal[j] and legal(k,pos)]
            if mid=='crocodile':
                if stage==2: pool=[j for j in pool if keys[j]['id']=='submerge_nuke']
                else: pool=[j for j in pool if keys[j]['id']!='submerge_nuke' and
                            (keys[j]['id']!='submerge' or stage==1)]
            for free,prior in gaps:
                allowed=[j for j in pool if free>={'summon_big_slime':2,'summon_slime':1,'summon_little_slime':1}.get(keys[j]['id'],0)]
                if not allowed:
                    after[pos,stage]+=mass*prior
                    continue
                dup=collections.Counter(keys[j]['nm'] for j in allowed)
                norm=sum(w[j]/dup[keys[j]['nm']] for j in allowed)
                for j in allowed:
                    k=keys[j]
                    p=mass*prior*w[j]/dup[k['nm']]/norm
                    exposure[j]+=p*min(1,moves-turn)
                    step=int(num(k['move'],r'(\d)'))*(-1 if '前进' in k['move'] else 1)
                    dest=clamp(pos+step,min(starts),max(starts))
                    state={'move_from_right':1,'move_from_left':1,'submerge':2,'submerge_nuke':0}.get(k['id'],stage)
                    after[dest,state]+=p
        assert abs(sum(after.values())-1)<1e-7
        locations=after
def estimate(a,c,iteration=5,alt=False):
    c=copy.copy(c)
    c.truncate=iteration>=5
    if iteration==1:
        if a['id']=='standard':
            a=copy.deepcopy(a)
            a['skills'][0]['fromPos']='1234'  # always at rank 1
        return v1['estimate'](a,c,alt)
    mid=a['id']; keys=a['skills']; size=a['size']
    hp,dodge,prot,spd,stun,blight,bleed,weak,push=[w if alt and w is not None else f for f,w in zip(a['stats'],a['wiki']+[None]*9)]
    opts=c.opts
    base=100+5*(c.h-1)
    first=st.mean(int(spd+x>v+y) for x in range(1,9) for y in range(1,9) for v in c.spd)
    if a['zone'] not in ('极暗地牢','农庄','农庄及游荡','破盾者梦魇'):
        first*=1-opts.get('surprise',0)
    fire=opts.get('burn',0)
    stats=[hp,dodge,prot,spd,stun,blight,bleed,weak,push]
    shot,hitrate,attacks=durability(stats,c,a['race'],iteration)
    share=0
    if mid=='thing':
        t=next(k['effect'] for k in keys if 'HP低于' in k['effect'])
        threshold=prob(num(t,r'HP低于(\d+)'))
        late=durability([hp,dodge,prot+num(t,r'防御\+(\d+)'),*stats[3:]],c,a['race'],iteration)[2]
        attacks=attacks*(1-threshold)+late*threshold
        share=late*threshold/attacks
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
        members=[x for x in D if x['id'].startswith('formless_') and x['tid'][-1]==a['tid'][-1]]
        pool=1/st.mean(1/durability(stats if x['tid']==a['tid'] else x['stats'],c,x['race'],iteration)[2] for x in members)
        budget=pool/4
        special='假设四种部位各一，按平均命中伤害共享轮数。每行承担四分之一击破量'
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
        ratio={'D':4/11,'E':3/11,'F':4/11}
        pool=1/sum(frac/durability(stats if a['tid'][-1]==i else by['countess_'+i]['stats'],c,a['race'],iteration)[2] for i,frac in ratio.items())
        budget=pool*ratio[a['tid'][-1]]
        special='三态共池，按 2、1.5、2 轮加权，三行合看一次完整遭遇'
    elif mid=='statue_head':special='石盾破坏前后各取一半时间'
    elif mid in ('brigand_cannon','brigand_fuseman'):special='假设点火者共存，不与炮组直接相加'
    elif mid=='ancestor_flawed':passive=-.45;special='击杀推进阶段'
    elif mid=='crow':budget=min(16,budget);special='至离场最多四轮'
    if mid=='brigand_barrel': budget*=.45
    if mid=='wiki_fungus': budget*=.45
    if mid=='thing':special='低血量防御进击破量，其他增益仅按低血量时间分支计入'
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
    if opts.get('solo'): delay=passive=0
    rounds=max(.12,budget/4+first-.5+delay)
    if mid.startswith('formless_'):rounds=pool/4
    if mid=='countess':rounds=budget/4
    if mid=='crow':rounds=min(rounds,4)
    if mid in ('corpse_crystal','castellan') or mid.startswith('seed_'):rounds=min(rounds,1)
    if mid=='wiki_dream':rounds=0
    if mid=='ancestor_pod':rounds=min(rounds,2)
    # Successful hero counters subtract opportunities, not fixed points.
    cc=1-.115*(.85*prob(base-stun)+.15*prob(base-stun-50))-.055*prob(base-weak)
    if opts.get('solo'): cc=1
    moves=rounds*count*cc
    if count and budget>0 and not opts.get('solo'):
        budget*=1-.04*prob(base-weak)
    starts=list(range(1,6-size))
    if mid in ('standard','drowned_anchor') or opts.get('solo'): starts=[1]
    def legal(k,pos):
        return not k['fromPos'] or any(str(i) in k['fromPos'] for i in range(pos,pos+size))
    data=[]; normal=[]; w=[]; exposure=[]; types=[]
    for j,k in enumerate(keys):
        name=k['nm']; e=k['extra']; mode=k['mode']
        reach=st.mean(int(legal(k,pos)) for pos in starts)
        f=skill(a,k,c,first,reach,rounds)
        data.append(f)
        t='常规'; freq=None
        if mode=='反击':
            t='条件反击'
            freq=budget*{'esquire':.15,'viscount':.24,'snake_rattler':.28,'farmer':.18,'revenant':.32,'brigand_barrel':.9}.get(mid,.2)
        elif mid=='brigand_cannon':
            t='点火 / 增援'
            freq=rounds*{'cannon_boom':.38*.65,'cannon_misfire':.38*.35,'cannon_summon':.74}[k['id']]
        elif mid=='wiki_fungus':freq=1;t='禁疗光环'
        elif mid=='curtain':freq=1/len(keys);t='互斥破卵'
        elif name in ('预言','投弹'):freq=rounds;t='先预告，伤害在结算技'
        elif mode=='预告位':freq=rounds*(.8 if mid=='prophet' else .58);t='轮末结算'
        elif name=='暴怒碾压':freq=rounds*.12;t='威尔伯受击'
        elif '回合末有尸体' in e or '消耗尸体' in e:freq=rounds*.38;t='遗体触发'
        elif name=='到汝之造物主身边来':freq=2;t='四人队两次阈值'
        elif name=='惊叫弃巢':freq=.65;t='离场'
        elif mid=='thing' and name=='重返星空':
            freq=max(0,rounds-1)*(share if 'HP低于' in k['effect'] else 1-share);t='第二轮起分支'
        elif mid=='foreman' and name=='搅拌':freq=rounds*.6;t='工人同场'
        elif mid=='brigand_fuseman' and name=='开火！':freq=moves*.7;t='有炮'
        elif mid=='baron' and '卵蛋' in k['effect']:freq=1;t='幕间'
        elif k['id'] in ('kill_self','xform_to_galaxy','pod_die'):freq=1;t='阶段交接'
        elif mid=='drowned_captain' and name=='紧急集合！':freq=rounds*.48;t='轮初补锚'
        elif mid=='fanatic' and name=='正义之怒':freq=rounds*.15;t='救人后反应'
        elif mid=='countess' and k['id'].startswith('transform_'):
            freq=pool/22;t='共用周期转态'
        elif mid=='viscount' and k['id'].startswith('feed_on_'):
            freq=min(rounds,moves/1.25)*{'feed_on_emaciated':.375,'feed_on_average':.375,'feed_on_bloated':.25}[k['id']]
            t='首动进食，最大袋占两动' if k['id']=='feed_on_bloated' else '首动进食'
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
    if mid in ('countess','viscount'):
        moves=max(0,moves-sum(x*(2 if k['id']=='feed_on_bloated' else 1) for k,x in zip(keys,exposure) if k['id'].startswith(('transform_','feed_on_'))))
    schedule(keys,normal,w,starts,legal,mid,moves,exposure)
    if mid in ('esquire','viscount','snake_rattler'):
        duration=sum(x*num(k['effect'],r'反击（[^）]*） ×(\d+)回合') for k,x in zip(keys,exposure) if '自身 反击（' in k['effect'])
        cancel=sum(x*f['p'] for x,f,k in zip(exposure,data,keys) if '解除反击' in k['effect'])
        active=1-math.exp(-duration/max(1,rounds+cancel))
        for j,k in enumerate(keys):
            if k['mode']=='反击':
                exposure[j]*=active
                types[j]='启动后反击，含解除'
    assert sum(x for x,b in zip(exposure,normal) if b)<=moves+1e-6
    out=collections.defaultdict(float)
    out['击破']=budget
    out['场面']=passive
    details=[]
    for j,(f,x,k) in enumerate(zip(data,exposure,keys)):
        if normal[j]:
            reach=st.mean(int(legal(k,pos)) for pos in starts)
            if mid=='crocodile':
                if k['id'] in ('submerge','submerge_nuke'):x*=1-.18*prob(base-push)
            elif mid!='standard' and not opts.get('solo'):x*=1-.18*(1-reach)*prob(base-push)
        for kind,v in f['ev'].items():out[kind]+=v*x
        details.append([k['nm'],k['id'],types[j],r(x),r(f['p']),r(f['n']),r(f['v']),r(x*f['v']),f['labels'],k['effect'],k['extra'],k['fromPos'],k['to'],k['side'],k['mode'],k['dmg'],k['acc'],k['crit'],k['move'],k['kind'],{i:r(y) for i,y in f['ev'].items()}])
    return dict(cost=sum(out.values()),parts={i:r(y) for i,y in out.items()},ex=details,first=r(first),shot=r(shot),hit=r(hitrate),turn=r(rounds),note=special)



def dataset():
    js="const {rows}=require('./tool/dd1-team-power-v4.cjs'); console.log(JSON.stringify(rows.map(q=>[q.n,q.ids])))"
    refs=dict(json.loads(subprocess.check_output(['node','-e',js],cwd=root)))
    def family(line):return '-'.join(sorted(by[i]['id'] for i in line))
    known={family(refs[n]) for n,_,_,_,kind,*_ in teams if kind=='四区常规'}
    groups={}; skip=[]
    for n,z,h,name,kind,x,y,*_ in teams:
        line=tuple(refs[n])
        if any(i not in by for i in line):
            skip.append([n,'缺少配置',line]);continue
        fam=family(line)
        if kind=='四区常规':split='开发'
        elif fam in known:
            skip.append([n,'开发同族',line]);continue
        elif kind=='首领或阶段估分':split='首领外推'
        else:split='其他留出'
        row=groups.setdefault((split,line),dict(n=n,name=name,ids=line,split=split,
           fold=int(hashlib.sha256(fam.encode()).hexdigest(),16)%5,values=[],
           dlc=any(by[i]['dlc']!='本体' for i in line)))
        row['values'].append(.8*x+.2*y)
    # Sharing a lineup across another split would make the estimate optimistic.
    assert len(set(line for _,line in groups))==len(groups)
    for row in groups.values():row['y']=st.mean(row.pop('values'))
    return list(groups.values()),skip

def solve(X,Y):
    # OLS, at most three explanatory features.
    cols=list(zip(*X))
    a=[[sum(x*y for x,y in zip(u,v)) for v in cols+[Y]] for u in cols]
    for i in range(len(a)):
        p=max(range(i,len(a)),key=lambda j:abs(a[j][i]))
        a[p],a[i]=a[i],a[p]
        a[i]=[x/a[i][i] for x in a[i]]
        for j in range(len(a)):
            if j!=i:a[j]=[x-a[j][i]*y for x,y in zip(a[j],a[i])]
    return [v[-1] for v in a]

def features(line,full,mode):
    if mode=='HP':return [1,math.log(sum(by[i]['stats'][0] for i in line))]
    if mode not in ('队伍','终版'):return [1,math.log(max(.01,sum(full[i]['cost'] for i in line)))]
    # A deterministic kill order removes the most incoming burden per point of break cost first.
    seq=list(line)
    if seq==['countess_D']:seq+=['countess_E','countess_F']
    b=sum(full[i]['parts']['击破'] for i in seq)
    waiting=0; threat=0; queue=[]
    for i in seq:
        f=full[i];v=f['parts']['击破']
        delay={'常规敌人':.48,'召唤与部件':.28}.get(by[i]['cat'],0)
        g=f['cost']-v-f['parts']['场面']
        per=g/max(.12,f['turn'])
        queue.append((per/max(.25,v),per,v,delay,f))
    for _,per,v,delay,f in sorted(queue,key=lambda item:-item[0]):
        # Replace the single-target waiting assumption only for regular foes.
        extra=(.8*waiting+.1*(b-v))/4-delay if delay else 0
        threat+=per*max(0,f['turn']+extra)+f['parts']['场面']
        waiting+=v
    b=max(.1,b)
    return [1,math.log(b),math.log1p(max(0,threat)/b)]

def metrics(errors):
    ae=sorted(map(abs,errors))
    return [r(st.mean(ae)),r(st.pvariance(errors)),r(st.mean(errors)),r(ae[math.ceil(.95*len(ae))-1]),len(ae),r(ae[-1])]

def benchmark(data,full,mode,hold=False):
    X=[features(d['ids'],full,mode) for d in data]
    train=[j for j,d in enumerate(data) if d['split']=='开发']
    def fit(fold):
        group=[j for j in train if data[j]['fold']!=fold]
        return solve([X[j] for j in group],[math.log(data[j]['y']) for j in group])
    coefs=[fit(f) for f in range(5)]+[fit(None)]
    errors=collections.defaultdict(list)
    for j,d in enumerate(data):
        split=d['split']
        if split!='开发' and not hold:continue
        beta=coefs[d['fold'] if split=='开发' else 5]
        pred=math.exp(sum(x*y for x,y in zip(X[j],beta)))
        delta=pred/d['y']-1
        d[mode]=[r(pred),r(delta)]
        errors[split].append(delta)
        if d['dlc']:errors['含DLC·'+split].append(delta)
    return {k:metrics(v) for k,v in errors.items()},coefs[-1]

def models():
    fixed=Context(3,{})
    result=[{i:estimate(a,fixed,j) for i,a in by.items()} for j in (1,2,3,5)]
    scales=[estimate(sample(),fixed,j)['cost'] for j in (1,2,3,5)]
    return result,scales

def singles():
    # The separate battle engine has its own move lists. A fresh seed, no refitting.
    code="""const {rows,setup,evaluate}=require('./tool/dd1-team-power-v4.cjs');
    const keys=JSON.parse(require('fs').readFileSync(0,'utf8')), q=[];
    for(const [j,id] of keys.entries()){
      if(!rows.some(a=>a.ids.includes(id))){q.push([id,null]);continue}
      let g=setup({ids:[id],n:9000+j,l:3,mode:'常规'},3)
      if(!g.opt[0]?.length){q.push([id,null]);continue}
      let v=evaluate(g,g.opt[0],4096,260021+j*1031);
      q.push([id,v.cost,v.se/v.cost])
    }console.log(JSON.stringify(q))"""
    keys=[i for i,a in by.items() if a['cat']=='常规敌人']
    raw=json.loads(subprocess.check_output(['node','-e',code],cwd=root,input=json.dumps(keys).encode()))
    out={};missing=[]
    for i,x,*se in raw:
        if x is None:missing.append(i);continue
        pred=estimate(by[i],Context(3,{'solo':True}))['cost']
        prev=estimate(by[i],Context(3,{'solo':True}),3)['cost']
        out[i]=[r(x),r(pred),r(pred/x-1),r(se[0]),r(prev/x-1)]
    return out,missing

def simulate(a,seed,n=8192):
    # Independent turn loop for deliberately simple archetypes; no call to the analytic evaluator.
    rng=random.Random(seed)
    k=a['skills'][0]
    costs=[]
    for run in range(n):
        hp=a['stats'][0]; t=hits=lost=0; injury=0
        stun=[False]*4; resist=[0]*4
        while hp>0:
            t+=1
            order=sorted(range(5),key=lambda j:-([2,5,6,8,5][j]+rng.randint(1,8)))
            for j in order:
                if j==4:
                    target=rng.randrange(2)
                    if rng.random()<.80:
                        crit=rng.random()<.05
                        dmg=1.5*k['dmg'][1] if crit else rng.randint(*k['dmg'])
                        if rng.random()<.96:injury+=.95*dmg
                        if k['effect'] and rng.random()<(.9+.20*crit-resist[target]):stun[target]=True
                elif stun[j]:
                    lost+=1;stun[j]=False;resist[j]=.5
                else:
                    resist[j]=0
                    hits+=1
                    if rng.random()<.95:hp-=rng.randint(7,13)
                    if hp<=0:break
            assert t<200
        costs.append(hits+lost+injury/7)
    return st.mean(costs),st.stdev(costs)/math.sqrt(n)/st.mean(costs)

def equal_power(scale):
    out=[]
    for j,(name,lo,hi,fx) in enumerate([('标准',6,10,''),('高血低攻',2,4,''),('低血高攻',11,17,''),('低伤控制',1,3,'眩晕（140%）')]):
        def power(hp):return 100*estimate(sample(hp,lo,hi,fx),Context(3,{}))['cost']/scale
        hp=min(range(10,51),key=lambda h:abs(power(h)-100))
        value,se=simulate(sample(hp,lo,hi,fx),9103+197*j)
        out.append([name,hp,lo,hi,fx,r(power(hp)),r(value),r(se)])
    for row in out:row.append(r(100*row[6]/out[0][6]))
    return out

def regression(f,scales):
    def freq(i,k):return next(x[3] for x in f[i]['ex'] if x[1]==k)
    def trial(i,change):
        a=copy.deepcopy(by[i]);change(a)
        return estimate(a,Context(3,{}))
    assert all(len(f[i]['ex'])==len(a['skills']) for i,a in by.items())
    assert all(math.isfinite(y['cost']) and y['cost']>=0 and abs(sum(y['parts'].values())-y['cost'])<.001 for y in f.values())
    assert abs(f['brigand_sapper_D']['ex'][3][-1]['事件']-.56925)<.00001
    assert f['prophet_A']['ex'][0][7]==0 and f['prophet_A']['ex'][1][5]==1.5
    for suffix in 'HIJ':
        assert abs(sum(x[3] for x in f['curtain_'+suffix]['ex'])-1)<.0001
    for suffix in 'ABC':
        i='crocodile_'+suffix
        assert 0<freq(i,'submerge_nuke')<=freq(i,'submerge')<=freq(i,'move_from_left')+freq(i,'move_from_right')
        assert len({y['turn'] for k,y in f.items() if k.startswith('formless_') and k[-1]==suffix})==1
        assert freq('drowned_anchor_'+suffix,'anchor_grapple')>0
    assert len({x[3] for i in 'DEF' for x in f['countess_'+i]['ex'] if x[1].startswith('transform_')})==1
    v=f['viscount_C']
    assert sum(x[3]*(1+(x[1]=='feed_on_bloated')) for x in v['ex'] if x[14]!='反击')<=v['turn']*3+.0001
    def clear(a):
        for k in a['skills']:
            k['effect']=k['effect'].replace('自身 反击（','移除（')
    for i in ('viscount_C','snake_rattler_C','esquire_C'):
        assert trial(i,clear)['ex'][-1][3]==0<f[i]['ex'][-1][3]
    def patch(i,s,t):
        def edit(a):
            for k in a['skills']:k['effect']=k['effect'].replace(s,t)
        return trial(i,edit)
    assert patch('thing_C','低于45%','低于5%')['cost']<f['thing_C']['cost']
    assert patch('revenant_C','基础率125','基础率10')['cost']<f['revenant_C']['cost']
    assert patch('countess_D','HP伤害 10','HP伤害 15')['cost']>f['countess_D']['cost']
    q=sample();q['skills'][0]['to']='34'
    assert estimate(q,Context(3,{}))['cost']>scales[-1]
    assert estimate(q,Context(3,{'cover':{'近战':.2}}))['cost']<scales[-1]
    assert trial('esquire_C',lambda a:a['skills'][0].update(move='前进2'))['cost']!=f['esquire_C']['cost']
    assert len({y['turn'] for k,y in f.items() if k.startswith('formless_')})==3

def run():
    data,skip=dataset()
    models_all,scales=models()
    f=models_all[-1]
    regression(f,scales)
    runs={}
    for mode,ix in zip(['HP','一','二','三','队伍','终版'],[0,0,1,2,2,3]):
        runs[mode],beta=benchmark(data,models_all[ix],mode,True)
    assert [runs['终版'][k][4] for k in ('开发','其他留出','首领外推')]==[490,101,60]
    raw=metrics([sum(f[i]['cost'] for i in q['ids'])/q['y']-1 for q in data if q['split']=='开发'])
    alltests=metrics([q['终版'][1] for q in data if q['split']!='开发'])
    solo,missing=singles()
    design=equal_power(scales[-1])
    sensitivity=[]
    for row in data:
        if row['ids'][0].startswith('thing_'):
            i=row['ids'][0]
            a=copy.deepcopy(by[i])
            for k in a['skills']:k['effect']=k['effect'].replace('HP低于45%','HP低于0%')
            hypothetical=estimate(a,Context(3,{}))
            v=features([i],{i:hypothetical},'终版')
            sensitivity.append([i,row['y'],row['终版'][0],math.exp(sum(b*x for b,x in zip(beta,v)))])
        row['y']=r(row['y'])
    stat=dict(solo=metrics([o[2] for o in solo.values()]),prev=metrics([o[4] for o in solo.values()]),
              se=max(o[3] for o in solo.values()),equal=r(cv([o[6] for o in design])),raw=raw,combined=alltests)
    rows=[]
    for i,a in by.items():
        row={k:a[k] for k in ('tid','id','nm','en','dlc','cat','zone','level','tier','size','race','act','corp','hidden','stats','src','diff')}
        row.update(f[i])
        row['meta']=a['note']
        row['scores']=[r(100*m[i]['cost']/s) for m,s in zip(models_all,scales)]
        row['solo']=solo.get(i)
        row['cost']=r(row['cost'])
        row['scenes']=[r(100*estimate(a,Context(3,o))['cost']/scales[-1]) for o in variants.values()]
        assert row['scores'][-1]==row['scenes'][0]
        row['cv']=r(cv(row['scenes'])) if row['cost'] else None
        row['peak']=r(max(abs(x/row['scores'][-1]-1) for x in row['scenes'])) if row['cost'] else None
        rows.append(row)
    for group in ('开发','其他留出','首领外推'):
        seen={i for q in data if q['split']==group for i in q['ids']}
        print(group,len(seen),runs['终版'][group])
    print(stat,sensitivity)
    return dict(rows=rows,tests=data,skip=skip,runs=runs,scales=scales,standard=estimate(sample(),Context(3,{})),
                beta=beta,stat=stat,design=design,missing=missing,scenes=list(variants),sensitivity=sensitivity)

template=r"""<!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>暗黑地牢 1 · 怪物强度表与计算公式</title><style>
*{box-sizing:border-box}html{scroll-padding-top:66px}body{margin:0;color:#272820;background:#f8f6ef;font:15px/1.72 "Microsoft YaHei",system-ui,sans-serif;font-variant-numeric:tabular-nums;--red:#903e2a;--line:#d7d1c0;--green:#236155}main,nav div{width:min(1380px,94vw);margin:auto}nav{background:#252e29;position:sticky;top:0;z-index:4}nav div{display:flex;align-items:center;gap:26px;overflow:auto;white-space:nowrap}nav a{color:#f6eeda;padding:12px 0;text-decoration:none}nav strong{color:#e3bc87;margin-right:auto;font-family:Georgia,serif;letter-spacing:2px}a{color:var(--red);text-underline-offset:4px}h1,h2,h3{font-family:Georgia,"Songti SC",SimSun,serif;line-height:1.32;margin:0}h1{font-size:clamp(29px,3.6vw,52px);margin:34px 0 10px}h2{font-size:26px;margin-bottom:12px}h3{font-size:20px}section{border-top:4px double #544f45;margin:32px 0;padding:20px 0 0}p{margin:9px 0}.cards,.two{display:grid;gap:14px;grid-template-columns:repeat(4,1fr);margin:16px 0}.two{grid-template-columns:1fr 1fr}.cards div,aside,.two div{background:#eeebdf;padding:14px 18px;border-left:3px solid #8e442d}.cards b{display:block;color:var(--red);font:700 32px/1.25 Georgia,serif}small,.meta{font-size:13px;color:#645f54}small{display:block}b{color:var(--red)}em{color:var(--green);font-weight:700;font-style:normal}.bar{display:flex;flex-wrap:wrap;align-items:center;gap:8px;margin:12px 0}.bar input{min-width:160px;flex:1}select,input,button{font:inherit;font-size:14px;padding:7px 10px;border:1px solid #c8bfae;background:#fffcf6;border-radius:3px;color:#323834}button,summary{cursor:pointer}button:hover,summary:hover{color:var(--red);background:#efe5d1}.scroll{overflow:auto;max-height:73vh;border:1px solid var(--line)}table{width:100%;border-collapse:separate;border-spacing:0;font-size:14px;line-height:1.55;text-align:left}td,th{padding:9px 12px;border-bottom:1px solid var(--line);vertical-align:top}th{background:#39433b;color:#f7f4e8;position:sticky;top:0;font-weight:500;white-space:nowrap;z-index:1}tr:nth-child(even){background:#f0ede4}tr:hover{background:#eae5d9}.num,.right{text-align:right;white-space:nowrap}.num{font-weight:bold}#table{min-width:1030px}#table td:first-child{min-width:170px}#table td:last-child{min-width:170px;max-width:280px}.pick{padding:0;border:none;background:none;text-align:left;font-weight:700;color:var(--red);font-size:15px}.pick:before{content:"＋ "}.pick[aria-expanded=true]:before{content:"− "}td.detail{padding:18px;border-left:4px solid #8e442d;background:#ece7d9;white-space:normal}.detail table{background:#fffdf7}.detail th{position:static;background:#645f54}.detail p{overflow-wrap:anywhere}.detail td{max-width:440px!important;min-width:0!important}.detail code{overflow-wrap:anywhere}details{margin-top:13px;border:1px solid var(--line);background:#fcfbf6;padding:0 15px 12px}summary{font-weight:bold;padding:11px 0}details:not([open]){padding-bottom:0}aside{margin:16px 0}.eq{color:#143e34;font:600 17px/1.8 Cambria,Georgia,serif;background:#e6eee7;padding:12px 18px;overflow-wrap:anywhere}.key{display:inline-block;padding:3px 9px;background:#fdfbf4;border:1px solid var(--line);margin:3px;font-size:13px}footer{padding:20px 0 55px}.warn{color:#a34325}.jump{background:#8a3827;color:white;border-color:#8a3827}#tot{margin-left:auto;color:var(--green);font-weight:bold}#factors td:first-child{width:160px;font-weight:bold;color:var(--red)}.nowrap{white-space:nowrap}
@media(max-width:850px){.cards{grid-template-columns:1fr 1fr}.two{grid-template-columns:1fr}nav div{gap:13px;font-size:13px}nav strong{display:none}.cards div{padding:8px}.cards b{font-size:24px}body{font-size:14px}td,th{font-size:13px;padding:7px}#factors td:first-child{width:92px}.bar select{max-width:47%}.scroll{max-height:68vh}.detail p{max-width:85vw}}
@media print{nav,.bar,button:not(.pick){display:none}.scroll{overflow:visible;max-height:none}#table{min-width:auto}.pick,td,th{font-size:10px;padding:3px}tr{break-inside:avoid}body,table{background:white}th{position:static;color:black;background:#eee}}
.detail table{min-width:950px}.detail .scroll{max-width:89vw}td.detail{max-width:88vw!important}.detail p{max-width:87vw}.scroll td:first-child{white-space:nowrap}td.detail{white-space:normal!important}.detail td:first-child{white-space:normal}h3{margin:20px 0 8px}#table td:last-child{min-width:120px}#audit td:nth-child(3){min-width:190px}button:focus-visible{outline:3px solid #227c68}.detail .scroll{max-height:42vh}@media(max-width:850px){td.detail{padding:8px}.detail .scroll{max-width:84vw}.cards{gap:8px}h2{font-size:22px}}h1{font-size:clamp(24px,3vw,37px);margin-top:20px}main{width:min(1440px,96vw)}.formula{display:flex;flex-wrap:wrap;justify-content:space-between;gap:8px;background:#e6eee7;border-left:4px solid #236155;padding:11px 16px;align-items:center;color:#143e34}.formula strong{font:700 21px/1.6 Cambria,Georgia,serif}#table{min-width:980px}#table>tbody>tr>td:not(:first-child){white-space:nowrap}#sheet{max-height:72vh;margin-bottom:20px}#table>tbody>tr>td:first-child:not(.detail){position:sticky;left:0;background:#f8f6ef;z-index:1}#table>thead>tr>th:first-child{position:sticky;left:0;z-index:3}#table>tbody>tr>td:last-child{min-width:72px}#table>tbody>tr>td:first-child:not(.detail){min-width:115px}.detail{max-width:91vw!important}.detail .scroll{width:min(87vw,1340px)}.detail .scroll table{min-width:820px}#table .detail td{white-space:normal}#table .detail th{position:static}#table th:not(:first-child){text-align:right}#table .detail th{text-align:left}#table .detail td:last-child{min-width:210px!important}#table .detail td:first-child{min-width:90px!important}#table .detail p{max-width:84vw}#table .detail{white-space:normal!important}@media print{#sheet{max-height:none}#table{min-width:0}}</style></head><body><main><h1>暗黑地牢 1　怪物强度表与计算公式</h1>
<div class="formula"><strong>P = 100 × C / 4.221212415</strong><strong>C = B + G + S</strong><strong>S = Σ (λᵢ × Vᵢ)</strong></div>
<p>击破成本 B、场面成本 G、技能净负担 S 均按英雄行动计。λᵢ 为技能预计使用次数，Vᵢ 为每次使用的净负担。标准怪 100 分，首领与共用生命的部位按阶段估算。</p>
<details><summary>展开计算公式与参数</summary><p><b>标准怪</b>　生命 30，防御 0%，闪避 10，速度 5，五抗各 50%，单格、前排一号位、每轮一动，无隐身和留尸。从 1、2 位攻击英雄 1、2 位中的一人，命中 90，暴击 5%，伤害 6–10，无特效。采用立即集火。五抗、初始位置和集火时机为研究假设。</p>
<p>固定队伍为十字军、强盗、修女、瘟疫医生。生命依次 47、33、34、30，速度 2、5、6、8。标准英雄命中 100，闪避 15，抗性 50，治疗 7，减压 12。每个档位都用这支队伍，英雄不随怪物升级。</p>
<details open><summary>击破和出手次数</summary>
<p>命中率 q = (命中 − 闪避 + 5) ÷ 100，限制在 5% 至 100%。有效防御系数 a = 1 − min(0.8, 防御率) × 0.9。持续效果成功率 u 为流血、腐蚀两种成功率的均值，各用 110% 减相应抗性，截到 0 至 1。</p>
<p class="eq">J = 10 × [0.8a + 0.2(0.4a + 0.88u)]<br>H(0) = 0　　H(h) = 1 + 平均 H(max(0, h − d))<br>d = 7 至 13 中每个整数 × J / 10，四舍五入，最低为 1<br>B₀ = H(生命) / q　　B = B₀ × (1 − 0.04 × 弱化成功率)</p>
<p>枚举双方速度加 d8 的先手率 I，平手英雄先。典型存活轮数 R = max(0.12, B₀ / 4 + I − 0.5 + 等候轮数)。常规怪等候 0.48 轮，召唤与部件 0.28 轮，标准怪立即集火。行动预算为 R × 每轮行动数，再扣眩晕与弱化预期损失。留尸加 0.13，隐身每轮加 0.23。</p>
<p>按体型允许的起点等权开局。每次先筛可用技能，再按权重分配概率。前进减位、后退加位，下一次按新位置重算。弱招权重 0.42，友军技能 0.8，纯治疗再乘 0.7。同名招式共享权重。对目标位的威胁按各英雄生命修正濒死项。近远程在这支队伍中没有额外抗性差，换队可单设掩护率。</p></details>
<details><summary>技能价值与兑现率</summary><div class="eq">V = (直伤 + 跳伤) / 单次治疗量 + 净压力 / 单次减压量 + 控制与归位 + 属性修正 + 协作 + 资源 + 濒死 + 特殊事件</div>
<p>凡非游戏原生数值的换算比，均为显式建模假设。逐招明细可检查每项贡献。</p>
<div class="scroll"><table><thead><tr><th>计量项</th><th>计算方式</th></tr></thead><tbody>
<tr><td>实际目标</td><td>单体 1，群体按目标位计数，追加为 1 + 概率 × 人数，预告按关联招。位置衰减按各目标平均。英雄向接触数 = 人数 × q。全体假设四人存活，濒死项另乘目标位的平均 36 / 生命。自身或场地没有命中字段时按事件判。</td></tr>
<tr><td>直伤</td><td>接触数 × 0.96 × min(0.95 × [(1−暴率) × 均值 + 暴率 × 1.5 × 上限] × 位置与条件倍率，0.85 × 英雄均血)。0.96 和 0.95 分别代表格挡与减伤。默认标记率 25%，猪王 75%，清标消费再乘 0.85。反击优先采用修正后区间。</td></tr>
<tr><td>流血和腐蚀</td><td>每跳 × 接触数 × 0.9 × [(1−暴率) × 效果成功率 × L(n) + 暴率 × 加成后的成功率 × L(n+2)]。L(n) = 1 + 0.72 + … + 0.72ⁿ⁻¹，表示逐跳留存。再按剩余 1 + R/2 轮的窗口折算可跳次数，单独集火用 0.5 + R/2 轮，尾跳按比例计。成功率以基础减对应抗性，暴击分支加 20 点作近似。并列档位取均值。</td></tr>
<tr><td>压力与濒死</td><td>即时压力乘触发率，恐惧另按概率与 L(n)，减压取负。默认每 12 点一手。压力风险倍率 1 + 0.10 × 0.75 + 0.02，近似折磨、美德、心脏病。暴击额外计 3 压力。濒死风险 = 非格挡接触数 × [5% + min(35%, 25% × 单击生命占比²)] × 33% × 1.5 手。</td></tr>
<tr><td>控制</td><td>晕判定一手，考虑破守与反击加 6%。推拉按 0.20 + 0.19 × 距离。单体乱阵 0.42，整队 1.25。重复洗牌乘 L(n)。捕获 1.65，美德能防时乘 0.9。魅惑 2.4。随机改靶先判状态，再乘改靶率。全部按作用范围和触发机会折算。</td></tr>
<tr><td>属性与支援</td><td>有向幅度 × 受影响人数 × 生效率 × L(n) × 兑现率 0.60 × 各属性系数。命中、闪避、防御为 1，速度每点 0.06，伤害 0.9，暴击 1.05，抗性 0.18。治疗先按缺血封顶，再取 68% 利用率。守护按 0.32 × L(n) × 0.8。分清自损、友方负面、反向保护、吸收、清除和禁疗。</td></tr>
<tr><td>场面与事件</td><td>召唤按空位、数量与上限，普通取 66% 兑现、需遗体取 55%，每只按 1.15 手。胞质体按 0、1、至少 2 可用格分别 45%、35%、20%，另扣反击阻断机会。疾病按触发概率乘 0.45，猩红诅咒乘 0.9。减光每 50 点折一手，强制重走 2.5 手，推进波次不计攻击。</td></tr>
</tbody></table></div>
</details>
<details><summary>联动和特殊机制</summary>
<p><a href="https://darkestdungeon.wiki.gg/wiki/Crocodilian">鳄鱼</a>从四号位开始，蛰伏之惧后才能潜入泥沼，随后才可凶残猎食。<a href="https://darkestdungeon.wiki.gg/wiki/Viscount">子爵</a>每轮先吃血袋，最大袋消耗两动，按冷却近似占四分之一，其余两种平分剩余机会。未逐袋追踪血量。</p>
<p><a href="https://darkestdungeon.wiki.gg/wiki/Countess">伯爵夫人</a>用 2、1.5、2 轮作为三态平均停留时间的假设，每周期各变身一次。血肉按四部位各一共用击破时间。抛锚手固定前排，破卵版本互斥，壁垒盾牌按 75% 召一只。反击先检查启动、持续与解除，再按受击机会计价。绅士缺少独立反击区间时，暂借启动招与伤害减幅估计。</p>
<p>同一事件的条件与效果分开计。星空怪的防御进入击破量，低血量分支按阶段时间加权。寄生扣血读取技能值。反击的减益基础率与效果合并解析。召唤空位、守护、反击覆盖率和阶段停留时间仍有假设，未完整还原游戏 AI。</p></details>
<details><summary>队伍换算公式</summary><p class="eq">队伍行动 = exp(−0.190163 + 1.145606 × ln B + 0.686424 × ln(1 + T / B))</p><p>先按每轮净威胁 ÷ 击破成本从高到低集火。常规与召唤单位的等待时间采用 80% 优先顺序、20% 随机顺序。预计等待轮数 = [0.8 × 排在前面的击破量 + 0.1 × 其余所有击破量] ÷ 4。扣掉单体原设的等待，再加入该时间。T 是各怪每轮净威胁乘修正后的存活时间，加场面成本之和。B 为队伍击破行动之和。伯爵夫人的单行遭遇补齐三个形态。</p>
</details></details>
<div class="bar"><input id="q" aria-label="检索" placeholder="搜索怪物、技能或配置 ID"><select id="dlc" aria-label="版本"></select><select id="cat" aria-label="类别"></select><select id="tier" aria-label="档位"></select><select id="sort" aria-label="排序"><option>强度从高到低</option><option>强度从低到高</option><option>图鉴顺序</option></select><button id="reset">重置</button><button id="export">导出当前表 CSV</button><span id="tot"></span></div>
<div class="scroll" id="sheet"><table id="table"><thead><tr><th>怪物 · 点开技能</th><th>强度 P</th><th>档位 / 形态</th><th>版本</th><th>类别</th><th>击破 B</th><th>场面 G</th><th>技能 S</th><th>总行动 C</th><th>生命</th><th>闪避</th><th>防御 %</th><th>速度</th><th>占格</th></tr></thead><tbody id="list"></tbody></table></div></main><script>
const rows=__DATA__;
const $=id=>document.getElementById(id),put=(id,s)=>$(id).innerHTML=s,esc=x=>String(x??'').replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;'),n=(x,d=2)=>x==null?'—':Number(x).toFixed(d),pct=x=>x==null?'—':n(x*100)+'%',sign=x=>(x>0?'+':'')+n(x,1)
function table(head,body){return '<div class="scroll"><table><thead><tr>'+head.map(x=>'<th>'+esc(x)+'</th>').join('')+'</tr></thead><tbody>'+body.map(row=>'<tr>'+row.map(x=>'<td>'+esc(x)+'</td>').join('')+'</tr>').join('')+'</tbody></table></div>'}
function csv(name,arr){
 const data=arr.map(row=>row.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')
 const a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['\ufeff'+data],{type:'text/csv;charset=utf-8'}));a.download=name+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),5000)
}

const kv=obj=>Object.entries(obj).map(([k,v])=>k+" "+n(v,3)).join("　")
const keys=['dlc','cat','tier'],fields=['名称','强度 P','档位或形态','版本','类别','击破 B','场面 G','技能 S','总行动 C','生命','闪避','防御 %','速度','占格','眩晕抗性','腐蚀抗性','流血抗性','减益抗性','移动抗性','配置 ID']
let shown=[]
keys.forEach((k,i)=>put(k,[['本体与 DLC','全部类别','全部档位'][i],...new Set(rows.map(x=>x[k]))].map(x=>'<option>'+esc(x)+'</option>').join('')))
function values(a){return [a.nm,a.p,a.tier,a.dlc,a.cat,a.parts.击破,a.parts.场面,a.v,a.cost,...a.stats.slice(0,4),a.size,...a.stats.slice(4),a.tid]}
function render(){
 const q=$('q').value.trim().toLowerCase()
 shown=rows.filter(a=>keys.every(k=>!$(k).selectedIndex||a[k]===$(k).value)&&(!q||[a.nm,a.en,a.tid,a.zone,JSON.stringify(a.ex)].join(' ').toLowerCase().includes(q)))
 if($('sort').selectedIndex!=2)shown.sort((a,b)=>($('sort').selectedIndex?1:-1)*(a.p-b.p))
 put('tot',shown.length+' / 327')
 put('list',shown.map((a,j)=>'<tr><td><button class="pick" aria-expanded="false" data-j="'+j+'">'+esc(a.nm)+'</button></td><td class="num"><b>'+n(a.p)+'</b></td>'+values(a).slice(2,14).map((v,i)=>'<td class="right">'+(i>=3&&i<=6?n(v,3):esc(v))+'</td>').join('')+'</tr>').join('')||'<tr><td colspan="14">没有匹配项</td></tr>')
 $('sheet').scrollLeft=$('sheet').scrollTop=0
}
function detail(a){
 return '<p><b>'+esc(a.tid)+'</b>　'+esc(a.zone)+'　预计存活 '+n(a.turn)+' 轮　'+esc(a.note)+'</p><p>'+fields.slice(14,19).map((x,i)=>x+' '+a.stats[4+i]+'%').join('　')+'</p><p>'+kv(a.parts)+'</p>'+
 (a.ex.length?table(['技能','发动 → 目标','预计次数 λ','单次 V','贡献 λ × V','条件和效果'],a.ex.map(k=>[k[0],(k[11]||'任意')+' → '+k[13]+k[12],n(k[3],4),n(k[6],4),n(k[7],4),[k[2],k[9],k[10],kv(k[20])].filter(Boolean).join(' · ')])):'')
}
$('list').onclick=e=>{const b=e.target.closest('button');if(!b)return;const tr=b.closest('tr'),open=b.getAttribute('aria-expanded')==='true';if(open)tr.nextElementSibling.remove();else tr.insertAdjacentHTML('afterend','<tr><td colspan="14" class="detail">'+detail(shown[b.dataset.j])+'</td></tr>');b.setAttribute('aria-expanded',!open)}
for(const k of [...keys,'q','sort'])$(k).oninput=render
$('reset').onclick=()=>{$('q').value='';for(const k of [...keys,'sort'])$(k).selectedIndex=0;render()}
$('export').onclick=()=>csv('暗黑地牢1怪物强度表',[fields,...shown.map(values)])
render()
</script></body></html>"""

def build(report):
    rows=[]
    for src in report['rows']:
        a={k:v for k,v in src.items() if k not in ('scores','scenes','cv','peak','meta','diff','solo')}
        a['p']=src['scores'][-1]
        a['v']=round(a['cost']-a['parts']['击破']-a['parts']['场面'],5)
        assert abs(a['v']-sum(k[7] for k in a['ex']))<0.0001
        rows.append(a)
    return template.replace('__DATA__',json.dumps(rows,ensure_ascii=False,separators=(',',':'),allow_nan=False).replace('</','<\\/'))

if __name__=='__main__':
    result=build(run())
    path=docs/'暗黑地牢1怪物强度表与计算公式.html'
    if '--check' in sys.argv:
        assert path.read_text(encoding='utf8')==result
        print('CHECK OK')
    else:
        path.write_text(result,encoding='utf8')
        print(path)
