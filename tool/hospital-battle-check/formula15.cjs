// Usage: node tool/hospital-battle-check/formula15.cjs <医院行动技能图鉴.html> [--tables]
// No game code is executed. Input is the discussion catalogue. W01 uses the revised 13–19.
'use strict';
const fs=require('node:fs'),assert=require('node:assert/strict');
const {ratings}=JSON.parse(fs.readFileSync(process.argv[2],'utf8').match(/const db=(.+);\r?\n/)[1]);
const byId=Object.fromEntries(ratings.map(x=>[x.id,x]));
assert.equal(Object.keys(byId).length,50);
const jitter=[-1,0,1],base=[9,7,6,5],rolls=[];
for(const w of jitter)for(const m of jitter)for(const a of jitter)for(const g of jitter)
 for(let x=13;x<=19;x++)for(let y=7;y<=9;y++){
  const sp=[w+9,m+7,a+6,g+5],d=[x,y,10,14];
  const order=[0,1,2,3].sort((i,j)=>sp[j]-sp[i]||base[j]-base[i]);
  rolls.push(order.map(i=>({speed:sp[i],d:d[i],actor:i})));
 }
assert.equal(rolls.length,1701);
// Exact distribution of each complete round's damage and its four cumulative prefixes.
// A surviving target receives the next round's prefix; W01 and W09 alternate.
function distribution(odd){
 const keys=new Map();
 for(const row of rolls){
  let sum=0;
  const k=row.map(h=>sum+=(!odd&&h.actor===0?10:h.d)).join(',');
  keys.set(k,(keys.get(k)||0)+1);
 }
 return [...keys].map(([k,n])=>[k.split(',').map(Number),n/rolls.length]);
}
const dist=[distribution(false),distribution(true)],memo=new Map();
function bare(h,odd=1){
 if(h<=0)return 0;
 const key=h*2+odd;
 if(!memo.has(key)){
  let value=0;
  for(const [s,p] of dist[odd]){
   const k=s.findIndex(v=>v>=h);
   value+=p*(k<0?4+bare(h-s[3],1-odd):k+1);
  }
  memo.set(key,value);
 }
 return memo.get(key);
}
function before(speed,skip){
 const shots=[];
 for(const row of rolls)for(const j of jitter)
  shots.push(row.slice(skip).reduce((x,h)=>x+(h.speed>=speed+j?h.d:0),0));
 return shots;
}
function quant(speed,target){
 const s=before(speed,0).sort((x,y)=>x-y);
 return s[Math.ceil(target*s.length)-1]+1;
}
function first(r){
 const counts=[0,1].map(i=>before(r.speed,i).filter(v=>v<r.hp).length);
 return {...r,b:bare(r.hp),counts};
}
// Two real first attacks: both already target Lin (65 HP). Being grabbed does not
// block her handgun. No ally dies/turns, no control or multi-target attacks here.
function pair(priority,block=false){
 const ids=['H02','H11'],counts=[0,0];let both=0,no=0,n=0,dmg=0,inf=0,safe96=0,untouched=0;
 for(const row of rolls)for(const b of jitter)for(const s of jitter){
  const hp=ids.map(i=>byId[i].hp),spd=[byId.H02.speed+b,byId.H11.speed+s];
  const events=row.concat(spd.map((speed,i)=>({speed,foe:i}))).sort((l,r)=>r.speed-l.speed);
  let used=0,guard=0,risk=0;
  for(const e of events){
   if(e.foe===undefined){
    if(block&&e.actor===1){guard=8;continue}
    const t=hp[priority]>0?priority:1-priority;
    if(hp[t]>0)hp[t]-=e.d;
   }else if(hp[e.foe]>0){
    const m=byId[ids[e.foe]].moves.fa;
    const [d,i]=resolve(m.a,m.i,guard);
    guard=Math.max(0,guard-m.a);
    counts[e.foe]++;dmg+=d;inf+=i;risk+=i;used++;
   }
  }
  if(used===2)both++;
  if(!used)no++;
  // Attacks are locked on Lin. Her first conversion depends only on the prefix
  // up to reaching 100, before any change to her later actions can matter.
  if(risk<4)safe96++;
  if(!risk)untouched++;
  n++;
 }
 assert.equal(n,15309);
 return {counts,both,no,n,dmg:dmg/n,inf:inf/n,safe96,untouched};
}
const resolve=(a,i,g)=>{
 const d=Math.max(0,a-g);return [d,a?Math.round(i*d/a):0];
};
function line(r,m){
 const hit=(guard,active=false)=>resolve(m.a+(active?m.da:0),m.i+(active?m.di:0),guard);
 const exp=hit(0),safe=hit(6),peak=hit(0,true);
 const desc=m.n?[exp.join('/'),safe.join('/'),peak.join('/'),safe[1]?100-safe[1]:'—']:['—','—','—','—'];
 return [r.id+' '+m.k.toUpperCase(),m.name,m.cost,m.n||'支援',...desc,(m.fx||'—').replace(/^，/,'')];
}
const rows=ratings.map(first),moves=rows.flatMap(r=>Object.values(r.moves).map(m=>line(r,m)));
assert.equal(moves.length,210);
assert.equal(rows[1].counts[0],5103-2295);
assert.equal(rows[10].counts[0],0);
assert.equal(rows.filter(x=>x.counts[0]===0).length,13);
assert.deepEqual(resolve(10,22,6),[4,9]);
assert.deepEqual(resolve(7,19,6),[1,3]);
const duo=[pair(0),pair(1),pair(1,true)];
assert.equal(duo[0].counts[0],rows[1].counts[0]*3);
assert.equal(duo[1].counts[1],rows[10].counts[0]*3);
assert.equal(duo[0].counts[0]+duo[0].counts[1],duo[0].n+duo[0].both-duo[0].no);
assert.equal(duo[1].counts[0],duo[1].n);
assert.equal(duo[0].safe96,duo[0].no);
assert.equal(duo[1].safe96,0);
assert(duo[2].safe96>duo[0].safe96);
assert(moves.every(r=>r.length===9&&r.every(x=>x!==undefined&&!Number.isNaN(x))));
const pct=x=>(100*x/5103).toFixed(2)+'%';
const data=rows.map(r=>[r.id+' '+r.name,r.hp,r.speed,r.b.toFixed(3),(100*r.b/rows[0].b).toFixed(1),...r.counts.map(pct)]);
const q=[3,4,5,6,7,8,9,10].map(s=>[s,...[.25,.50,.75].map(t=>quant(s,t))]);
function table(header,rows){
 const row=xs=>'| '+xs.join(' | ')+' |';
 return [row(header),row(header.map(()=> '---')),...rows.map(row)].join('\n');
}
if(process.argv.includes('--tables')){
 console.log('## 撕咬者与喷吐者同场\n\n'+table(['先打','扑抓次数','喷吐次数','都出手','都未出手','平均损血','平均增感','感染 96% 生还次数'],duo.map((p,i)=>[['H02','H11','H11，林岚招架'][i],...p.counts,p.both,p.no,p.dmg.toFixed(3),p.inf.toFixed(3),p.safe96]))+'\n');
 console.log('## 反推血量\n\n'+table(['速度','至少 25%','至少 50%','至少 75%'],q));
 console.log('\n## 50 种敌人\n\n'+table(['编号与名称','生命','速度','裸击破手数','耐久指数','全员打它时出手率','首位队员不打它时'],data));
 console.log('\n## 210 个招式的单人结算\n\n'+table(['编号','招式','常规占用','最多人数','裸伤/感','协防 6 后','条件满足裸伤/感','挡 6 后转敌起点','原表附注'],moves));
}else{
 console.log(q,data.filter((r,i)=>[0,1,7,10,14,15,20,21,49].includes(i)));
 console.log('H02 first',duo[0],'H11 first',duo[1],'H11 with block',duo[2]);
 console.log('zero first action',rows.filter(r=>!r.counts[0]).length,rows.filter(r=>!r.counts[1]).length);
 console.log('moves',moves.length,'support',moves.filter(m=>m[3]==='支援').length);
}
