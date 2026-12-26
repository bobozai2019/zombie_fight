# 医院行动 · 3D Low Poly 资产手册

[世界生产规范](Standards/Production.md) · [05 界面](UI/README.md) · [图录](index.html) · [来源与引用](catalog.json) · [物资详情](Environment/HospitalSupplies/README.md)

场景入口为 [Expedition](../Assets/Scenes/Expedition.unity)。[表现预制体](../Assets/Scripts/View/Original/Resources/Expedition/Presentation.prefab) 保留输入、界面和音频引用。房间、门、角色、装备与物资由 [运行时代码](../Assets/Scripts/View/Original/Runtime/) 生成网格。场景共用 URP Forward、透视相机和 [顶点色材质着色器](../Assets/Scripts/View/Original/Resources/Expedition/HospitalInterior.shader)。

复用前按 ID 核对现有引用。委托时给出已确认玩法、玩家需要辨认的信号和实际使用机位。可引用的外部资产放在 Assets/Art，工程内程序化模型以生成源为准。原始来源、许可、预览和交付记录归 ArtSource。改动后同步清单及图录。
