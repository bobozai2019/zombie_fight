// Independent design calculations. Do not import these hypothetical skills into the 08 game.
'use strict';
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../../docs/tmp');
const html=fs.readFileSync(path.join(root,'战斗推演/医院行动技能图鉴.html'),'utf8');
const db=JSON.parse(html.match(/const db=(.+);\r?\n/)[1]);
const {ratings,scores}=db;
const round=(x)=>Math.round(x*100)/100;
const strike=(a,i,g=0)=>[Math.max(0,a-g),a?Math.round(i*Math.max(0,a-g)/a):0];
const plus=(x,y)=>[x[0]+y[0],x[1]+y[1]];
const front=(m,guard,prime=false)=>{
 const a=m.a+(prime?m.da:0),i=m.i+(prime?m.di:0);
 return m.n?plus(strike(a,i,guard),[(m.n-1)*a,(m.n-1)*i]):[0,0]
};
const pierce=['W02','G04','A05'];
function heroes(){
 const v=Object.fromEntries(scores.map(x=>[x.id,x.v]));
 v.W01=16;
 return scores.map(s=>{
  const d=v[s.id], guard=pierce.includes(s.id)?0:8;
  const sample=s.path.split(' ').map(p=>p.endsWith('×2')?16:v[s.id[0]+p.slice(0,2)]+(p.endsWith('+')?6:0));
  const sum=sample.reduce((z,n)=>z+n,0);
  assert.equal(sum,s.sum-2*s.path.split(' ').filter(k=>k.startsWith('01')&&s.id[0]==='W').length,s.id);
  const drill=(hp,mark,shield)=>!d?0:Math.min(hp,Math.max(0,d+mark-shield));
  if(s.id!=='W01'){assert.equal(drill(22,6,0),s.marked);assert.equal(drill(22,0,guard),s.def)}
  return [s.id+' '+s.name,d,drill(22,0,guard),drill(22,6,0),s.path,s.sum,sum]
 });
}
function focus(hp,speed,mid){
 let cnt=0;
 for(const w of [8,9,10])for(const n of [6,7,8])for(const a of [5,6,7])for(const g of [4,5,6])for(const e of [speed-1,speed,speed+1]){
  for(let x=mid-3;x<=mid+3;x++)for(let y=7;y<=9;y++){
   if((w>=e?x:0)+(n>=e?y:0)+(a>=e?10:0)+(g>=e?14:0)>=hp)cnt++
  }
 }
 return cnt
}
// Non-boss, all targets survive. FA already locked. pin joins after lock
// and before that move, so it only affects the following letter.
function trace(row,pin,guard){
 let grapple=pin,letter='a',scent=false,ready=false,total=[0,0],steps=[],covered=false;
 for(let turn=0;turn<3;turn++){
  const k=ready||((!turn?'f':grapple?'g':'f')+letter);
  const m=row.moves[k];
  if(!ready&&m.cost>1){ready=k;steps.push('蓄');continue}
  ready=false;letter=letter==='a'?'b':'a';
  const fallback=k==='fb'&&['H18','H37','H39','H49'].includes(row.id);
  const fx=fallback?'抓':m.fx;
  const peak=(scent&&fx.includes('循味'))||fx.includes('无包扎');
  const hit=fallback?{a:5,i:4,n:1,da:0,di:0}:{...m,n:row.id==='H29'&&k==='gb'?1:m.n};
  const received=front(hit,covered?0:guard,peak);
  if(hit.n)covered=true;
  total=plus(total,received);
  if(fx.includes('抓')&&received[0])grapple=true;
  if(fx.includes('离'))grapple=false;
  scent=fx.includes('留味')&&received[0]>0;
  steps.push(fallback?'扑':k.toUpperCase());
 }
 return [steps.join('·'),total]
}
const support={
 H18fb:'缺血 6 时只能回 6，满血无伤员改扑抓',
 H21fa:'8 盾可抵未加成 5 晕弹，再上同类盾不叠',
 H25fa:'强化单体 9→13，挡 6 后实伤 3→7，无对象改扑抓',
 H28fa:'两人各 5，不合并成单盾 10，5 伤震撼弹仍会全挡',
 H37fb:'拆同类贴装并给盾，不能解自己，旧关系失效时不转移',
 H39fb:'缺血 6 时回 6，另清已锁目标的晕，不能补回旧行动',
 H44fa:'速 4 提到 7，次轮越过阿洛，与林岚同速仍后动',
 H49fb:'拆最快同类并加速，下轮生效，不能取消旧攻击',
 H40p1:'本体缺血 6 时只回 6，供体仍扣 8。断线则无回补',
 H50p1:'叫来 H45，下轮才行动。提前落闸或拆泵阻止追加'
};
const danger={
 H10p1:'首动预蓄，拔销后 5/0',H10p2:'一枚销只改变一人，合计 16/6',
 H20p1:'夹闭只阻止抽取，喷射仍在',H20p2:'两人有味增至 30/18',
 H30p1:'缠住使准备盾从 8 降到 5',H30p2:'单人接触，援击可接，仍须承伤',
 H40p2:'已缠者多受 7，剪线与解围不同',H50p2:'拆泵后全队 16/8，先晕可停本次'
};
function analyze(){
 const rows=[],cards=[];
 for(const r of ratings){
  const old=focus(r.hp,r.speed,18),now=focus(r.hp,r.speed,16);
  assert.equal(old,r.hit);
  let pinned;
  if(!r.moves.p1){
   const base=trace(r,false,0),assist=trace(r,false,6);
   assert.deepEqual(base[1],[r.normal.d,r.normal.inf],r.id+' baseline');
   assert.deepEqual(assist[1],[r.block.d,r.block.inf],r.id+' guard');
   pinned=trace(r,true,0);
  }
  rows.push([r.id+' '+r.name,r.hp+'/'+r.speed,old,now,[r.normal.d,r.normal.inf],[r.block.d,r.block.inf],pinned]);
  for(const [k,m] of Object.entries(r.moves)){
   const id=r.id+k, spend=Number(m.fx.match(/先耗(?:目标)?\s*(\d+)/)?.[1]||0);
   const base=front(m,0),assist=front(m,6),high=front(m,0,true),block=front(m,Math.max(0,8-spend));
   assert.deepEqual(base,m.tot);assert.deepEqual(assist,m.help);assert.deepEqual(high,m.hi);
   assert(!m.n===!!support[id],id);
   const notes=[];
   if(m.n&&!support[id]&&!danger[id]){
    if(spend)notes.push('先耗 '+spend);
    if(m.cost>1)notes.push('可晕断释放');
    if(m.n>1)notes.push('群攻不可接');
    if(m.fx.includes('抓'))notes.push(assist[0]===0?'协防挡抓':'协防仍抓');
    if(m.fx.includes('离'))notes.push('自行脱离');
    if(m.fx.includes('留味'))notes.push('全挡断味');
    if(m.fx.includes('速'))notes.push('下轮调速');
    if(m.fx.includes('实损'))notes.push('按实损回血');
    else if(m.fx.includes('回 '))notes.push('回补看缺口');
    if(m.fx.includes('盾'))notes.push('另查获盾');
    if(m.fx.includes('解开'))notes.push('拆关系');
    if(m.da||m.di)notes.push('有条件增幅');
    if(m.n===1&&m.fx.includes('远'))notes.push('远程不可接');
    if(m.a>9*m.cost&&m.i>6*m.cost)notes.push('单体双高');
    if(!notes.length)notes.push(m.a<=6?'协防全挡':m.a<=8?'自挡可清':'8 挡仍穿');
   }
   cards.push([r.id+'-'+k.toUpperCase()+' '+m.name,m.cost,base,assist,block,high,support[id]||danger[id]||notes.join('、')])
  }
 }
 assert.equal(cards.length,210);assert.equal(rows.length,50);
 return {rows,cards}
}
const out={players:heroes(),...analyze()};
assert.equal(out.players.length,45);
assert.deepEqual(out.rows[10][6][1],[19,23]);
assert.equal(out.rows[1][3],2295);
assert.deepEqual(out.players.filter(x=>x[5]!==x[6]).map(x=>x[0].slice(0,3)),['W01','W07']);
console.log(JSON.stringify(out))
