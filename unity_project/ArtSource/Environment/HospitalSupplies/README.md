# 医院探索 · 三维物品

[建模源码](../../../Assets/Scripts/View/Original/Runtime/HospitalSupplies.cs) · [摆放与复用](../../../Assets/Scripts/View/Original/Runtime/HospitalStageRig.cs) · [批次清单](../../Batches/hospital-supplies/manifest.json)

六类模型使用实体网格与顶点色，局部原点贴在治疗车台面。摄影机移动时，点击范围跟随网格边界。物品转出视野后可点房内文字提示。截图仅作验收，游戏运行不加载这些图片。

## 药房

![药房视角](Previews/Shelf.png)

| 医疗包 | 已打开 | 已取空 |
| --- | --- | --- |
| ![合盖](Previews/Case.png) | ![内有绷带](Previews/Opened.png) | ![空箱](Previews/Looted.png) |

[抑制剂](Previews/Vial.png) · [急救站](Previews/Station.png) · [补给箱](Previews/Cache.png) · [病历夹](Previews/Chart.png) · [空包装](Previews/Wrapper.png)

## 复核记录

R1 退回，修正夹板与空包装的倾斜轴、底面接地和瓶盖法线。R2 美术复核六件近景通过，开箱和取空可辨。R3 将选中时覆盖物资的黄色矩形改成四角标识，保留完整点击范围。验收使用 Unity PlayMode 的 SupplyModels 独立测试档。
