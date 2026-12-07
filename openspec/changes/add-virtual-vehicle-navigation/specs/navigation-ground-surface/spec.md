## ADDED Requirements

### Requirement: Configurable finite navigation surface
The system SHALL provide a finite rectangular proxy surface whose world position, orientation, width, and length can be configured independently of the Gaussian asset transform.

#### Scenario: Surface is aligned with visible ground
- **WHEN** a user configures the navigation surface transform and dimensions in the Unity scene
- **THEN** the displayed proxy surface and its usable navigation bounds match that configured world-space plane

#### Scenario: Surface uses an inclined orientation
- **WHEN** the navigation surface is rotated away from world horizontal
- **THEN** its normal and local movement axes follow the configured rotation

### Requirement: Surface projection and finite bounds
The system SHALL expose operations that project world positions onto the navigation plane and constrain projected positions to the finite rectangular bounds.

#### Scenario: Position is above the surface
- **WHEN** a world position above or below the plane is projected
- **THEN** the returned position lies on the configured navigation plane

#### Scenario: Position exceeds the surface boundary
- **WHEN** a projected position lies outside the configured width or length
- **THEN** the constrained position lies on the nearest valid point inside the navigation rectangle

### Requirement: Navigation surface visualization
The system SHALL provide an optional runtime visualization and physical proxy Collider for inspecting alignment with the visible 3DGS ground.

#### Scenario: Debug visualization is enabled
- **WHEN** the navigation surface visualization is enabled
- **THEN** the user can see the finite surface without obscuring the 3DGS scene

#### Scenario: Debug visualization is disabled
- **WHEN** visualization is disabled
- **THEN** the surface remains available for vehicle constraint and its Renderer does not draw

### Requirement: Future calibration compatibility
The navigation surface SHALL allow its plane pose and dimensions to be updated through a component API without requiring changes to vehicle movement code.

#### Scenario: A future calibration tool supplies a fitted plane
- **WHEN** the navigation surface receives an updated pose and dimensions
- **THEN** subsequent projection, bounds, visualization, and vehicle constraint use the updated surface definition
