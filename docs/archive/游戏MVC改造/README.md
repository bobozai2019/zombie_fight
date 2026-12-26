# 医院行动 · 运行结构

[入口](../../../unity_project/Assets/Scripts/SceneScripts/Bootstrap/GameBootstrap.cs) 打开医院存档并加载唯一表现预制体。控制器通过 [契约](../../../unity_project/Assets/Scripts/Model/Contracts/) 向营地、探索和回合战斗提供状态。队员视角、三维模型和相机归 [View](../../../unity_project/Assets/Scripts/View/Original/Runtime/) 管理。控制器和领域规则不持有相机或场景对象。

[审核入口](../../tmp/架构审核.md) · [程序集和引用检查工具](../../../tool/check-mvc-boundaries.py) · [脚本定位工具](../../../tool/review-scope.py)
