## Why

The viewer currently supports free-camera inspection of a 3D Gaussian Splatting scene but has no physical surface or vehicle-based navigation. Adding a lightweight drivable proxy surface, vehicle, and live onboard camera creates an initial virtual-navigation workflow without requiring mesh reconstruction of the 3DGS data.

## What Changes

- Add a finite, manually configurable navigation surface aligned to the visible 3DGS ground, with an interface that can later accept fitted ground data.
- Add a simplified vehicle that can drive and steer on the navigation surface using keyboard input, reset to a configured spawn pose, and remain constrained to the surface.
- Add explicit viewer-camera and vehicle control modes so existing `W/A/S/D` roaming controls do not move both systems simultaneously.
- Add an untagged onboard camera that renders the 3DGS scene into a low-resolution RenderTexture.
- Add a separate IMGUI vehicle window showing the live onboard view, speed, active control mode, reset controls, and trajectory-recording controls.
- Reuse `CameraTrajectoryRecorder` with the onboard camera while retaining the existing main-camera capture and viewer workflows.
- Preserve main-camera picking, measurement, box selection, and mouse input behavior when a second 3DGS-rendering camera is active.
- Add verification for dual-camera rendering cost and camera-dependent Gaussian view data used by picking.
- Exclude WheelCollider simulation, NavMesh navigation, automatic point-cloud ground detection, obstacle reconstruction, and autonomous driving from this MVP.

## Capabilities

### New Capabilities
- `navigation-ground-surface`: A finite, configurable proxy surface aligned with the visual 3DGS ground and usable by vehicle movement.
- `virtual-vehicle-control`: A simplified player-controlled vehicle, spawn/reset behavior, surface constraint, and viewer/vehicle input ownership.
- `vehicle-camera-feed`: An onboard camera, low-resolution live RenderTexture display, vehicle status UI, and trajectory-recording controls.

### Modified Capabilities
- `runtime-roaming-camera-controls`: Roaming keyboard input becomes conditional on the active viewer/vehicle control mode, and vehicle UI is included in pointer blocking.
- `accurate-3dgs-picking`: Main-camera picking must remain camera-consistent when an additional vehicle camera also renders the shared Gaussian renderer.

## Impact

- Runtime code: `Assets/GSViewerUI.cs`, `Assets/CameraTrajectoryRecorder.cs`, and new navigation/vehicle components.
- Scene content: `Assets/GSTestScene.unity` gains the navigation surface, vehicle hierarchy, onboard camera, and vehicle UI manager.
- Rendering: `GaussianSplatRenderer` will render for both the main and onboard cameras; the package implementation should remain unchanged unless testing proves camera-specific picking cannot be maintained externally.
- Input/UI: Existing IMGUI pointer blocking and roaming input ownership will be extended.
- Performance: A second camera introduces additional Gaussian view calculation, sorting, drawing, and compositing work; the onboard feed defaults to a low resolution and can be disabled when hidden.
- Dependencies: No new Unity packages are required.
