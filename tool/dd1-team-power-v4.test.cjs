'use strict'
const assert=require('node:assert/strict')
const {rows,evaluate,estimate4,setup}=require('./dd1-team-power-v4.cjs')
const unit=(n,h=3)=>setup(rows.find(x=>x.n===n),h)
function mock(first,late={},hp=10){
 const g=unit(1)
 g.c.lo=g.c.hi=10;g.c.spd=[40,30,20,10]
 const e=g.u[0]
 e.aim=1;e.hp=hp;e.prot=0;e.spd=99
 const attack={name:'测试',lo:0,width:1,p:1,targets:[0,1,2,3],ao:true,dotPer:0,stun:0,shift:0}
 e.pools=e.pools.map((_,i)=>[{...attack,...(i&1?late:first)}])
 return g
}
const run=(g,n=1,seed=19)=>evaluate(g,[0],n,seed)
// 150% 的净眩晕率首轮必晕，第二轮仍必晕，第三轮因叠加抗性降至 50%。
const chain=run(mock({stun:1,stunRaw:1.5},{stun:1,stunRaw:1.5},10),2048)
assert.ok(chain.z>8&&chain.z<10)
// 同为 40 点伤害。2 号位生命 33，单次打到零不立刻死亡。
const spread=run(mock({lo:10})),focused=run(mock({lo:40,ao:false,targets:[1]}))
assert.equal(spread.d,focused.d);assert.equal(spread.door,0);assert.equal(focused.door,1)
assert.equal(focused.death,0);assert.equal(focused.loss,0)
assert.equal(spread.peak,10);assert.equal(focused.peak,40)
// 每人带三跳，但只有两个角色迎来回合，实际伤害 6。
const poison=run(mock({dotPer:3,duration:3,dp:1},{},20))
assert.equal(poison.t,6);assert.equal(poison.clean2,0)
// 被击退到边界无须归位，拉修女到 1 号位则需要归位。
assert.equal(run(mock({ao:false,targets:[3],shift:1,move:1})).move,0)
assert.ok(run(mock({ao:false,targets:[2],shift:-2,move:1},{},40)).move>0)
// 眩晕的槽不计第二次，第一轮跳过四手；其后立即团灭只追补八个攻击槽。
const killed=run(mock({lo:99,stun:1},{lo:99},80),1,106)
assert.deepEqual([killed.a,killed.z,killed.loss,killed.wipe],[8,4,8,1])
const normal=run(mock({lo:99},{lo:99},80),1,106)
assert.deepEqual([normal.a,normal.z,normal.loss,normal.wipe],[8,0,4,1])
for(const n of [413,476,542]){
 const g=unit(n)
 assert.ok(g.u[1].by['刺耳尖叫'].ao)
 assert.ok(evaluate(g,g.opt,1024,1234).z>0)
}
const single=estimate4(rows.find(x=>x.n===66),3)
assert.equal(single[0].cost,single[1].cost)
assert.equal(single[0].cost,single[2])
const heart=unit(731);assert.equal(evaluate(heart,heart.opt,512,177).death,1)
const incubate=unit(739);assert.ok(evaluate(incubate,incubate.opt,512,177).roundWin<=3)
console.log('V4 行动与风险回归通过')
