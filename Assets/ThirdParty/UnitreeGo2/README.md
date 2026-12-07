# Unitree Go2 静态巡检模型

来源：宇树官方 [unitreerobotics/unitree_ros](https://github.com/unitreerobotics/unitree_ros/tree/157ff950351e5f535e03c5d85a16b7d594b3dbcc/robots/go2_description)，提交 `157ff950351e5f535e03c5d85a16b7d594b3dbcc`，`robots/go2_description/meshes` 和 `urdf/go2_description.urdf`。模型遵循原仓库 BSD-3-Clause 许可；完整声明保存在 `LICENSE.txt`，构建时复制至 `build/ThirdPartyNotices/UnitreeGo2-LICENSE.txt`。

`Meshes/` 保留官方 COLLADA 原文件，`go2_description.urdf.txt` 保留关节位置来源。本项目通过 `Tools/build_go2_static.py`（Python + numpy）按原始节点矩阵与 URDF 组装，在髋关节 0、大腿 0.8 rad、小腿 -1.6 rad 的站姿下烘焙，转换 ROS FLU 到 Unity 坐标，将脚底置于局部 Y=0，输出 `Go2Standing.go2mesh`。保留模型法线与原有材质颜色，合并相同颜色的子网格。

`Go2ModelImporter` 导入为一个 MeshRenderer 和一个 MeshFilter。没有 Animator、Animation、骨骼动画、Rigidbody 或新碰撞体。游戏运行时由原来的 `SimpleVehicleController` 实例化；只替换外观、修改导航界面名称，原来的加减速、转向、碰撞盒、地面约束、巡检相机、轨迹记录和灯光设置保留。模型保持局部零偏移，沿用控制器相对导航平面 0.2 m 的 rideHeight，避免脚部被有厚度的重建高斯地面盖住。

重新应用模型：Unity 菜单 `3DGS > Go2 > Apply Static Go2 Visual`。

验证和截图：`3DGS > Go2 > Check Visual and Navigation`，截图输出到 `Captures/Go2`。

当前沿用原有小车的平面移动和较大的碰撞盒；四条腿始终保持静态站姿，不模拟步态、关节动力学或越障。

2026-11-13 验证：Unity 2022.3.62f3 / Direct3D 12，模型导入与实际渲染检查通过；检查了原有加速、移动、转向、制动、重置、巡检相机挂点和轨迹组件。运行时模型没有新增物理或动画组件。原始 Go2 网格尺寸约为 0.70 × 0.32 × 0.41 m，烘焙后 290,667 个顶点、7 个材质分组。日志为 `Logs/Go2Checks.log`；新 Windows 构建成功并包含模型，构建日志为 `Logs/Go2Build.log`。
