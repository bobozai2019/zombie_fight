"""重建《暗黑地牢 1》技能强度。Python 3.10+，无第三方依赖。
从工作区根目录执行 python tool/dd1-skill-score.py [--test]。不联网。"""
from pathlib import Path
import re, json, statistics as st, math, sys, hashlib, html
from functools import lru_cache
from collections import defaultdict
base=Path(__file__).resolve().parents[1]/'docs/research'
def read(name):return (base/name).read_text(encoding='utf-8-sig')
db=json.loads(re.search(r'const db=(.+)',read('暗黑地牢1英雄图鉴.html')).group(1).strip().rstrip(';'))
mon=[json.loads(x.rstrip(',')) for x in read('暗黑地牢1怪物战斗因素与怪物表.html').splitlines() if x.startswith('{"i":')]
pool={l:[r for r in mon if r['cat']=='常规敌人' and r['level']==str(l)] for l in (1,3,5)}
assert [len(a) for a in pool.values()]==[40,53,43]
skills=[r for r in db['skills'] if r[2]==5]
def key(r): return r[0],r[1],r[3]
data={(key(r),r[2]):r for r in db['skills']}
assert len(data)==len(db['skills'])==710 and len(set(map(key,skills)))==142 and len(set(k[:2] for k in map(key,skills)))==140
gear={(r[0],r[1]):r for r in db['gear']}
res={r[0]:r for r in db['res']}
def clamp(x,a=0,b=1):return max(a,min(x,b))
def nums(s):return [float(v) for v in re.findall(r'[+-]?\d+(?:\.\d+)?',s)]
def get(i,l):return data[key(skills[i-1]),l]
def ranks(s):return [int(k) for k in re.findall('[1234]',s)]
# 同层普通攻击、治疗、减压的交换单位。全技能共享，独立于各招的分数。
D=[0,6,7.25,8.5,9.75,11]
H=[0,4.5,5.5,6.5,7.5,8.5]
K=['直伤','持续','控制','攻辅','防护','治疗','压力','阵位','追击','代价']
# 名称 权重 敌方有效格位 剩余敌行动窗 余轮 受伤人数 自身缺血比例 其他伤员缺血比例 受压比例 己方需净化概率 敌当前血量比例
cases=[('开局',.30,'1234',2.25,3.6,1,.12,.22,.55,.08,1),
       ('交锋',.35,'123',1.8,2.6,2,.25,.38,.72,.26,.83),
       ('危局',.20,'134',1.65,2.3,4,.65,.62,.95,.58,.71),
       ('收尾',.15,'12',.9,1.2,3,.32,.42,.84,.32,.48)]
# 模型外部条件。种族从敌人实际行读取，不能由本表观测的条件使用边际概率。
ctx=dict(mark=.26,stun=.16,blight=.19,burn=.23,guard=.13,hide=.10,block=.04,retaliate=.07,
         light=68,gearHit=0,gearDMG=0,melee=0,ranged=0,heal=1,stress=1,allyProt=0,allyDodge=0,
         dot=1,control=1,follow=1,party=4,foeStunBuff=.13,reset=.06,move=.30,virtue=.25,afford=.68)
@lru_cache(None)
def spec(i,l):
 r=get(i,l)
 hero,name,_,form,launch,targ,kind,acc,mul,cr,heal,fx,own,limit,_=r
 a,b=nums(fx),nums(own.replace('-前进','前进'))
 if i==39 and len(b)==8:b=b[:2]+[b[3],b[5],b[7]]
 if i in [13,97] and len(b)==4:b.insert(3,0)
 if i==84 and len(b)==3:b.insert(1,8)
 if i==33 and not b:b=[0,4]
 if i==122:a.pop(2)
 if i==117 and not a:a=[0,0,0]
 atk='敌' in targ
 area='群' in targ
 rg=ranks(launch)
 target=[1,2,3,4] if '随机' in targ else ranks(targ)
 cap=re.search(r'(\d+)次/战',limit)
 return r,a,b,atk,area,rg,target,int(cap[1]) if cap else 99
@lru_cache(None)
def initiative(s,t): return sum(1 if s+x>t+y else .5 if s+x==t+y else 0 for x in range(8) for y in range(8))/64
def fire(n,t,decay=.5):
 total=0
 for j in range(math.ceil(t)):
  total+=n*min(1,t-j)
  n=math.floor(n*(decay if j==0 else .5))
 return total
def hits(rolls,cap,crit):
 return sum(min(cap,x) for x in rolls)/len(rolls)*(1-crit)+min(cap,max(rolls)*1.5)*crit
def critical_value(hero,m):
 # 各职业暴击附益的后续兑现量，用与普通增益相同的边际量纲
 return {'十字军':.15*.6,'强盗':2*.021,'修女':.25*.5,'瘟疫医生':.2*.5,'憎恶':.2*.65,
 '古董商':.10*.7,'弩手':.33*m,'赏金猎人':.33*m,'盗墓贼':.1*.7,'恶女':.33*.24,
 '训犬师':.2*.5,'小丑':.4*.4,'麻风剑士':.1*.8,'老兵':.33*.27,'神秘学者':.25*.48,
 '苦修者':.20*.5,'破盾者':.15*.6,'火枪手':.33*m,'决斗家':.1*.7,'逃离者':2*.021}[hero]
@lru_cache(None)
def avail(hero,form,k):return sum(k in ranks(x[4]) for x in skills if x[0]==hero and (not form or x[3]==form) and '免费' not in x[13])
@lru_cache(None)
def crisis(u,shift,own,virtue=.25):
 # 高压场景的一部分人在下一次12点压力后穿越100/200。其余人有足够的压力余量。
 # 档位 77、82、87、92、97。按当前受压比例抽样。施放转压的人通常留有余量。
 weight=(.09 if own else .42)*u*u
 def loss(stress):
  return (1-virtue)*float(stress>=100) + .20*float(stress>=200)
 return weight*sum(loss(v+12)-loss(max(0,v-shift)+12) for v in (77,82,87,92,97,177,182,187,192,197))/5
def calc(idx,l,case,e,c=ctx):
 r,a,b,attack,area,slots,targs,cap=spec(idx,l)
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
 # 装备席的随机机会。凡不具备施放条件时，另有一手等价常规行动。
 q=len(slots)/4
 if attack and not eligible:q=0
 if '他人' in targ and not others:q=0
 if '≤40%' in limit:q*=float(selflost>=.60)
 if i==142:q*=fireRate
 if form and not free:q*=.5
 if not free and cap!=99:
  q*=min(1,cap/((1-c['reset'] if '每波' in limit else 1)*3))
 if i==29 or i==33:q*=min(1,2/(3*(1-c['reset'])))
 # 条件成立时评估一次实际动作
 z=[0.]*10
 def add(k,v):z[k if v>=0 else 9]+=v
 def future(x):return min(R-1 if not free else R,x)*c['follow']
 def window(x):return min(R,x)*c['follow']
 def opp(x):return min(T,x)*c['follow']
 def speedgain(x,t=3):return (initiative(speed+x,spd)-initiative(speed,spd))*.21*future(t)
 def expose(t):return c["afford"]*window(t)
 def stress(x,own=False):
  return c['stress']*(x/12*(upset if x>0 else 1)+crisis(upset,x,own,c['virtue']))
 def torch(x):return clamp(x,-c['light'],100-c['light'])*(.009 if c['light']<50 else .004)
 def sustain(x,missing,crit=.12):
  return sum((1-crit)*min(missing,y*c['heal'])+crit*min(missing,y*2*c['heal']) for y in x)/len(x)/h
 def rescue(p,miss):return p*(.32 if miss>=.6 else .045)*(.67/res[hero][6])
 def offense(dmg=0,ac=0,cc=0):return .68*(.01*dmg+.008*ac+.011*cc)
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
 acc0=(acc or 0)+c['gearHit']+(c['melee'] if kind=='近战' else c['ranged'])+(c['hide']*b[1] if i==139 else 0)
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
  # 主目标4层，副目标有火时3层，两者按原层数分别结算
  v=[direct(a[0]*j) for j in (4,0,3)]
  damage,kill=[(v[0][j]+(1-fireRate)*v[1][j]+fireRate*v[2][j])/2 for j in (0,1)]
 if attack:
  add(0,phi*damage/d*targetvalue)
  if damage:
   add(8,phi*kill*(.12*first+.06*upset))
   add(9,-phi*c['retaliate']*(1-kill)*.45)
   anycrit=1-(1-p*crit)**n
   add(6,anycrit*stress(3))
   add(3,anycrit*critical_value(hero,m)*future(2))
  if i==134:add(8,p*kill)
 rem=phi*(1-kill)
 # 只计仍存活时可兑现的持续伤害、控制和后续减益。
 def ticks(t):
  # 80% 短窗口、20% 长窗口，未截断时均值保持 T
  return .8*min(.65*T,t)+.2*min(2.4*T,t)
 def dot(ch,val,length,rs):
  normal=clamp((ch-rs)/100)*ticks(length)
  special=clamp((ch+20-rs)/100)*ticks(math.ceil(length*1.5))
  room=max(0,enemyhp-damage)/max(.001,1-kill)
  return rem*min(room,val*((1-crit)*normal+crit*special))*targetvalue*c['dot']/d
 if i in (14,22,23,25,31,38,57,63,68,71,72,73,80,83,107,108,109,116,117,119):
  add(1,dot(*(a[1:4] if i==119 else a[:3]),br if '腐蚀' in fx else lr))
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
  add(1,(min(rem*harm,phi*max(0,enemyhp-damage))+phi*spread)*c['dot']/d*.91)
 if i==142:
  add(1,p*(fire(7,T)-fire(3,T)-fire(4,T))*fireRate*c['dot']/d)
  add(7,p*.16*(1-hpr))
 stun=0
 if '眩晕' in fx and i!=56 and i not in (50,134):
  ch=float(re.search(r'眩晕（基础(\d+)',fx)[1])
  stun=((1-c['foeStunBuff'])*prob(ch,stunr)+c['foeStunBuff']*prob(ch,stunr+50))*(1-u)
  add(2,rem*stun*(.92*first+.25*g+.16*c['retaliate'])*c['control'])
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
  add(2,rem*(1-stun)*prob(float(ch),mr)*(.4*loss+.095*dist*bool(lanes))*(alive>1)*c['control'])
 if '清除全部尸体' in fx:add(7,p*(4-len(field))*.19)
 shift=re.search(r'(前进|后退)(\d)',own)
 if shift:
  delta=(1 if shift[1]=='前进' else -1)*int(shift[2])
  def access(k):return avail(hero,form,k)
  after=[clamp(x-delta,1,4) for x in slots]
  add(7,st.mean([.045*(access(y)-access(x))+.035*abs(x-y)-.022*(party>1)*abs(x-y) for x,y in zip(slots,after)])+.06*c['move']*abs(delta))
 # 标记与揭隐；减益按各自概率与时长。一次施法中的自身收益不随敌数放大。
 if reveal:add(7,phi*conceal*.6)
 if i in (46,52,53,74,104):add(3,rem*(1-m)*opp(a[0])*.5*.72*.65)
 if i in (11,118):add(3,rem*deb(a[1])*opp(a[2])*a[0]*.011)
 if i in (14,31,38,63,107,108):
  add(3,rem*deb(a[4])*opp(a[-1])*min(-a[3],lr if i in (14,107,108) else br)*.0025)
 if i==60:add(3,rem*deb(a[1])*opp(a[2])*min(-a[0],lr)*.0025)
 if i in (20,36,46,95,104):
  j={20:1,36:2,46:1,95:0,104:1}[i]
  add(3,rem*deb(a[j+1])*opp(a[-1] if i==95 else a[j+2])*min(-a[j],max(5,ev+10-5*(l-1)))*.009)
 if i in (14,36,57,92,95,115,118):
  j={14:5,36:5,57:5,92:2,95:2,115:4,118:3}[i]
  add(2,rem*deb(a[j+1])*(initiative(speed,spd+a[j])-reaction)*.43*opp(a[-1]))
 if i in (22,40,45,130):
  j=3 if i==22 else 0
  add(4,rem*deb(a[j+1])*opp(a[-1])*(-a[j])*.009*(.4 if i==130 else 1))
 if i==45:add(4,rem*deb(a[3])*opp(a[-1])*min(-a[2],10)*.012)
 if i in (52,74,102,130):
  j=2 if i in (102,130) else 1
  add(3,rem*deb(a[j+1])*min(-a[j],prot)*opp(a[-1])*.013)
 if i==57:add(3,rem*deb(a[4])*opp(a[-1])*a[3]*.012)
 if i in (92,102):add(4,rem*deb(a[1])*opp(a[-1])*(-a[0])*.008)
 if i==95:add(3,rem*deb(a[5])*opp(a[-1])*a[4]*.011*m)
 if i==115:add(7,rem*prob(a[0],dr)*g*(1+.3*opp(a[1])))
 if i in (4,17,20,50,105,140):add(6,torch(a[0]))
 if i==7:add(6,stress(-a[0])+torch(a[1]))
 if i in (137,141):add(6,torch(a[-1] if i==137 else a[1]))
 # 回复、净化、抗性。危局中选当前最需要治疗的对象，健康者不吃群疗。
 allyhp=st.mean(x[2] for x in gear.values() if x[1]==l)
 selfmiss=hp*selflost
 othermiss=allyhp*otherlost
 if heal:
  if i==110:
   val,duration=nums(heal);add(5,sustain([val],othermiss)*min(duration,R)*.88)
  elif i==111:add(5,sustain([nums(heal)[0]*allyhp/100],othermiss)+rescue(1,otherlost))
  else:
   hh=[int(v) for v in re.findall(r'\d+',heal)]
   x=list(range(hh[0],hh[-1]+1))
   ownheal=targ=='自身'
   miss=selfmiss if ownheal else othermiss
   targets=min(party,wounded) if area else 1
   add(5,targets*(sustain(x,miss,.05 if area else .12)+rescue(1-x.count(0)/len(x),selflost if ownheal else otherlost)))
 if i in (16,29,109,111):
  val=b[0] if i==16 else b[6] if i==29 else b[0]*hp/100
  add(5,sustain([val],selfmiss)*(p if i==16 else 1))
 if i in (103,110):
  chance,tick,length=a if i==103 else b
  resist=(.35 if i==103 else res[hero][3])*100+10*(l-1)
  add(9,-clamp((chance-resist)/100)*tick*min(length,R)*.82/h)
 if i in (26,64,70):
  add(5,ill*(1.75 if i==26 and others else 1)*.94)
 if i==41:add(4,sum(a[:2])*.003*window(a[2]))
 if i==49:add(5,a[0]*.007*min(1,window(a[1])*.48))
 if i in (32,91):add(6,stress(-b[0],True))
 if i in (50,75):
  count=others if i==50 else party
  add(6,count*stress(-a[-2])*a[-1]/100)
  if i==50:add(2,others*(.32*ill+.06*m))
 if i==85:add(6,stress(-a[0])+stress(-a[1]*.055*window(a[2])))
 if i in (109,111):
  add(9,(b[1]*.002+b[2]*.0025)*future(b[4])+speedgain(b[3],b[4]))
 if i==112:
  add(6,c['stress']*(-a[0]/12+crisis(upset,-a[0],False,c["virtue"])));add(9,stress(-b[0],True));add(3,speedgain(b[1],b[2]))
 if i==113:
  add(4,ill*(.5+.6*otherlost)+m*.17)
  add(9,-ill*(.45+selflost*.2))
  add(6,stress(-b[1]*.065*window(b[2])))
  add(4,b[3]*.01*selflost*window(b[4])*.4)
 # 守护、格挡、暴露和反击
 cover=clamp(1-(armor/100+c['allyProt']))*clamp((91+5*(l-1)-dodge-c['allyDodge'])/100)
 if i in (4,43,82,90,92,97,113,130,133):
  length={4:R,43:3,82:3,90:R,92:3,97:2,113:2,130:2,133:2}[i]
  add(4,(.69-cover)*window(length)*.2)
 if i==4:add(4,b[0]/100*expose(R))
 if i==43:add(4,(a[0]*.01*expose(a[1])+a[2]*.008*expose(a[3]))+.36*window(a[5])*(.55+selflost))
 if i in (76,96):
  add(4,.38*window(a[0])*(.65+otherlost)+b[0]*.01*expose(b[1]))
 if i==90:add(4,expose(R)*b[0]/100+window(R)*b[1]*.004)
 if i==120:add(4,min(b[1],R*.71)*cover*.84);add(3,speedgain(b[2],b[3]))
 if i in (13,97,128,132):
  ra,rc={13:(85,.05),97:(90,0),128:(100,.04),132:(100,.04)}[i]
  scale=1+b[2]/100 if i in (13,97) else 1
  rc+=basecrit+(b[3]/100 if i in (13,97) else b[1]/100 if i==128 else 0)
  triggers=(.55 if i==13 else .78 if i==97 else .5)*window(3 if i in (13,97) else 2)
  add(8,triggers*clamp((ra+5-ev)/100,.05,1)*hits([j*scale*(1-prot/100) for j in range(lo,hi+1)],enemyhp,rc)/d)
  if i==132:add(4,b[1]*.01*expose(min(b[0],b[2])))
 if i==129:
  attempts=expose(b[2]);rate=clamp(1-cover+b[1]/100)
  add(4,b[1]/100*(1-(1-rate)**attempts)/max(.001,rate))
 if i==130:add(8,b[1]/100*.45*window(b[2]))
 if i==131:
  add(4,b[6]*.01*expose(b[8])*after.count(int(b[7]))/len(after))
  add(3,speedgain(b[1],b[2])+offense(ac=b[3])*future(b[4]))
  add(7,.22*future(b[5]))
 if i in (61,138):
  active=sum(x>2 or i==61 for x in after)/len(after)
  add(4,active*window(b[1])*.19)
  if i==61:add(3,offense(b[2],0,b[4])*future(b[3]));add(4,b[6]*.01*expose(b[7]))
  else:add(5,active*min(window(b[5]),b[1])*sustain([b[4]],selfmiss)*.83)
 # 属性增益、形态和准备下一招
 if i in (12,21,62,70,89):
  if i==12:buff=offense(b[2],b[0],b[1]);dur=R
  elif i==89:buff=offense(b[1],b[0],b[2])*((lo+hi)/2/d);dur=R
  elif i==62:buff=offense(ac=b[0]);dur=b[1]
  else:buff=offense(b[1],b[0]);dur=b[2]
  add(3,buff*future(dur))
  if i==89:add(9,(b[3]-b[4]*cover)*.01*expose(R))
 if i==27:add(3,offense(a[0])*window(R)+speedgain(a[1],R))
 if i==29:
  add(3,speedgain(b[0],b[1])+offense(b[4])*future(b[5]))
  add(4,b[2]*.0014*window(b[3]))
  add(9,others*stress(-a[0])+stress(-b[7]*min(1.4,R-1),True))
 if i==33:add(6,others*stress(-a[0]));add(3,speedgain(b[0],b[1]))
 if i in (29,33,128,132):
  afterform={29:'兽形',33:'人形',128:'进攻',132:'防御'}[i]
  old,new=[sum(len(ranks(x[4])) for x in skills if x[0]==hero and x[3]==j and '免费' not in x[13]) for j in (form,afterform)]
  add(7,(new-old)/12*.32)
 if i==34:add(3,.5*b[0]/100*min(1,future(b[1]))*.62)
 if i==39:
  add(3,speedgain(b[3],b[4])+b[1]*.003*future(b[4]));add(4,b[2]*.01*expose(b[4]))
 if i==42:add(4,party*a[0]*.01*expose(a[1]))
 if i in (48,52,92):add(3,speedgain(b[0],b[1]))
 if i==64:add(3,speedgain(b[1],R));add(4,b[0]*.01*expose(R))
 if i in (67,69,71):add(9,offense(b[-3])*future(b[-1])+speedgain(b[-2],b[-1]))
 if i in (79,80,82,83,84,85):
  x=b[-4] if i in (82,84,85) else b[-2]
  y=b[-2] if i in (82,84,85) else 0
  chance=clamp(future(8)*.41)*(.93 if i in (79,82) else .65)
  add(8,chance*.5*(x*.01+y*.014))
 if i==81:add(9,(b[1]*.01*expose(R)+speedgain(b[2],R)-b[3]*.0016*future(R)))
 if i==88:add(3,offense(ac=b[0])*future(b[1]))
 if i in (84,98,140):
  turns=others*min(R-.45,a[-1] if i!=140 else b[-1])*c['follow']+future(a[-1] if i!=140 else b[-1])
  if i==84:add(3,turns*offense(0,a[0],a[1])+party*speedgain(a[2],a[3]))
  if i==98:add(3,turns*offense(a[2]*g,a[0],a[1]))
  if i==140:add(3,turns*offense(0,b[0],b[1]*fireRate))
 if i==99:
  add(4,party*a[0]*.01*expose(R));add(6,party*stress(-a[2]*.045*window(R)))
 return z,q

def stat(vals):
 x=list(vals);mu=st.mean(x)
 return [mu,st.pvariance(x),st.pstdev(x),st.pstdev(x)/abs(mu)*100 if mu else 0,min(x),max(x)]
def evaluate(i,l,context=ctx,parity=None):
 r=get(i,l)
 # 2、4级线性混合相邻两个敌人档。每条敌人记录等权。
 levels=[l] if l%2 else [l-1,l+1]
 samples=[]
 for t in levels:
  enemies=pool[t] if parity is None else pool[t][parity::2]
  for case in cases:
   for pos,e in enumerate(enemies):
    z,q=calc(i,l,case,e,context)
    samples.append((case[0],case[1]/len(enemies)/len(levels),z,q,pos%2))
 def average(rows):
  den=sum(x[1] for x in rows)
  q=sum(w*q for _,w,z,q,_ in rows)/den
  cost=int('免费' not in r[13])
  parts=[sum(w*z[k]*chance for _,w,z,chance,_ in rows)/max(.000001,den*q) for k in range(len(K))]
  raw=sum(parts)
  return [100*(1+q*(raw-cost)),q,100*(raw+1-cost) if q else None,parts]
 score,q,raw,z=average(samples)
 casescores=[average([x for x in samples if x[0]==s[0]])[0] for s in cases]
 return dict(i=i,l=l,r=r,z=z,q=q,score=score,raw=raw,sc=casescores,fold=[average([x for x in samples if x[-1]==j])[0] for j in (0,1)])
def merge(entries):
 groups=defaultdict(list)
 for row in entries:groups[tuple(row['r'][:2])].append(row)
 return [dict(name='·'.join(n),score=st.mean(x['score'] for x in g),raw=st.mean(x['raw'] for x in g),sc=[st.mean(x['sc'][k] for x in g) for k in range(4)],fold=[st.mean(x['fold'][k] for x in g) for k in range(2)],ids=[x['i'] for x in g]) for n,g in groups.items()]
def verify(entries):
 assert len(entries)==142
 both=merge(entries)
 assert len(both)==140
 for x in entries:
  assert x['raw'] is not None and 0<x['q']<=1.0000001 and math.isfinite(x['score']),x
  assert abs(x['score']-(100+x['q']*(x['raw']-100)))<1e-7
  assert abs(x['score']-sum(t[1]*v for v,t in zip(x['sc'],cases)))<1e-6
  assert any(abs(k)>1e-7 for k in x['z']),x
 for k in range(7):
  for field in ['score','raw','z','sc']:assert entries[43+k][field]==entries[120+k][field],(k,field)
 return both
def run(levels=range(1,6)):
 result=[]
 for l in levels:
  entries=[evaluate(i,l) for i in range(1,143)]
  merged=verify(entries)
  result.append(dict(l=l,rows=entries,merged=merged))
  print(l,*[[round(v,3) for v in stat(x[field] for x in merged)] for field in ('score','raw')],flush=True)
 return result

def regression(allrows):
 # 校验结算分支与复算，不把“方差小”当成数值正确性的证据。
 assert fire(7,3)==11 and fire(9,1)==9
 assert spec(69,4)[2][0]==1 and spec(33,5)[2][0]==0
 assert spec(84,1)[2]==spec(84,5)[2]
 for tier in allrows:
  l=tier['l'];rows=tier['rows']
  assert (rows[116]['z'][1]==0)==(l<=2)
  assert rows[28]['r'][13].startswith('共2次') and rows[32]['r'][13]==rows[28]['r'][13]
  assert all(x['sc'][0]==100 for x in (rows[108],rows[110]))
  assert all(x['z'][0]==0 for x in rows if x['r'][8]==-1)
  assert all(x['z'][9]<=0 for x in rows)
  assert all(len(x['ids']) in (1,2) for x in tier['merged'])
  assert len({x['name'] for x in tier['merged']})==140
  assert sum(abs(x['score']-100)>1e-7 for x in rows)>135
  for x in rows:
   assert all(math.isfinite(v) for v in [*x['sc'],*x['z'],*x['fold'],x['raw']])
 sample=pool[5][0]|{'stats':[90,22,0,6,35,25,30,25,40],'hidden':0,'size':1}
 def check(i,c=ctx,e=sample):return calc(i,5,cases[0],e,c)
 tank=sample|{'stats':[90,22,60,6,35,25,30,25,40]}
 assert check(114)[0][0]==check(114,e=tank)[0][0] and check(1)[0][0]>check(1,e=tank)[0][0]
 assert check(24)[0][2]>check(24,ctx|{'foeStunBuff':1})[0][2]
 assert check(142,ctx|{'burn':0})[1]==0 and check(142)[1]>0
 assert check(44,ctx|{'mark':1})[0][0]>check(44,ctx|{'mark':0})[0][0]
 assert check(140)[0][3]==check(140,e=sample|{'size':2})[0][3]
 assert check(141)[0][1]>check(141,ctx|{'move':0})[0][1]
 assert check(89)[0][9]<0 and check(110)[0][9]<0
 assert check(24)[0][0]==0 and check(24)[0][2]>0
 assert check(3)[0][2]>check(3,e=sample|{'stats':[90,22,0,6,999,25,30,25,40]})[0][2]
 assert sum(len(t['rows']) for t in allrows)==710
 for tier in allrows:
  rows=tier['merged']
  dif=[abs(r['fold'][0]-r['fold'][1]) for r in rows]
  print('分半 平均绝对差 / 最大差 / 过线数',round(st.mean(dif),2),round(max(dif),2),sum(d<=10 for d in dif))
  print('各场景CV',*(round(stat(x['sc'][j] for x in rows)[3],2) for j in range(4)))
 return True

if __name__=='__main__':
 regression(run())
 print('OK',len(data),'条动作面板')
