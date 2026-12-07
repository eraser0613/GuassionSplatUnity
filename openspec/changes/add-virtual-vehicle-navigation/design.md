## Context

The project renders a transformed 3D Gaussian Splatting asset in a Built-in Render Pipeline scene. The Gaussian data provides visible geometry and GPU-assisted pixel picking but no Mesh, Collider, Terrain, or NavMesh surface. `GSViewerUI` currently owns runtime roaming input and IMGUI windows, while `GaussianSplatRenderer` calculates and stores camera-dependent view and sort data in renderer-level GPU buffers. `CameraTrajectoryRecorder` can already record an explicitly assigned Camera.

The MVP must work in the existing `GSTestScene`, preserve the current main-camera inspection and picking workflow, avoid new packages, and coexist with uncommitted viewer/capture work.

## Goals / Non-Goals

**Goals:**
- Provide a finite proxy ground surface that can be manually aligned with the visible 3DGS ground.
- Provide a stable, simplified vehicle controlled with `W/A/S/D` and constrained to that surface.
- Provide explicit input ownership between the existing roaming camera and vehicle.
- Render a live 3DGS onboard view in a separate IMGUI window.
- Record onboard-camera trajectories with the existing recorder.
- Preserve accurate main-camera picking and acceptable runtime performance with two cameras.

**Non-Goals:**
- Reconstructing collision geometry from Gaussian data.
- Automatic ground segmentation or plane fitting in the MVP.
- WheelCollider suspension, tire simulation, obstacle collisions, NavMesh, autonomous driving, or path planning.
- Supporting arbitrary curved terrain or multiple connected surfaces.
- Replacing the existing IMGUI viewer with UI Toolkit.

## Decisions

### Use a finite transformed proxy plane

`GroundNavigationSurface` will represent a rectangular local XZ surface whose GameObject transform defines the world-space origin, orientation, and scale. It will expose world-space projection, containment, and clamping operations and optionally display a translucent debug mesh. A thin BoxCollider will make the proxy surface explicit in the scene, although vehicle motion will not depend on physics raycasts.

This keeps the MVP deterministic and lets the surface be aligned directly in the Unity Inspector. The component API will accept plane pose and dimensions so a later multi-point fitting tool can update the same representation without changing vehicle code.

Alternatives considered:
- Using the full Gaussian bounds: rejected because the bounds do not represent the visible ground.
- Per-frame Gaussian picking under the vehicle: rejected because synchronous GPU readback is unsuitable for continuous collision.
- Automatic RANSAC ground extraction: deferred because Gaussian positions are compressed and large scenes make decoding and classification a separate feature.

### Use a kinematic planar vehicle controller

`SimpleVehicleController` will apply acceleration, deceleration, and yaw steering in the navigation surface coordinate frame. The vehicle position will be projected and clamped to the finite surface every update, and its up direction will align with the surface normal. The initial pose will be captured as the reset pose.

The vehicle visual can use simple Unity primitives for the MVP. A kinematic Rigidbody/BoxCollider may be present for scene identity and future extension, but gravity, wheel suspension, and collision response are not part of the movement model.

Alternatives considered:
- WheelCollider: rejected for the MVP because suspension, friction curves, wheel placement, and center-of-mass tuning do not improve the core 3DGS navigation validation.
- Free Transform translation without surface projection: rejected because it allows the vehicle to drift away from the visual ground.

### Give input to exactly one navigation target

A shared `VehicleControlMode` state will have `ViewerCamera` and `Vehicle` values. `VehicleNavigationUI` will own mode switching and update `GSViewerUI.CameraRoamEnabled` and `SimpleVehicleController.InputEnabled`. Viewer mode remains the startup default.

The vehicle UI Rect will participate in `GSViewerUI` pointer blocking so clicks and right drags over the feed do not trigger picking, box selection, or viewer rotation.

Alternatives considered:
- Let both components read `W/A/S/D` and rely on focus: rejected because IMGUI focus does not reliably establish movement-input ownership.
- Change vehicle controls to different keys: rejected because `W/A/S/D` is the expected driving interaction.

### Use a dedicated untagged onboard Camera and runtime RenderTexture

The onboard Camera will be a child of a vehicle camera mount, remain untagged, and have no AudioListener. `VehicleNavigationUI` will create or own a 640x360 RenderTexture, assign it to the camera, and draw it in a separate draggable IMGUI window. The Camera remains disabled for automatic rendering and is rendered manually at a configurable 10 FPS default while the feed is visible; hiding or disabling the feed releases the RenderTexture.

The low default resolution and reduced update rate limit the second viewpoint's sorting, view-calculation, drawing, and compositing cost. `GaussianSplatRenderer` already renders manual non-preview Camera renders through `Camera.onPreCull`.

Alternatives considered:
- A second screen viewport: rejected because it complicates main-camera pixel coordinates and picking.
- UI Toolkit: rejected because the current runtime UI is IMGUI and no active UIDocument workflow exists.

### Restore main-camera sort and view data before picking

Before a main-camera pick dispatch, `GsPixelPicker` will explicitly refresh both Gaussian sorting and view data for its assigned target camera. `GaussianSplatRenderer.CalcViewData` will pass that Camera's GPU projection and view-projection matrices explicitly to the compute shader instead of relying on render-context global matrices. This prevents the onboard Camera from leaving shared `GpuSortKeys` and `GpuView` buffers in a vehicle-camera state.

The refresh remains tied to explicit picking rather than every frame. Box selection refreshes only view data because selection operates on original splat indices and does not require depth sorting. Tests must compare picks and box selection before and after enabling the onboard feed and after moving both cameras.

### Reuse the existing trajectory recorder

The onboard Camera will be explicitly assigned to `CameraTrajectoryRecorder`; it will never rely on the `Camera.main` fallback. Vehicle UI controls will start, stop, and save recordings and show recording state and sample count. The MVP records trajectory JSON only and does not continuously encode PNG frames.

## Risks / Trade-offs

- [Proxy plane differs from visual ground] → Make pose and dimensions inspector-configurable, show a debug surface, and provide reset/spawn configuration.
- [Second Gaussian camera reduces frame rate] → Default to 640x360, allow hiding/disabling the feed, record baseline and dual-camera FPS, and avoid high-resolution defaults.
- [Shared Gaussian GPU buffers corrupt picking] → Refresh target-camera sort and view buffers immediately before explicit pick dispatch and add dual-camera picking regression tests.
- [Vehicle and viewer both consume movement input] → Centralize mode switching and expose explicit input-enabled properties.
- [Vehicle window clicks pass through to scene tools] → Include the vehicle UI Rect in the viewer pointer-blocking decision.
- [Inclined proxy surface causes unstable physics] → Use kinematic surface projection rather than gravity-driven vehicle physics.
- [Scene YAML and user changes conflict] → Keep scene edits minimal, avoid modifying existing serialized references unnecessarily, and add new root objects/components only.

## Migration Plan

1. Add runtime navigation and vehicle scripts without changing Gaussian package behavior.
2. Extend `GSViewerUI` with camera-roam enablement and external UI pointer blocking.
3. Add navigation surface, vehicle, onboard Camera, recorder, and vehicle UI objects to `GSTestScene`.
4. Align the proxy surface and vehicle spawn pose in the Inspector for the current Gaussian asset.
5. Validate viewer mode, vehicle mode, trajectory recording, picking, box selection, and dual-camera performance in Play mode.
6. Roll back by removing the added scene roots and reverting the small `GSViewerUI`/picker integrations; existing viewer behavior remains the default when navigation components are absent.

## Open Questions

- The exact navigation-plane pose, dimensions, and vehicle spawn pose must be tuned visually against the current `lcccut_lod2` asset during Play mode.
- The acceptable dual-camera frame-rate threshold should be recorded from the target machine; the MVP will report observed behavior rather than impose a hardware-independent number.
