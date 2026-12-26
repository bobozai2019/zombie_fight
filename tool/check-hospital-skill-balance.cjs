// Recompute the v10 design tables. Offline snapshot checks, not a combat simulator.
// Run from any directory with Node.js 18+.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '..', 'docs', 'tmp');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const html = read('战斗推演/医院行动技能图鉴.html');
const db = JSON.parse(html.match(/const db=(.+);\r?\n/)[1]);
const design = read('医院行动四职业与五十种感染者技能设计.md');
const review = read('医院行动技能强度与两轮复核.md');
function rateHeroes(db) {
 const inputs=db.samples,lookup=Object.fromEntries(inputs.map(([id,v])=>[id,v]));
 const cards=db.heroes.flatMap(h=>h.skills).concat(db.base.map((s,j)=>['T0'+(j+1),s[0],s[1],s[2],s[3],'0']),[['A11','拉索引爆','缠斗','本人对手','22','替换']]);
 return inputs.map(([id,v,path,note])=>{
  const card=cards.find(s=>s[0]===id);
  const direct=(shield,mark)=>v?Math.min(22,Math.max(0,v+mark-(['W02','G04','A05'].includes(id)?0:shield))):0;
  const seq=path.split(' ').map(part=>{
   const key=id[0]+part.slice(0,2);
   if(!Object.hasOwn(lookup,key))throw Error(key);
   return part.endsWith('×2')?16:lookup[key]+(part.endsWith('+')?6:0)
  });
  return {id,name:card[1],cd:card[5],v,ratio:v/10,def:direct(8,0),marked:direct(0,6),path,seq,sum:seq.reduce((s,v)=>s+v,0),note};
 })
}

function audit(db) {
const rush = new Map();
function focus(speed,hp){
 if(!rush.has(speed)){
  let hits=[];
  for(let n=0;n<243;n++){
   const speeds=[9,7,6,5,speed].map((s,k)=>s+Math.floor(n/3**k)%3-1);
   for(let x=15;x<=21;x++)for(let y=7;y<=9;y++)hits.push([x,y,10,14].reduce((sum,v,k)=>sum+(speeds[k]>=speeds[4]?v:0),0))
  }
  rush.set(speed,hits)
 }
 return rush.get(speed).filter(x=>x>=hp).length
}
const extra={
 '05fa':[4,0],'13fa':[7,0],'13ga':[6,0],'14gb':[0,5],'20gb':[5,0],'33fa':[5,0],'34fb':[6,0],'36ga':[5,0],'38fb':[4,0],'43gb':[3,0],'47fb':[5,0],'48fa':[4,0]
};
const special={
 H10:[[18,8,1,'拔销 5/0，器械不可接'],[12,6,2,'每拔一销，对应一人改 4/0']],
 H20:[[8,10,1,'另抽同类至多 12 并等量回血。夹管只断吸血'],[9,9,2,'每名带味者额外 +6 攻击',6]],
 H30:[[11,8,2,'准备时护卫 8，已被缠则 5'],[21,6,1,'单体接触，可换人承担']],
 H40:[[0,0,0,'本体回 16，供体失 8。剪线免去回补，至多省两次短点'],[10,5,2,'每名仍被缠者攻击另加 7，可自行剪线',7]],
 H50:[[0,0,0,'H45 血 26，若不阻止需另打 3 次短点。落闸花一手'],[10,12,4,'拆泵后每人 4/2，总 16/8。泵 18 血相当于两枪']]
};
const support={'18fb':'回 10，最多多花一枪','21fa':'盾 8 可挡住未加成的震撼弹，阻止附晕','25fa':'给单人伤害预告加 4。本人无直伤','28fa':'盾 5×2 可分别挡掉震撼弹','37fb':'解除一对并加盾 8，可拆掉贴装','39fb':'回 12，最多多花两枪。可清晕','44fa':'最慢同类下一轮速 +3，检查是否越过救援者','49fb':'解除一对，下轮速 +3，可夺先手'};
const rnd=x=>+x.toFixed(2);
const apply=(a,i,guard)=>{const x=Math.max(0,a-guard);return [x,a?Math.round(i*x/a):0]};
const shot=(a,i,n,guard)=>{const [x,y]=apply(a,i,guard);return n?[x+(n-1)*a,y+(n-1)*i]:[0,0]};
const rows=db.monsters.map(e=>{
 const [hp,speed]=e.stats.split('/').map(Number),moves={};
 function append(k,name,a,i,n,cost,fx,da=0,di=0){
  const tot=shot(a,i,n,0),help=shot(a,i,n,6),hi=shot(a+da,i+di,n,0);
  moves[k]={k,name,a,i,n,cost,fx,da,di,tot,help,hi,per:tot.map(x=>rnd(x/cost)),ratio:rnd(tot[0]/(9*cost))}
 }
 for(const k of ['fa','fb','ga','gb']){
  const raw=e[k],name=raw.split(' ')[0],hit=raw.match(/(\d+)\/(\d+)/),key=e.id.slice(1)+k;
  if(!hit&&!support[key])throw Error('Missing support '+key)
  const n=hit?(/(快＋|弱＋|缠＋|对手＋)/.test(raw)?2:1):0;
  const fx=hit?raw.split(hit[0])[1].trim():support[key];
  append(k,name,hit?+hit[1]:0,hit?+hit[2]:0,n,name.startsWith('蓄')?2:1,fx,...(extra[key]||[0,0]))
 }
 if(e.boss)special[e.id].forEach(([a,i,n,fx,da],j)=>append('p'+(j+1),e.boss[2+j*3],a,i,n,2,fx,da||0))
 // Three personal actions, with the first damaging impact optionally assisted.
 function trace(guard){
  let grap=false,seq=0,d=0,inf=0,path=[],moved=false,charged=null,stage=!!e.boss;
  let pre=['H10','H40','H50'].includes(e.id),scent=false;
  for(let j=1;j<=3;j++){
   let k=charged||(stage?'p1':(grap?'g':'f')+(seq?'b':'a'));
   let m=moves[k],raw=e[k]||'',a=m.a,i=m.i,n=m.n,add='';
   if(m.cost===2&&!charged&&!pre){path.push('蓄'+m.name.replace('蓄·',''));charged=k;continue}
   pre=false;charged=null;
   if(['H18','H37','H39','H49'].includes(e.id)&&k==='fb'){
    a=5;i=4;n=1;raw='扑抓 5/4 弱 抓';add='扑抓'
   }
   if(k==='p1')stage=false;
   else{seq=1-seq;if(e.boss&&!['H50'].includes(e.id))stage=true}
   // No outside debuffs. H34/47 create their own scent and H14/43 hit unbandaged heroes.
   if((scent&&raw.includes('循味'))||raw.includes('无包扎')){a+=m.da;i+=m.di;add=add||m.name+'↑'}
   if(e.id==='H29'&&k==='gb')n=1;
   let cover=guard&&n&&!moved?6:0;
   let [x,y]=shot(a,i,n,cover);d+=x;inf+=y;
   if(n)moved=true;
   if(raw.includes(' 抓')&&a>cover)grap=true;
   if(raw.includes(' 离')||raw.includes('，离'))grap=false;
   scent=raw.includes('留味')&&a>cover;
   path.push(add||m.name.replace('蓄·',''))
  }
  return {path:path.join(' → '),d,inf}
 }
 let hit=focus(speed,hp);
 return {id:e.id,name:e.name,hp,speed,ratio:rnd(hp/22),guns:Math.ceil(hp/10),fast:[9,7,6,5].filter(x=>x>=speed).length,hit,prob:rnd(hit/5103*100),moves,normal:trace(false),block:trace(true)}
});
return rows
}

const scores = rateHeroes(db);
const ratings = audit(db);
assert.deepEqual(scores,db.scores);
assert.deepEqual(ratings,db.ratings);
assert.equal(new Set(scores.map(r=>r.id)).size,45);
assert.equal(scores.length,45);
assert.equal(ratings.length,50);
assert.equal(db.examples.length,11);
assert.equal(db.combos.length,10);
for(const h of db.heroes){
 assert.equal(h.skills.length,10);
 for(const option of ['start','build1','build2']){
  const ids=h[option].split(' ');
  assert.equal(new Set(ids).size,option==='start'?3:5);
  const states=ids.map(i=>h.skills[+i-1][2]);
  if(option!=='start')assert(states.includes('缠斗')&&states.includes('自由'));
 }
 for(const row of h.skills)assert(design.includes('| '+row.join(' | ')+' |'),row[0]);
}
for(const r of scores){
 assert(review.includes('| '+[r.id+' '+r.name,r.v+' / '+r.ratio,r.def+' / '+r.marked,r.cd,r.path,r.seq.join('＋')+'＝'+r.sum,r.note].join(' | ')+' |'),r.id);
 const last={};
 for(const [i,code] of r.path.split(' ').entries()){
  const id=r.id[0]+code.slice(0,2);
  const cd=scores.find(t=>t.id===id).cd;
  if(Object.hasOwn(last,id)){
   assert(!cd.startsWith('每战1') && i-last[id]>Number(cd.replace('每战2','0')),r.id);
  }
  last[id]=i;
 }
}
const unique = new Set();
const pair=x=>x.join('/');
for(const [idx,r] of ratings.entries()){
 const e=db.monsters[idx];
 assert.equal(r.id,'H'+String(idx+1).padStart(2,'0'));
 assert(design.includes(e.stats));
 for(const k of ['fa','fb','ga','gb'])assert(design.includes(e[k]));
 if(e.boss)for(const s of e.boss)assert(design.includes(s));
 for(const x of [r.normal,r.block])assert(review.includes(x.path+'　'+x.d+'/'+x.inf),r.id);
 for(const s of Object.values(r.moves)){
  unique.add(s.name);
  assert(review.includes('| '+[r.id+'-'+s.k.toUpperCase()+' '+s.name,pair([s.a,s.i])+' × '+s.n,s.cost,pair(s.tot),pair(s.help),pair(s.hi),pair(s.per),s.ratio,s.fx||'本人对手'].join(' | ')+' |'),r.id+s.k);
 }
}
assert.equal(unique.size,210);
for(const zone of db.zones)assert.deepEqual(['常规','精英','首领'].map(t=>db.monsters.filter(e=>e.zone===zone&&e.tier===t).length),[7,2,1]);
for(const file of [design,review])for(const [,p] of file.matchAll(/\]\(([^)]+)\)/g)){
 if(!/^https?:/.test(p))assert(fs.existsSync(path.resolve(root,p)),p);
}
const at=id=>ratings.find(e=>e.id===id);
const skill=id=>scores.find(s=>s.id===id);
for(const [id,expected] of Object.entries({H01:[22,18,16,14],H02:[21,31,11,9],H03:[16,10,13,18],H04:[27,19,22,15],H11:[25,32,19,24],H15:[17,39,9,17],H19:[20,20,18,24],H22:[26,32,20,22],H29:[23,11,17,8],H34:[23,13,13,8],H38:[29,12,23,9],H41:[24,34,20,27],H48:[31,21,25,17]})){
 const {normal:a,block:b}=at(id);
 assert.deepEqual([a.d,a.inf,b.d,b.inf],expected,id);
}
assert.deepEqual(['W01','W05','G05','A04','A06','G07'].map(id=>skill(id).sum),[46,35,44,36,38,42]);
assert.deepEqual(['H02','H09','H11','H44'].map(id=>at(id).hit),[2835,1539,5103,2646]);
assert.equal(ratings.filter((r,j)=>db.monsters[j].tier==='常规'&&r.hit===5103).length,15);
assert.deepEqual(ratings.filter((r,j)=>db.monsters[j].tier==='精英'&&r.hit===5103).map(r=>r.id),['H08']);
const bite=at('H02').moves.gb;
const inf=(reduce,guard)=>Math.round((bite.i-reduce)*Math.max(0,bite.a-guard)/bite.a);
assert.deepEqual([[0,8],[8,8],[8,0],[0,6]].map(([i,g])=>inf(i,g)),[4,3,14,9]);
const follow=at('H13').moves.fa, bleed=at('H12').moves.fa;
assert.deepEqual([bleed.a+follow.hi[0]-6,bleed.i+Math.round(follow.i*(follow.hi[0]-6)/follow.hi[0])],[15,11]);
const paid=['G02','W02','M02'].reduce((s,id)=>s+skill(id).v,0);
assert.deepEqual([35,at('H29').hp,39].map(hp=>hp-paid),[7,9,11]);
assert.equal(at('H21').hp-20-8,0);
assert.equal(at('H29').hp-8-skill('G02').v-skill('W02').v-7,0);
assert.equal(at('H38').hp-16-skill('T03').v,17);
assert.deepEqual(['H10','H20','H30','H40','H50'].map(id=>at(id).normal.path.split(' → ')[0]),['插销砸落','蓄红袋接管','蓄闭门曝光','抽线补创','撞开隔离舱']);
console.log('PASS | 4 jobs, 12 teaching picks, 8 builds, 45 player actions, 50 enemies, 210 enemy actions');
console.log('PASS | 5103 focus cases per enemy, 100 three-move paths, thresholds, cooldowns, references and document rows');
