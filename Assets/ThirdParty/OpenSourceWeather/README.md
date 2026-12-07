# 开源雨雪接入

本目录保存开源贴图、许可证和来源记录。适配代码位于 `Assets/OpenSourceWeatherVolume.cs` 和 `Assets/OpenSourceWeather.shader`，由原有 `LightweightWeatherController` 管理。没有导入上游旧版 Unity 项目的场景、Standard Assets 或相机脚本。

后续已增加地面积雪、水坑、涟漪、3DGS 平面反射和降水深度遮挡。当前完整效果的设置与验证见项目根目录 [GroundWeatherIntegration.md](../../../GroundWeatherIntegration.md)；本文件主要记录开源降水部分的来源与许可证。

## 开源来源

| 来源 | 许可证 | 本项目使用的部分 |
| --- | --- | --- |
| [rngtm/unity-sample-rain](https://github.com/rngtm/unity-sample-rain) | MIT，Copyright (c) 2017 rngtm | `Assets/Rain.shader` 的顶点着色器降雨运动、逐雨滴速度随机化；已改写为透明、无光照的雨丝绘制 |
| [XJINE/Unity3D_SnowFallScene](https://github.com/XJINE/Unity3D_SnowFallScene) | BSD-3-Clause，Copyright (c) 2017 XJINE | `Assets/Snow/Snow.cs` 的四顶点雪花网格、`snow.shader` 的相机周围循环与 billboard 方法，以及原始 `snow.png` |

固定版本：

- Rain: [`ac8dbcb9991435fb9d78b9c8e8f5770e555cb7d3`](https://github.com/rngtm/unity-sample-rain/tree/ac8dbcb9991435fb9d78b9c8e8f5770e555cb7d3)
- Snow: [`89ed5ecd796ea57828a8c1a0b3a37b15c2ced98f`](https://github.com/XJINE/Unity3D_SnowFallScene/tree/89ed5ecd796ea57828a8c1a0b3a37b15c2ced98f)
- `Snowflake.png` 是上游 `Assets/Snow/snow.png` 的原样副本；SHA-256: `9d25392cb3a8afb0eeda277801e416c49faddd18ebfbb9ca80f862846cc5f4a2`。

完整许可证见 `LICENSE.rngtm.txt`、`LICENSE.XJINE.txt`。分发源码或构建产物时请随附这两份许可证；构建产物可将本目录的说明与许可证复制到发行包中。上述许可证适用于相应上游内容，不改变本项目其他文件的许可。

## 如何使用

1. Unity Hub 打开本项目，使用 Unity `2022.3.62f3`，保持当前 Built-in 管线与 Direct3D 12。
2. 打开 `Assets/GSTestScene.unity` 并 Play。
3. 左侧查看器的“天气效果”中点“下雨”或“下雪”，用“强度”调节数量；默认仍为“关闭”。面板较矮时可滚动。
4. 主相机、车载实时画面和原有截图功能都会使用当前天气。

Inspector 中 `GSViewerUIManager > LightweightWeatherController > Use Open Source Weather` 默认开启；取消可比较原来的粒子效果。两个 Shader 及雪花贴图已经由场景直接引用，不依赖 `Shader.Find`，也不需要安装额外包。

## 针对此项目的适配

- 将 Unity 5.x 的 shader 矩阵、UV 与 billboard 写法更新到 Unity 2022.3。
- 每个视角一个静态网格，运动在 GPU 顶点着色器中执行；关闭时不绘制。强度改变实际绘制的索引数量，每视角最多 5500 条雨丝或 3500 片雪花。
- 降落方向沿既有导航平面的朝向，独立于相机旋转；相机移动不会拖动所有雪花，瞬移后立即有覆盖。
- 雪花大小、相位、速度、旋转与飘动各有差异。雨丝有速度与宽度差异、小幅侧风和柔和边缘。
- 保留原有双相机图层隔离、隐藏车载画面暂停、辅助相机排除和关闭/销毁清理。
- 单独使用此降水路径时支持镜头附近与体积边缘淡出。当前场景另外接入 `GroundWeatherController`：在导航地面处裁切降水，使用额外生成的高斯深度近似遮挡，并绘制湿地面、水坑反射和积雪。没有全场景粒子碰撞或室内检测。

## 验证

菜单 `3DGS > Weather > Run Smoke Checks` 同时检查原有粒子路径及新开源路径。运行前先保存当前场景；检查会打开测试场景并进入 Play Mode。

批量验证命令：

```powershell
& 'E:\unityhub\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe' -batchmode -force-d3d12 -projectPath 'E:\unityhub\UnityGaussianSplatting-main\projects\GaussianExample' -executeMethod WeatherSmokeTests.Run -logFile "$env:TEMP\weather-opensource-smoke.log"
```

异步检查完成后 Unity 会自行退出，不要加 `-quit` 或 `-nographics`。截图写入 `%TEMP%/GaussianWeatherSmoke`。完整交互体验与帧率需在实际场景中确认，粒子数量限制不是帧率保证。

2026-09-09 实测：Unity 2022.3.62f3 / Direct3D 12 / RTX 4060 Laptop，编译与两套效果的全部 smoke checks 通过；检查了默认关闭、Shader/贴图引用、模式/强度切换、双视角隔离、相机旋转/瞬移、车载画面隐藏/恢复、辅助相机排除、截图、关闭/重启及网格释放。主视角关闭前后的平均 RGB 误差为 `0.000069/255`，518400 个像素中仅 5 个像素的 RGB 差值总和超过 3；关闭时两套天气绘制均已停止。

已查看实际 GPU 渲染的主视角和车载雨雪截图。效果对比存放于项目 `Captures/OpenSourceWeather/weather-comparison.jpg`。完整交互驾驶、连续相机运动观感及帧率对比尚未测量；本次没有重建现有 Windows exe。
