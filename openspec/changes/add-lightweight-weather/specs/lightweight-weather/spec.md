## ADDED Requirements

### Requirement: Shared weather controls
The viewer SHALL provide mutually exclusive Off, Rain, and Snow modes, defaulting to Off, and one shared intensity control in the range zero to one. Weather controls SHALL remain reachable within the viewer panel and SHALL NOT trigger scene picking or camera movement when operated.

#### Scenario: Start with unchanged scene
- **WHEN** the scene starts
- **THEN** weather is Off and no precipitation is rendered

#### Scenario: Switch weather and intensity
- **WHEN** the user selects Rain or Snow and changes intensity
- **THEN** both camera views use that mode and intensity and the previous mode's particles are cleared

#### Scenario: Zero intensity or Off
- **WHEN** intensity becomes zero or the user selects Off
- **THEN** no precipitation particles remain visible

#### Scenario: Small display
- **WHEN** the control panel content exceeds the available screen height
- **THEN** the user can scroll to weather and existing controls without moving or selecting scene content

### Requirement: Bounded visual precipitation without physics
The system SHALL use Unity Particle System rain streaks and softly drifting snow in finite camera-centered volumes with bounded particle counts. It SHALL NOT enable particle collision, triggers, global gravity changes, or scene raycasts for weather.

#### Scenario: Rain versus snow
- **WHEN** Rain is selected
- **THEN** particles appear as fast falling elongated streaks
- **AND** selecting Snow replaces them with slower drifting soft billboards

#### Scenario: Particle budget
- **WHEN** weather runs at maximum intensity for an extended interval
- **THEN** the live count remains within the configured per-camera maximum and no collision-based effects are generated

### Requirement: Scene-aligned motion and continuous coverage
Precipitation SHALL move in world space using a fixed scene-down direction derived from the configured navigation surface, or world down when no surface is assigned. The volume SHALL follow camera position without inheriting camera look rotation and SHALL refill after a large camera jump.

#### Scenario: Rotate the camera
- **WHEN** the viewer pitches or yaws the camera
- **THEN** the precipitation down direction remains aligned to the scene rather than the screen

#### Scenario: Move or reset camera
- **WHEN** a camera moves continuously or resets to a distant position
- **THEN** its precipitation remains locally available without waiting for snow to fall from the top of an empty volume

### Requirement: Independent camera rendering
The main and onboard cameras SHALL render only their own precipitation while sharing weather settings. Weather SHALL prepare its volume before camera culling, including manual camera renders. Existing camera rendering frequency and ordinary scene layer visibility SHALL be preserved.

#### Scenario: Cameras overlap
- **WHEN** the main and onboard cameras occupy nearby positions
- **THEN** neither view draws both precipitation volumes

#### Scenario: Vehicle feed lifecycle
- **WHEN** the onboard feed is hidden and then shown again
- **THEN** its precipitation stops while hidden and resumes with current settings when shown without affecting main-view weather

### Requirement: Capture and resource lifecycle
Existing main-camera image capture SHALL include enabled weather without changing pose metadata or selection behavior. Disabling or destroying the weather component SHALL stop precipitation, clean up owned runtime resources, unsubscribe callbacks, and restore weather-related camera mask bits.

#### Scenario: Capture with and without weather
- **WHEN** the existing image capture runs with weather enabled and then with weather Off
- **THEN** the first image contains precipitation and the second does not, while the existing pose export format remains unchanged

#### Scenario: Disable and re-enable
- **WHEN** the weather component is disabled, re-enabled, or the scene is exited
- **THEN** it leaves no orphan particle systems, duplicated render callbacks, or persistent weather-only camera mask changes
