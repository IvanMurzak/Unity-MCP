# Changelog

## [Unreleased]

## [2.1.20] - 2027-01-02

- Rebuilt for the Unity-MCP version named in `package.json`.

## [2.1.19] - 2026-12-30

- Rebuilt for the Unity-MCP version named in `package.json`.

## [2.1.18] - 2026-12-28

- This changelog lists the released versions.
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
- `UNITY_MCP_DISABLE=1` also turns off the Editor hook of the extension.

### Changed

- Rebuilt for Unity-MCP 1.7.1.

## [2.1.0] - 2026-10-31

### Added

- A dry run of `CreateAsset` reports a wrong argument or asset path.

### Changed

- **Breaking:** the `path` member of an InputActionAsset is now `assetPath`, as on every other asset.
- Rebuilt for Unity-MCP 1.6.0.

### Fixed

- When `CreateAsset` cannot save the asset, the folders created for it are removed again.
- On Unity 6000.6 and newer the installer raises an older `com.unity.inputsystem` to 1.19.0: 1.8.2 does not compile there.
- Unity skips the extension instead of failing to compile when the NuGet packages of Unity-MCP are of another version.
- No "will not be compiled, because it has no scripts" warning on every compilation.

## [2.0.2] - 2026-10-24

### Changed

- Requires Unity-MCP 1.5.0 or newer.

## [2.0.1] - 2026-10-17

### Changed

- Released from the [Unity-MCP](https://github.com/IvanMurzak/Unity-MCP) repository.
- Requires `com.unity.inputsystem` 1.8.2 or newer (was 1.7.0).

## [2.0.0] - 2026-10-16

### Changed

- **Breaking:** an RQL module (source `input`) replaces the MCP tools of the extension: agents use
  `rql-query`, `rql-mutate` and `rql-schema` of Unity-MCP.
- Requires Unity-MCP 1.0.1 or newer.

## Earlier versions

See the [releases of the former repository](https://github.com/IvanMurzak/Unity-AI-InputSystem/releases).
