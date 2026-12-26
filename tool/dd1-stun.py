"""离线试算眩晕的边际行动价值。python tool/dd1-stun.py [--test]"""
from pathlib import Path
from statistics import mean
import json, re, runpy, sys

here = Path(__file__).resolve().parent
root = here.parent
out = root / "docs/research/暗黑地牢1眩晕行动价值.html"
z = runpy.run_path(str(here / "dd1-skill-score.py"))
enemies = {m["tid"]:m for m in z["mon"] if m["cat"]=="常规敌人"}
source = (here / "dd1-team-power.cjs").read_text(encoding="utf8")
source = json.loads(re.search(r"^const source=(.+)", source, re.M)[1].rstrip(";"))
rows = [r for r in source["rows"] if r["ok"] and r["mode"]=="常规" and r["l"] in (1,3,5)]
assert len(rows)==575
groups = [i for i,r in enumerate(z["skills"],1) if "眩晕（基础" in r[11]]
assert len(groups)==12
ranks = range(1,6)
clamp = z["clamp"]

def targets(row, skill):
    # 按独立个体枚举。两个同种怪算两只，占两格的同一只怪只算一次。
    _,_,_,_,area,_,lanes,_ = z["spec"](skill,1)
    pos=1
    result=[]
    for tid in row["ids"]:
        m=enemies[tid]
        assert str(row["l"]) in m["level"].split("/") and m["act"]==1
        end=pos+m["size"]
        if any(pos<=j<end for j in lanes) and (area or not m["hidden"]):
            result.append(m)
        pos=end
    assert pos<=5
    return result

def params(i,rank):
    r=z["get"](i,rank)
    chance=int(re.search(r"眩晕（基础(\d+)",r[11])[1])
    gear=z["gear"][r[0],5]
    crit=0 if r[9] is None else clamp(gear[6]+r[9])
    return r[7],chance,crit,r[8],gear[7],gear[8]

def branches(p,stats,extra=0):
    acc,ch,crit,mod,lo,hi=p
    hp,ev,prot,_,res=stats[:5]
    hit=clamp((acc+5-ev)/100,.05,1)
    scale=max(0,1+mod)*(1-prot/100)
    live=sum(j*scale<hp for j in range(lo,hi+1))/(hi-lo+1)
    livecrit=float(hi*scale*1.5<hp)
    normal=clamp((ch-res-extra)/100)
    critical=clamp((ch+20-res-extra)/100)
    return hit,live,livecrit,normal,critical

def outcome(p,stats,extra=0):
    hit,live,livecrit,normal,critical=branches(p,stats,extra)
    crit=p[2]
    return hit*((1-crit)*live*normal + crit*livecrit*critical)

def points(prob,protected,already=0,buffed=0,window=1,value=1):
    # buffed 是未被眩晕时有保护的条件概率
    return 100*value*window*(1-already)*((1-buffed)*prob+buffed*protected)

def estimate(i,rank,ms,prior=False):
    p=params(i,rank)
    vals=[points(outcome(p,m["stats"]),outcome(p,m["stats"],50),
                 .16 if prior else 0,.13 if prior else 0) for m in ms]
    return sum(vals) if z["spec"](i,rank)[4] else max(vals)

def summarize(tier):
    pool=[r for r in rows if r["l"]==tier]
    unique=list({tuple(r["ids"]):r for r in pool}.values())
    table=[]
    for i in groups:
        legal=[ms for row in pool if (ms:=targets(row,i))]
        seq=[mean(estimate(i,l,ms) for ms in legal) for l in ranks]
        assert all(y>=x-1e-9 for x,y in zip(seq,seq[1:])),(i,tier,seq)
        table.append([*z["get"](i,1)[:2],len(legal),*seq])
    gas=[(r,targets(r,24)) for r in pool]
    usable=[ms for r,ms in gas if ms]
    def avg(teams,prior=False):
        return [mean(estimate(24,l,ms,prior) for ms in teams) for l in ranks]
    one,two=([ms for ms in usable if len(ms)==n] for n in (1,2))
    assert len(one)+len(two)==len(usable)
    all_avg=avg(usable)
    for j,(a,b) in enumerate(zip(avg(one),avg(two))):
        assert abs((a*len(one)+b*len(two))/len(usable)-all_avg[j])<1e-9
    cases=[
        ["双目标",len(two),*avg(two)],
        ["单目标",len(one),*avg(one)],
        ["可施放编队",len(usable),*all_avg],
        ["按阵容去重",None,*avg([ms for row in unique if (ms:=targets(row,24))])],

    ]
    cases[3][1]=sum(bool(targets(r,24)) for r in unique)
    detail=[[r["n"],r["zone"],r["names"],[[m["nm"],m["stats"][1],m["stats"][4]] for m in ms]] for r,ms in gas if ms]
    return dict(total=len(pool),table=table,gas=cases,detail=detail)

def validate():
    p=(100,100,0,-1,1,1)
    e=(10,0,0,0,0)
    q=outcome(p,e)
    assert q==1 and points(q,.5)==100 and points(q,.5,1)==0
    assert points(q,.5,0,1)==50 and points(q,.5,window=0)==0
    assert points(q,.5,value=1.5)==150 and 2*points(q,.5)==200
    assert outcome((100,100,1,0,10,10),(11,0,0,0,30))==0
    assert abs(outcome((100,100,.5,0,10,10),(11,0,0,0,30))-.35)<1e-9
    for i in groups:
        for rank in ranks:
            p=params(i,rank)
            for m in enemies.values():
                stats=m["stats"]
                assert 0<=outcome(p,stats,50)<=outcome(p,stats)<=1
    test=next(r for r in rows if r["n"]==25)
    assert abs(estimate(24,1,targets(test,24))-171)<1e-9
    assert any(len(targets(r,24))==1 and sum(enemies[k]["size"] for k in r["ids"])==4 for r in rows)

def joint(i,rank,row,ms):
    """单体以新增取消次数最大为目标，同分取靠前者。位移只分配未晕且存活的分支。"""
    p=params(i,rank)
    acc,ch,crit,mod,lo,hi=p
    move=re.search(r"(击退|打乱目标位置)(\d*)（基础(\d+)",z["get"](i,rank)[11])
    choices=[]
    pos=1
    for tid in row["ids"]:
        m=enemies[tid]
        k=pos
        pos+=m["size"]
        if m not in ms or not any(k<=lane<pos for lane in z["spec"](i,rank)[6]):
            continue
        hp,ev,prot,_,res,_,_,_,mr=m["stats"]
        hit,live,livecrit,normal,critical=branches(p,m["stats"])
        stun=outcome(p,m["stats"])
        bonus=0
        loss=dist=base=0
        if move and len(row["ids"])>1:
            mode,d,base=move.groups()
            dist=int(d or 2)
            base=int(base)
            if mode=="打乱目标位置":
                loss=.32
            else:
                pool=[s for s in m["skills"] if str(k) in s["fromPos"]]
                new=min(5-m["size"],k+dist)
                if new==k:
                    dist=0
                loss=sum(str(new) not in s["fromPos"] for s in pool)/max(1,len(pool))
            unspent=hit*((1-crit)*live*(1-normal)*clamp((base-mr)/100)
                        +crit*livecrit*(1-critical)*clamp((base+20-mr)/100))
            assert stun+unspent<=hit+1e-12
            bonus=unspent*(.4*loss+.095*dist)
        choices.append([m["nm"],k,hp,ev,prot,res,hit,live,livecrit,normal,critical,
                        stun,bonus,base,mr,dist,loss])
    if not z["spec"](i,rank)[4]:
        choices=[max(choices,key=lambda t:t[11])]
    return [row["n"],row["zone"],row["names"],choices]

def control_rows():
    result={}
    for offset,i in enumerate(groups):
        pool=[(r,targets(r,i)) for r in rows if r["l"]==5]
        for l in ranks:
            entries=[joint(i,l,r,ms) for r,ms in pool if ms]
            quantities=[mean(sum(t[k] for t in e[3]) for e in entries) for k in (11,12)]
            comparison=[reports[t]["table"][offset][2+l] for t in (1,3,5)]
            assert abs(quantities[0]*100-comparison[-1])<1e-9
            result[l,i]=dict(teams=entries,qty=quantities,tiers=comparison,
                             params=params(i,l),move="击退" in z["get"](i,l)[11] or "打乱目标位置" in z["get"](i,l)[11])
    return result


validate()
reports={l:summarize(l) for l in (1,3,5)}
payload=dict(reports=reports,params=[params(24,l)[:2] for l in ranks])
html=r'''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>暗黑地牢 1 · 眩晕与行动价值</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#f6f5ef;color:#203431;font:15px/1.65 "Microsoft YaHei",sans-serif;font-variant-numeric:tabular-nums}
main{max-width:1060px;padding:22px 16px 60px;margin:auto}section,header{background:white;border-radius:12px;border:1px solid #d8e1db;padding:20px;margin:14px 0}
header{background:#103f38;color:#fff}h1,h2,p{margin:0 0 8px}h1{font-size:26px}h2{font-size:19px}small,.tip,footer{color:#526863;font-size:13px}header small{color:#aadaa9;letter-spacing:1px}a,b{color:#076658}
.controls,.nums,.line{display:flex;gap:12px;flex-wrap:wrap;align-items:center}.nums{margin-top:18px}.nums div{flex:1;min-width:110px}.nums strong{display:block;font-size:29px;color:#c3ebbd}
select,input,button{background:#fff;font:inherit;padding:6px 8px;color:#153c36;max-width:100%;border:1px solid #bacfc8;border-radius:6px}button,select{cursor:pointer}button:hover{background:#d8ede6}input{width:80px}
.scroll{overflow:auto}table{width:100%;border-collapse:collapse;white-space:nowrap;margin:10px 0;text-align:right}td,th{padding:7px 10px;border-bottom:1px solid #e1e7e1}td:first-child,th:first-child{text-align:left}th{color:#516c63;font-weight:normal}tr.focus{background:#edf6ee;font-weight:bold}td.pick,th.pick{background:#ddede6;color:#125746;font-weight:bold}
.result,.formula{background:#eff5f0;margin:10px 0;padding:12px;border-left:3px solid #237065;overflow-wrap:anywhere}.result{font-size:17px}.enemy{padding:12px 0;border-bottom:1px solid #dfebe4}.enemy .line{margin:6px 0}#team{width:100%}summary{cursor:pointer;font-weight:bold;color:#0b5d51}li{margin:5px 0}
@media(max-width:610px){main{padding:6px 9px 30px}section,header{padding:14px}h1{font-size:22px}td,th{padding:6px}.nums strong{font-size:24px}.nums{gap:6px}.nums div{min-width:90px}td:first-child,th:first-child{position:sticky;left:0;background:#f5f8f5}.line{gap:6px}}
</style><main>
<header><small>暗黑地牢 1　/　战斗研究　·　行动基准</small>
<h1>致盲气体能换掉几次行动？</h1>
<p>确定让敌人少用一次标准行动，记 100 分。以下是施放前的期望收益，未扣除自己的行动成本。</p>
<div class="nums" id="nums"></div></header>
<div class="controls"><label>敌人难度 <select id="tier"><option value="1">学徒</option><option value="3">老手</option><option value="5">冠军</option></select></label>
<label>技能面板 <select id="rank"><option>1</option><option>2</option><option>3</option><option>4</option><option>5</option></select> 级</label>
<button id="reset">还原弩手示例</button></div>
<section><h2>01　编队平均值</h2><p id="scope"></p><div id="gas"></div>
<div class="tip">默认取开局，敌人满血、未被眩晕、无复晕保护，本来都能行动。每条编队等权，每只敌人最多计一次。去重行按相同敌人顺序合并。去重行仅供对照。</div></section>
<section><h2>02　逐只查看命中与抗性</h2>
<p class="tip">下方可单独调整每个目标的状态。改动只影响选中编队。行动机会表示若本次没有眩晕，目标在下次出手前仍能存活且战斗未结束的概率。</p>
<select id="team" aria-label="选敌方编队"></select><div id="enemies"></div><div id="result" class="result"></div>
<p class="tip">这里固定施术者花费 1 次标准行动。净值只比较行动交换，零分表示一换一。若队友原本也会在敌人行动前将其击杀，就把行动机会设为 0%。</p></section>
<section><h2>03　12 招的眩晕分</h2><p>只看新增取消的行动。单体技能选择眩晕期望最高的可选目标，群体技能逐个相加。命中造成击杀时，眩晕部分记零。直伤、推拉、减益和自身代价另计。</p>
<div id="skills"></div><p class="tip">编队数只统计有合法目标的记录。按可施放条件比较，假设英雄站位、形态及剩余使用次数满足要求。固定满阶装备，技能等级只读取面板。选敌按初始潜行标记过滤单体目标，群体按位置覆盖。未模拟后续移位、守护转移和怪物 AI。</p></section>
<section><h2>04　计算依据</h2>
<details open><summary>计算公式与参数</summary>
<div class="formula">眩晕分 = Σ目标 100 × 行动价值倍率 × 行动机会 × (1 − 已晕率) × 命中率 × Σ分支 [分支概率 × 该分支存活率 × 该分支过抗率]</div>
<ul>
<li>命中率 = 限制到 5%～100% 的 (基础命中 + 5 − 闪避) ÷ 100。概率按小数代入。</li>
<li>普通过抗率 = 限制到 0～1 的 (基础眩晕 − 晕抗 − 保护加成) ÷ 100。暴击分支的基础眩晕再加 20 点。复晕保护加 50 点抗性，不额外乘惩罚。状态未知时，对两种保护状态分别算完再加权。</li>
<li>普通分支概率为 1 − 暴击率，暴击分支概率为暴击率。普通伤害枚举武器区间的整数 × (1 + 伤害修正) × (1 − 防御率)，暴击伤害按最大值的 1.5 倍估算。分支存活率是伤害小于当前生命的比例。沿用原研究的连续伤害近似，不逐点取整。致盲气体无伤害、无暴击，分支存活率为 1。</li>
<li>已经被取消的同一次行动没有新增收益。先后手只影响能否等到下次行动。若本轮已出手，评估下一轮的机会。守护、反击和出手顺序不再混成一个倍率。每次标准行动固定为 100，未用方差反推价格。</li>
<li>按编队逐只取数，每条可选编队等权，非实战频次统计。</li></ul></details>
</section>
<footer>输入来自项目英雄图鉴、怪物表及敌队样本。统计 139 条学徒、207 条老手、229 条冠军常规编队，含标注 5/6 的共用怪物。<a href="暗黑地牢1技能公式与逐招推导.html#24-1">正式评分与推导</a>　·　<a href="https://darkestdungeon.wiki.gg/wiki/Status_Effects_%28Darkest_Dungeon%29">眩晕与复晕保护</a>　·　<a href="../../tool/dd1-stun.py">试算脚本</a></footer>
</main><script>
const data=@DATA@, $=id=>document.getElementById(id), fixed=x=>x.toFixed(2), pct=x=>+(100*x).toFixed(4)+'%', clamp=x=>Math.max(0,Math.min(x,1))
const report=()=>data.reports[$('tier').value],rank=()=>+$('rank').value
const opts=items=>items.map(([v,label])=>'<option value="'+v+'">'+label+'</option>').join('')
function table(cols,rows,focus){
 const row=(cells,tag,k)=>'<tr class="'+(k===focus?'focus':'')+'">'+cells.map((v,i)=>'<'+tag+' class="'+(i===rank()+1?'pick':'')+'">'+v+'</'+tag+'>').join('')+'</tr>'
 return '<div class="scroll"><table><thead>'+row([...cols,'1 级','2 级','3 级','4 级','5 级'],'th',-1)+'</thead><tbody>'+rows.map(([a,b,...v],k)=>row([a,b,...v.map(fixed)],'td',k)).join('')+'</tbody></table></div>'
}
function summary(){
 const d=report(), vals=d.gas, i=rank()+1
 $('nums').innerHTML=[['可施放平均',vals[2][i]],['双目标',vals[0][i]],['单目标',vals[1][i]]].map(([label,v])=>'<div>'+label+'<strong>'+fixed(v)+'</strong></div>').join('')
 $('scope').textContent='共 '+d.total+' 条，能打到后排的有 '+d.detail.length+' 条。另有 '+(d.total-d.detail.length)+' 条没有合法目标，不计入单次均值。'
 $('gas').innerHTML=table(['取样条件','编队数'],vals,2)
 $('skills').innerHTML=table(['职业 · 技能','编队数'],d.table.map(([h,n,...t])=>[h+' · '+n,...t]),2)
}
const current=()=>report().detail.find(x=>x[0]===+$('team').value)[3]
function fight(){
 $('enemies').innerHTML=current().map(([nm,ev,res],i)=>'<div class="enemy"><b>目标 '+(i+1)+'　'+nm+'</b>　闪避 '+ev+'　晕抗 '+res+'%<div class="line"><select aria-label="眩晕状态" id="s'+i+'">'+opts([[0,'正常'],[1,'已晕'],[2,'复晕保护']])+'</select><label>行动机会 <input id="w'+i+'" type="number" min="0" max="100" value="100"> %</label><label>行动价值 <input id="v'+i+'" type="number" min="0" max="500" value="100"> 分</label></div><div id="eq'+i+'"></div></div>').join('')
 calc()
}
function calc(){
 const [acc,ch]=data.params[rank()-1]
 let total=0,n=0
 current().forEach(([nm,ev,res],i)=>{
  const state=+$('s'+i).value,bonus=state===2?50:0,available=state===1?0:1
  const hit=Math.max(.05,clamp((acc+5-ev)/100)),pass=clamp((ch-res-bonus)/100)
  const win=clamp(+$('w'+i).value/100),value=Math.min(500,Math.max(0,+$('v'+i).value))
  const act=hit*pass*available*win
  n+=act;total+=act*value
  $('eq'+i).innerHTML='命中 '+acc+' + 5 − '+ev+' → '+pct(hit)+'　过抗 '+ch+' − '+res+' − '+bonus+' → '+pct(pass)+'<br>'+pct(hit)+' × '+pct(pass)+' × '+available+' × '+pct(win)+' × '+value+' = <b>'+fixed(act*value)+' 分</b>'
 })
 $('result').innerHTML='预计取消 <b>'+n.toFixed(3)+'</b> 次行动　·　眩晕收益 <b>'+fixed(total)+'</b> 分　·　净值 '+(total>=100?'+':'')+fixed(total-100)+' 分'
}
function loadTier(){
 $('team').innerHTML=opts(report().detail.map(([id,zone,name])=>[id,'#'+id+'　'+zone+'　'+name]))
 const example=report().detail.find(x=>x[0]===25)||report().detail.find(x=>x[3].length===2)
 $('team').value=example[0];summary();fight()
}

$('tier').onchange=loadTier;$('rank').onchange=()=>{summary();calc()};$('team').onchange=fight
$('enemies').oninput=calc;$('enemies').onchange=calc
$('reset').onclick=()=>{$('tier').value='1';$('rank').value='1';loadTier()}
loadTier()
</script></html>'''
assert html.count("@DATA@")==1
html=html.replace("@DATA@",json.dumps(payload,ensure_ascii=False,separators=(",",":")).replace("</","<\\/"))
if __name__ == "__main__":
    control_rows()
    if "--test" in sys.argv:
        assert out.read_text(encoding="utf8")==html
    else:
        out.write_text(html,encoding="utf8",newline="\n")
    print("OK",out)
