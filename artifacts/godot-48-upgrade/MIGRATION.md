# Godot 4.8 upgrade notes

## Toolchain decision

Godot 4.8 stable was released 2026-12-10. The project uses the official Windows x64 Mono editor build `4.8.stable.mono.official.6b1d9928d` and its matching .NET export templates. Official published SHA-512 values are recorded in the task-local `toolchains/godot-4.8-SHA512-SUMS.txt` file and will be copied into this evidence after verification.

Godot 4.8 requires .NET 10. The project SDK pin is `Godot.NET.Sdk/4.8.0`; active application, library, utility, and test projects target `net10.0` (Windows projects use `net10.0-windows10.0.19041.0`). .NET SDK `10.0.204` remains pinned and was already installed under the project-scoped development environment. Builds use `dotnet`, not Visual Studio. Godot's documentation specifies Visual Studio 2026 only when using Visual Studio as the IDE.

The Windows project target platform remains Windows 10.0.19041.0; it describes the Windows API target, not the .NET runtime. The EOS SDK and Windows runtime redistributables remain locally provisioned and are not copied into source control.

## Official migration guidance reviewed

- [Godot 4.6 to 4.7 migration guide](https://docs.godotengine.org/en/4.7/tutorials/migrating/upgrading_to_godot_4.7.html)
- [Godot 4.7 to 4.8 migration guide](https://docs.godotengine.org/en/4.8/tutorials/migrating/upgrading_to_godot_4.8.html)
- [Godot 4.8 C# prerequisites](https://docs.godotengine.org/en/4.8/tutorials/scripting/c_sharp/c_sharp_basics.html)

The 4.6→4.7 source-breaking C# changes include the `Animation.length` metadata type changing from `float` to `double`, and `Control.accessibility_live` moving its enum to `AccessibilityServer`. The 4.7→4.8 source-breaking C# changes include the `DisplayServer.orientation_changed` signal parameter becoming `SensorOrientation` and removal of `AnimationNodeBlendSpace2D.triangles`. Searches of project C# and resource files did not find use of those changed members or of the changed blend-space `sync`/`SyncMode` behavior. No Jolt-specific `WorldBoundaryShape3D` or `SoftBody3D` resources are present. Godot's 4.8 default fullscreen shortcut is new; the existing project uses its established input and window configuration and will be exercised in gameplay review.

The 4.8 behavior notes also describe a depth-buffer resolve timing change for transparent rendering and Jolt changes for world-boundary planes, soft-body defaults, and area overlaps. The project retains Jolt and will use route, physics, and RideScreen regressions to detect effects. No shader/renderer migration was required by the reviewed guides; Compatibility mode and the existing Windows driver setting are preserved.

## Source-level migration discovered by the first build

The .NET 10 / C# 14 compiler reported that `field` is a reserved contextual keyword in property accessors. `EosClientConfiguration.MissingVariables` used `field` as a LINQ lambda parameter; it is now named `configField`. This keeps the existing EOS configuration behavior and removes the compile error.

## Validation record

This document is extended with the actual import, scene, performance, packaging, and CI outcomes before the upgrade PR is considered complete. The 4.6.2 comparison point is documented in [`baseline/README.md`](baseline/README.md). The prior engine folder remains installed at `D:\wodra_dev\toolchains\Godot-4.6.2` for rollback; the new toolchain is kept separately under `D:\wodra_dev\toolchains\Godot-4.8`.

The official Windows Mono editor and matching export template SHA-512 values were verified against the downloaded official sums: editor `949d5e8cb5c6e59d6c62ba925e41eb944500a11f5bf3f1959bfc6adf7b416b61229814de9a9ab6f834f40db6324c7a7dd76c16bdd631a7829d1e128c234fca79`, templates `50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c`.

Builds, headless import/startup, production headless scene tests, the domain regression executables, updater/release policy scripts, companion trace invariance, and the local Alpha and Stable packaging pipelines pass. Package hashes and performance measurements are in [`4.8/README.md`](4.8/README.md). The Alpha package `0.1.0-alpha.96` has SHA-256 `e4a1d883735bcd483c342add64ddb18908b214bc83a70cee5e1278e7e66b2a44`; Stable `0.1.0` has SHA-256 `c015fe767895cfbfb1e69d5c3bca9d472ebe3f8b07f85db3caa91985a073cf5a`. No package was published.

The expanded 267-assertion visible Velodrome review passes on both engines. The 4.8 HUD y-offset was caused by minimum-size growth moving the panel's authored top edge; restoring its pre-resize position fixes the regression without changing the HUD design or weakening its fit assertions. The [matched window comparison](controlled-window/README.md) now records four 12-rider performance runs per engine, all at an exact 1152×648 window and viewport. The normal animated baseline is unchanged, but the animated restart/steer/coast phase is slower on 4.8 (p50 +11.1%, p95 +14.7%, median FPS −10%). The Setup installers remain unexecuted: Windows Sandbox and Hyper-V VM tools are unavailable in this session, and checking the optional feature requires elevation. No safe disposable Windows profile/VM was available, and the documented rule prohibits using the owner's account. The PR remains draft while the owner reviews these two remaining acceptance decisions.

## Rollback and portability

The worktree is based on the Phase 1 commit and keeps the upgrade isolated in its own PR. Reverting that PR restores the existing Godot 4.6.2 project pins and workflows; the prior `D:\wodra_dev\toolchains\Godot-4.6.2` installation remains available for comparison. This work validates the Windows desktop target. It does not implement or claim Android/Linux portability changes; those remain out of scope.
