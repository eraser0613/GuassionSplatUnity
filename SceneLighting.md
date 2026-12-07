# 场景天气暗化与车辆前照灯

`GSTestScene` 的 `GSViewerUIManager > GaussianSceneLighting` 将天空的阴天程度应用到整个高斯场景，并提供跟随车辆位置和方向的柔边锥形前照灯。

## 使用

- 天气页：选择下雨或下雪，“场景随天气变暗”默认开启；“阴天暗化”控制满强度阴天的暗化程度。天空原有的 2 秒过渡继续生效。
- 导航页：前照灯默认开启，可调亮度和照射距离；`L` 切换开关。在训练输入框中打字不会触发此快捷键。
- 车灯跟随车辆，主相机移动不会改变光区；主视角、车载视角和图像采集共用设置。
- 晴天、关闭车灯时，保留原始高斯颜色。禁用 `GaussianSceneLighting` 会恢复该渲染器之前的灯光绑定。

## 实现

参考 Spark Dynamic Lighting 示例的空间调色思路，自行实现线性颜色空间中的环境乘法暗化和局部增亮，不依赖 Spark 运行库，也无需重新训练或生成 PBR 数据。

`GaussianSplatRenderer.CalcViewData` 在记录每个视角的绘制命令前刷新并绑定灯光常量；不依赖相机事件订阅顺序，组件重新启用后立即截图也能取得正确的天气状态。`CSCalcViewData` 在原有颜色求值后应用效果，然后按原格式写回 GPU 视图缓冲。只有 RGB 改变，透明度、位置、协方差、排序和原始资产数据保持不变。无灯光绑定的渲染器显式绑定中性状态，避免共用 ComputeShader 时残留其他渲染器的参数；法线、深度等诊断模式保持原始输出。

车灯用世界坐标中的夹角计算柔边锥形遮罩，叠加有限距离衰减。灯光颜色在线性空间相加，然后转回该包原有的高斯颜色表示。积雪使用同一光区，避免在已照亮的地面底色上重复乘以天气暗化；水坑里的高斯反射使用相同着色计算。

已有的旧 `PointLight` 组件关闭了 `LightSwitch`，避免车辆移动时额外捕获立方体贴图；新的空间车灯不使用这条旧 PBR 阴影路径。

这是视觉光照效果：不计算真实投影阴影、墙体遮挡、表面法线反射或新的间接光。处于光区内但被墙隔开的高斯仍可能增亮，拍摄时已经烘焙进模型的阴影仍然保留。

## 主要文件

- `../../package/Runtime/GaussianSpatialLighting.cs`：每渲染器的灯光状态和参数绑定。
- `../../package/Shaders/GaussianSpatialLighting.hlsl`：柔边光锥和 RGB 着色。
- `Assets/GaussianSceneLighting.cs`：天气与车辆参数、绘制前刷新和禁用恢复。
- `Assets/Editor/SceneLightingSmokeTests.cs`：实际 GPU 颜色、图像、反射和状态恢复检查。

从菜单 `3DGS > Weather > Run Scene Lighting Checks` 运行检查，图像写入 `Captures/SceneLighting`。Windows 程序通过原有工作台构建菜单更新到仓库根目录 `build/GaussianViewer.exe`。

## 验证记录

2026-09-22，Unity 2022.3.62f3 / Direct3D 12 / RTX 4060 Laptop：

- 光照 GPU 检查全部通过：抽样的 28,793 个可比较高斯颜色全部在阴天下变暗；透明度、位置和投影椭圆保持一致。
- 固定车载视角中，车灯使 125,369 个像素明显变亮；积雪和高斯倒影也通过增亮检查。光源位置、方向跟随车辆旋转。
- 关闭车灯、禁用组件、重新启用后恢复晴天，均通过 GPU 颜色精确恢复检查。
- 原有地面和天空回归检查全部通过，包括非地面设备保留、反射完成后恢复视角数据、天空过渡和资源释放。
- 实际查看主视角、车载、积雪与积水画面；对比图为 `Captures/SceneLighting/scene-lighting-comparison.png`。为便于比较光照，灯光截图隐藏了降水粒子。
- 日志：`Logs/SceneLightingChecks.log`、`Logs/SceneLightingGroundRegression.log`、`Logs/SceneLightingSkyRegression.log`。
- Windows 构建成功，输出 `../../build/GaussianViewer.exe`（需与同目录数据和运行库一起使用）。新程序通过隐藏窗口启动检查，Direct3D 12 与界面初始化正常，未记录运行时异常或着色器错误；见 `Logs/SceneLightingBuild.log`、`Logs/SceneLightingPlayerSmoke.log`。

参考：[Spark 示例](https://sparkjs.dev/examples/#dynamic-lighting)、[Splat Editing 文档](https://github.com/sparkjsdev/spark/blob/main/docs/docs/splat-editing.md)。
