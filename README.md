# GuassionSplatUnity

面向四足机器人巡检预研的 Unity 3D Gaussian Splatting（3DGS）工作台。在重建场景中自由漫游，或操控虚拟 Go2 观察机载画面、测量两点距离、记录相机轨迹。天气与灯光面板可切换雨雪、积水、积雪和前照灯，用于比较同一站位在不同环境下的观察效果。

![虚拟 Go2 在变电站 3DGS 场景中的实际渲染画面](Captures/Go2/go2-in-scene.png)

## 首次运行

1. 在 Unity Hub 安装 **Unity 2022.3.62f3**。当前示例使用 Windows、内置渲染管线（Built-in）和 Direct3D 12，需要支持相应计算着色器的显卡。构建 exe 时需安装 Windows 构建模块。
2. 克隆仓库，在 Unity Hub 中打开包含 `Assets`、`Packages` 和 `ProjectSettings` 的目录。配套的 Gaussian Splatting 渲染包随源码提供，含本工程使用的拾取与光照接口。首次打开时等待 Unity Package Manager 解析依赖。[渲染包](LocalPackages/GaussianSplatting) · [依赖清单](Packages/manifest.json)
3. 打开 `Assets/GSTestScene.unity`，为场景准备高斯数据。默认渲染器引用 `lcccut_lod2.asset`。仓库保留资产描述和 Unity 引用，体积较大的 `.bytes` 数据需单独准备。要复现截图，将与该资产匹配的 `lcccut_lod2_*.bytes` 放入 `Assets/GaussianAssets/`。也可通过 **Tools → Gaussian Splats → Create GaussianSplatAsset** 选择自己的 3DGS PLY/SPZ，点击 **Create Asset**，再把生成的资产赋给场景对象 **GaussianSplats → Gaussian Splat Renderer → Asset**。使用其他场景时，请按新模型的位置、比例和地面朝向调整相机及导航地面。
4. 点击 **Play**，进入 **Game** 视图。先用自由相机观察场景，打开左侧 **导航** 面板即可切换到机器狗，并查看机载相机的实时预览。

## 工作台操作

| 任务 | 入口与操作 |
| --- | --- |
| 自由漫游 | 鼠标右键拖动环视，中键拖动平移。`W/A/S/D` 移动，`Q/E` 下降或上升，`Left Shift` 加速。 |
| 操控机器狗 | 在 **导航** 页点击 **操控机器狗**，或按 `Tab` 切换控制模式。`W/S` 前进和后退，`A/D` 转向，`Space` 制动，`L` 开关前照灯。Go2 模型采用固定站姿，控制器模拟沿导航地面移动与碰撞。 |
| 点选与测距 | 在 **测量 → 点选测距** 中依次点击主画面的两个位置，面板显示距离与当前选点的世界坐标。**框选高亮** 可查看一个区域内的高斯。 |
| 保存图片与位姿 | **采集 → 保存图像与位姿** 输出同名 PNG 和 JSON，记录主相机位姿与画面，图像不含工作台界面。默认写入项目或 exe 旁的 `Captures/`。 |
| 记录巡检相机轨迹 | **导航 → 开始记录 → 停止记录 → 保存轨迹** 导出带时间戳的相机姿态、视场和投影参数。默认写入 `Application.persistentDataPath/VehicleTrajectories/`，完整路径可在 Unity 日志中查看。 |
| 调整天气和灯光 | 在 **天气** 页选择雨雪并调节强度、地面覆盖率、反射及阴天暗化。在 **导航** 页调整前照灯亮度和照射距离。 |
| 收起工具 | `Esc` 收起当前面板，`F1` 切换全画面。 |

### 如何理解测距值

默认模式沿点击像素的渲染顺序累积高斯透明度，用可见贡献对深度加权，再将结果投回点击射线。**测量 → 高级选点设置 → 表面透明度** 默认取 `0.55`，数值越小越偏向前层。在有遮挡或多层半透明高斯重叠的位置，结果可能偏离设备的实体表面。也可切换 **按点云中心选择**，调节射线容差，或打开调试标记比较候选高斯。关于相机移动后的帧同步、屏幕 Y 翻转和前层深度偏差，见[拾取修正记录](PickingDebugFixNotes.md)和[深度偏差分析](PickingDepthBiasInvestigationReport.md)。

## 构建 Windows 查看器

先在 Editor 中确认场景已绑定可渲染的高斯资产，再从菜单选择构建方式。下表的路径均相对 Unity 项目根目录。

| Unity 菜单 | 输出 |
| --- | --- |
| **3DGS → Build Windows Player** | `Builds/GaussianExample/GaussianExample.exe` |
| **3DGS → Build Workspace Viewer (build folder)** | `../../build/GaussianViewer.exe`，用于外层工作区的构建目录 |

运行时保留 exe 同目录的 `*_Data/`、`UnityPlayer.dll`、`MonoBleedingEdge/` 及其他构建文件。桌面版显示打包时绑定的场景资产，替换高斯模型后需要重新构建。分发时随附第三方素材的许可证。[Go2 模型与许可证](Assets/ThirdParty/UnitreeGo2/README.md) · [雨雪素材与许可证](Assets/ThirdParty/OpenSourceWeather/README.md)

## 巡检点规划设计

拟议中的离线点位编辑器将 GIM、3DGS 与 SLAM 地图对齐。操作员输入设备和部件后，可让软件推荐机器狗站位与云台视角。GIM 缺少目标或预览效果不理想时，操作员可在实景中手动调整，保存一处停车点及其对应的拍摄动作。完成后规划路线，并以 `inspection_task.json` 向真机下发任务。

当前工作台提供虚拟机器狗操控、双视角预览、截图和相机轨迹。GIM 设备映射、自动选点、SLAM 地图任务导出和真机下发属于后续开发。现有轨迹 JSON 记录 Unity 相机的运动。完整操作流程见[巡检视点规划图（SVG）](docs/inspection-workflow.svg)。

## 开发与验证

- **检查工作台。** 使用 **3DGS → Run Workspace UI Checks** 检查界面与截图功能，使用 **3DGS → Go2 → Check Visual and Navigation** 检查模型与操控。检查需在已配置场景数据的 Editor 中运行。
- **生成碰撞体。** 更换模型并对齐导航地面后，可在 **3DGS → Vehicle Collision → Generator...** 中从高斯数据生成近似障碍碰撞体，随后在场景中核对障碍范围。
- **验证天气与光照。** **3DGS → Weather** 下提供降水、地面、天空和场景光照检查。水坑会从镜像视角重绘高斯场景，积雪改变可见地面的外观。前照灯通过空间范围调节高斯颜色，烘焙在场景中的原始阴影会保留。[地面天气与反射](GroundWeatherIntegration.md) · [场景光照](SceneLighting.md)
- **连接训练后端（可选）。** 在自己的训练环境中启动兼容的 Python TCP 服务，然后在 **训练** 页填写数据路径并连接。默认地址为 `127.0.0.1:9090`，服务脚本需单独准备。训练完成后，Unity Editor 可将可访问的输出 PLY 转换为高斯资产。接口与消息格式见[训练系统说明](Assets/TrainingSystem_README.md)。
- **查阅设计记录。** 功能规格与变更记录位于 [openspec](openspec/)。
