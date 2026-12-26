"""固定面板的 DD1 单次技能强度简报。python tool/dd1-skill-brief.py [--test]"""
from pathlib import Path
from html import escape
import runpy
import sys
import numpy as np

r = runpy.run_path(str(Path(__file__).with_name("dd1-skill-rounds.py")))
v = r["v"]
groups, order, meta = r["rows"], r["order"], r["meta"]
# PANEL 只选取固定战斗环境。各列从图鉴读取技能参数，评分函数不接受技能等级。
PANEL = 5
RANKS = range(1, 6)
target = r["base"] / "暗黑地牢1技能强度简报.html"


def quantities(skills):
    raw, q = v["build"](PANEL, skill_rows=skills)
    effective = v["effective"](raw, PANEL)
    x = v["retune"]({"l": PANEL, "V": q, "X": effective}, skill_rows=skills)
    x = r["r5"](x, PANEL, skill_rows=skills)
    x = r["r6"](x, PANEL, skill_rows=skills)
    assert x.shape == (142, 4, 62) and (q @ r["CW"] > 0).all()
    # 使用次数对各场景施加的相同系数在条件平均中相消。
    return x, q, r["meanby"](x, q)


def legacy():
    samples = [quantities([r["spec"](i, rank) for i in range(1, 143)]) for rank in RANKS]
    # 保留单列简报的效果单价。只用完整技能面板校准一次，五列共享同一个单位价格数组。
    base = r["price"](PANEL)
    design = r["merge"](samples[-1][2]) * base
    assert design.shape == (140, 62)
    unit = base * r["fit7"](design)
    assert len(set(order)) == 140 and len(set(hero for hero, _ in order)) == 20
    qty = np.stack([t[2] for t in samples])
    per_action = qty @ unit
    scores = np.stack([r["merge"](a) for a in per_action])
    assert scores.shape == (5, 140) and np.isfinite(scores).all()
    # 按场景独立汇总，核对全部动作及两个双向技能的等权合并。
    for i, (x, q, _) in enumerate(samples):
        by_scene = ((x @ unit) * q) @ r["CW"] / (q @ r["CW"])
        np.testing.assert_allclose(per_action[i], by_scene, atol=1e-9)
        np.testing.assert_allclose(scores[i], [np.mean(by_scene[g]) for g in groups], atol=1e-9)
        np.testing.assert_allclose(scores[i, 42:49], scores[i, 119:126])
    # 激励呐喊 1→2 只增加一点光亮，差值应当恰好等于该效果的单价。
    np.testing.assert_allclose(scores[1, 6] - scores[0, 6], unit[r["ids"]["torch"]], atol=1e-9)
    print("十字军", np.round(scores[:, :7].T, 2))
    for j, i in np.argwhere(np.diff(scores, axis=0) < -1e-7):
        print("下降", order[i], j+1, j+2, scores[j:j+2, i])
    return scores, qty, unit, per_action


def render(scores, qty, unit, per_action):
    panels, details = {}, []

    for i, ((hero, name), actions) in enumerate(zip(order, groups)):
        hero, name = escape(hero), escape(name)
        cells = []
        for j, rank in enumerate(RANKS):
            key = f"{i}-{rank}"
            score = f"{scores[j, i]:.2f}"
            cells.append(f'<td><button data-i="{key}" aria-label="{hero} {name} {rank}级 计算明细">{score}</button></td>')
            parts = [f'<template id="d{key}"><h2>{hero} · {name}</h2><b>{rank} 级　{score} 分</b>']
            for a in actions:
                record = r["get"](a+1, rank)
                assert tuple(record[:2]) == order[i] and record[2] == rank
                if len(actions) > 1:
                    parts.append(f'<p>从{record[3]}切换　{per_action[j, a]:.2f} 分</p>')
                parts.append('<table><thead><tr><th>效果</th><th>有效数量</th><th>单价</th><th>贡献</th></tr></thead><tbody>')
                for m, x, p in zip(meta, qty[j, a], unit):
                    if x:
                        parts.append(f'<tr><th>{m[2]}</th><td>{x:.4f}</td><td>{p:.4f}</td><td>{x*p:.3f}</td></tr>')
                parts.append('</tbody></table>')
                if (rank,a+1) in details_by_action:
                    d=details_by_action[rank,a+1]
                    vals="　".join(f"{label} {v:.2f}" for label,v in zip(("学徒","老手","冠军"),d["tiers"]))
                    parts.append(f'<p>仅眩晕分　{vals}</p><small>正式列使用 {len(d["teams"])} 条可选冠军编队。'
                                 '复合控制的位移只计未晕且存活的分支。</small>')
                parts.append(f'<p><a href="暗黑地牢1技能公式与逐招推导.html#{i+1}-{rank}">逐项代入公式</a></p>')
            parts.append('<small>眩晕与伴随位移按可选编队取平均，其余项按场景权重和可用率加权。总分用未取整数据计算。</small></template>')
            details.append(''.join(parts))
        panels.setdefault(hero, []).append(f'<tr><th scope="row">{name}</th>{"".join(cells)}</tr>')
    assert all(len(rows) == 7 for rows in panels.values()) and len(details) == 700
    heads = ''.join(f'<th>{rank} 级</th>' for rank in RANKS)
    tables = ''.join(f'<section><h2>{h}</h2><table><thead><tr><th>技能</th>{heads}</tr></thead><tbody>{"".join(t)}</tbody></table></section>'
                     for h, t in panels.items())
    example = " ＋ ".join(f"{m[2]} {x*p:.3f}" for m, x, p in zip(meta, qty[-1, 6], unit) if x)
    assert order[6] == ("十字军", "激励呐喊")
    return (PAGE.replace("@TABLES@", tables).replace("@DETAILS@", "".join(details))
                .replace("@EXAMPLE@", f"{example} ≈ <b>{scores[-1, 6]:.2f} 分</b>"))


control = runpy.run_path(str(Path(__file__).with_name("dd1-stun.py")))
details_by_action = control["control_rows"]()
STUN, MOVE = r["ids"]["stun"], r["ids"]["move"]
from functools import lru_cache
legacy = lru_cache(maxsize=1)(legacy)


def apply_control(cube, rank):
    # 编队期望独立于旧场景。对所有场景加同一项，归一化后恰好只计一次。
    for i in control["groups"]:
        d = details_by_action[rank,i]
        cube[i-1,:,STUN] = d["qty"][0]
        if d["move"]:
            cube[i-1,:,MOVE] = d["qty"][1]


def calculate():
    before, old, prices, _ = legacy()
    unit = prices.copy()
    unit[STUN] = 100.
    qty = old.copy()
    for rank in RANKS:
        apply_control(qty[rank-1,:,None,:], rank)
    actions = qty @ unit
    scores = np.stack([r["merge"](a) for a in actions])
    assert np.isfinite(scores).all() and scores.shape == (5,140)
    assert np.allclose(before[:,23], [29.81620177,42.49417595,57.40945613,74.50956974,93.19768004])
    affected = [j for j,g in enumerate(groups) if g[0]+1 in control["groups"]]
    assert len(affected)==12
    mask = np.ones(140,dtype=bool)
    mask[affected]=False
    np.testing.assert_allclose(scores[:,mask],before[:,mask],rtol=0,atol=1e-10)
    assert np.min(np.diff(scores[:,affected],axis=0))>=-1e-9
    for j in affected:
        a=groups[j][0]
        delta = (qty[:,a,STUN]*100-old[:,a,STUN]*prices[STUN]
                 +(qty[:,a,MOVE]-old[:,a,MOVE])*prices[MOVE])
        np.testing.assert_allclose(scores[:,j],before[:,j]+delta,rtol=0,atol=1e-9)
    print("致盲气体",np.round(scores[:,23],2),"标准差",np.round(scores.std(axis=1),2))
    return scores,qty,unit,actions


PAGE = """<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>暗黑地牢 1 · 战斗技能强度简报</title>
<style>
*{box-sizing:border-box}body{background:#f6f4ee;color:#23312e;font:15px/1.65 "Microsoft YaHei",sans-serif;max-width:1200px;margin:auto;padding:24px 20px 60px;font-variant-numeric:tabular-nums}
header{border-top:4px solid #23534b;padding:14px 0}h1,h2,p{margin:0}h1{font-size:26px}h2{font-size:17px;color:#185649}small,nav{color:#52645d;font-size:14px}
article,section,dialog{border:1px solid #dcded5;background:white;border-radius:8px}article{padding:14px 18px}article p+p{margin-top:6px}b{color:#16584b}
.example{border-top:1px solid #e4e7de;padding-top:8px}nav{display:flex;gap:10px;align-items:center;flex-wrap:wrap;margin:14px 0}
input,button{font:inherit;color:inherit}input{width:190px;border:1px solid #adbbb3;border-radius:6px;padding:6px 10px}
main{display:grid;gap:14px;grid-template-columns:repeat(2,1fr)}section{padding:12px 16px}
table{width:100%;border-collapse:collapse;text-align:right;font-size:14px}th,td{border-bottom:1px solid #e8ece6;padding:4px 0;white-space:nowrap}
th:first-child{text-align:left}th{font-weight:400}thead{color:#617169;font-size:13px}tbody tr:last-child>*{border:0}
button{border:0;background:none;padding:0;cursor:pointer;color:#175a4d}section td{padding:5px 4px}section td:last-child{background:#f0f7f3;font-weight:700}td button{width:100%;text-align:right}button:hover,button:focus-visible{text-decoration:underline;color:#934117}tbody tr:hover{background:#f4f7f2}
dialog{width:min(510px,96%);padding:18px;color:#24362e}dialog::backdrop{background:#10241f80}dialog form{float:right}dialog p,dialog small{display:block;margin-top:10px}dialog h2{margin-right:40px}
@media(max-width:970px){main{grid-template-columns:1fr}}
@media(max-width:530px){main{grid-template-columns:1fr}body{padding:12px;font-size:14px}h1{font-size:21px}article,dialog{padding:10px}small,nav{font-size:13px}section{padding:10px 7px}table,thead{font-size:clamp(11px,3.25vw,14px)}section td{padding:6px 1px}tbody th:first-child{white-space:normal;max-width:6em}}
@media print{@page{size:A4;margin:10mm}body{background:white;padding:0;font-size:10pt}nav,dialog{display:none}article{margin-bottom:8px}main{grid-template-columns:repeat(2,1fr);gap:8px}section{display:block!important;break-inside:avoid;padding:6px}main tr{display:table-row!important}th,td,section td{padding:2px}table,thead,small{font-size:8pt}h2{font-size:11pt}}
</style></head><body>
<header><h1>暗黑地牢 1 · 战斗技能强度简报</h1><small>单人战役及 DLC　/　20 个职业　/　140 项技能　/　统一基准</small></header>
<article>
<p><b>100 分代表一次基准行动。</b>等级只用于读取技能参数。五列固定使用满阶装备、冠军敌人样本和同一套效果单价，衡量技能可以施放时的平均收益。</p>
<p><b>单次得分</b> ＝ 编队平均眩晕与伴随位移分 ＋ 其他效果的场景加权分。眩晕固定每次 100 分，按 229 条常规冠军编队中可选的队伍等权估算，满血、无已有眩晕和复晕保护、原本有行动机会。眩晕附带位移只计算存活且未晕的分支。</p>
<p><a href="暗黑地牢1眩晕行动价值.html">三档敌人及状态试算</a>　·　<a href="暗黑地牢1技能公式与逐招推导.html#24-1">逐招计算公式</a></p>
<small>有效数量考虑命中、抗性、目标数和持续时间，代价记负。以 11 点有效直伤为 100 分，其他效果按统一倍率表计价。开局、交锋、危局、收尾分别占 30%、35%、20%、15%。可用率考虑站位、形态、血量和次数限制。</small>
<p class="example"><b>5 级激励呐喊</b>　@EXAMPLE@</p></article>
<nav><input type="search" placeholder="搜索职业或技能" aria-label="搜索职业或技能"><span id="count"></span><span>点击分数查看明细，负面效果会扣分。「变身」和「料敌机先」取两个切换方向的平均分。</span></nav>
<main>@TABLES@</main>
<dialog><form method="dialog"><button>关闭</button></form><div></div></dialog>
@DETAILS@
<script>
const dlg=document.querySelector('dialog'),q=document.querySelector('input')
q.oninput=()=>{let n=0
 for(const s of document.querySelectorAll('section')){let m=0
  for(const row of s.querySelectorAll('tbody tr')){
   row.hidden=!(s.querySelector('h2').textContent+' '+row.cells[0].textContent).includes(q.value.trim())
   if(!row.hidden)m++
  }
  s.hidden=!m;n+=m
 }
 document.getElementById('count').textContent=q.value?n+' 项匹配':''
}
document.querySelector('main').onclick=e=>{
 const btn=e.target.closest('button');if(!btn)return
 dlg.querySelector('div').replaceChildren(document.getElementById('d'+btn.dataset.i).content.cloneNode(true))
 dlg.showModal()
}
</script></body></html>"""


if __name__ == "__main__":
    result = render(*calculate())
    if "--test" in sys.argv:
        assert target.read_text(encoding="utf-8") == result
    else:
        target.write_text(result, encoding="utf-8", newline="\n")
    print("OK", target)
