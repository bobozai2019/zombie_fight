# 医院房间通行与点位

[当前交付与操作说明](../Hospital-3D/README.md) · [房间矩阵](房间矩阵.md) · [早期规则与回归样本](回归.csv)

矩阵记录两张地图的有向通路和首访点。任务房封住来门后，队伍要从另一条通路撤离。表内节选了保留模块的历史回归样本，结果对应当时的版本，只用于规则与存档对照。

[房间与状态](../../../unity_project/Assets/Scripts/Model/Domain/HospitalPoints.cs) · [门与相邻房间](../../../unity_project/Assets/Scripts/View/Original/Runtime/HospitalInterior.cs) · [可玩路径测试](../../../unity_project/Assets/Scripts/View/Original/Tests/PlayMode/HospitalV2Journey.cs)
