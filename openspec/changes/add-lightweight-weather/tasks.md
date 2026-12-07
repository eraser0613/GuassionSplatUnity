## 1. Weather runtime

- [x] 1.1 Add the weather controller with Off/Rain/Snow, intensity, bounded world-space particles, scene-aligned motion, initial fill, and recycling/reset handling.
- [x] 1.2 Add the referenced unlit soft-footprint particle shader and rain/snow renderer settings without collision or lighting integration.
- [x] 1.3 Implement dual-camera layer isolation, pre-cull preparation, hidden-feed suspension, and complete resource/camera-mask cleanup.

## 2. Scene and UI integration

- [x] 2.1 Register two unused weather layers and wire the controller, shader, cameras, and navigation surface into the existing scene without overwriting unrelated edits.
- [x] 2.2 Add compact shared weather controls to the viewer and make its panel body scrollable with a title-only drag region.

## 3. Verification

- [x] 3.1 Compile/import with Unity 2022.3 and validate the OpenSpec change and working-tree diff.
- [x] 3.2 Add and run available runtime smoke checks for default Off, mode/intensity changes, count bounds, direction, camera masks, resets, hidden feeds, and disable/re-enable cleanup.
- [ ] 3.3 Visually exercise rain/snow in both views, nearby cameras, camera movement/reset, small-window UI, and capture with weather on/off; verify existing picking and driving and compare performance. Record unavailable checks honestly rather than marking them passed.

## Verification notes

- Unity 2022.3.62f3 with Direct3D 12 completed `WeatherSmokeTests.Run` in batch Play Mode with exit code 0 and all assertions passing. Run from `3DGS > Weather > Run Smoke Checks`, or use `-batchmode -force-d3d12 -executeMethod WeatherSmokeTests.Run` with this project. The runner exits batch Unity itself; do not add `-quit` before its asynchronous stages finish.
- Verified Off, Rain, Snow, exact intensity-scaled live counts, particle count limits, disabled collision/triggers, world-space scene-down velocity, camera rotation and teleport refill, overlapping camera masks, hidden/showing feed, auxiliary camera exclusion, unchanged ordinary camera layers, disable/re-enable cleanup, and unchanged global gravity.
- Manually inspected actual GPU-rendered main/onboard rain and snow PNGs and main-view Off images. Also invoked the existing viewer `SaveCameraImage` path successfully and inspected its rain capture. Images are written outside the repository to `%TEMP%/GaussianWeatherSmoke`; the successful log is `%TEMP%/weather-unity-smoke-d3d12.log`.
- Tuned rain width/length and added camera-distance fading after inspecting the first renders. This fade does not sample Gaussian or camera scene depth.
- Full interactive UI clicking/scrolling, continuous-motion visual inspection, picking/driving regression checks, and representative frame-rate comparisons remain unverified. Batch mode did not produce the optional full-screen UI screenshot. Task 3.3 remains open; the change is not ready for archive.
- Direct3D 11 was unsuitable for the existing Gaussian wave-operation shaders; runtime checks use the project's Direct3D 12 backend. No renderer/package changes were needed.
- Existing scene whitespace findings predate this change and were left untouched. Viewer/layer diff whitespace checks and OpenSpec validation pass; unrelated working-tree edits remain preserved.
