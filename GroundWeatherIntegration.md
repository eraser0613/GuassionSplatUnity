# 地面积雪、积水与反射

`Assets/GSTestScene.unity` 已将 `GroundWeatherController` 接到现有 `NavigationGround` 和雨雪控制器上，保持 Unity 2022.3.62f3 / Built-in / Direct3D 12。

## 使用

Play 后在左侧“天气效果”选择“下雨”或“下雪”，并保持“地面积雪 / 水坑与反射”开启。

- **下雨**：地面变湿、变暗，不规则低洼区域出现水坑；可调积水覆盖率与反射强度。水面有动态雨滴涟漪、细小波动和掠射角更明显的反射。
- **下雪**：地面出现不规则积雪，保留部分原地面；可调积雪覆盖率和雪层起伏。积雪表面使用高度法线、浅视差和细颗粒着色。
- **关闭**：恢复无降水、无积雪/积水的场景，天空平滑恢复晴天，释放地面天气占用的相机资源。
- 主视角、车载画面和原有截图功能共用这些设置。

积水/积雪覆盖率是直接控制的场景状态，不要求等待真实时间。雨雪“强度”控制降水数量及涟漪密度；强度为零时仍可展示已设置的地面积水/积雪。

## 天空与阴天光照

Play 后，`GSViewerUIManager > WeatherSkyController` 为主相机和车载相机加入程序化天空：晴天蓝色渐变、太阳与缓慢移动的云层。下雨、下雪都会增加云量并压低天空亮度，强度越大越暗；完整过渡默认 2 秒。积雪颜色与细颗粒高光同步衰减，仍保留原有覆盖率和表面细节。水坑反射中的空白区域采用同一天空，反射纹理按原有频率更新。

Inspector 的 `Transition Seconds` 调整过渡速度，`Rain Overcast` / `Snow Overcast` 调整满强度雨雪的阴天程度，`Cloud Speed` 调整云层移动速度。天空的朝向跟随导航地面，兼容当前倾斜的 3DGS 场景。天空使用相机独立的 Skybox，辅助相机背景和全局 RenderSettings 不受改动；禁用天空组件会恢复两个相机原有的背景设置。

`GaussianSceneLighting` 默认将阴天程度同步应用到整个高斯场景的显示颜色，并为车辆添加柔边前照灯；积雪和高斯反射共用这套光照，原始资产数据不变。天气页可以关闭场景暗化，导航页或 `L` 可以开关车灯。这是空间调色方式的视觉重光照，不会移除拍摄时已有的阴影，也不计算墙体遮挡与物理投影阴影。详见 [场景灯光说明](SceneLighting.md)。切换到下雨仍使用原有的积水模式，不保留上一模式的积雪。

## 实现与边界

1. 从当前相机已经计算好的 Gaussian view/sort 数据，额外绘制可见贡献加权的深度、地面归属和高度。它沿用高斯的投影与前向 alpha 合成，地面材质只影响可见地面贡献，避免把设备正面涂白或变成水。
2. 以 `NavigationGround` 的实际位置和旋转计算反射矩阵。镜像视角重新排序和绘制场景中的 3DGS，生成每视角独立的反射纹理；反射不是一张固定倒影贴图。计算后恢复主/车载视角的共享 GPU 数据，保留拾取所需的相机一致性。
3. 按当前世界坐标投影反射纹理，结合菲涅耳、粗糙度、湿润暗化与水面法线着色。排除贴近地面的高斯层，防止镜像相机被重建地面的底面挡住。
4. 雪采用地面材质覆盖、法线和视差表现厚薄；它不改变导航碰撞网格，也不是可被车辆推开的体积雪。当前没有车辙、铲雪或水流物理模拟。
5. 新降水路径会在地面处淡出，并利用新增的高斯深度对前景遮挡进行近似判断。高斯本身是半透明表示，所以设备边缘的遮挡与地面归属仍是软边近似。
6. 平面反射绘制当前指定的 GaussianSplatRenderer，并在空白处合成与当前天气一致的程序化天空。普通 Unity 网格车辆和其他渲染器不参与这次额外的高斯反射绘制。

## Inspector 调整

组件位于 `GSViewerUIManager > GroundWeatherController`：

| 参数 | 用途 |
| --- | --- |
| Ground | 现有导航地面引用；使用其位置、朝向、宽和长 |
| Ground Height Offset | 水面/积雪基准相对导航平面的高度偏移 |
| Ground Height Tolerance | 将靠近地面的高斯判为地面的容差；默认 0.6 米，过大会影响设备底部 |
| Reflection Ground Cutoff | 反射中排除地面高斯层的高度；此场景设为 0.25 米，过大将截去物体底部 |
| Reflection Resolution | 默认 0.5，即每个方向半分辨率 |
| Reflection Frames Per Second | 默认 12 Hz；倒影使用其记录的投影矩阵重投影，减少相机移动时纹理滑动 |
| Debug View | 0 为正常效果，1 为地面遮罩，2 为高度，3 为反射纹理 |

新增深度绘制和反射会增加 GPU 开销。反射分辨率影响光栅化成本，更新频率影响额外排序/视图计算成本。雪模式不更新反射；关闭天气或隐藏车载画面时释放对应资源。Profiler 中可以查看 `Weather.GaussianDepth`、`Weather.PlanarReflection`、`Weather.GroundSurface`。未承诺特定帧率。

## 文件

- `Assets/GroundWeatherController.cs`：相机资源、倾斜地面反射、渲染顺序和清理。
- `Assets/GaussianWeatherSplat.shader`：高斯深度/地面归属与镜像场景绘制。投影和 alpha 合成遵循现有 MIT 许可的 Gaussian Splatting 包。
- `Assets/GroundWeatherSurface.shader`：积水、反射、涟漪与积雪材质。
- `Assets/OpenSourceWeather.shader` / `OpenSourceWeatherVolume.cs`：降水的地面裁切与高斯深度遮挡。
- `Assets/Editor/GroundWeatherSmokeTests.cs`：实际 GPU 渲染、图像比较及生命周期检查。
- `Assets/WeatherSkyController.cs` / `WeatherSky.shader` / `WeatherSky.cginc`：天空、雨雪过渡及积雪/反射共享光照。
- `Assets/Editor/WeatherSkySmokeTests.cs`：天空亮度、雨雪强度、积雪像素亮度与相机生命周期检查；菜单 `3DGS > Weather > Run Sky Checks`，截图输出至 `%TEMP%/GaussianWeatherSky`。

## 验证记录

2026-09-22，Unity 2022.3.62f3 / Direct3D 12 / RTX 4060 Laptop，新增天空 GPU 检查通过：

- 天空截图平均亮度（0–255）：晴天 `129.8`、强雨 `57.7`、轻雨 `114.4`、强雪 `82.3`；固定云层时，关闭天气和零强度的天空恢复晴天像素。
- 相同积雪覆盖下，地面积雪像素平均亮度从晴天光照的 `196.9` 降为阴天的 `153.0`。
- 检查了平滑过渡、主/车载相机共享状态、辅助相机背景不变、禁用与重新启用、隐藏与恢复车载画面，以及材质和相机组件的释放。
- 原有地面 GPU 检查通过。独立检查地面时关闭天空组件，继续验证非地面设备像素不被地面着色覆盖。
- 原有雨雪两种渲染路径回归检查全部通过，包括截图、相机切换、零强度、关闭和资源清理；日志为 `Logs/WeatherSkyParticleRegression.log`。
- 对比图位于 `Captures/WeatherSky/weather-sky-comparison.png`，天空测试日志位于 `Logs/WeatherSkyChecks.log`。

2026-09-09，Unity 2022.3.62f3 / Direct3D 12 / RTX 4060 Laptop：

- 新地面检查全部通过，实际查看了干地、下雨、积雪、不同覆盖率、设备遮挡及反射纹理。
- 车载深度图中 419454 个像素有足够可见贡献，其中 203898 个像素以地面贡献为主。
- 无降水粒子的对照图中，雨天地面平均 RGB 变化 `20.546/255`，雪天地面变化 `100.370/255`；地面遮罩之外的前景平均变化均小于 `0.001/255`。
- 镜像矩阵符合现有倾斜地面；反射完成后的 GPU 视图数据与显式重算该相机的结果一致。
- 检查了关闭、重新启用、纹理释放、命令缓冲清理和相机 depthTextureMode 恢复。
- 原有 `WeatherSmokeTests` 的粒子/GPU 两条路径回归检查也全部通过。积雪覆盖设为零的图像与原始车载画面完全一致；关闭天气后主视角的平均 RGB 差异约 `0.000000643/255`。

可从菜单 `3DGS > Weather > Run Ground Weather Checks` 复验。日志写到启动命令指定位置；测试截图默认写入 `%TEMP%/GaussianGroundWeather`。项目 `Captures/GroundWeather` 保存交付用对比图。

尚未做完整交互驾驶、车辙测试或长期性能基准。当前工作台版本可通过 `3DGS > Build Workspace Viewer (build folder)` 构建至仓库根目录的 `build/GaussianViewer.exe`。
