## ADDED Requirements

### Requirement: Onboard 3DGS camera
The system SHALL provide a Camera attached to the vehicle that renders the same active Gaussian scene from the vehicle viewpoint without becoming the Unity main camera.

#### Scenario: Vehicle moves through the scene
- **WHEN** the vehicle position or heading changes
- **THEN** the onboard Camera viewpoint follows the configured vehicle camera mount
- **AND** visible Gaussian splats render from that viewpoint

#### Scenario: Camera identities are evaluated
- **WHEN** the scene contains both viewer and onboard cameras
- **THEN** only the viewer camera has the `MainCamera` tag
- **AND** only one active AudioListener is present

### Requirement: Live vehicle camera window
The system SHALL display the onboard Camera target texture in a separate draggable IMGUI window with a low-resolution default render target.

#### Scenario: Vehicle feed is visible
- **WHEN** the vehicle camera window is enabled
- **THEN** it displays a continuously updated onboard view using a default resolution no greater than 640 by 360

#### Scenario: Feed is disabled
- **WHEN** the vehicle feed component or feed visibility is disabled
- **THEN** unnecessary onboard Camera rendering stops and runtime RenderTexture resources are released or retained without leaking

### Requirement: Vehicle camera controls and status
The vehicle window SHALL display the active control mode and vehicle speed and SHALL provide controls for mode switching and vehicle reset.

#### Scenario: User switches to driving
- **WHEN** the user activates vehicle control from the window
- **THEN** the displayed mode changes to `Vehicle` and vehicle movement input becomes active

#### Scenario: User resets from the window
- **WHEN** the user activates the reset button
- **THEN** the vehicle returns to its spawn state

### Requirement: Onboard trajectory recording
The vehicle window SHALL use `CameraTrajectoryRecorder` with the onboard Camera to start, stop, and save trajectory JSON and SHALL display recording state and sample count.

#### Scenario: User records a vehicle trajectory
- **WHEN** the user starts recording, drives the vehicle, and stops recording
- **THEN** recorded frames contain the onboard Camera pose and camera parameters sampled over the driving interval

#### Scenario: User saves a recording
- **WHEN** the user saves a non-empty recording
- **THEN** a trajectory JSON file is written to the configured output directory
- **AND** the UI reports the saved path or status

### Requirement: Vehicle window blocks scene input
The vehicle camera window SHALL be treated as viewer UI for pointer interaction.

#### Scenario: User interacts with the vehicle window
- **WHEN** the pointer presses, drags, or right-drags inside the vehicle window
- **THEN** the same input does not trigger 3DGS picking, box selection, or roaming-camera rotation behind the window
