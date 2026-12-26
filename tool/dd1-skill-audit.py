"""复算当前技能简报并在独立进程做敏感性检查。依赖 NumPy。python tool/dd1-skill-audit.py [--test]"""
from pathlib import Path
import runpy, hashlib, sys, io, tokenize, json
import numpy as np


here = Path(__file__).resolve().parent
b = runpy.run_path(str(here / "dd1-skill-brief.py"))
r, v = b["r"], b["v"]
order, meta, groups = b["order"], b["meta"], b["groups"]
ids, ctx, cases = r["ids"], r["ctx"], r["cases"]

skills = [[r["spec"](i, rank) for i in range(1,143)] for rank in b["RANKS"]]
names = [" · ".join(row) for row in order]
scene_names = [s[0] for s in cases]
original_ctx = ctx.copy()
original_cases = list(cases)
assert v["calc"].__defaults__[0] is ctx and r["r6"].__globals__["ctx"] is ctx
assert v["build"].__globals__["cases"] is cases and r["r5"].__globals__["cases"] is cases

# 每个变量只改变一项。空值会令分母为零的情况单列，绝不自动替换成有利数值。
tests = {
 "mark": (0,"敌方标记率"),"stun":(0,"已有眩晕率"),"blight":(0,"已有腐蚀率"),
 "burn":(.5,"敌方灼烧率"),"guard":(0,"敌方守护率"),"hide":(.01,"潜行先验"),
 "block":(0,"敌方格挡率"),"retaliate":(0,"敌方反击率"),"light":(100,"当前光亮"),
 "gearHit":(5,"装备命中"),"gearDMG":(10,"装备伤害加成"),"melee":(5,"近战命中"),
 "ranged":(5,"远程命中"),"heal":(1.1,"治疗倍率"),"stress":(1.1,"压力倍率"),
 "allyProt":(.1,"承伤方防御比例"),"allyDodge":(5,"承伤方闪避点"),
 "dot":(0,"持续伤害倍率"),"control":(0,"控制倍率"),"follow":(0,"后续机会倍率"),
 "party":(3,"队伍人数局部参数"),"foeStunBuff":(0,"复晕保护率"),"reset":(0,"旧版重置参数"),
 "move":(0,"移动先验"),"virtue":(0,"美德率"),"afford":(0,"来袭次数"),
 "friendlyStun":(0,"友方受晕率"),"friendlyMark":(0,"友方被标记率"),
 "friendlyGuard":(0,"友方受守护率"),"selfStealth":(0,"自己潜行率"),
 "newWave":(0,"换波率"),"existingRiposte":(0,"已有反击覆盖率")}
axes = {2:("1234","敌方占位"),3:(1.,"有效跳数"),4:(2.,"剩余轮数"),5:(4,"受伤人数"),
        6:(.75,"自己缺血比例"),7:(.75,"他人缺血比例"),8:(1.,"受压率"),
        9:(1.,"异常率"),10:(1.,"敌方剩余生命比例")}
assert tests.keys() == ctx.keys()


def fixed_sample():
    x, q, a = b["quantities"](skills[-1])
    return r["merge"](a), q


def run():
    # 从图鉴开始，连同数值、分项、模版逐字符重放并校验。
    scores, qty, prices, actions = b["calculate"]()
    assert b["render"](scores, qty, prices, actions) == b["target"].read_text(encoding="utf-8")
    scores, qty, prices, actions = b["legacy"]()  # 下方保留原审计的复现条件
    result = {"effects":[], "sweeps":[], "skills":[], "stuns":[]}
    merged = np.stack([r["merge"](a) for a in qty])
    np.testing.assert_allclose(merged @ prices, scores, atol=1e-8)
    for k, m in enumerate(meta):
        active = np.flatnonzero(np.any(merged[:,:,k]!=0, axis=0))
        result["effects"].append([m[0],m[2],m[3],float(prices[k]),[names[i] for i in active]])
    x, q, a = b["quantities"](skills[-1])
    # 每个动作都用原始样本重建四场景得分。只在该动作的合法场景内取平均。
    for i, group in enumerate(groups):
        detail=[]
        for j in group:
            usable=q[j]*r["CW"]
            amount=x[j] @ prices
            assert abs(np.average(amount,weights=usable)-actions[-1,j])<1e-8
            detail.append([r["get"](j+1,5)[3],[float(a) if w else None for a,w in zip(amount,usable)]])
        result["skills"].append([names[i],scores[:,i].tolist(),detail])
    def sweep(key,label,prev,val):
        response, q1 = fixed_sample()
        values = response @ prices
        indices = np.argsort(-abs(values-scores[-1]))
        change = [[int(i),float(values[i])] for i in indices if abs(values[i]-scores[-1,i])>1e-7]
        q_changed=sum(int(not np.allclose(q[group],q1[group])) for group in groups)
        result["sweeps"].append([key,label,prev,val,change,q_changed])
    try:
        for key,(val,label) in tests.items():
            ctx[key]=val
            sweep(key,label,original_ctx[key],val)
            ctx[key]=original_ctx[key]
        for k,(val,label) in axes.items():
            cases[:] = [(*s[:k],val,*s[k+1:]) for s in original_cases]
            sweep(f"case[{k}]",label," / ".join(str(s[k]) for s in original_cases),val)
            cases[:] = original_cases
    finally:
        ctx.update(original_ctx)
        cases[:] = original_cases
    np.testing.assert_allclose(fixed_sample()[0],merged[-1],atol=1e-9)
    # 只替换眩晕分支中的两个先验。其余命中、抗性、暴击、目标存活与单价不变。
    for rank, sheet in enumerate(skills,1):
        rows=[]
        for u,protect in ((.16,.13),(0,.13),(.16,0),(0,0)):
            vals=[]
            for scene in cases:
                samples=[v["calc"](24,5,scene,e,ctx | {"stun":u,"foeStunBuff":protect},skill=sheet[23]) for e in r["pool"][5]]
                vals.append(np.mean([a[ids["stun"]]*prices[ids["stun"]] for a,_ in samples]))
            rows.append([float(np.average(vals,weights=q[23]*r["CW"])),float(vals[0])])
        assert abs(rows[0][0]-scores[rank-1,23])<1e-7
        result["stuns"].append(rows)
    return result

def challenges():
    # 事件边界测试。本文件只读原模型，并在本进程临时切换上下文。
    def one(i, case, **override):
        return np.array(v["calc"](i,5,case,r["pool"][5][0],ctx|override)[0])
    assert one(19,cases[2],heal=0)[ids["team"]]==0
    assert one(19,cases[2],heal=0)[ids["rescue"]]>0
    zero = list(cases[0]); zero[8]=0
    assert one(112,zero)[ids["stress"]]==14
    assert one(85,zero)[ids["stress"]]==0
    assert one(28,cases[0],stun=1)[ids["move"]]>one(28,cases[0])[ids["move"]]
    saved = ctx["hide"]
    try:
        ctx["hide"]=0
        fixed_sample()
    except ZeroDivisionError:
        print("复现 hide=0 的除零边界")
    else:
        raise AssertionError("此前的零值异常现已变化，请重新审核")
    finally:
        ctx["hide"]=saved


BLOCKS="""S10-19 C 图鉴键与敌池 名称、形态、档位共同索引。各档敌人等权，未按出场率或后排资格采样。以唯一键断言防重复。
S20-23 C 数值解析 clamp 只限上下界。nums 支持小数与正负号但看不懂单位，ranks 把每位数字看成一个站位。get 的动作编号从 1 转为 0 起。
S25-26 C 基准 D、H 只有第 5 档生效。固定 11 点直伤或 8.5 点初始治疗对应 100 分，治疗另乘拟合倍率。
S29-32 C 场景 每行分别给场景权重、敌位、跳数、余轮、伤员和五个状态量。权重和为 1，状态间的相关性只由四行决定。
S33-35 C 先验 小数概率与整点命中分开。固定假设不等于技能面板。逐参数影响见单变量试验。
S37-46 C 动作解析 星号、索引与插入只为对齐数值槽。核对 013、033、039、084、097、117、122 的缺项或重复字段，漏写与数值零不能互换。
S47-52 C 目标与限次 以字串判断攻防、单群与随机，限次缺省 99。cap 不参与条件单次分。
S54 A 先手 双方各八个掷骰结果，平手各半。除 64 合理，忽略多人的实际排序。
S55-60 A 灼烧 末跳取小数，逐跳向下取整。首跳后才用半衰，须区分行动开始和结束。
S61-62 A 直伤 逐伤害结果先截血量，暴击走最大值乘 1.5。命中在外层只乘一次。
S63-68 A 暴击职业收益 职业专属常数和状态率是估价。标记的 m 与实际目标未联立，不能当成固定面板增益。
S70 A 可选动作数 只数同职业、同形态、非免费且位置合法的招式。数量增量不等于最佳招式的价值变化。
S72-78 B 压力阈值 u 在此表示受压率。平方、0.09/0.42 和预设下一击 12 点皆为模型假设。两组各五点求风险差后相加。
E13-19 C 特例解析 039 四阶专用索引截取，原始重复持续期须均为 4。此处 l 仅为图鉴查表索引。
E22 C 参数合并 字典并集合并友方概率，不要用敌方状态代替。新波次参数在本分支无效。
E86-91 C 单价 分母为 D 或 H，其余转浮点，同一键仅单价随单位变化。再乘共用倍率，详见 62 项表。
E94 B 友方血量 所有职业等权求均值，无法代替一个已知队友的实际生命上限。
E96-101 B 持续治疗 每跳只扣剩余缺口，普疗与暴击按概率互斥，小数跳用相邻两个整数跳求加权和。
E102-103 A 转火 合并后目标收益减去两个目标原有收益，可为负。两目标的时间和血量上限需独立。
E118-119 B 反击时间 有效轮数取余轮与持续期最小值，只扣首轮重叠。旧反击超过一轮会少扣。
E120-127 C 参数解包 从外部传入技能行，装备仍用固定面板。镜像动作复用分支，技能原文保留。h 未在此继续使用。
E128-134 A 目标数量 全场人数估计与可打格数取小，不能识别同一大型敌人同时占两格。强制至少一人依赖 q=0 屏蔽非法样本。
E135-143 C 合法性 可用位置除四，非法或血量不合适归零，形态占半。成比例缩放 q 在条件平均相消。免费动作直接加一手。
E144-148 B 未来窗口 付费行动扣当前一轮，免费不扣。窗口截断、后续行动倍率、承受攻击次数应各用一次。余轮小于一时注意负数。
E149-151 B 压力 正负号选择减压或加压。减压乘受压率，scheduled 跳过该折扣。阈值另加，口径须统一。
E152-153 B 光亮 限于当前与上限之间，低于 50 整段乘 2.25 产生跳变。耗光为负。
E154-157 B 即疗与救助 治疗按缺口截断。救助用非零面板率和缺血档，可能在实际治疗为零时仍给分。
E158-159 B 增益 点数乘未来次数，使用百分数点单位。价格中已含攻击机会的项目勿再折算。
E160-164 A 目标价值 先手映射 0.72 到 1，后排奖励和随机折价另算。优先选最后一排是假设。剩余生命由上限乘场景比例。
E165-169 A 隐身门槛 至少一个可见目标用补事件，假设独立。无视、揭隐与群攻绕过。空场 q 已清零。
E170-173 A 命中暴击 先加点数再除 100 并限定 5% 到 100%。暴击按小数直接加，空值禁暴击与零修正不同。
E174-179 A 附效检定 加暴击受剩余概率限制，抗性从基础率扣，普通与暴击各自裁剪再相加。命中人数 phi 不等于发生至少一次命中。
E180-192 A 条件增伤 简单相加后再进伤害截断。种族来自样本，标记、眩晕、腐蚀与火为假定概率，连携再分半。先平均后截断可能偏高。
E193-201 A 伤害和击杀 非穿甲乘防御剩余比例。格挡和守护统一折损。整数伤害枚举含上界。击杀与暴击有关，后续独立相乘会丢失相关性。
E202-213 A 殃及 两组离散火层概率各和为一。双目标平均后再乘人数，转移要求两者命中用 p²，独立且同闪避为近似。两人的剩余生命不能用期望直伤替代实际分支。
E214-223 A 攻击附益 伤害和射程增量相加。未来反击是负项，至少一次暴击用补事件。击杀附益和额外行动若重复兑现需分开。
E224-233 A 持续伤害 短长窗口均值等于 T，暴击延长向上取整。room 除生存率还原条件余血，再乘 rem。截断期望不能替代逐分支截断。
E234-238 A 毒与血 抗性槽按文本选择。119 先跳过标记项。伤害断言仅约束总量，不能证明每个暴击分支正确。
E239-251 A 燃烧与传火 减益混合、格位多次触发、暴击和传播独立估价。传播概率及 0.91 均未经实战校准。
E252-256 A 单价校准样本 先混合基础抗性和额外 50 点，再乘未晕率及行动系数。只在未知状态平均时考虑先验，已知目标用实际状态。
E257-267 A 位移（复合控制用T116） 移位后失效技能数除原技能数。打乱、距离、权重为近似。1−stun 仅表示本次未新增晕，不表示目标能行动。
E268 A 清尸 4−场上位置数是空位数，缺少尸体标志。实际清除数可为零，需独立输入。
E269-274 A 自移 前进减站位，后退加站位，截断到 1–4。位移奖励与挤位代价并计，名义位移和实际位移可能不同。
E275-280 A 揭隐标记与降抗 人数按命中或存活分别乘。标记用 1−m 会抹掉刷新，降抗用现有抗性作上限是模型选择。
E281-286 A 降闪避与减速 数值槽按招式定位。降闪避上限依赖固定装备环境，减速看先手概率差，不能替代完整行动顺序。
E287-290 A 降命中与暴击 负修正取反成为正收益。130 另乘 0.4，敌方暴击按最多 10 点估计，均待验证。
E291-297 A 降防降伤与破守护 符号反转区分降低与提高。可降防御截断，易暴击限标记。守护发生率只适用于随机敌人。
E298-300 B 光与减压 取对应数值槽，资源和队友端效果按一次施放记账，未区分部分附效是否依赖命中。
E302-310 B 治疗对象 生命上限乘缺口比。110 逐跳算后乘 0.88。111 按职业平均生命百分比，对已知目标会偏差。
E311-320 B 常规治疗 含两端整数等权。只在全员受伤时把自己算入群疗，受伤分配不唯一。救助以非零面板率计，零倍率仍可能加分。
E321-327 B 自疗与失血 仅 016 自疗乘命中。失血按正概率乘跳数再记负，抗性取固定环境，0.82 属时机折扣。
E328-330 B 净化与抗性 双方净化 1.75 为假设。抗性合计乘 0.003，受疗增幅乘未来有治疗的机会，依赖战况。
E331-338 B 自身与群体减压 压力负号转为正向收益。按其他队友或全队数乘技能自身触发率。解晕和清标使用独立队友率。
E339-344 B 低血代价与转压 施疗与受疗均为负项。速度项算先手差。忍耐的 scheduled 绕过受压率，与其他减压口径不同。
E345-349 B 转移异常 清除和承接分别按个人缺口计。死门抗性应按实际检定机会计，缺血比例只是替代量。
E351-359 B 自标记 风险差乘受击机会，减伤和闪避的顺序影响结果。固定 0.69 不能随整个队伍面板变化。
E360-369 B 守护与格挡 被保护者缺口放大代受价值，还需扣除实际代受伤害。格挡数先截断再乘命中，与逐击枚举不同。
E370-378 B 反击 暴击基础与修正相加，伤害乘命中和触发数。附带闪避取两个时长最小值，另见 R70 的刷新处理。
E379-386 B 防御架势 首次闪避用几何级数，分数次来袭为插值。条件闪避按落位比例，速度和射界另加。
E387-391 B 潜行 先退后校验，取合法落位比例。增伤、闪避、持续治疗分开计。治疗额外乘 0.83。
E392-399 B 自强化与加速 对攻击性收益使用未来窗口。复仇将武器均值与基准 D 的比例作用在多项强化上，可能与单位估价重叠。
E400-408 B 形态转换 按技能原文读取加速、伤害、压力。前后合法格数差除 12，无法反映新动作质量。变身两方向须分别检查。
E409-415 B 蓄势与自损 撕扯后续份额不是确定收益。抗性、增速与闪避各用相应时间。自损取末三项，前提是索引与符号正确。
E416-423 B 谢幕连携 伤害与暴击先按系数折为一手，再乘追击概率与分摊。谢幕自身闪避、速度、压力为代价。
E424-431 B 群体强化 其他人减 0.45 轮与自身扣一手使用不同窗口。守护和灼烧条件仅作用于对应附益，覆盖率是假设。
E433-446 C 敌人平均 每个动作和场景先用 q 对敌样本加权，再除平均 q。全无目标时保持零，不能对这时的单次收益做排序。
E448-454 C 合并方向 以职业和技能名分组，双向各半。只适用当前每组最多两个动作的结构，镜像职业仍各自参与。
E463-472 B 治疗分段 单体以 H 分段，群体乘人数。0.45 和 0.15 在 R99 反解，非线性折算位置在取期望之后。
E473-478 B 续存与标记 0.85 幂按余轮整体平均，即使效果先过期也被折损。标记追击乘 1 到 1.5，未检查队伍是否能追击。
E479-480 C 复核指标 总体标准差、总体方差和距 100 的均方根偏差。用于诊断，不参与当前简报得分。
E481-495 C 约束与联动 矩阵除 100。普通直伤、免费动作等锁定。子列先映射至主项，联动的是倍率而非所有基础价。
E496-504 C 求解 正则强度按样本量比例缩放，坐标更新后投影到区间。目标是接近 100，无法独立验证游戏内价值。
E545-557 A 群攻折价 次目标伤害按 70% 估，n 由目标格推算，未取最初体型修正后的人数。眩晕不乘该项。
E559-561 B 指定强化 以 0.88 取代 0.68 的择人折算同时作用于速度，速度原式未必已有同一系数。
E563-567 A 单体揭隐 非开局将按单人概率计算的揭隐扩大到多候选。h=0 时出现 0/0，需显式处理。
E568-575 B 清标与净化 至少一人适用的概率换算。转入负担必须同步改变。硬编码三人及独立性要分场景，不能与已选中状态再乘。
R24-25 C 单次平均 分子按场景权重与合法率求和，分母归一。全零时用极小分母得到零，会混淆不可用与合法但无收益。
R45-54 C 来袭抽样 只用固定冠军档，按每敌每招等权。剔除反击与缺失面板。是否会使用仍取决于位置与敌方策略。
R55-60 C 目标与伤害 比值分母分别是总人次和有伤人次。可追加目标招式被当单体。支援不产生目标但仍在招式数内。
R61-78 B 反击刷新 对已有覆盖和可能刷新求净时段，乘有伤比例。分母原时段在完全覆盖时可能为零。
R79-87 B 受袭互斥 潜行与闪避按重叠时长扣重复，群攻不被单体守护拦截的比例为估计。格挡与额外受伤按有伤比例修正。
R88-95 A 后续攻击机会 增强按一次追击封顶。降命中与降暴击乘目标数，后者额外乘有伤比例。使用全敌平均值而非当前敌人的招式。
R96-103 B 治疗边际 先反解再用泊松尾概率混合，10% 余值与 H 分段源于假设。非线性下必须核对逐结果与先平均的差。
R104-115 B 承伤期望 余轮乘来袭、伤害率、命中率和均伤再除 H。群疗合并缺口，治疗者和被治疗者的承伤差别未建模。
R116-121 B 压力代价 承接压力用受压率三次方估计，其余线性。主动择时与未来成本分摊未经验证。
R122-128 B 定向减压与负担 单体减压由随机一人改为至少一人。目标已知时不需抽人。p=0 需与上游零值守卫合看。
R130-142 C 共用倍率 组内列先求和再清零，求解后复制主倍率。每组只受一次主项惩罚，组内各自的单位价格仍可不同。
B9-25 C 固定环境 五组技能参数注入同一个战斗环境。原始事件、时段修正、反击、治疗、场景加权依次执行。
B28-39 C 校准单价 只取最后一组的数量校价一次，再将五组都乘同一单价。等级用于查表，未直接加分。
B40-51 C 校验 分场景点积、镜像、一级到二级补光差检查算术。它们共享相同原始效果，不能排除模型错误。
B54-92 C 显示 五级逐动作枚举，贡献保留三位，综合用未取整值。示例与详表取同一数据。
T9-33 A 目标筛选 开局编队按占位取交集，单体排除潜行。相同怪物按个体计数。
T35-66 A 眩晕行动价值 计价固定100。普攻和暴击分别判断存活与过抗，已晕和保护只在情景开关中加入。
T68-95 A 编队均值 每条可施放编队等权。单体择优，群体对各目标相加。去重与旧概率单列。
T97-114 A 控制边界 必晕、复晕、暴击必杀、无行动机会、双格和同种个体的回归测试。
T116-154 A 眩晕附带位移 同目标上，只在各分支存活且未晕时计算位移。打乱失效比例和位移代价沿用估计值。
T156-168 A 三档核对 按三档独立计算。与冠军样本逐只累加的结果交叉核对。
B95-134 C 控制替换 保持其他单价不变，替换眩晕和伴随位移数量。使用独立编队的均值计算眩晕和伴随位移。"""
def index():
    sources = {}
    digest = {}
    rows = []
    used = set()
    for letter, key in zip("SERB", ("score","effects","rounds","brief")):
        file = here / f"dd1-skill-{key}.py"
        digest[letter] = [file.name, hashlib.sha256(file.read_bytes()).hexdigest()]
        sources[letter] = file.read_text(encoding="utf8").splitlines()
    file=here/"dd1-stun.py"
    digest["T"]=[file.name,hashlib.sha256(file.read_bytes()).hexdigest()]
    sources["T"]=file.read_text(encoding="utf8").splitlines()
    for record in BLOCKS.splitlines():
        loc,team,title,verdict = record.split(" ",3)
        start,*last = map(int,loc[1:].split("-"))
        end = last[0] if last else start
        f=loc[0]
        chunk=sources[f][start-1:end]
        stream=tokenize.generate_tokens(io.StringIO("\n".join(sources[f])+"\n").readline)
        tokens=[([],[],[]) for _ in chunk]
        for t in stream:
            if not start<=t.start[0]<=end: continue
            syms,values,ops=tokens[t.start[0]-start]
            if t.type==tokenize.OP and t.string not in "(),.:{}": ops.append(t.string)
            if t.type==tokenize.NUMBER: values.append(t.string)
            if t.type==tokenize.NAME:
                if t.string in ("if","else","elif","for","in","is","not","and","or"): ops.append(t.string)
                elif t.string not in ("return","assert","def","continue","break"): syms.append(t.string)
        lines=[]
        for no,(line,(syms,values,ops)) in enumerate(zip(chunk,tokens),start):
            if not line.strip() or line.strip().startswith(("#","@")):continue
            assert (f,no) not in used
            used.add((f,no))
            lines.append([f+str(no),line, " ".join(dict.fromkeys(syms)), " ".join(values)," ".join(ops)])
        rows.append([loc,team,title,verdict,lines])
    return rows,digest

if __name__ == "__main__":
    run()
    challenges()
    print("OK",len(index()[0]),"组公式")
