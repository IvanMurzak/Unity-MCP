# Changelog

## [Unreleased]

## [2.1.20] - 2027-01-02

- Rebuilt for the Unity-MCP version named in `package.json`.

## [2.1.19] - 2026-12-30

- Rebuilt for the Unity-MCP version named in `package.json`.

## [2.1.18] - 2026-12-28

- This changelog lists the released versions.
- The README links to the current releases, no longer to the former repository.
- The README names the tested Unity versions instead of badges that all showed the same state.
- The installer `.unitypackage` imports again (Unity refused it with "Failed to copy package file"); its README describes the installer, no longer the package template.
- The installer `.unitypackage` also works in a project without the Test Framework: it no longer ships its own tests, which did not compile there.

## [2.1.17] - 2026-12-28

- Rebuilt for Unity-MCP 2.3.0 (no other changes).

## [2.1.16] - 2026-12-26

- Rebuilt for Unity-MCP 2.2.1 (no other changes).

## [2.1.15] - 2026-12-23

- Rebuilt for Unity-MCP 2.2.0 (no other changes).

## [2.1.14] - 2026-12-20

- Rebuilt for Unity-MCP 2.1.1 (no other changes).

## [2.1.13] - 2026-12-15

- Rebuilt for Unity-MCP 2.1.0 (no other changes).

## [2.1.12] - 2026-12-02

- Rebuilt for Unity-MCP 2.0.1 (no other changes).

## [2.1.11] - 2026-12-01

- Rebuilt for Unity-MCP 2.0.0 (no other changes).

## [2.1.10] - 2026-11-29

### Changed

- Player builds leave the extension out unless `UNITY_MCP_RUNTIME` is defined for the build.
- The package no longer needs the `extensions.unity` registry scope.
- Rebuilt for Unity-MCP 1.17.0.

## [2.1.9] - 2026-11-28

- Rebuilt for Unity-MCP 1.16.0 (no other changes).

## [2.1.8] - 2026-11-28

- Rebuilt for Unity-MCP 1.15.0 (no other changes).

## [2.1.7] - 2026-11-24

- Rebuilt for Unity-MCP 1.14.3 (no other changes).

## [2.1.6] - 2026-11-24

- Rebuilt for Unity-MCP 1.14.2 (no other changes).

## [2.1.5] - 2026-11-23

- Rebuilt for Unity-MCP 1.14.1 (no other changes).

## [2.1.4] - 2026-11-22

- Rebuilt for Unity-MCP 1.14.0 (no other changes).

## [2.1.3] - 2026-11-22

### Changed

- The extension compiles only with the Unity-MCP version it is published for (here 1.13.0). With another version Unity
  skips it instead of failing to compile.

## [2.1.2] - 2026-11-22

### Fixed

- Works with Unity-MCP 1.13.0: Unity skipped version 2.1.1 with every Unity-MCP after 1.7.1.
- The package depends on Unity-MCP 1.13.0. Version 2.1.1 named 1.6.2, which was never released.

## [2.1.1] - 2026-11-07

### Added

- The scripting symbol `UNITY_MCP_EXCLUDE_FROM_COMPILATION` excludes the extension from compilation, together with Unity-MCP.

### Changed

- Rebuilt for Unity-MCP 1.7.1.

## [2.1.0] - 2026-10-31

### Changed

- Rebuilt for Unity-MCP 1.6.0.

### Fixed

- Unity skips the extension instead of failing to compile when the NuGet packages of Unity-MCP are of another version.
- No "will not be compiled, because it has no scripts" warning on every compilation.

## [2.0.2] - 2026-10-24

### Changed

- Requires Unity-MCP 1.5.0 or newer.

## [2.0.1] - 2026-10-17

### Changed

- Released from the [Unity-MCP](https://github.com/IvanMurzak/Unity-MCP) repository.
- On Unity 6000.6 and newer the installer raises an older `com.unity.probuilder` to 6.1.3.

## [2.0.0] - 2026-10-16

### Changed

- **Breaking:** an RQL module (source `probuilder`) replaces the MCP tools of the extension: agents use
  `rql-query`, `rql-mutate` and `rql-schema` of Unity-MCP.
- Requires Unity-MCP 1.0.0 or newer.

## Earlier versions

See the [releases of the former repository](https://github.com/IvanMurzak/Unity-AI-ProBuilder/releases).

## [1.0.0] - 2025-12-09

### Added
- Initial release of **AI ProBuilder** (`com.ivanmurzak.unity.mcp.probuilder`).
- Integration with Model Context Protocol (MCP) to enable AI agents to interact with ProBuilder.
- **Shape Creation**:
  - `CreateShape`: Generate standard ProBuilder primitives.
  - `PolyShape`: Create custom polygonal shapes.
- **Mesh Editing**:
  - `Extrude`: Extrude selected faces.
  - `Bevel`: Bevel edges for rounded corners.
  - `Bridge`: Create geometry between edges or faces.
  - `ConnectEdges`: Insert new edges between selected ones.
  - `SubdivideEdges`: Divide edges to increase geometry density.
  - `DeleteFaces`: Remove faces from the mesh.
  - `FlipNormals`: Invert the direction of face normals.
  - `MergeObjects`: Combine multiple ProBuilder objects into one.
  - `SetPivot`: Adjust the pivot point of the mesh.
- **Material & Info**:
  - `SetFaceMaterial`: Assign materials to specific faces.
  - `GetMeshInfo`: Retrieve detailed mesh data for AI analysis.
