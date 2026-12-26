"""暗黑地牢 1 · 英雄技能效果研究 V2。Python 3.10+、NumPy。
直接使用图鉴校验数据，运行模块仅执行数值检查。"""
import runpy, math, json, re, statistics as st, sys, hashlib, itertools
from pathlib import Path
from functools import lru_cache
from collections import defaultdict
import numpy as np
here=Path(__file__).resolve().parent
v1=runpy.run_path(str(here/'dd1-skill-score.py'))
for k in 'base db gear res skills spec get cases pool D H ctx critical_value avail clamp crisis initiative fire hits ranks nums'.split():
 globals()[k]=v1[k]
@lru_cache(None)
def spec(i,l):
 # 卧倒！仅四级将每段的四回合各写了一遍，合并为与其他等级一致的持续字段。
 r,a,b,*rest=v1['spec'](i,l)
 if i==39 and l==4 and len(b)==7:
  assert b[2]==b[4]==b[6]==4
  b=[b[0],b[1],b[3],b[5],b[6]]
 return r,a,b,*rest
assert len(v1['data'])==710

ctx=ctx|dict(friendlyStun=.105,friendlyMark=.17,friendlyGuard=.13,selfStealth=.10,newWave=.06,existingRiposte=.45)
# 编号、类型、名称、自然单位、每单位初价（分）、经济解释。D / H 分别随阶变化。
SPEC="""hit 攻击 直接伤害 生命 D 命中、暴击、防御、击杀截断后的伤害
focus 攻击 射程与随机修正 等价生命 D 直伤和流血腐蚀的后排优先及随机折价
bleed 攻击 流血 生命 D 按抗性、存活窗口与剩余生命截断
blight 攻击 腐蚀 生命 D 与流血分判抗性
fire 攻击 灼烧 生命 D 含格火、衰减、转移净增减
finish 攻击 击杀 手 100 击杀时机与减压机会
extra 行动 击杀续动 手 100 按赐死击杀概率另加一手
stun 控制 眩晕 有效跳过 100 已晕、控制保护、提前死亡均扣除
move 控制 推拉与打乱 手 100 只计未被眩晕取消的行动
order 控制 敌方减速 先手变化 43 速度差改变先手概率
clear 控制 清尸 具 19 空位视为可清尸体的近似
mark 削弱 标记 可追击窗 23.4 按剩余时间、已有标记和连携分摊
expose 削弱 降防 点次 1.3 不能降过现有防御
weaken 削弱 降伤 点次 0.8 只在存在后续敌方行动时计入
miss 削弱 敌方降命中 点次 0.9 乘剩余攻击和减益成功率
lower 削弱 降敌暴击 点次 1.2 敌方可削暴击按至多10点估计
evasion 削弱 降敌闪避 点次 0.9 受原闪避和命中余量限制
vulnerable 削弱 提高被暴击率 点次 1.1 条件目标另乘标记概率
taken 削弱 提高所受伤害 点次 1.2 乘可跟进次数
strip 削弱 削减持续伤害抗性 点次 0.25 乘未来附效机会
heal 恢复 单体治疗 生命 H 单疗遍历区间，逐结果截断缺口
team 恢复 群体治疗 生命 H 按各自缺口和受伤人数
self 恢复 自身治疗 生命 H 含百分比、攻击附带及变身治疗
regen 恢复 持续治疗 生命 H 逐跳扣减缺口，不假设额外受伤
rescue 恢复 濒危救助 手 100 低血比例与正治疗概率的额外风险价值
clean 恢复 净化与转移 手 100 清流血和腐蚀、转出与承受分别计
unstun 恢复 解晕 行动 100 单独输入队友眩晕概率
unmark 恢复 清标记 个 17 单独输入队友被标记概率
stress 精神与光 减压 压力 8.3333333333 乘受压、人数与触发率
crisis 精神与光 压力阈值 手 100 下一击穿越100或200压力的边际风险
torch 精神与光 提高光亮 亮度 0.4 按亮度上限实际增加，低光乘2.25
stressres 增益 压力减免 压力 8.3333333333 预期避免的压力
power 增益 增伤 点次 0.68 1个百分点作用于一次未来机会
acc 增益 命中 点次 0.544 乘后续可攻击次数
crit 增益 暴击 点次 0.748 条件暴击须满足目标状态
speed 增益 速度 先手变化 21 以64种掷骰组合换算
dodge 增益 闪避 点次 1 受击曝光，首次闪避后清除另算
prot 增益 防御 点次 0.8 受击曝光及格挡、守护窗口
resist 增益 抗性与附效概率 手 100 按外加抗性和相应事件概率
healin 增益 受治疗提升 点次 0.7 只计未来有治疗的窗口
special 增益 职业暴击增益 手 100 群攻按至少一次暴击概率
guard 防护 守护与反向守护 代受 38 来袭次数、守护时长与被保护者缺血
block 防护 格挡 有效格挡 84 不能超过余次或来袭次数
rip 防护 反击 生命 D 扣除已覆盖时段后按独立命中和暴击计算
stealth 防护 潜行 受袭机会 28 退后满足条件且可避免攻击
target 防护 自标记引流 手 100 以实际承担者防闪相对全队的差值估算
position 战术 自移与队友让位 手 100 移动前后可用招数和换位代价
reach 战术 射界与形态切换 手 100 可用格数和后续合法动作变化
reveal 战术 揭隐 个 60 隐身目标被命中才计入
breakguard 战术 破守护 手 100 计入守护和禁止再守护
setup 战术 连携蓄势 手 100 撕扯、谢幕、反击强化的未来兑现
selfbleed 代价 友方或自身失血 生命 H 自伤记负，考虑抗性与持续时间
pressure 代价 额外压力 压力 8.3333333333 队友、自身、承接压力均记负
dark 代价 消耗光亮 亮度 0.4 按现有亮度截断
weak 代价 自我虚弱 手 100 伤害与速度的负向变化
burden 代价 承接异常 手 100 受难转入的负担
death 防护 死门抗性 手 100 发生检定的机会乘额外抗性
incoming 代价 额外承伤 手 100 既有命中事件伤害提高
lostheal 代价 施疗衰减 手 100 未来给他人的治疗损失
lostreceive 代价 受疗衰减 手 100 未来本人被治疗的损失
retaliation 代价 触发敌人反击 手 100 存活敌人的预期反击代价
free 行动 免费动作 手 100 节省的普通行动，只在单次比较中计一次"""
meta=[line.split() for line in SPEC.splitlines()]
assert all(len(m)==6 for m in meta)
ids={m[0]:j for j,m in enumerate(meta)}
N=len(ids)
def price(l):
 return np.array([100/D[l] if v=='D' else 100/H[l] if v=='H' else float(v) for _,_,_,_,v,_ in meta])

@lru_cache(None)
def meanhp(l):return st.mean(v[2] for v in gear.values() if v[1]==l)
@lru_cache(None)
def hot(val,n,missing,crit=.12):
 # 对每个暴击分支分别扣减缺口。没有新的来伤。小数回合按末跳概率计算。
 def tick(k,left):
  if k<=0 or left<=0:return 0
  return sum(p*(min(v,left)+tick(k-1,max(0,left-v))) for v,p in ((val,1-crit),(val*2,crit)))
 return (1-n%1)*tick(int(n),missing)+(n%1)*tick(math.ceil(n),missing)
def transfer(left,right,t1,t2,h1,h2):
 return min(h2,fire(left+right,t2))-min(h2,fire(right,t2))-min(h1,fire(left,t1))
@lru_cache(None)
def refresh(p,cap,reset=0.):
 # 三次独立机会。只有发生有效施放才能扣次数，波次重置发生在两手之间。
 states={cap:1.};out=0.
 for _ in range(3):
  new=defaultdict(float)
  for n,w in states.items():
   pp=p if n else 0
   out+=w*pp
   new[n]+=w*(1-pp)*(1-reset)
   if n:new[n-1]+=w*pp*(1-reset)
   new[cap]+=w*reset
  states=new
 return out/3
def riptime(remaining,duration,overlap):
 return max(0,min(remaining,duration)-overlap*min(remaining,duration,1))
def calc(idx,l,case,e,c=ctx,*,skill=None):
 r,a,b,attack,area,slots,targs,cap=spec(idx,l) if skill is None else skill
 i={121:44,122:45,123:46,124:47,125:48,126:49,127:50}.get(idx,idx)
 hero,name,_,form,launch,targ,kind,acc,mul,cr,heal,fx,own,limit,_=r
 _,_,hp,dodge,armor,speed,basecrit,lo,hi=gear[hero,l]
 _,_,field,T,R,wounded,selflost,otherlost,upset,ill,hpr=case
 mh,ev,prot,spd,stunr,br,lr,dr,mr=e['stats']
 d,h=D[l],H[l]
 m=c['mark'];g=c['guard'];u=c['stun'];fireRate=c['burn']
 party=c['party'];tall=e['size'];alive=max(1,len(field)-tall+1)
 others=party-1
 allpos=[int(k) for k in field];eligible=[k for k in allpos if k in targs]
 if i==142:eligible=[k for k in eligible if k+1 in allpos and alive>=2]
 n=min(alive,len(eligible)) if area and attack else (2 if i==142 else 1)
 n=max(1,n)
 free='免费' in limit
 q=len(slots)/4
 if attack and not eligible or '他人' in targ and not others:q=0
 if '≤40%' in limit and selflost<.60:q=0
 if i==142:q*=fireRate
 if form:q*=.5
 z=[0.]*N
 def add(k,v):z[ids[k]]+=v
 if free:add('free',1)
 def future(x):return min(R-1 if not free else R,x)*c['follow']
 def window(x):return min(R,x)*c['follow']
 def opp(x):return min(T,x)*c['follow']
 def speedgain(x,t=3):return (initiative(speed+x,spd)-initiative(speed,spd))*future(t)
 def expose(t):return c['afford']*window(t)
 def stressfx(x,count=1,own=False,scheduled=False):
  add('stress' if x>=0 else 'pressure',count*c['stress']*x*(upset if x>=0 and not scheduled else 1))
  add('crisis',count*c['stress']*crisis(upset,x,own,c['virtue']))
 def torch(x):
  add('torch' if x>=0 else 'dark',clamp(x,-c['light'],100-c['light'])*(2.25 if c['light']<50 else 1))
 def sustain(x,missing,crit=.12):
  return sum((1-crit)*min(missing,y*c['heal'])+crit*min(missing,y*2*c['heal']) for y in x)/len(x)
 def rescue(p,miss,owner=False):
  return p*(.32 if miss>=.6 else .045)*(.67/(res[hero][6] if owner else .67)) if miss>0 else 0
 def offense(dmg=0,ac=0,cc=0,t=1):
  for k,x in (('power',dmg),('acc',ac),('crit',cc)):add(k,x*t)
 reaction=initiative(speed,spd)
 first=.72+.28*reaction
 back=(max(eligible or [1])-1)/3 if not area else (sum(eligible)/max(1,len(eligible))-1)/3
 targetvalue=(1+.14*back)*(.85 if '随机' in targ else 1)
 enemyhp=mh*hpr
 conceal=1 if e['hidden'] and field=='1234' else c['hide']*.35
 reveal='解除潜行' in fx
 bypass='无视守护' in fx
 if attack and not area and not reveal and not '无视潜行' in fx:q*=1-conceal**max(1,len(eligible))
 if i==142 and not eligible:q=0
 acc0=(acc or 0)+c['gearHit']+(c['melee'] if kind=='近战' else c['ranged'])+(c['selfStealth']*b[1] if i==139 else 0)
 p=clamp((acc0-ev+5)/100,.05,1) if attack else 1
 crit0=0 if cr is None else clamp(basecrit+cr)
 crit=crit0
 if i==44:crit+=m*a[1]/100
 if i==134:crit+=(1-crit)*u
 crit=clamp(crit)
 def prob(x,resist):return (1-crit)*clamp((x-resist)/100)+crit*clamp((x+20-resist)/100)
 def deb(x):return prob(x,dr)
 phi=p*n
 cond=0
 if i in (1,6,15,21) and '邪秽' in e['race']:cond+=a[0]
 if i in (100,101) and '异魔' in e['race']:cond+=a[0]
 if i==51 and '人类' in e['race']:cond+=a[1]
 if i==72 and '野兽' in e['race']:cond+=a[3]
 # 已有连携奖励与设置者各分一半。条件伤害按发生率混合。
 if i in (9,44,51,62,119):cond+=a[0]*m*.5
 if i==72:cond+=a[4]*m*.5
 if i==56:cond+=a[0]*u*.5
 if i in (59,62):cond+=a[-1]*c['blight']*.5
 if i==136:cond+=a[1]*fireRate*.5
 if i==34:cond+=b[0]*.25*.5
 if i==81:cond+=.5*(30+75*.42);crit=clamp(crit+.5*.08)
 pierce='无视防御' in fx
 passed=(1-c['block'])*(1 if bypass or area else 1-.2*g)
 def direct(extra):
  scale=max(0,1+(mul or 0)+(c['gearDMG']+cond+extra)/100)*(1 if pierce else 1-prot/100)
  if mul is None or mul<=-1:return 0,0
  rolls=[j*scale for j in range(lo,hi+1)]
  kill=(1-crit)*sum(y>=enemyhp for y in rolls)/len(rolls)+crit*(max(rolls)*1.5>=enemyhp)
  return hits(rolls,enemyhp,crit)*passed,kill*passed
 damage,kill=direct(0)
 if i==142:
  # 灼烧转移按双目标施放前的层数增伤，给身后目标独立时间窗和血量。
  damage=kill=transfergain=0.
  for j,pj in [(1,.35),(4,.40),(7,.25)]:
   for k,pk in [(0,1-fireRate),(1,fireRate/2),(3,fireRate/2)]:
    wt=pj*pk
    left,kl=direct(a[0]*j)
    right,kr=direct(a[0]*k)
    damage+=wt*(left+right)/2
    kill+=wt*(kl+kr)/2
    transfergain+=wt*(1-kl)*(1-kr)*transfer(j,k,T,min(T+.35,R),max(0,enemyhp-left),max(0,enemyhp-right))
  add('fire',p*p*transfergain*c['dot'])
 if attack:
  add('hit',phi*damage)
  add('focus',phi*damage*(targetvalue-1))
  if damage:
   add('finish',phi*kill*(.12*first+.06*upset))
   add('retaliation',-phi*c['retaliate']*(1-kill)*.45)
   anycrit=1-(1-p*crit)**n
   stressfx(3,anycrit,True)
   add('special',anycrit*critical_value(hero,m)*future(2))
  if i==134:add('extra',p*kill)
 rem=phi*(1-kill)
 # 只计仍存活时可兑现的持续伤害、控制和后续减益。
 def ticks(t):
  # 80% 短窗口、20% 长窗口，未截断时均值保持 T
  return .8*min(.65*T,t)+.2*min(2.4*T,t)
 def dot(ch,val,length,rs):
  normal=clamp((ch-rs)/100)*ticks(length)
  special=clamp((ch+20-rs)/100)*ticks(math.ceil(length*1.5))
  room=max(0,enemyhp-damage)/max(.001,1-kill)
  return rem*min(room,val*((1-crit)*normal+crit*special))*c['dot']
 if i in (14,22,23,25,31,38,57,63,68,71,72,73,80,83,107,108,109,116,117,119):
  applied=dot(*(a[1:4] if i==119 else a[:3]),br if '腐蚀' in fx else lr)
  add('blight' if '腐蚀' in fx else 'bleed',applied)
  add('focus',applied*(targetvalue-1))
  assert damage*phi+applied<=enemyhp*n+1e-9 or not q
 if i in (136,137,141):
  burn=a[0];duration=min(T,3)
  def ignite(j):
   if i==137:return fire(j,duration)+deb(a[2])*(fire(j,duration,.5+a[1]/200)-fire(j,duration))
   if i!=141:return fire(j,duration)
   ans=0
   for t in range(math.ceil(min(duration,a[2]))):
    j+=a[3]*(1+c['move'])
    ans+=j*min(1,duration-t);j=math.floor(j/2)
   return ans
  harm=(1-crit)*ignite(burn)+crit*ignite(math.ceil(burn*1.5))
  spread=(alive>1)*(.12 if e['corp']=='否' else .06)*burn*.5
  add('fire',(min(rem*harm,phi*max(0,enemyhp-damage))+phi*spread)*c['dot']*.91)
 stun=0
 if '眩晕' in fx and i!=56 and i not in (50,134):
  ch=float(re.search(r'眩晕（基础(\d+)',fx)[1])
  stun=((1-c['foeStunBuff'])*prob(ch,stunr)+c['foeStunBuff']*prob(ch,stunr+50))*(1-u)
  add('stun',rem*stun*(.92*first+.25*g+.16*c['retaliate'])*c['control'])
 move=re.search(r'(击退|拉近|打乱目标位置)(\d*)（基础(\d+)',fx)
 if move:
  mode,dist,ch=move.groups();dist=int(dist or 2)
  lanes=[k for k in eligible if (mode=='拉近' and k>1) or (mode=='击退' and k<4) or mode=='打乱目标位置']
  def displaced(k):
   new=clamp(k+(dist if mode=='击退' else -dist),1,4)
   if mode=='打乱目标位置':return .32
   pool0=[s for s in e['skills'] if str(k) in s['fromPos']]
   return sum(str(new) not in s['fromPos'] for s in pool0)/max(1,len(pool0))
  loss=sum(displaced(k) for k in lanes)/max(1,len(eligible))
  add('move',rem*(1-stun)*prob(float(ch),mr)*(.4*loss+.095*dist*bool(lanes))*(alive>1)*c['control'])
 if '清除全部尸体' in fx:add('clear',p*(4-len(field)))
 shift=re.search(r'(前进|后退)(\d)',own)
 if shift:
  delta=(1 if shift[1]=='前进' else -1)*int(shift[2])
  def access(k):return avail(hero,form,k)
  after=[clamp(x-delta,1,4) for x in slots]
  add('position',st.mean([.045*(access(y)-access(x))+.035*abs(x-y)-.022*(party>1)*abs(x-y) for x,y in zip(slots,after)])+.06*c['move']*abs(delta))
 if reveal:add('reveal',phi*conceal)
 if i in (46,52,53,74,104):add('mark',rem*(1-m)*opp(a[0]))
 if i in (11,118):add('vulnerable',rem*deb(a[1])*opp(a[2])*a[0])
 if i in (14,31,38,63,107,108):
  add('strip',rem*deb(a[4])*opp(a[-1])*min(-a[3],lr if i in (14,107,108) else br))
 if i==60:add('strip',rem*deb(a[1])*opp(a[2])*min(-a[0],lr))
 if i in (20,36,46,95,104):
  j={20:1,36:2,46:1,95:0,104:1}[i]
  add('evasion',rem*deb(a[j+1])*opp(a[-1] if i==95 else a[j+2])*min(-a[j],max(5,ev+10-5*(l-1))))
 if i in (14,36,57,92,95,115,118):
  j={14:5,36:5,57:5,92:2,95:2,115:4,118:3}[i]
  add('order',rem*deb(a[j+1])*(initiative(speed,spd+a[j])-reaction)*opp(a[-1]))
 if i in (22,40,45,130):
  j=3 if i==22 else 0
  add('miss',rem*deb(a[j+1])*opp(a[-1])*(-a[j])*(.4 if i==130 else 1))
 if i==45:add('lower',rem*deb(a[3])*opp(a[-1])*min(-a[2],10))
 if i in (52,74,102,130):
  j=2 if i in (102,130) else 1
  add('expose',rem*deb(a[j+1])*min(-a[j],prot)*opp(a[-1]))
 if i==57:add('taken',rem*deb(a[4])*opp(a[-1])*a[3])
 if i in (92,102):add('weaken',rem*deb(a[1])*opp(a[-1])*(-a[0]))
 if i==95:add('vulnerable',rem*deb(a[5])*opp(a[-1])*a[4]*m)
 if i==115:add('breakguard',rem*prob(a[0],dr)*g*(1+.3*opp(a[1])))
 if i in (4,17,20,50,105,140):torch(a[0])
 if i==7:stressfx(-a[0]);torch(a[1])
 if i in (137,141):torch(a[-1] if i==137 else a[1])

 allyhp=meanhp(l)
 selfmiss=hp*selflost
 othermiss=allyhp*otherlost
 if heal:
  if i==110:
   val,duration=nums(heal);add('regen',hot(val*c['heal'],min(duration,R),othermiss)*.88)
  elif i==111:
   add('heal',sustain([nums(heal)[0]*allyhp/100],othermiss))
   add('rescue',rescue(1,otherlost))
  else:
   hh=[int(v) for v in re.findall(r'\d+',heal)]
   x=list(range(hh[0],hh[-1]+1))
   ownheal=targ=='自身'
   owner=int(area and wounded==party or ownheal)
   count=min(party,wounded) if area else 1
   for cnt,miss,ratio,isown in [(owner,selfmiss,selflost,True),(count-owner,othermiss,otherlost,False)]:
    if cnt:
     add('team' if area else 'self' if isown else 'heal',cnt*sustain(x,miss,.05 if area else .12))
     add('rescue',cnt*rescue(1-x.count(0)/len(x),ratio,isown))
 if i in (16,29,109,111):
  val=b[0] if i==16 else b[6] if i==29 else b[0]*hp/100
  add('self',sustain([val],selfmiss)*(p if i==16 else 1))
 if i in (103,110):
  chance,tick,length=a if i==103 else b
  resist=(.35 if i==103 else res[hero][3])*100+10*(l-1)
  add('selfbleed',-clamp((chance-resist)/100)*tick*min(length,R)*.82)
 if i in (26,64,70):add('clean',ill*(1.75 if i==26 and others else 1)*.94)
 if i==41:add('resist',sum(a[:2])*.003*window(a[2]))
 if i==49:add('healin',a[0]*min(1,window(a[1])*.48))
 if i in (32,91):stressfx(-b[0],own=True)
 if i in (50,75):
  stressfx(-a[-2],(others if i==50 else party)*a[-1]/100)
  if i==50:
   add('unstun',others*c['friendlyStun'])
   add('unmark',others*c['friendlyMark'])
 if i==85:
  stressfx(-a[0]);add('stressres',-a[1]*.055*window(a[2])*upset)
 if i in (109,111):
  add('lostheal',b[1]*.002*future(b[4]))
  add('lostreceive',b[2]*.0025*future(b[4]))
  add('weak',.21*speedgain(b[3],b[4]))
 if i==112:
  stressfx(-a[0],scheduled=True);stressfx(-b[0],own=True);add('speed',speedgain(b[1],b[2]))
 if i==113:
  add('clean',ill*(.5+.6*otherlost));add('unmark',c['friendlyMark'])
  add('burden',-ill*(.45+selflost*.2))
  add('stressres',-b[1]*.065*window(b[2])*upset)
  add('death',b[3]*.01*selflost*expose(b[4])*.4)
 # 防护效果共享同一个有效来袭强度，区分承受者
 cover=clamp(1-(armor/100+c['allyProt']))*clamp((91+5*(l-1)-dodge-c['allyDodge'])/100)
 if i in (4,43,82,90,92,97,113,130,133):
  length={4:R,43:3,82:3,90:R,92:3,97:2,113:2,130:2,133:2}[i]
  risk=.69 if i==43 else cover
  if i in (4,90):risk*=1-b[0]/100
  if i==82:risk=clamp(risk-b[2]/100)
  if i==43:risk=clamp(risk-a[0]/100)*(1-a[2]/100)
  add('target',(.69-risk)*expose(length)*.3)
 if i==4:add('prot',b[0]*expose(R))
 if i==43:
  add('dodge',a[0]*expose(a[1]));add('prot',a[2]*expose(a[3]))
  add('guard',expose(a[5])*(.55+selflost))
 if i in (76,96):
  add('guard',expose(a[0])*(.65+otherlost))
  add('dodge' if i==76 else 'prot',b[0]*expose(b[1]))
 if i==90:
  add('prot',expose(R)*b[0]);add('resist',window(R)*b[1]*.004)
 if i==120:
  add('block',min(b[1],expose(R))*cover);add('speed',speedgain(b[2],b[3]))
 if i in (13,97,128,132):
  ra,rc={13:(85,.05),97:(90,0),128:(100,.04),132:(100,.04)}[i]
  scale=1+b[2]/100 if i in (13,97) else 1
  rc+=basecrit+(b[3]/100 if i in (13,97) else b[1]/100 if i==128 else 0)
  length=3 if i in (13,97) else 2
  extra=riptime(R,length,c['existingRiposte'] if free else .15)
  triggers=(.81 if i==13 else 1.15 if i==97 else .74)*expose(extra)
  add('rip',triggers*clamp((ra+5-ev)/100,.05,1)*hits([j*scale*(1-prot/100) for j in range(lo,hi+1)],enemyhp,rc))
  if i==132:add('dodge',b[1]*expose(min(b[0],b[2])))
 if i==129:
  attempts=expose(b[2]);rate=clamp(1-cover+b[1]/100)
  add('dodge',b[1]*(1-(1-rate)**attempts)/max(.001,rate))
 if i==130:add('setup',b[1]/100*.65*expose(b[2]))
 if i==131:
  add('dodge',b[6]*expose(b[8])*after.count(int(b[7]))/len(after))
  add('speed',speedgain(b[1],b[2]));offense(ac=b[3],t=future(b[4]))
  add('reach',.22*future(b[5]))
 if i in (61,138):
  active=sum(x>2 or i==61 for x in after)/len(after)
  add('stealth',active*expose(b[1]))
  if i==61:offense(b[2],0,b[4],future(b[3]));add('dodge',b[6]*expose(b[7]))
  else:add('regen',active*hot(b[4]*c['heal'],min(window(b[5]),b[1]),selfmiss)*.83)
 if i==12:offense(b[2],b[0],b[1],future(R))
 if i==89:
  offense(b[1],b[0],b[2],future(R)*(lo+hi)/2/d)
  add('dodge',b[3]*expose(R))
  add('incoming',-b[4]*.01*cover*expose(R))
 if i==62:offense(ac=b[0],t=future(b[1]))
 if i in (21,70):offense(b[1],b[0],t=future(b[2]))
 if i==27:offense(a[0],t=window(R));add('speed',speedgain(a[1],R))
 if i==29:
  add('speed',speedgain(b[0],b[1]));offense(b[4],t=future(b[5]))
  add('resist',b[2]*.0014*window(b[3]))
  stressfx(-a[0],others);stressfx(-b[7]*min(1.4,R-1),own=True)
 if i==33:stressfx(-a[0],others);add('speed',speedgain(b[0],b[1]))
 if i in (29,33,128,132):
  afterform={29:'兽形',33:'人形',128:'进攻',132:'防御'}[i]
  prev,nextset=[sum(avail(hero,f,k) for k in range(1,5)) for f in (form,afterform)]
  add('reach',(nextset-prev)/12*.32)
 if i==34:add('setup',.5*b[0]/100*min(1,future(b[1]))*.62)
 if i==39:
  add('speed',speedgain(b[3],b[4]));add('resist',b[1]*.003*future(b[4]));add('dodge',b[2]*expose(b[4]))
 if i==42:add('dodge',party*a[0]*expose(a[1]))
 if i in (48,52,92):add('speed',speedgain(b[0],b[1]))
 if i==64:add('speed',speedgain(b[1],R));add('dodge',b[0]*expose(R))
 if i in (67,69,71):add('weak',.0068*b[-3]*future(b[-1])+.21*speedgain(b[-2],b[-1]))
 if i in (79,80,82,83,84,85):
  x=b[-4] if i in (82,84,85) else b[-2];y=b[-2] if i in (82,84,85) else 0
  chance=clamp(future(8)*.41)*(.93 if i in (79,82) else .65)
  add('setup',chance*.5*(x*.01+y*.014))
 if i==82:add('dodge',b[2]*expose(b[3]))
 if i==81:
  add('dodge',b[1]*expose(R));add('speed',speedgain(b[2],R));stressfx(-b[3]*.0192*future(R),own=True)
 if i==88:offense(ac=b[0],t=future(b[1]))
 if i in (84,98,140):
  dur=b[-1] if i==140 else a[-1]
  turns=others*min(R-.45,dur)*c['follow']+future(dur)
  if i==84:offense(0,a[0],a[1],turns);add('speed',party*speedgain(a[2],a[3]))
  if i==98:offense(a[2]*c['friendlyGuard'],a[0],a[1],turns)
  if i==140:offense(0,b[0],b[1]*fireRate,turns)
 if i==99:add('dodge',party*a[0]*expose(R));add('stressres',party*(-a[2])*.045*window(R)*upset)
 return z,q

def build(l,*,skill_rows=None):
 # 一次遍历同一批敌方样本，先记录每个情境的触发量，再在合法动作内加权
 levels=[l] if l%2 else [l-1,l+1]
 raw=np.zeros((142,4,N))
 valid=np.zeros((142,4))
 for ix in range(142):
  skill=spec(ix+1,l) if skill_rows is None else skill_rows[ix]
  for j,c in enumerate(cases):
   for t in levels:
    a=np.array([(*v,q) for v,q in (calc(ix+1,l,c,e,skill=skill) for e in pool[t])])
    valid[ix,j]+=a[:,-1].mean()/len(levels)
    raw[ix,j]+=np.mean(a[:,:-1]*a[:,[-1]],axis=0)/len(levels)
   if valid[ix,j]>0:raw[ix,j]/=valid[ix,j]
 return raw,valid

CW=np.array([c[1] for c in cases])
groups=defaultdict(list)
for ix,r in enumerate(v1['skills']):groups[tuple(r[:2])].append(ix)
order=list(groups)
rows=list(groups.values())
def merge(v):
 return np.array([v[g[0]] if len(g)==1 else (v[g[0]]+v[g[1]])/2 for g in rows])
def aggregate(X,V,w=CW):
 denom=V@w
 return np.einsum('iaj,ia->ij',X,V*w)/np.maximum(denom[:,None],1e-12)
def opportunity(ix,p):
 cap=spec(ix+1,5)[-1]
 if ix+1 in (29,33):return refresh(min(1,2*p),cap,ctx['newWave'])/2
 if cap>=3:return p
 return refresh(p,cap,ctx['newWave'] if '每波' in get(ix+1,5)[13] else 0.)
def effective(raw,l):
 # 第二轮：同一角色未来面对的伤害量有限。按每人一次威胁估算，多人治疗分别处理。
 z=raw.copy()
 for i,(_,_,_,_,r,w,*_) in enumerate(cases):
  for k in ('heal','self','team','regen'):
   j=ids[k]
   x=raw[:,i,j]
   unit=H[l]*(w if k=='team' else 1)
   z[:,i,j]=np.minimum(x,unit)+np.minimum(np.maximum(0,x-unit),unit)*.45+np.maximum(0,x-2*unit)*.15
  # 同类效果刷新、后续出手不一定发生。第一轮保留，之后每个完整行动窗的续存率以85%估算。
  surv=sum(min(1,r-t)*.85**t for t in range(math.ceil(r)))/r
  for k in ('power','acc','crit','speed','dodge','prot','healin','stressres','resist','special','setup','lower','order','evasion','reach'):
   z[:,i,ids[k]]*=surv
  # 标记者推动后续多人追击，未来友军行动机会按目标在场时钟估算
  z[:,i,ids['mark']]*=1+.5*min(1,r-1)
 return z
def summary(v):
 return [float(x) for x in (np.mean(v),np.var(v),np.std(v),np.std(v)/abs(np.mean(v))*100,np.min(v),np.max(v),np.sqrt(np.mean((v-100)**2)))]
# 对统一系数做带约束的正则最小二乘。常规攻击和一整次行动的定义固定。
locked={'hit','extra','free','focus'}
def fit(mat,reg=1.0):
 A=mat/100
 n=len(A);scale=np.ones(N)
 lower=np.full(N,.65);upper=np.full(N,1.65)
 for k in locked:lower[ids[k]]=upper[ids[k]]=1.
 # 不用鼓励自伤或机械减轻负面效果的方法求低方差。消耗、代价与相应正项共用一组权重。
 link={'dark':'torch','pressure':'stress','selfbleed':'heal','stressres':'stress','rip':'hit','blight':'bleed'}
 for k in ('weak','burden','lostheal','lostreceive','incoming','retaliation'):
  lower[ids[k]]=upper[ids[k]]=1.
 M=np.eye(N)
 for child,master in link.items():M[ids[child]]=M[ids[master]]
 B=A@M
 S=B.T@B
 P=reg*np.eye(N)*n/140
 G=S+P
 y=B.T@np.ones(n)+P@scale
 for _ in range(180):
  before=scale.copy()
  for j in range(N):
   scale[j]=clamp(scale[j]+(y[j]-G[j]@scale)/G[j,j],lower[j],upper[j])
  if max(abs(before-scale))<1e-11:break
 return M@scale
def matrix():
 old=v1["run"]()
 pack=[]
 for l in range(1,6):
  raw,V=build(l)
  X=effective(raw,l)
  baseprice=price(l)
  x=aggregate(raw,V)
  f=aggregate(X,V)
  ref=np.array([r['raw'] for r in old[l-1]['rows']])
  before=merge(ref)
  first=merge(x@baseprice);second=merge(f@baseprice)
  assert np.allclose(before,[t['raw'] for t in old[l-1]['merged']])
  pack.append(dict(l=l,X=X,V=V,raw=raw,P=baseprice,x=x,f=f,ref=ref,mat=merge(f)*baseprice,first=first,second=second,before=before))
 return pack
def optimize(pack):
 A=np.vstack([p['mat'] for p in pack])
 heroes=[x[0] for x in order[::7]]
 # 五折按职业分配。火枪手与弩手锁在同一折，避免同构技能泄漏。每折4职业，跨级一起留出。
 assert len(heroes)==20 and heroes[6]=='弩手' and heroes[17]=='火枪手'
 heroes[16],heroes[17]=heroes[17],heroes[16]
 mask=np.tile([heroes.index(k[0])%5 for k in order],5)
 cv=np.zeros(len(A))
 for j in range(5):
  test=mask==j
  assert test.sum()==140
  cv[test]=A[test]@fit(A[~test])
 weights=fit(A)
 for i,p in enumerate(pack):
  p['third']=p['mat']@weights
  p['valid']=cv[i*140:(i+1)*140]
 return weights
def overview(pack,weights):
 for p in pack:
  print(p['l'],[tuple(round(x,2) for x in summary(p[k])[:4]) for k in ['before','first','second','third','valid']])
 print('价',[m[2]+str(round(w,3)) for m,w in zip(meta,weights) if abs(w-1)>.01])
 for i in [0,4]:
  p=pack[i]
  ix=np.argsort(p['third'])
  print(i+1,[order[j][1]+str(round(p['third'][j],1)) for j in [*ix[:12],*ix[-12:]]])

def retune(p,*,skill_rows=None):
 # R4：增益拆开保证每种效应都有价格；区分主目标与其余目标的集火机会成本，余量不换成统一保底分。
 z=p['X'].copy()
 for i in range(142):
  r,a,b,atk,aoe,slots,targ,cap=spec(i+1,p['l']) if skill_rows is None else skill_rows[i]
  for j,(scene,w,field,T,R,wounds,sm,om,stress,ill,hpr) in enumerate(cases):
   if not p['V'][i,j]: continue
   v=z[i,j]
   if aoe and atk or i==141:
    n=max(1,len(set(targ).intersection(map(int,field)))) if i!=141 else 2
    # 给主目标满价，次目标会较晚转化为减员。
    for k in ('hit','focus','bleed','blight','fire'):
     v[ids[k]]*=.70+.30/n
   # 多个增益一起时，优先施加到未来仍有输出的队友，不额外提升自身增益。
   if '友单' in r[5] and '速度' in r[11]:
    for k in ('power','acc','crit','speed'):
     v[ids[k]]*=1/.68*.88
   # 当目标可选时，单体解除异常、揭隐和降低抗性按有至少一名适用对象的机会计
   if '解除潜行' in r[11] and not aoe:
    count=max(1,len(set(targ).intersection(map(int,field))))
    if j!=0:
     h=ctx['hide']*.35
     v[ids['reveal']]*=(1-(1-h)**count)/h
   if '友单' in r[5] and '标记' in r[11] and v[ids['unmark']]:
    v[ids['unmark']]*=(1-(1-ctx['friendlyMark'])**3)/ctx['friendlyMark']
   if '友单' in r[5] and v[ids['clean']]:
    # 优先治疗有异常的队友。若是双方净化，自身部分仍按自身概率。
    ratio=(1-(1-ill)**3)/ill
    v[ids['clean']]*=1+(ratio-1)*(1/1.75 if '他人' not in r[5] else 1)
    v[ids['burden']]*=ratio
 return z

def sparse(v):
 return {int(k):round(float(v[k]),10) for k in np.nonzero(v)[0]}
def benefit(pay,prob,alts):
 # 缺少其他可选行动时，改位等公共行动按无技能增量计零。
 remain=1.;delta=0.
 for val,p in sorted(alts,reverse=True):
  delta+=remain*p*max(0,pay-max(0,val))
  remain*=1-p
 return prob*(delta+remain*max(0,pay))
def option(rs,pay):
 # 逐站位、逐场景比较同职业的三个候补技能。双形态只比较当前三招，免费切换单列净收益。
 out=[]
 for r in rs:
  i=r['i']-1
  slots=r['slots'];form=r['r'][3]
  if r['free']:
   out.append(sum(CW[j]*r['v'][j]*max(0,pay[i,j]-100) for j in range(4)))
   continue
  candidates=[s for s in rs if s['i']!=r['i'] and not s['free'] and s['r'][0]==r['r'][0] and s['r'][3]==form]
  combos=list(itertools.combinations(candidates,min(len(candidates),3)))
  total=0
  for j in range(4):
   gate=r['v'][j]*4/len(slots)
   if not gate:continue
   for slot in slots:
    for comb in combos:
     alts=[(pay[s['i']-1,j],min(1,s['v'][j]*4/len(s['slots'])*(2 if form else 1))) for s in comb if slot in s['slots']]
     total+=CW[j]*benefit(pay[i,j],gate,alts)/(4*len(combos))
  out.append(total)
 return np.array(out)
def payload():
 pack=matrix()
 w3=optimize(pack)
 for p in pack:
  p['r3']=p['third'];p['hold3']=p['valid']
  p['final']=retune(p)
  p['mat']=merge(aggregate(p['final'],p['V']))*p['P']
 weights=optimize(pack)
 alltiers=[]
 for p in pack:
  l,X,V,P=p['l'],p['final'],p['V'],p['P']
  ref=p['ref'];score=X@(weights*P)
  f=aggregate(X,V)
  pay=f@(weights*P)
  stages=np.stack([ref,p['x']@P,p['f']@P,p['f']@(w3*P),pay],axis=1)
  rs=[]
  for ix in range(142):
   r=get(ix+1,l)
   legal=float(V[ix]@CW)
   rate=opportunity(ix,legal)
   assert 0<rate<=legal+1e-10
   v=V[ix]*(rate/legal)
   rs.append(dict(i=ix+1,r=r,slots=spec(ix+1,l)[5],free='免费' in r[13],steps=stages[ix].tolist(),
        v=v.tolist(),raw=sparse(p['x'][ix]),x=sparse(f[ix]),by=[sparse(x) for x in X[ix]]))
  opt=option(rs,score)
  for s,num in zip(rs,opt):s['gain']=float(num)
  merged=merge(stages)
  assert np.allclose(merged[:,-1],p['third'])
  assert np.allclose(merged[:,3],p['r3'])
  stats=[summary(v) for v in [*merged.T,p['hold3'],p['valid']]]
  print('阶',l,'均值 / 方差 / CV',[(round(x[0],2),round(x[1],2),round(x[3],2)) for x in stats])
  validation(p,rs,weights,stages,opt)
  alltiers.append(dict(l=l,P=P.tolist(),rows=rs,check=p['valid'].tolist(),stats=stats))
 print('62 维、710 行逐条通过，5 阶共 35 组镜像对照通过')
 return dict(meta=meta,levels=alltiers,weights=weights.tolist(),w3=w3.tolist(),cases=cases,groups=rows)
def validation(p,rs,W,stages,opt):
 l=p['l'];V=p['V'];X=p['final']
 assert len(rows)==140 and len(rs)==142 and np.isfinite(stages).all()
 assert np.all((W>=.65)&(W<=1.65)) and all(W[ids[j]]==1 for j in locked)
 assert all(np.allclose(stages[43+j],stages[120+j]) and abs(opt[43+j]-opt[120+j])<1e-7 for j in range(7))
 assert all(np.allclose(X[43+j],X[120+j]) for j in range(7))
 assert all(np.count_nonzero(X[i])>0 for i in range(142))
 assert np.allclose((V*CW).sum(1),V@CW) and (opt>=0).all()
 for j,r in enumerate(rs):
  assert abs(stages[j,4]-sum(r['x'].get(k,0)*W[k]*p['P'][k] for k in range(N)))<1e-5
  assert all(r['v'][c]==0 or r['by'][c] for c in range(4))
  assert abs(stages[j,4]-sum(CW[c]*r['v'][c]*sum(q*W[k]*p['P'][k] for k,q in r['by'][c].items()) for c in range(4))/(CW@r['v']))<1e-5
  fx=r['r'][11]+r['r'][12]
  if '火把+' in fx:assert X[j,:,ids['torch']].max()>0
  if '火把-' in fx:assert X[j,:,ids['dark']].min()<0
  if '开启反击' in fx:assert X[j,:,ids['rip']].max()>0
  if re.search(r'\+\d+闪避',r['r'][12]) and '反击时' not in fx:assert X[j,:,ids['dodge']].max()>0,(l,j)
  if r['r'][8]==-1:assert not X[j,:,ids['hit']].any()
 assert (X[116,:,ids['blight']].max()>0)==(l>=3)
 assert X[81,:,ids['dodge']].max()>0 and X[80,:,ids['dodge']].min()<0
 assert V[110,0]==V[110,1]==V[110,3]==0 and V[110,2]==1
 assert abs(refresh(.2,2)-(3*.2-.2**3)/3)<1e-9
 assert benefit(21.21,.25,[(10,1)])<benefit(21.21,1,[(10,1)])
 assert benefit(21.21,.25,[(35,1)])==benefit(21.21,1,[(35,1)])==0
 assert transfer(1,1,2,2,100,100)==1 and riptime(1,2,1)==0
 assert abs(hot(5,3,4.56)-4.56)<1e-7 and hot(4,3,0)==0
 assert all(hot(4,n,7)<=7.00000001 for n in [1,1.2,2,2.7,3])
 e=pool[5][0]
 def getz(i,c=ctx,state=cases[2]):return np.array(calc(i,l,state,e,c)[0])
 assert np.allclose(getz(50),getz(50,state=cases[2][:9]+(0,)+cases[2][10:]))
 assert getz(50,ctx|{'friendlyStun':0})[ids['unstun']]==0
 assert getz(50,ctx|{'friendlyMark':0})[ids['unmark']]==0
 assert np.allclose(getz(98,ctx|{'guard':1}),getz(98,ctx|{'guard':0}))
 assert getz(98,ctx|{'friendlyGuard':0})[ids['power']]==0
 assert getz(139,ctx|{'hide':.9})[ids['hit']]==getz(139,ctx|{'hide':.1})[ids['hit']]
 assert np.allclose(p['X'][111,:,ids['speed']],p['final'][111,:,ids['speed']])
 assert getz(7,ctx|{'light':100})[ids['torch']]==0
 for i in (43,76,96,97,120,128,132,138):
  z=getz(i,ctx|{'afford':0.})
  assert not any(z[ids[k]] for k in ('guard','rip','stealth','block','dodge','prot','target'))
 assert getz(128,ctx|{'existingRiposte':0})[ids['rip']]>getz(128)[ids['rip']]
 if l==5:
  assert np.all(np.max(abs(X),axis=(0,1))>1e-9)
  for j in [7,18,82,84,111,138]:
   print(j,rs[j-1]['r'][1],np.round(stages[j-1],2),round(opt[j-1],2))

if __name__=='__main__':
 assert spec(39,4)[2]==[2,13,22,4,4]
 for i in range(1,143):
  assert len({tuple(map(len,spec(i,l)[1:3])) for l in range(1,6)})==1,i
 print('OK',len(payload()['levels']),'档效果')
