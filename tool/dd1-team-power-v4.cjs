'use strict'
// node tool/dd1-team-power-v4.cjs  [--test]
// 保留 V3 编队和技能表。输出按原表 E 编号索引的公开资料情景模拟。
const {prepare,source,orders}=require('./dd1-team-power.cjs')
const {extra,skip}=require('./dd1-team-scenarios.cjs')
const supplemental={"drowned_anchor_A":{"id":"drowned_anchor","name":"溺亡拉绳手（抛锚前）","num":"1","act":1,"size":1,"v":[14,0,0,0],"boss":"溺亡船员","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/Drowned_Anchorman","sk":[{"n":"抛锚！","a":102.5,"f":"1","t":"1","d":[0,0],"e":"捕获（有美德的英雄可以防住）","dot":0,"stress":"","ao":false,"side":"英雄方"}]},"drowned_anchor_B":{"id":"drowned_anchor","name":"溺亡钩套手（抛锚前）","num":"3","act":1,"size":1,"v":[21,8.75,0,1],"boss":"溺亡船员","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/Drowned_Anchorman","sk":[{"n":"抛锚！","a":108.75,"f":"1","t":"1","d":[0,0],"e":"捕获（有美德的英雄可以防住）","dot":0,"stress":"","ao":false,"side":"英雄方"}]},"drowned_anchor_C":{"id":"drowned_anchor","name":"溺亡定锚手（抛锚前）","num":"5","act":1,"size":1,"v":[29,22.5,0,2],"boss":"溺亡船员","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/Drowned_Anchorman","sk":[{"n":"抛锚！","a":122.5,"f":"1","t":"1","d":[0,0],"e":"捕获（有美德的英雄可以防住）","dot":0,"stress":"","ao":false,"side":"英雄方"}]},"collector_battle_A":{"id":"collector_battle","name":"被收集的强盗","num":"1","act":1,"size":1,"v":[16,7.5,0,3],"boss":"收藏家","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/The_Collector_(Darkest_Dungeon)","sk":[{"n":"狩猎藏品","a":87.5,"f":"1234","t":"1234","d":[5,11],"e":"流血 每回合2点×3回合（100%）","dot":2,"stress":"","ao":false,"side":"英雄方"}]},"collector_battle_B":{"id":"collector_battle","name":"被收藏的强盗","num":"3","act":1,"size":1,"v":[22,16.25,0,4],"boss":"收藏家","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/The_Collector_(Darkest_Dungeon)","sk":[{"n":"狩猎藏品","a":93.75,"f":"1234","t":"1234","d":[7,15],"e":"流血 每回合2点×3回合（110%）","dot":2,"stress":"","ao":false,"side":"英雄方"}]},"collector_battle_C":{"id":"collector_battle","name":"被珍藏的强盗","num":"5","act":1,"size":1,"v":[31,28.75,0,5],"boss":"收藏家","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/The_Collector_(Darkest_Dungeon)","sk":[{"n":"狩猎藏品","a":107.5,"f":"1234","t":"1234","d":[10,20],"e":"流血 每回合3点×3回合（120%）","dot":3,"stress":"","ao":false,"side":"英雄方"}]},"shambler_tentacle_A":{"id":"shambler_tentacle","name":"跛行衍生","num":"1","act":1,"size":1,"v":[8,17.5,0,10],"boss":"跛行者","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/Shambler_(Darkest_Dungeon)","sk":[{"n":"钩爪拍刺","a":82.5,"f":"1234","t":"1234","d":[2,4],"e":"压力 +10，自身 命中 +20, 速度 +3, 暴击加成 +5%, 防御 +25%, 伤害 +50%","dot":0,"stress":"10","ao":false,"side":"英雄方"}]},"shambler_tentacle_B":{"id":"shambler_tentacle","name":"跛行孢体","num":"3","act":1,"size":1,"v":[12,26.25,0,11],"boss":"跛行者","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/Shambler_(Darkest_Dungeon)","sk":[{"n":"钩爪拍刺","a":88.75,"f":"1234","t":"1234","d":[3,5],"e":"压力 +10，自身 命中 +20, 速度 +3, 暴击加成 +5%, 防御 +25%, 伤害 +50%","dot":0,"stress":"10","ao":false,"side":"英雄方"}]},"shambler_tentacle_C":{"id":"shambler_tentacle","name":"跛行幼体","num":"5","act":1,"size":1,"v":[16,40,0,12],"boss":"跛行者","cat":"召唤与部件","src":"https://darkestdungeon.wiki.gg/wiki/Shambler_(Darkest_Dungeon)","sk":[{"n":"钩爪拍刺","a":102.5,"f":"1234","t":"1234","d":[4,7],"e":"压力 +10，自身 命中 +20, 速度 +3, 暴击加成 +5%, 防御 +25%, 伤害 +50%","dot":0,"stress":"10","ao":false,"side":"英雄方"}]},"countess_E":{"id":"countess","name":"伯爵夫人","num":"5/6","act":1,"size":4,"v":[400,0,10,1],"boss":"伯爵夫人","cat":"首领","src":"https://darkestdungeon.wiki.gg/wiki/Countess","sk":[{"n":"短暂的休憩","a":null,"f":"1234","t":"1234","d":[null,null],"e":"自身 眩晕抗性+10%, 腐蚀抗性+10%, 流血抗性+10%, 减益抗性+10% ×2回合","dot":0,"stress":"","ao":false,"side":"怪物方"},{"n":"变身","a":null,"f":"1234","t":"1234","d":[0,0],"e":"变身 伯爵夫人，压力 +5/回合 ×3回合。【命中时】自身 清除流血、腐蚀","dot":0,"stress":"5每回合","ao":true,"side":"英雄方"}]},"countess_F":{"id":"countess","name":"伯爵夫人","num":"5/6","act":4,"size":4,"v":[400,30,40,8],"boss":"伯爵夫人","cat":"首领","src":"https://darkestdungeon.wiki.gg/wiki/Countess","sk":[{"n":"难堪求婚","a":115,"f":"1234","t":"1234","d":[3,13],"e":"流血 每回合3点×4回合（140%）","dot":3,"stress":"","ao":true,"side":"英雄方"},{"n":"再次求爱","a":null,"f":"1234","t":"","d":[null,null],"e":"变身 伯爵夫人","dot":0,"stress":"","ao":false,"side":"自身或场地"},{"n":"为卿宽衣","a":110,"f":"1234","t":"1234","d":[10,14],"e":"","dot":0,"stress":"","ao":false,"side":"英雄方"},{"n":"饥渴","a":110,"f":"1234","t":"1234","d":[7,17],"e":"【命中时】自身 回复生命 20","dot":0,"stress":"","ao":false,"side":"英雄方"},{"n":"迷醉之痛","a":118,"f":"1234","t":"34","d":[2,4],"e":"眩晕（140%）","dot":0,"stress":"","ao":false,"side":"英雄方"}]},"farmer_B":{"id":"farmer","name":"农场工人","num":"3","act":1,"size":1,"v":[17,16.75,0,3],"boss":"磨坊主","cat":"常规敌人","src":"https://darkestdungeon.wiki.gg/wiki/Farmhand","sk":[{"n":"播种","a":91.75,"f":"1234","t":"1234","d":[1,2],"e":"腐蚀 每回合3点×3回合（120%），压力 +10","dot":3,"stress":"10","ao":false,"side":"英雄方"},{"n":"定身","a":null,"f":"1234","t":"","d":[null,null],"e":"自身 回复生命 5，自身 速度 +4 ×2回合","dot":0,"stress":"","ao":false,"side":"自身或场地"},{"n":"不懈劳动","a":83.75,"f":"1234","t":"12","d":[4,7],"e":"","dot":0,"stress":"","ao":false,"side":"英雄方"},{"n":"反击","a":98.75,"f":"1234","t":"1234","d":[3,5],"e":"","dot":0,"stress":"","ao":false,"side":"英雄方"}]}}
Object.assign(source.mobs,supplemental)
const rows=source.rows.concat(extra.rows).sort((a,b)=>a.n-b.n)
const HP={1:[33,23,24,22],3:[47,33,34,30],5:[61,43,44,38]}
const lower=[0,1,2,1],upper=[1,3,3,3]
const clamp=x=>Math.max(0,Math.min(1,x))
function setup(row,h){
 const copies=row.n===738,incubate=row.n===739
 const ids=copies?Array(3).fill('ancestor_flawed_D'):row.ids
 const core=prepare({...row,ids},h),{c,u}=core
 function extend(e,key){
  const mob=source.mobs[key], all=new Set([...e.pools.flat(),...(e.rear||[]),e.ret].filter(Boolean))
  for(const s of all){
   const raw=mob.sk.find(t=>t.n===s.name&&t.a!=null)
   const fx=raw.e
   if(s.stun)s.stunRaw=(Number(fx.match(/眩晕（(\d+)%/)[1])-c.res)/100
   s.dotPer=raw.dot||0;s.duration=+(fx.match(/点×(\d+)回合/)?.[1]||0)
   if(s.dotPer&&!s.duration)throw Error(key+' '+s.name+' 缺持续时间')
   s.horror=+(fx.match(/压力 \+(\d+)\/回合/)?.[1]||0)
   s.horrorN=+(fx.match(/\/回合 ×(\d+)回合/)?.[1]||0)
   if(s.horror)s.panic=s.name==='必要的管教'?20:0
   s.shift=+(fx.match(/击退 (\d+)/)?.[1]||0)-Number(fx.match(/拉近 (\d+)/)?.[1]||0)
   s.shuffle=fx.includes('打乱目标')&&!fx.includes('自身 打乱')?clamp((+(fx.match(/打乱.*?概率 (\d+)%/)?.[1]||100)-c.res)/100):0
  }
  e.by=Object.fromEntries([...all].map(s=>[s.name,s]))
  e.count=typeof mob.act==='number'?mob.act:1
  e.list=e.pools[0].filter(s=>!['预言','惊叫弃巢','到汝之造物主身边来','正义之怒','反击'].includes(s.name))
  return e
 }
 const make=k=>extend(prepare({ids:[k]},h).u[0],k)
 for(let i=0;i<u.length;i++)extend(u[i],ids[i])
 if(u[1]?.id==='swine_piglet'){
  u[1].by['刺耳尖叫']=make(ids[1]).by['刺耳尖叫']
  if(!u[1].by['刺耳尖叫']?.ao)throw Error('威尔伯前排技能缺失')
 }
 const boss=row.mode==='首领估分'||row.mode==='机制战'
 const targets=u.map((e,i)=>i).filter(i=>!skip.has(u[i].id))
 const opt=orders(targets).filter(o=>u[0].id!=='swine_prince'||o[0]===0)
 const summons={collector:'collector_battle',shambler:'shambler_tentacle',necromancer:'skeleton_common',miller:'farmer',drowned_captain:'drowned_anchor',siren:'fishman_harpoon'}
 const minion=summons[u[0].id]?make(summons[u[0].id]+'_'+ids[0].slice(-1)):null
 const forms=row.n===763?[u[0],make('countess_E'),make('countess_F')]:null
 return {...core,h,hTier:row.l,copies,incubate,opt,boss,forms,minion,n:row.n,hp:HP[h]}
}
// 按样本、轮、行动者和事件流分流，分支不共享可变的随机状态。
function draw(x){
 x=Math.imul(x^(x>>>16),0x7feb352d)
 x=Math.imul(x^(x>>>15),0x846ca68b)
 return ((x^(x>>>16))>>>0)/4294967296
}
const names=['a','d','t','s','z','move','stagger','loss','door','death','wipe','one','two','clean2','roundWin','win','r2','burst','peak','cost','se']
function evaluate(g,policy,n,seed){
 const {c,u,h,partner,forms,copies,incubate,minion,boss}=g,len=u.length
 const health=[],guard=[],cover=[],shot=[],cool=[],initiative=[],queue=[],formation=[],mark=[],stun=[],capture=[],hp=[],dots=new Float64Array(32),horror=new Float64Array(32)
 const plan=new Uint8Array(800),hurt=[0,0,0,0],recovery=[0,0,0,0]
 const opts=Array.isArray(policy[0])?policy:null
 let ord,base,rnd,key,cursor,dead,turn,hits,forced,grave,door,wipe,loss,r2,active,peak,burst
 let a,d,t,s,z,move,skipTurn,attackCount,baseEnd,spent,phase,parasite=[0,0,0,0],adds,actionSeed
 const next=()=>draw((key+Math.imul(++cursor,0x9e3779b9))|0)
 function damage(i,amt){
  if(amt<=0)return
  hurt[i]+=amt;peak=Math.max(peak,hurt[i]);if(hp[i]<0)return
  if(hp[i]>0){
   hp[i]=Math.max(0,hp[i]-amt)
   if(!hp[i]){door=1;if(turn<2)burst=1}
  }else if(draw((actionSeed^Math.imul(++hits,0x3c79ac49)^Math.imul(i+1,0x13579bdf))|0)<.33){
   hp[i]=-1;grave=1;dead++
   if(!base)formation.splice(formation.indexOf(i),1)
  }
 }
 function tick(i){
  let q=8*i+(turn&7),v=dots[q]
  t+=v;s+=horror[q];dots[q]=0;horror[q]=0;damage(i,v)
 }
 function shove(i,dist){
  const at=formation.indexOf(i)
  if(at<0)return
  const to=Math.min(formation.length-1,Math.max(0,at+dist))
  if(at!==to){formation.splice(at,1);formation.splice(to,0,i)}
 }
 function strike(sk,i){
  if(next()>=sk.p)return false
  const dmg=(sk.lo+Math.floor(next()*sk.width))*(1+(mark[i]>turn?sk.bonus:0))
  d+=dmg;damage(i,dmg)
  if(!base&&hp[i]<0)return true
  const first=turn+(active>>i&1)
  if(sk.dotPer&&next()<sk.dp)for(let k=0;k<sk.duration;k++)dots[i*8+((first+k)&7)]+=sk.dotPer
  if(sk.panic&&next()<sk.odds)s+=sk.panic
  if(sk.horror&&next()<(sk.panic?1:sk.odds))for(let k=0;k<sk.horrorN;k++)horror[i*8+((first+k)&7)]+=sk.horror
  if(sk.stun&&next()<clamp((sk.stunRaw??sk.stun)-recovery[i]))stun[i]=true
  if(sk.shift&&next()<sk.move)shove(i,sk.shift)
  if(sk.mark)mark[i]=turn+sk.mark
  if(sk.name==='请君入瓮！'||sk.name==='执行裁决'||sk.name==='媚惑歌调'&&next()<.7)capture[i]=1
  if(sk.name==='一封情书')parasite[i]=1
  return true
 }
 function cast(sk){
  if(!sk||!formation.length)return
  const ts=sk.targets
  let mask=0,preferred=-1,num=0
  for(const pos of ts)if(pos<formation.length){
   const i=formation[pos];mask|=1<<i;num++
   if(sk.bonus&&mark[i]>turn)preferred=i
  }
  if(!mask)return
  if(turn===1)r2++
  let hit=false
  if(sk.ao){
   for(let i=0;i<4;i++)if(mask>>i&1)hit=strike(sk,i)||hit
  }else{
   let k=Math.floor(next()*num),i=0
   if(preferred>=0)i=preferred
   else for(;i<4;i++)if((mask>>i&1)&&k--===0)break
   hit=strike(sk,i)
   if(sk.name==='深埋奇袭'&&num>1){
    let j=Math.floor(next()*(num-1))
    for(let p=0;p<4;p++)if((mask>>p&1)&&p!==i&&j--===0){hit=strike(sk,p)||hit;break}
   }
  }
  if(sk.shuffle&&hit&&next()<sk.shuffle){
   for(let j=formation.length-1;j>0;j--){
    let k=Math.floor(next()*(j+1)),v=formation[k];formation[k]=formation[j];formation[j]=v
   }
  }
 }
 function play(isBase){
  base=isBase
  dead=door=grave=wipe=loss=spent=active=burst=peak=forced=adds=0
  a=d=t=s=z=move=skipTurn=r2=0
  for(let i=0;i<len;i++){health[i]=u[i].hp;guard[i]=-1;cover[i]=shot[i]=false;cool[i]=0}
  for(let i=0;i<4;i++){formation[i]=i;mark[i]=capture[i]=parasite[i]=0;stun[i]=false;hp[i]=g.hp[i]}
  dots.fill(0);horror.fill(0);recovery.fill(0)
  let ix=0,slain=0
  function advance(){while(ix<ord.length&&health[ord[ix]]<=0)ix++}
  function start(id){key=actionSeed=(rnd+Math.imul(turn+1,0x2c1b3c6d)+Math.imul(id+1,0x297a2d39))|0;hits=cursor=0}
  function special(e,i){
   const f=e.by
   if(e.id==='brigand_fuseman'){if(health[1]&&next()<.625+.025*Math.min(5,g.hTier))cast(u[1].list[0]);return}
   if(e.id==='prophet'){cast(next()<.5?f['空洞注视']:f['怒斥']);return}
   if(e.id==='swine_piglet'){cast(health[0]?(next()<.5?f['了结这个！']:f['了结这俩！']):f['刺耳尖叫']);return}
   if(e.id==='swine_prince'){
    const p=mark[formation[0]]>turn&&mark[formation[1]]>turn
    cast(p?f['群体毁灭']:formation.some(h=>mark[h]>turn)?f['毁灭肉体']:f['狂乱挥舞'])
    mark.fill(0);return
   }
   if(e.id==='ancestor_pod'&&turn===2||e.id==='statue_head')return
   if(e.id==='crocodile'){cast(f['腐化虫群']);if(turn%2)cast(f['凶残猎食']);else cast(f['撕扯抓咬']);return}
   if(e.id==='spire'){if(turn%2)cast(e.list[0]);return}
   if(e.id==='brigand_sapper'){cast(f['干掉他们！']);if(turn>0)cast(f['时间到！']);return}
   if(forms){
    if(phase===0){cast(f['一封情书']);cast(f['为卿宽衣']);if(turn%5===0)cast(f['翩翩摇曳'])}
    if(phase===2){cast(f['难堪求婚']);cast(f['为卿宽衣']);cast(f['迷醉之痛']);if(turn%5===3)cast(f['饥渴'])}
    return
   }
   if(e.id==='collector'&&turn===0)return
   if(e.id==='baron'&&turn%3===0)return
   for(let j=0;j<e.count;j++)cast(e.list[Math.floor(next()*e.list.length)])
  }
  for(turn=0;ix<ord.length&&(base||dead<4)&&(!incubate||turn<3);turn++){
   if(turn>=195)throw Error('战斗未收敛 '+g.n+' '+h)
   phase=turn%5<2?0:turn%5===2?1:2
   active=0;hurt.fill(0);if(base)plan.fill(0,turn*4,turn*4+4)
   let k=0
   for(let i=0;i<len+4;i++){
    if(i>=4&&health[i-4]<=0)continue
    start(i+12)
    initiative[i]=(i<4?c.spd[i]:forms?forms[phase].spd:u[i-4].spd)+1+Math.floor(next()*8)
    let j=k++
    while(j&&initiative[queue[j-1]]<initiative[i]){queue[j]=queue[j-1];j--}
    queue[j]=i
   }
   for(let q=0;q<k&&ix<ord.length&&(base||dead<4);q++){
    const v=queue[q];start(v)
    if(v<4){
     const at=turn*4+v
     const ref=!base&&at<baseEnd?plan[at]:0
     if(base)plan[at]=0
     spent+=ref
     active|=1<<v
     if(base||hp[v]>=0)tick(v)
     if(!base&&hp[v]<0){loss+=ref;continue}
     if(capture[v]){capture[v]=0;stun[v]=false;recovery[v]=0;skipTurn++;continue}
     if(stun[v]){z++;stun[v]=false;recovery[v]+=.5;continue}
     recovery[v]=0
     const pos=formation.indexOf(v),lo=Math.min(lower[v],formation.length-1)
     if(pos<lo||pos>upper[v]){shove(v,pos<lo?1:-1);move++;continue}
     let i=ord[ix]
     if(turn<3&&guard[i]>=0&&health[guard[i]])i=guard[i]
     const foe=forms?forms[phase]:u[i]
     a++
     if(base)plan[at]=1
     if(incubate&&next()<clamp((150-c.res)/100))for(let j=1;j<=3;j++)dots[8*v+((turn+j)&7)]+=2
     if(next()<foe.aim){
      const dmg=c.lo+Math.floor(next()*(1+c.hi-c.lo))
      health[i]=Math.max(0,health[i]-Math.max(1,Math.round(dmg*(100-foe.prot-(turn<3&&cover[i]?10:0))/100)))
      if(foe.id==='ancestor_heart'&&health[i]>0&&forced<2&&3*health[i]<=(2-forced)*foe.hp){
       if(4-dead>=4-forced){
        let who=-1
        for(let j=0;j<4;j++)if(hp[j]>=0&&(who<0||hp[j]<hp[who]))who=j
        hp[who]=-1;grave=1;dead++
        if(!base)formation.splice(formation.indexOf(who),1)
       }
       forced++
      }
      if(!health[i]&&copies&&++slain<=2)health[i]=foe.hp
      advance()
     }
     if(turn<3&&cover[i]&&health[i])cast(foe.ret)
     if(parasite[v]){d+=3;damage(v,3);if(++parasite[v]>3)parasite[v]=0}
    }else{
     const i=v-4,e=forms?forms[phase]:u[i]
     if(!health[i])continue
     if(boss){special(e,i);continue}
     if(!turn&&e.guard){
      const t=u.findIndex((f,j)=>f.id==='snake_cobra'&&health[j]&&guard[j]<0)
      if(t>=0){guard[t]=i;cover[i]=true;continue}
     }
     let marked=false
     for(let j=0;j<formation.length&&(j<2||e.id!=='fungal_bloat');j++)if(mark[formation[j]]>turn)marked=true
     let pool=e.pools[(turn?1:0)+(marked?2:0)+(health[partner]?4:0)+(shot[i]?8:0)]
     if(e.rear){if(turn%2===(e.rank<3?0:1))continue;pool=e.rear}
     if(!pool.length)continue
     let sk=pool[Math.floor(next()*pool.length)]
     if(sk.name==='深埋奇袭'){
      if(turn<cool[i])sk=pool.find(s=>s.name==='地下叉刺')
      else cool[i]=turn+4
     }
     shot[i]=sk.name==='近距射击';cast(sk)
     if(sk.name==='复仇'){health[i]=0;advance()}
    }
   }
   if(ix<ord.length&&(base||dead<4)){
    start(24)
    if(u[3]?.id==='prophet')cast(u[3].by['废墟碎石'])
    if(minion){
     for(let j=0;j<adds;j++)cast(minion.list[Math.floor(next()*minion.list.length)])
     adds=Math.min(u[0].id==='necromancer'?3:u[0].id==='shambler'?2:1,adds+(u[0].id==='shambler'?2:1))
    }
   }
  }
  if(base){baseEnd=turn*4;attackCount=a}
  if(!base&&dead===4){wipe=1;loss+=attackCount-spent}
 }
 const sum=Array(names.length).fill(0)
 for(let j=0;j<n;j++){
  rnd=(seed+Math.imul(j,92821))|0
  ord=opts?opts[Math.floor(draw(rnd^0x35fed321)*opts.length)]:policy
  play(true)
  const refCost=a+(d+t)/c.heal+s/12+z+move+skipTurn
  sum[0]+=a;sum[1]+=d;sum[2]+=t;sum[3]+=s;sum[4]+=z;sum[5]+=move;sum[6]+=skipTurn
  if(grave)play(false)
  if(loss<0||loss>attackCount)throw Error('缺席越界')
  sum[7]+=loss;sum[8]+=door;sum[9]+=grave;sum[10]+=wipe
  if(!wipe){
   if(turn===1)sum[11]++
   if(turn<=2){sum[12]++;if(d+t===0)sum[13]++}
   sum[14]+=turn;sum[15]++
  }
  sum[16]+=r2;sum[17]+=burst;sum[18]+=peak;sum[19]+=refCost+loss;sum[20]+=(refCost+loss)**2
 }
 const v=Object.fromEntries(names.map((k,i)=>[k,sum[i]/n]))
 v.se=Math.sqrt(Math.max(0,v.se-v.cost*v.cost)/n)
 v.prio=opts?'随机':policy.map(i=>u[i].rank).join('→')
 return v
}
function estimate4(row,h){
 const g=setup(row,h)
 const rank=(os,n,seed)=>os.map(o=>({o,c:evaluate(g,o,n,seed).cost})).sort((a,b)=>a.c-b.c).map(x=>x.o)
 const finals=rank(g.opt,256,90333).slice(0,3)
 const pick=rank(finals,1024,190913)[0]
 const test=g.opt.slice().sort((a,b)=>{
  for(let j=0;j<a.length;j++){
   let diff=g.u[a[j]].hp-g.u[b[j]].hp||a[j]-b[j]
   if(diff)return diff
  }
  return 0
 })[0]
 const best=evaluate(g,pick,4096,831777)
 const blind=g.opt.length===1?{...best,prio:'随机'}:evaluate(g,g.opt,4096,831777)
 return [best,blind,evaluate(g,test,4096,831777).cost]
}
function compute(i,total){
 const cache=new Map(),out={}
 for(const r of rows){
  const key=r.ids.join('/')
  const bucket=Array.from(key).reduce((s,k)=>(s*31+k.charCodeAt(0))>>>0,0)
  if(bucket%total!==i)continue
  out[r.n]=[3,Math.min(r.l,5)].map(h=>{
   const id=h+'/'+key
   if(!cache.has(id))cache.set(id,estimate4(r,h))
   return cache.get(id)
  })
 }
 return out
}
if(require.main===module){
 const {Worker,isMainThread,parentPort,workerData}=require('node:worker_threads')
 if(!isMainThread)parentPort.postMessage(compute(...workerData))
 else if(process.argv.includes('--test')){
  for(const r of rows)for(const h of [3,Math.min(r.l,5)]){
   const g=setup(r,h),v=evaluate(g,g.opt,12,831777)
   if(!Number.isFinite(v.cost)||v.wipe>v.death||(r.n!==731&&v.death>v.door)||v.loss>v.a)throw Error('校验失败 '+r.n)
  }
  console.log('OK',rows.length)
 }else{
  const workers=Math.min(5,require('node:os').availableParallelism())
  Promise.all(Array.from({length:workers},(_,i)=>new Promise((resolve,reject)=>{
   const w=new Worker(__filename,{workerData:[i,workers]})
   w.once('message',resolve);w.once('error',reject)
  }))).then(parts=>process.stdout.write(JSON.stringify(Object.assign({},...parts))))
 }
}
module.exports={rows,evaluate,setup,estimate4,compute,names,HP}
