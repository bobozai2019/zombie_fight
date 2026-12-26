# 医院行动工程质量与候选发布

[审核索引](审核索引.md) · [规则清单](规则.md) · [状态与接口](契约.md) · [策划总览](../design/README.md) · [本次验收](../archive/quality26/README.md)

## 变更流程

1. 需求方与策划确认输入、拒绝路径、恢复结果和文档版本。未确认的设计保留在讨论目录。文档变更时，列出在途任务，暂停受影响的候选，向开发逐项交接新版或明确沿用旧版。延期保留恢复条件，取消撤销候选。
2. 开发冻结基线，把任务单移到自己的任务记录，填写版本、责任范围、禁止范围、验收输入及独立复核项。变更前由审核人核对任务单和基线摘要。审批发生在本机工具之外。任务单和基线不要存入被检查的源码目录。
3. 开发自审，核对 L0 和 L1。提交与推送后，评审人以实际交付的检出目录重跑对应层级。禁止把工作区报告直接套到另一份暂存区或提交。主干变化后重建候选。测试失败保留原报告，修复后另跑。环境问题按同一候选复验。合并被拒先查版本、权限或保护规则，再交回评审。
4. 集成人在合并前核对任务版本、差异、例外和新旧报告。修改断言、枚举、存档字段、入口、规则或检测器要单独说明。未完成评审保留在 manual，L4 会拒绝发布。有业务歧义时退回需求确认。

## 在工作区根目录执行

使用 Windows、Python 3.13、.NET SDK 10、Unity CLI 和项目指定的 Unity 6000.4.0f1。先启动带 Pipeline 的本工程编辑器，等待空闲，关闭自动播放。每次只运行一个 Unity 作业。建议在独立工作副本跑完整回归，测试会在工作区 tmp 写入临时数据。

```powershell
.\tool\Check-CodeQuality.ps1 -Freeze
# 在输出目录找到 baseline.json 和 task-template.json，复制后由负责人填入本次依据
.\tool\Check-CodeQuality.ps1 -Task $task -Baseline $baseline -Level L1
.\tool\Check-CodeQuality.ps1 -Task $task -Baseline $baseline -Level L4 -Folder Candidate-20261226-01
```

任务单 status 设为 active 后才可运行。allow 用工作区相对文件名，统一正斜线。protect 用文件或目录前缀。review 逐个文件登记理由、风险、复核人和补测。add 按 editor、playmode 填完整名称数组，含每个参数。remove 用同名分组的对象登记旧全名和批准原因。重命名同时登记两边。exceptions 字段见[规则](规则.md)。performance 填同机基线中用例全名与秒数的键值对。按环境与样本人工判断时间变化，单次耗时不作为帧率保证。

| 层级 | 累计执行内容 |
| --- | --- |
| L0 | 工具自检、范围、审核索引、MVC、格式提示、Roslyn、Unity 刷新与控制台 |
| L1 | 完整 EditMode，含配置、状态机、真实存档和重放 |
| L2 | 完整 PlayMode，含两版交互，核对作业 ID、终态与 NUnit XML |
| L3 | 另建隔离 Unity 工程，先原版再依次重置并注入两处单点变异，对照固定用例时间 |
| L4 | 独立 Windows x64 构建、两次隔离启动、两张地图、进度恢复、包摘要和备用入口切换演练 |

每次在 tmp/quality 下新建运行 ID 目录。report.md 提供摘要，report.json 记录决策，files.json 记录候选文件摘要。退出码 0 通过，1 失败，2 未执行，3 环境阻塞。检查首败后保留精简证据，不覆盖原始输出。以实际进入测试的完整名称比对计划、发现和结果，跳过、少测、重复、无报告和套件错误均不能放行。CLI 连接中断先查原作业，不重复提交。项目区、测试清单或任务单变化后重新验证。

## 构建、启动与回退

现役包的首次基准记录在 [active.json](../../tool/quality/active.json)。启动脚本校验整个包。缺文件或内容变化会停止启动。旧版启动脚本的 rebuild 参数仅新建试构建，不更换现役包。独立试构建也可使用以下命令。

```powershell
.\tool\Build-Expedition.ps1 -Folder Candidate-trial01 -Development
python -B -X utf8 tool/quality/release.py activate $report
python -B -X utf8 tool/quality/release.py rollback
```

第二条只接受通过 L4 且源码、包摘要仍相符的 report.json。发布人复核报告与人工项目后单独执行。第三条在切换后恢复前一份已校验包。回退时保留新旧包和玩家 v2、v3 存档。若回退包校验也失败，停止并从可信交付副本恢复。L4 演练用副本指针，不触碰实际启动入口。候选必须是 Builds 的全新直接子目录，名称以 Candidate- 开头，后缀限制为 1 至 64 个字母、数字或连字符。独立启动验证使用 GUID 隔离存档，结项核对 Builds/Rehearsal-* 的归属后回收。

## 证据范围

文件清单覆盖 Assets、Packages、ProjectSettings、TestData、tool、docs/design、docs/engineering、根启动脚本、忽略与格式配置。程序检查无法替代玩法确认、视觉判断、性能采样和独立批准。报告是本地证据，非签名发布凭据。HTML 变更检查结尾及内联脚本语法，交互、模板下载与图像放大需另做浏览器验收。
