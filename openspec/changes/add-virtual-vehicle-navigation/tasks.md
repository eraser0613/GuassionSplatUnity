## 1. Navigation Surface

- [x] 1.1 Add `GroundNavigationSurface` with configurable width, length, world-space projection, bounds clamping, and runtime pose-update API.
- [x] 1.2 Add optional translucent surface visualization and a thin BoxCollider that remain synchronized with the configured dimensions.
- [x] 1.3 Verify projection and clamping for horizontal, translated, rotated, and inclined surface transforms.

## 2. Vehicle Movement

- [x] 2.1 Add `SimpleVehicleController` with acceleration, deceleration, steering, signed speed, and explicit input enablement.
- [x] 2.2 Constrain vehicle position and orientation to `GroundNavigationSurface`, including finite-edge clamping.
- [x] 2.3 Add spawn-pose capture and reset behavior that clears movement speed.
- [x] 2.4 Add a simple vehicle visual hierarchy and onboard camera mount without WheelCollider or gravity-driven movement.

## 3. Control Mode and Vehicle UI

- [x] 3.1 Extend `GSViewerUI` with camera-roaming enablement and external IMGUI pointer-blocking support while preserving existing defaults.
- [x] 3.2 Add `VehicleNavigationUI` with `ViewerCamera`/`Vehicle` mode switching and exclusive input routing.
- [x] 3.3 Add a draggable vehicle window that displays mode, speed, reset controls, and blocks picking, selection, and camera rotation behind it.
- [x] 3.4 Update runtime instructions to describe the control-mode switch and vehicle driving keys.

## 4. Onboard Camera and Trajectory

- [x] 4.1 Add an untagged onboard Camera without an AudioListener and attach it to the vehicle camera mount.
- [x] 4.2 Create and manage a default 640x360 RenderTexture and display the live 3DGS view in the vehicle window.
- [x] 4.3 Stop unnecessary onboard rendering when the feed is hidden or disabled and release runtime RenderTexture resources safely.
- [x] 4.4 Assign `CameraTrajectoryRecorder` explicitly to the onboard Camera and add start, stop, save, recording-state, and sample-count UI.

## 5. Multi-Camera Picking Compatibility

- [x] 5.1 Update `GsPixelPicker` to refresh target-camera Gaussian sort and view data immediately before explicit pick dispatch when camera refresh is requested.
- [ ] 5.2 Ensure main-camera point picking and two-point measurement return the same visible locations with the onboard Camera disabled and enabled.
- [ ] 5.3 Ensure main-camera box selection uses main-camera view data after the onboard Camera has rendered.

## 6. Scene Integration

- [x] 6.1 Add navigation, vehicle, onboard Camera, recorder, and vehicle UI objects to `GSTestScene` with all required references assigned.
- [ ] 6.2 Align the navigation plane and vehicle spawn pose with the current `lcccut_lod2` visual ground and keep the proxy surface visibly configurable.
- [x] 6.3 Confirm the main viewer Camera remains the only `MainCamera` and the only active AudioListener belongs to it.

## 7. Validation

- [ ] 7.1 Enter Play mode and verify viewer roaming, vehicle driving, steering, reset, finite-boundary constraint, and control-mode exclusivity.
- [ ] 7.2 Verify vehicle-window pointer interactions do not trigger picking, box selection, or roaming-camera rotation.
- [ ] 7.3 Record and save an onboard trajectory and verify the JSON contains changing vehicle-camera poses and camera parameters.
- [ ] 7.4 Compare baseline and dual-camera FPS with the default feed resolution, record the observed impact, and confirm hiding the feed removes its additional render work.
- [x] 7.5 Compile the project and build or run the Windows player path without new errors, documenting any UI or performance limitation that remains.
