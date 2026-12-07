## Context

The project uses Unity 2022.3 and the built-in render pipeline. `GSViewerUI` owns an IMGUI panel and captures images by manually rendering its main camera. `VehicleNavigationUI` manually renders a dedicated disabled camera at 10 Hz. The navigation surface is rotated relative to world Y. Gaussian rendering runs before ordinary transparent rendering and does not write conventional scene depth.

## Goals / Non-Goals

**Goals:**
- Off/Rain/Snow and one intensity control, initially Off.
- Visually distinct precipitation in both existing camera views, with bounded cost and no particle collision.
- Correct fixed scene-down direction, camera isolation, immediate initial coverage, stable behavior on camera movement/reset, and capture compatibility.
- Preserve existing user edits, camera controls, vehicle collisions, and Gaussian picking.

**Non-Goals:**
- Scene-aware occlusion, indoor detection, collision, splashes, wet materials, accumulation, audio, headlight scattering, external weather assets, or modifying global gravity.
- Deterministic trajectory/weather replay or a benchmark performance guarantee.

## Decisions

### Use Unity Particle System with a small world-space particle pool per camera

A dedicated `LightweightWeatherController` owns one particle system per camera and switches its rain/snow configuration. Particles simulate in world space. The controller fills a bounded camera-centered volume immediately and recycles particles leaving that volume using simple coordinate wrapping; this is not collision or scene sampling. Stable reusable particle buffers avoid per-frame allocations. Intensity sets a hard bounded live count, including zero. Off and mode switching clear old particles.

A top-only emitter was considered, but slow snow takes too long to fill the view and fast camera movement can leave the snowfall behind. Camera-parented local simulation avoids gaps but incorrectly carries every visible flake with the camera. World-space simulation and bounded wrapping retain relative camera motion without either problem.

### Derive a fixed weather frame from scene orientation

Use the navigation surface orientation when configured; otherwise use world up. Keep the emitter independent of camera look rotation. Use explicit particle velocities, with gravity/collision/triggers disabled, so scene alignment does not modify global physics. Snow uses modest built-in noise; rain uses stretched billboards.

### Isolate weather using two dedicated layers

Use named `WeatherMain` and `WeatherVehicle` layers. Each tracked camera retains its ordinary culling bits and renders only its own weather layer. Restore the weather-related culling bits when disabling the controller. This prevents overlapping camera volumes doubling precipitation. No scene obstacle layers are reused. Pre-cull handling also disables weather renderers for auxiliary cameras, including the existing headlight cubemap camera, without changing those cameras' masks.

### Prepare weather before camera culling

Subscribe to `Camera.onPreCull` for the two tracked cameras, so normal main rendering, manually rendered vehicle feeds, and existing capture all see correctly centered weather. Maintain configuration/lifecycle during regular updates; do not add camera renders or change vehicle feed rate. Hidden feeds stop and clear their weather. The controller must tolerate the existing onboard camera being assigned during `Start`.

### Use a small referenced unlit transparent shader

Render a soft round footprint analytically from particle UVs, using vertex alpha/color. Stretch the rain renderer; keep snow billboards round. This avoids external textures and packages. Reference the shader from the scene so builds retain it; do not depend exclusively on `Shader.Find`. No lighting, depth fades, or Gaussian shader changes are needed.

### Extend the existing control panel without adding another window

Add compact mode buttons and an intensity slider near display controls. Make the existing panel body scroll within the available screen height, with a title-only drag region, so controls remain reachable on smaller windows and dragging the slider does not move the window. Existing pointer blocking stays in place.

## Risks / Trade-offs

- [Particles appear in front of splatted walls] → Document as an intentional first-version limitation; keep the effect near the camera and reasonably translucent.
- [Navigation surface could represent a physical slope rather than reconstruction tilt] → Use an explicit inspector reference for orientation and verify the chosen direction visually in this scene.
- [World-space recycling can pop at volume boundaries] → Use a generous volume, soft billboards, restrained density, and reset/repopulate on large camera jumps.
- [Onboard rain appears choppy at 10 Hz] → Preserve the current rendering budget; evaluate visually before any separate feed-rate change.
- [Regular capture includes weather] → This is intentional; turning weather Off produces the original clean view. Verify capture separately from screen rendering.
- [UI addition exceeds the current fixed panel height] → Scroll only the panel body and retain pointer interception.
- [Editor/browser automation availability] → Compile and run available automated checks, but do not mark visual acceptance complete without actually exercising the UI in Unity or a usable built player.

## Migration Plan

Add the runtime component, shader, scene references, and two unused named layers. Default weather remains Off. No data migration, package changes, commits, or deployment are required. Rollback consists of removing the new scene component/UI bindings and weather assets/layers while preserving unrelated work.

## Open Questions

Final particle widths, counts, volume size, and snow drift require visual tuning against the scene. No additional user decision blocks implementation.
