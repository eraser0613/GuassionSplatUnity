## MODIFIED Requirements

### Requirement: Render-consistent 3DGS picking
The system SHALL determine 3DGS pick hits using the assigned target camera, renderer transform, splat scale, opacity scale, camera-specific sorted order, camera-specific view data, Gaussian footprint, and alpha cutoff semantics used by visible splat rendering, including when another camera also renders the same Gaussian renderer.

#### Scenario: User clicks visible 3DGS content
- **WHEN** the user clicks a pixel covered by rendered Gaussian splats
- **THEN** the picker returns a successful hit
- **AND** the returned hit corresponds to the visible splat contribution at that pixel

#### Scenario: User picks after camera movement
- **WHEN** the picker target camera has moved or rotated immediately before a click
- **THEN** the picker uses current camera-dependent sort and view data
- **AND** the returned hit is not based on stale projection or sorting data

#### Scenario: Onboard camera rendered most recently
- **WHEN** an onboard vehicle Camera has rendered the shared Gaussian renderer after the main viewer Camera and the user picks in the main viewer
- **THEN** the picker refreshes or otherwise uses sort and view data for its assigned main Camera before evaluating the click
- **AND** the pick result is not computed from the onboard Camera projection

### Requirement: Existing viewer workflow remains intact
The system SHALL preserve the current viewer, measurement, and selection interaction model while an onboard vehicle Camera is active.

#### Scenario: User performs two-point measurement
- **WHEN** point-picking mode is enabled and the user selects two visible 3DGS points with the main Camera view
- **THEN** the measurement tool uses main-camera-consistent pick result world positions
- **AND** the UI still displays the selected coordinates and measurement status

#### Scenario: User performs box selection
- **WHEN** box-selection mode is enabled and the user drags a selection rectangle in the main Camera view
- **THEN** selection uses view data corresponding to the main Camera rather than the onboard Camera

#### Scenario: Existing UI is used without vehicle navigation
- **WHEN** navigation components are absent or disabled
- **THEN** the existing `GSViewerUI`, `GsPixelPicker`, and `GaussianSplatRenderer` workflow continues without additional setup
