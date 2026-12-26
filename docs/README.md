# 医院行动 · 第一人称 3D Low Poly

[启动游戏](../启动游戏.bat) · [当前版本与实拍](archive/Hospital-3D/README.md) · [试玩验证](design/试玩验证.md) · [游戏 PRD](design/游戏PRD.html) · [正文](design/游戏PRD.md)

WASD 自由探索，右键拖动或 Q / E 转向。抵达有敌人的房间进入回合制战斗。观察队友与确认攻击分别使用队友和行动者的第一人称视角。

[三维资产手册](../unity_project/ArtSource/README.md) · [图录](../unity_project/ArtSource/index.html) · [缠斗研究](tmp/第一人称缠斗.md) · [任务结项流程](任务结项.md)

[工程质量与候选发布](engineering/README.md) · [审核索引](engineering/审核索引.md) · [检查规则](engineering/规则.md)

## 正式策划 `design/`

开发与验收采用[策划总览](design/README.md)列出的现行专题版本。

| 专题 | 内容 |
| --- | --- |
| [GD-001 货物与交付](design/GD-001-货物与交付.md) | 取物、带回、提前回营、覆没和挑战成绩 |
| [GD-002 单区域任务与探索](design/GD-002-单区域任务与探索.md) | 医院地图、路线、遭遇和救援支路 |
| [GD-003 战斗意图与防御](design/GD-003-战斗意图与防御.md) | 攻击预告、站位与选取、协防、脱战与续战 |
| [GD-004 感染与尸变](design/GD-004-感染与尸变.md) | 感染结算、消杀、治疗和转敌 |
| [GD-005 安全区与队员成长](design/GD-005-安全区与队员成长.md) | 设施、职业、敌人、补员和后续建设 |
| [GD-006 技能强度基准](design/GD-006-技能强度基准.md) | 技能与强度计算 |

- 制作拆分、历次决定与待定议题 · [医院行动制作计划](design/医院行动制作计划.md) · [讨论记录](design/讨论记录.md) · [待讨论](design/待讨论.md)
- 策划文档的维护规则与模板 · [文档管理](design/文档管理.md) · [玩法模板](design/玩法模板.md)

## 研究资料 `research/`

| 主题 | 文档 |
| --- | --- |
| 路线图设计 | [42 款游戏路线图研究](research/路线图设计研究-42款游戏.html) · [研究总览图](research/route-study-overview.png) |
| 回合战斗设计 | [暗黑地牢 1 与 2 战斗设计研究](research/暗黑地牢1与2战斗设计研究.html) · [初代敌队战力 V4](research/暗黑地牢1敌队战力V4.html) |
| 初代英雄 | [战斗因素与角色表](research/暗黑地牢1英雄战斗因素与角色表.md) · [英雄图鉴](research/暗黑地牢1英雄图鉴.html) · [属性与技能表](research/暗黑地牢1属性与技能.xlsx) |
| 初代怪物强度 | [最终计算公式与计算结果](research/暗黑地牢1怪物强度表与计算公式.html) |
| 初代怪物数据源 | [战斗因素与怪物表](research/暗黑地牢1怪物战斗因素与怪物表.html) · [怪物战斗图鉴](research/outputs/dd1-bestiary/暗黑地牢1怪物战斗图鉴.html) · [怪物属性与技能表](research/outputs/dd1-bestiary/暗黑地牢1怪物属性与技能.xlsx) |

## 测试、讨论与归档

- `testing/` 记录具体测试失败、原因和复测结果。 [Playwright 端到端测试失败记录](testing/playwright-e2e-failures.md)
- `tmp/` 按主题保留草案、参数试算和离线试玩。 [临时讨论索引](tmp/README.md)
- `archive/` 按交付版本和任务保存结项说明、正式路径和验收证据。 [归档索引](archive/README.md)
