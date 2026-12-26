# 医院行动 · 第一人称 3D

[启动游戏](../../../启动游戏.bat) · [玩法 v3.0](../../design/README.md) · [PRD R7](../../design/游戏PRD.html) · [正式场景](../../../unity_project/Assets/Scenes/Expedition.unity) · [美术图录](../../../unity_project/ArtSource/index.html)

2026-12-26，Windows x64，Unity 6000.4.0f1。双击工作区根目录的启动脚本，打开 `Builds/Hospital-3D/Expedition.exe`。独立版应用标识为 `com.expedition.hospital`。复用医院玩家存档，首次启动可能回到上次离开的房间。按 F8 可进入验证台。以 `启动游戏.bat rebuild` 从正式工程重建。

[三轮审核与修复记录](三轮审核.md) · 2026-12-26 · 已复测战斗镜头、选敌和多人受击反馈。下文的首发验收数据按原版本保留。

## 试玩

- 集合室用 WASD 移动，点姓名编队，Tab 进出整备，Ctrl+Z 撤销。
- 探索时按住右键拖动环顾，Q / E 转身。水平连续旋转，上下观察限制在 ±82°。往门口走会打开双扇门，通道内按 Esc 可退回，进房才结算移动。点模型或用 Tab 选中再按 Enter 检查。
- 战斗按 1–4 或点人物卡左侧职业切换眼位，Esc 回行动者。切镜保留原有行动权和敌方意图。选技能、选目标、确认后，从出手者眼中看到攻击。战斗中可转头，站位由回合规则控制。
- [缠斗研究](../../tmp/第一人称缠斗.md)保留两个候选动作。当前版通过距离、姿势、目标编号与受困者姓名识别配对，抓握接触和冲击镜头尚未定稿。

## 同一回合切人

检验科第 1 轮，闻川先行动。切到老周能看到刀盾，切回闻川能看到狙击枪。上方行动顺序、敌方意图和右侧可选技能一致。

| [老周 · 战士](Warrior.png) | [闻川 · 狙击手](Sniper.png) |
| --- | --- |
| ![老周眼位](Warrior.png) | ![闻川眼位](Sniper.png) |

[集合室](Camp.png) · [推门看到下一间](Door.png) · [药房三维物资](../../../unity_project/ArtSource/Environment/HospitalSupplies/README.md) · [门诊室求救](Patient.png) · [开枪瞬间](Attack.png) · [八敌四护送](Eight.png) · [被抓者视角](Grab.png)

实拍来自 PlayMode 加载正式场景的独立测试档。开枪图保留透视相机的原始 1280 × 640 画面，其他图保留 1280 × 720 游戏界面。八敌图中的测试姓名用于区分单位。

## 实现与复核

- [场景入口](../../../unity_project/Assets/Scripts/SceneScripts/Bootstrap/GameBootstrap.cs)只加载医院。保留正式场景 GUID 和医院规则，移除旧镜头、角色贴图、旧诊所入口、演示场景及其专用脚本和依赖。保留 05「隔离警示」界面、路线图、音效和战斗数据。Unity 自带模块与 UI 的纹理、裁剪依赖随引擎保留。
- [运行时表现](../../../unity_project/Assets/Scripts/View/Original/Runtime/)使用 URP Forward、透视相机、实体网格与顶点色。人物和武器由代码建模，动作使用程序化位移和旋转。当前未制作精细手指绑定。房间按方向和通路复用模块，未给每间病房单独制作一套模型。
- [项目约定](../../../AGENTS.md)及[策划、角色、环境和美术总监配置](../../../.codex/agents/)已同步。策划验收以[试玩验证](../../design/试玩验证.md)为准。
- 美术总监独立复核了同景实拍。H3D-SHELL r4 集合室与相连房间通过。H3D-FIG 初稿的盾柄退回，修正后复查。r3 八敌编号重叠退回，r4 分开编号和点击区域，720p 与 1080p 复核通过。r4 开火瞄具遮挡退回，H3D-FIG、H3D-SURFACE r5 下移枪身并减弱枪火后通过。另核对了两种眼位、求救者和近身配对。未逐帧审核连续回弹。
- 独立测试档执行 EditMode 375/375、PlayMode 45/45，无跳过。覆盖换人、全门与交互点、进退、开箱、护送、预演取消、实射、轮次切换、八敌点击及读档。[测试入口](../../../unity_project/Assets/Scripts/View/Original/Tests/PlayMode/HospitalV2Journey.cs)与[固定输入](../../../unity_project/TestData/Hospital/README.md)在工程中。MVC 严格检查、审核范围检查通过。
- [构建脚本](../../../tool/Build-Expedition.ps1)只构建 Expedition。正式包 190 个文件，100,486,927 字节。启动时对四份玩家存档及备份加只读保护。进程响应正常，退出码 0，前后文件名与 SHA-256 一致。独立包仅验证启动与退出，操作回归在编辑器中完成。
- Unity 控制台零错误，未登录 Unity Cloud 有一条调试符号未上传警告。独立版报告 D3D12 信息队列接口不可用，仍完成显卡和输入初始化，未记录脚本异常。
- 使用 Unity CLI 1.4.0 和 Pipeline 1.1。操作依据包括本机 Pipeline 的 `integration-advanced.md`、`connectivity.md`、`testing.md`、`playmode-verification-loop.md`、`build-run-test.md` 和命令参考中的脚本、场景、包管理、构建与编辑器状态章节。

## 恢复与保留

改动前的本机 Git 引用为 `refs/backup/before-fps3d`（`4af2e67`），包含当时未提交的工程和文档。原有归档包保留在 `Builds/` 和 `unity_project/Builds/`，均未被正式入口引用。整批旧包超过 D 盘回收容量。未清空回收站，也未更改容量。

本轮已结项。2026-12-26 07:03:16 将本任务专属目录 `tmp/fps3d` 整体送入 Windows 回收站，记录 `$IZFD4LJ`，恢复后的目录名为 `fps3d`。包括退役内容、旧物资预览、临时工具、测试输出和构建产生的 Burst 调试信息。共 10,413 个文件，2,110,754,437 字节。首次调用 Shell 接口失败后复核了原目录与容量，修正接口参数后重试成功。已比对原始位置、操作时间、全部文件的相对路径与大小，原有 912 条记录仍在。未回收其他任务、在用文件或任何旧发行包。
