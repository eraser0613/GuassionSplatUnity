## ADDED Requirements

### Requirement: Surface-constrained vehicle movement
The system SHALL provide a simplified vehicle that moves forward and backward, steers left and right, and remains aligned with and constrained to the configured navigation surface.

#### Scenario: User drives forward or backward
- **WHEN** vehicle control mode is active and the user presses `W` or `S`
- **THEN** the vehicle accelerates forward or backward along the navigation surface

#### Scenario: User steers the vehicle
- **WHEN** vehicle control mode is active, the vehicle is moving, and the user presses `A` or `D`
- **THEN** the vehicle changes heading around the navigation surface normal

#### Scenario: Vehicle reaches the surface edge
- **WHEN** vehicle movement would place it outside the finite navigation surface
- **THEN** the vehicle remains at the nearest valid position inside the surface boundary

#### Scenario: Navigation surface is inclined
- **WHEN** the configured navigation surface is not world-horizontal
- **THEN** the vehicle remains on the plane and its up direction remains aligned with the surface normal

### Requirement: Vehicle reset
The system SHALL allow the vehicle to return to a configured or initially captured spawn position and heading on the navigation surface.

#### Scenario: User resets the vehicle
- **WHEN** the user activates the reset control
- **THEN** the vehicle position, heading, and movement speed return to the spawn state

### Requirement: Exclusive navigation input mode
The system SHALL provide `ViewerCamera` and `Vehicle` control modes and SHALL route movement input to only the active navigation target.

#### Scenario: Viewer-camera mode is active
- **WHEN** the active mode is `ViewerCamera`
- **THEN** `W/A/S/D` control the existing roaming camera
- **AND** the vehicle does not respond to movement input

#### Scenario: Vehicle mode is active
- **WHEN** the active mode is `Vehicle`
- **THEN** `W/A/S/D` control the vehicle
- **AND** the main roaming camera does not translate from those keys

#### Scenario: Navigation starts
- **WHEN** the scene enters Play mode
- **THEN** the default active mode is `ViewerCamera`

### Requirement: Vehicle status
The vehicle controller SHALL expose its current planar speed and input-enabled state for runtime UI and testing.

#### Scenario: Vehicle speed changes
- **WHEN** the vehicle accelerates, decelerates, or resets
- **THEN** the exposed speed reflects the current signed movement state
