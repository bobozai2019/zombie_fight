# 医院行动 R8 战斗修复

[当前版本](../Hospital-3D/README.md) · 以下仅作战斗规则回归对照。

## 评审问题与回归

| 编号 | 修复 | 验证用例 |
|---|---|---|
| 1、6 | 护送者回合开始结算迟缓和持续伤害，死亡后刷新敌方目标，意图面板过滤无效目标 | R8_EscortTickClearsDeadTargetsAndSluggish |
| 2 | 预演沿用实际结算流程，计入暴怒及待入场援军。巨尸从 65 生命降至暴怒线以下时，预计和实际伤害均由 22 变为 24 | R8_EnrageForecastMatchesHit、R8_PreviewReinforcementPreventsFalseEscape |
| 3 | 按主目标概率排除不可能的攻击结果。必中特例不显示未命中，98% 命中样本保留三种结果 | R8_ImpossibleBranches、T11_T12_Preview |
| 4 | 满血目标只有流血时可用绷带，只有中毒时可用急救 | R8_OnlyUsefulCleanses |
| 5、9 | 透支欠行动时无法拦截，首领和精英的固定伤害按单值展示 | R8_DebtAndFixedDamage |
| 7 | 强化技引用校验职业、基础单攻类型和数值，拒绝治疗、群攻、标记及嵌套引用 | R8_RejectWrongReferences |
| 8 | 群攻意图逐个显示目标的命中概率 | T30_MixedResults |
| 10 | 按回合和攻击者区分表现队列，同一敌人跨回合连续出手分别播放 | R8_TwoEnemyTurnsStaySeparate |

## 验证范围

Unity 6000.4.0f1，按 unity-cli 的 SKILL.md 和 references/build-run-test.md 执行。医院 EditMode 108 项、HospitalV2Journey PlayMode 16 项全部通过。[逐项结果及耗时（秒）](回归.csv)

预演遇到需要玩家选择的友方行动时不代选，后续攻击按所示情景优先估算，不穷举所有随机组合。Windows 构建成功，构建前后控制台错误数均为 0。场景回归在编辑器中完成，未手动试玩独立包。R7 平衡性复查仍保留。
