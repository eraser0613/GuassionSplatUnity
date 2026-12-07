## MODIFIED Requirements

### Requirement: Runtime roaming movement
The system SHALL allow users to move the runtime camera through the 3DGS scene using keyboard controls during play mode only while `ViewerCamera` control mode is active.

#### Scenario: User moves relative to the camera view
- **WHEN** `ViewerCamera` mode is active and the user presses `W`, `A`, `S`, or `D` while the viewer is running
- **THEN** the camera moves forward, left, backward, or right relative to its current orientation

#### Scenario: User moves vertically
- **WHEN** `ViewerCamera` mode is active and the user presses `Q` or `E` while the viewer is running
- **THEN** the camera moves down or up in world space

#### Scenario: User accelerates movement
- **WHEN** `ViewerCamera` mode is active and the user holds `Left Shift` while pressing a movement key
- **THEN** the camera moves faster than the normal roaming speed

#### Scenario: Vehicle mode owns movement input
- **WHEN** `Vehicle` mode is active and the user presses a roaming movement key
- **THEN** the runtime roaming camera does not translate from that input

### Requirement: Right-drag camera rotation
The system SHALL rotate the runtime camera when the user holds the right mouse button and drags outside all viewer UI windows.

#### Scenario: User right-drags in the scene
- **WHEN** the user holds the right mouse button and moves the mouse over the scene area
- **THEN** the camera yaw and pitch update according to mouse movement
- **AND** the camera does not roll

#### Scenario: User right-drags over an IMGUI window
- **WHEN** the user holds or starts holding the right mouse button while the cursor is over the control, information, or vehicle camera window
- **THEN** the camera does not rotate from that mouse input
