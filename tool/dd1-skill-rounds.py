"""DD1 效果强度 V3。运行 python tool/dd1-skill-rounds.py [--test]，Python 3.10+ 与 NumPy。
复用 62 项计价与四情境，仅作计算与校验。"""
import json, runpy, re, math, sys, hashlib
from functools import lru_cache
from pathlib import Path
import numpy as np
here=Path(__file__).resolve().parent
v=runpy.run_path(str(here/'dd1-skill-effects.py'))
for k in 'base rows order get spec merge meta N ids cases CW price pool ctx opportunity option H D summary fit gear locked'.split():
 globals()[k]=v[k]
assert len(rows)==140 and len(meta)==62


def dense(o):
 x=np.zeros(N)
 for k,z in o.items():x[int(k)]=z
 return x
def from4(t):
 l=t['l']
 assert all(r['r']==get(r['i'],l) for r in t['rows'])
 X=np.array([[dense(o) for o in r['by']] for r in t['rows']])
 q=np.array([r['v'] for r in t['rows']])
 return X,q
def meanby(X,q,w=CW):
 return np.einsum('ij,ijk->ik',q*w,X)/np.maximum((q@w)[:,None],1e-12)
def aggregate(X,q,l):
 return merge(meanby(X,q))*price(l)
def foldset(heroes):
 # 复现第四轮的职业分组。火枪手与弩手一起留出，各等级同折。
 heroes=heroes.copy()
 heroes[16],heroes[17]=heroes[17],heroes[16]
 return np.array([heroes.index(name)%5 for name,skill in order])
heroes=[k[0] for k in order[::7]]
fold=foldset(heroes)
assert fold[42]==fold[119] and all(np.sum(fold==f)==28 for f in range(5))
def diagnose(A,method,masks=fold):
 a=np.concatenate(A);mask=np.tile(masks,5)
 w=method(a)
 test=np.zeros(len(a))
 for f in sorted(set(mask)):
  use=mask==f
  test[use]=a[use]@method(a[~use])
 return w,(a@w).reshape(5,140),test.reshape(5,140)
@lru_cache(None)
def threats(l):
 # 压力、无伤、支援等招式不触发普通伤害反击。按每种怪物等权，内部每招等权。
 if l%2==0:return (threats(l-1)+threats(l+1))/2
 seen=[]
 for e in pool[l]:
  sk=[s for s in e['skills'] if s['mode']!='反击' and (s['side']!='英雄方' or (len(s['dmg'])==2 and all(isinstance(n,(int,float)) for n in s['dmg'])))]
  if not sk:continue
  d=np.zeros(4)
  for s in sk:
   if s['side']!='英雄方':continue
   n=max(1,len(set(s['to'])&set('1234'))) if s['mode']=='群体' else 2 if s['mode']=='多目标' else 1
   dm=np.mean(s['dmg'])
   d+=np.array([n,n*int(dm>0),n*int(n==1),n*dm])
  seen.append(d/len(sk))
 a,b,c,h=np.mean(seen,axis=0)
 return np.array([b/a,c/a,h/b,a])
def r5(X,l,*,skill_rows=None):
 z=X.copy()
 damaging,single,mean_hit,targets=threats(l)
 for i in range(142):
  r,a,b,attack,area,slots,targ,cap=spec(i+1,l) if skill_rows is None else skill_rows[i]
  fx,own=r[11:13]
  for j,(_,_,field,T,R,wounded,sm,om,upset,ill,hpr) in enumerate(cases):
   x=z[i,j]
   # 无伤来袭不产生伤害反击。在本人后续回合重新施放会刷新反击。
   if x[ids['rip']]:
    duration=2 if '免费' in r[13] else 3
    n=min(R,duration)
    # 默认免费切换有两向选择，付费动作按装备的四招等权近似刷新概率
    renew=.5 if '免费' in r[13] else .25
    old=ctx['existingRiposte'] if '免费' in r[13] else .15
    orig=n-old*min(1,n)
    net=sum(min(n-t,1)*(1-renew)**t for t in range(math.ceil(n)))-old*min(1,n)
    x[ids['rip']]*=damaging*net/orig
   if x[ids['stealth']]:
    # 潜行仅阻止可选单体；仍会被群攻命中。按实际重叠时段扣除闪避重复收益。
    x[ids['stealth']]*=single
    if x[ids['dodge']]:
     x[ids['dodge']]*=1-single*min(R,b[1])/min(R,b[-1])
   if x[ids['guard']]:
    x[ids['guard']]*=single
   x[ids['block']]*=damaging
   x[ids['incoming']]*=damaging
   # 同一目标的短效攻击强化和位移不能保证所有后续行动都拿去攻击。
   if '潜行' in own and '伤害' in own and not attack:
    for k in ('power','crit'):
     x[ids[k]]*=min(1,1/max(.01,min(R-1,b[3])*.68))
   # 降命中对群攻会影响多条伤害判定。按各档平均受影响人数计算。
   x[ids['miss']]*=targets
   x[ids['lower']]*=targets*damaging
 return z
def marginal_hp(amount,h,mu):
 # 近期交战后还有继续远征的价值。第一段 H 全计，额外段按会再遭几次命中的概率计入。
 # 对比 R4 已经折算的结果，先还原三段，避免重复折损。
 physical=min(h,amount)+min(.45*h,max(0,amount-h))/.45+max(0,amount-1.45*h)/.15
 p=math.exp(-mu)
 second=max(0,1-p*(1+mu))
 third=max(0,second-p*mu*mu/2)
 return min(physical,h)+min(h,max(0,physical-h))*(.10+.90*second)+max(0,physical-2*h)*(.10+.90*third)
def r6(X,l,*,skill_rows=None):
 z=X.copy()
 harmful,single,mean_hit,targets=threats(l)
 for i in range(142):
  r,a,b,atk,area,slots,targ,cap=spec(i+1,l) if skill_rows is None else skill_rows[i]
  for j,(_,_,field,T,R,wounded,sm,om,upset,ill,hpr) in enumerate(cases):
   x=z[i,j]
   # 先按本档每次命中伤害换算成 H，再乘来袭次数、会造成伤害的比例及命中率。
   mu=R*ctx['afford']*harmful*.8*mean_hit/H[l]
   for k in ('heal','self','team','regen'):
    ind=ids[k]
    if x[ind]:x[ind]=marginal_hp(x[ind],H[l]*(wounded if k=='team' else 1),mu)
   # 承接压力的施术者可以主动选择低压窗口。散布给全队的压力要逐个评估。
   # 未受压者仍按一半的未来减压机会成本，阈值另计。
   if x[ids['pressure']]<0:
    transfer=x[ids['stress']]>0 and '他人' in r[5]
    high=upset**3 if transfer else upset
    x[ids['pressure']]*=.5+.5*high
   # 指定单体减压优先选全队有压力的人；原估计仅抽了随机一人。
   if '友单' in r[5] and x[ids['stress']]>0 and x[ids['pressure']]==0:
    n=3 if '他人' in r[5] else 4
    x[ids['stress']]*=(1-(1-upset)**n)/upset
   # 团队异常转移按最需要护理的人处理，承接者可以优先挑安全的时点。
   if x[ids['burden']]<0:x[ids['burden']]*=.5+.5*sm
 return z

def fit7(mat,reg=1.,linkset=('heal team self','power acc crit','expose evasion vulnerable taken strip','miss lower weaken','unstun unmark clean reveal','prot guard','order speed')):
 # 分组后每组只交一次正则罚项。先合并列，再沿用原求解器，映射还原所有单价。
 a=mat.copy()
 # selfbleed 与 heal 的链接由原求解器保留
 for family in linkset:
  i,*children=[ids[k] for k in family.split()]
  a[:,i]+=a[:,children].sum(1)
  a[:,children]=0
 u=fit(a,reg)
 for family in linkset:
  i,*children=[ids[k] for k in family.split()]
  u[children]=u[i]
 return u

def evaluate():
 doc=json.loads(json.dumps(v["payload"](),default=lambda a:a.tolist()))
 assert [list(c) for c in cases]==doc['cases']
 data=[]
 for t in doc['levels']:
  l=t['l'];x,q=from4(t);y=r5(x,l);z=r6(y,l)
  assert np.allclose(price(l),t['P']) and np.all(q@CW>0)
  assert np.isfinite(z).all() and np.all((x==0)==(z==0))
  assert (np.sign(z)==np.sign(x)).all()
  assert np.allclose(meanby(x,q),[dense(r['x']) for r in t['rows']])
  assert np.allclose(z[43:50],z[120:127]) and np.allclose(q[43:50],q[120:127])
  data.append((q,x,y,z,z))
 methods=[fit,fit,fit,fit7]
 A=[[aggregate(a[j],a[0],l) for l,a in enumerate(data,1)] for j in range(1,5)]
 results=[diagnose(m,method) for m,method in zip(A,methods)]
 # 换成逐职业留出，弩手与火枪手仍同时留出。仅检验先前确定的配置。
 one=np.repeat(np.arange(20),7);one[one==17]=6
 extra=[diagnose(m,method,one)[2] for m,method in zip(A,methods)]
 assert np.allclose(results[0][0],doc['weights'])
 assert np.allclose(results[0][2],[t['check'] for t in doc['levels']])
 W=results[3][0]
 assert np.all((W>=.65)&(W<=1.65))
 for family in fit7.__defaults__[1]:
  assert len(set(W[ids[k]] for k in family.split()))==1
 assert W[ids['selfbleed']]==W[ids['heal']]
 for i,t in enumerate(doc['levels']):
  l=i+1;rs=t['rows'];q,x,y,z,_=data[i];P=price(l)
  scores=np.array([meanby(scene,q)@(P*u) for scene,(u,m,c) in zip(data[i][1:],results)]).T
  assert np.allclose(scores[:,0],[r['steps'][4] for r in rs],atol=1e-6)
  assert np.allclose(merge(scores),np.array([m[i] for u,m,c in results]).T)
  f=meanby(z,q);pay=z@(P*W);gains=option(rs,pay)
  assert np.allclose(scores[:,3],np.sum(q*CW*pay,axis=1)/(q@CW))
  assert np.all(gains>=0)
  for j,r in enumerate(rs):
   r.update(raw=r['x'],x=v['sparse'](f[j]),by=[v['sparse'](a) for a in z[j]],
            steps=[r['steps'][0],*scores[j].tolist()],gain=float(gains[j]))
   assert abs(dense(r['x'])@(P*W)-r['steps'][4])<1e-6
  t['stats']=[t['stats'][0]]+[summary(m[i]) for u,m,c in results]+[summary(c[i]) for u,m,c in results]
  t['checks']=[c[i].tolist() for u,m,c in results];t['check']=t['checks'][-1]
  t['one']=[summary(e[i]) for e in extra]
  t['threat']=threats(l).tolist()
  t['shift']=[]
  for w in [[.35,.40,.10,.15],[.25,.30,.30,.15]]:
   t['shift'].append([summary(merge(meanby(scene,q,w))@(P*u))[3] for scene,(u,m,c) in zip(data[i][1:],results)])
  print(l,'CV 全量 / 职业五折',np.round([s[3] for s in t['stats'][1:]],2),'逐职业',np.round([s[3] for s in t['one']],2))
 doc.update(weights=W.tolist(),history=[u.tolist() for u,m,c in results])
 doc.pop('w3',None)
 for h in H[1:]:
  for mu in [0,.5,1,3]:
   assert abs(marginal_hp(h,h,mu)-h)<1e-9
   assert marginal_hp(1.45*h,h,mu)<2*h
   assert (np.diff([marginal_hp(x,h,mu) for x in np.arange(0,4*h,.25)])>=-1e-9).all()
 return doc

if __name__=='__main__':
 print('OK',len(evaluate()['levels']),'档参数')
