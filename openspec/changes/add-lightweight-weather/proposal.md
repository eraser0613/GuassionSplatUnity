## Why

The Gaussian viewer and onboard vehicle feed currently have no precipitation. Add lightweight, adjustable rain and snow for visual scene inspection without particle collision, physical weather simulation, external packages, or changes to Gaussian rendering.

## What Changes

- Add mutually exclusive Off, Rain, and Snow modes, defaulting to Off, with a shared intensity slider in the existing viewer panel.
- Render built-in Particle System rain streaks and softly drifting snow in bounded regions around the main and onboard cameras.
- Isolate each camera's precipitation so nearby cameras do not render both particle volumes.
- Keep precipitation oriented to a fixed scene up direction, initially the navigation surface normal, independently of camera look rotation.
- Handle camera resets, weather switching, hidden vehicle feeds, resource cleanup, and existing image capture.
- Keep the existing panel accessible when weather controls increase its height.
- Exclude collision, splashes, accumulation, wet surfaces, indoor detection, weather audio, PBR headlight integration, and Gaussian depth/occlusion work.

## Capabilities

### New Capabilities
- `lightweight-weather`: Camera-local rain/snow visuals, shared UI control, camera isolation, lifecycle handling, and capture compatibility.

### Modified Capabilities

None. Existing navigation, selection, measurement, and capture contracts remain unchanged.

## Impact

- Runtime: a new weather component and small integration changes in `Assets/GSViewerUI.cs`, consuming the existing camera/feed state from `Assets/VehicleNavigationUI.cs` without changing its render loop.
- Assets: an analytic soft-footprint particle shader and runtime material, scene wiring in `Assets/GSTestScene.unity`, and dedicated weather layers in project settings.
- Rendering: regular transparent particles using the built-in pipeline; Gaussian package code remains unchanged. Gaussian-only walls and roofs do not occlude precipitation.
- Performance: bounded particle counts per camera, no particle collision or triggers, no added camera renders, and no change to the existing vehicle feed rate.
- Dependencies: Unity's already-installed particle system module only.
