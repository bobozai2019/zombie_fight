# 医院行动 R9 群攻预演修复

[当前版本](../Hospital-3D/README.md) · 以下仅作战斗规则回归对照。

[战斗预演](../../../unity_project/Assets/Scripts/Model/Domain/HospitalActions.cs)分别计算主、副目标可发生的命中、暴击和未命中结果，组合后使用本次攻击共用的伤害浮动。两者都失手时只列一次。后续行动沿用主目标情景估算，不展开后续行动的全部随机组合。

## 回归样本

[测试 R9_StunForecastSplitsTargets](../../../unity_project/Assets/Scripts/Controller/Tests/EditMode/HospitalImpactTests.cs)使用 4 级爆破手，瞄具与治疗各加 5 点命中。首次震撼弹对普通尸命中率 100%，对撕咬者 98%。交换选取顺序，各生成 12 条预演。双方均命中的 8 条允许脱战，撕咬者闪避的 4 条不允许脱战。条数用于检查覆盖范围，不代表概率。两次实战固定掷点均仅眩晕普通尸，预演前后原存档数据一致。

Unity 6000.4.0f1，按 unity-cli 的 SKILL.md 和 references/build-run-test.md 执行。首次 PlayMode 运行在医院场景切换期间无响应，结束该批处理进程后完整重跑，统计仅采用完整报告。医院 EditMode 110 项、HospitalV2Journey PlayMode 16 项全部通过。[逐项结果和耗时（秒）](回归.csv)

Windows 构建成功，控制台错误数从 0 到 0。未手动试玩独立包。
