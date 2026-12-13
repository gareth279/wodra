# Godot 4.8 validation evidence

The upgrade was exercised with the official Godot `4.8.stable.mono.official.6b1d9928d` build, .NET SDK `10.0.204`, NVIDIA Quadro P620/OpenGL Compatibility, Windows 10, and D: isolated app data and temporary folders. The [4.6.2 baseline](../baseline/README.md) records the matched starting point.

## Toolchain integrity

The official Windows Mono editor archive SHA-512 is `949d5e8cb5c6e59d6c62ba925e41eb944500a11f5bf3f1959bfc6adf7b416b61229814de9a9ab6f834f40db6324c7a7dd76c16bdd631a7829d1e128c234fca79`. The matching Mono export templates SHA-512 is `50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c`. Both were checked against the official Godot sums before installation; the installed template version is `4.8.stable.mono`.

## Builds, tests, and local packages

- .NET 10 Debug and Release solution builds pass. Release also builds with the locally provisioned Epic Online Services SDK. The EOS enabled build currently reports 281 nullable warnings in Epic's generated SDK and related code; it has no errors.
- Godot 4.8 headless import/startup and the Release scene suite pass. Route, physics, recording, multiplayer, companion, trainer simulation, Strava client, update, and release-policy checks were run. No physical trainer, Strava service, or public multiplayer service was used.
- The publisher now exports with the matching 4.8 templates. The local Alpha candidate `0.1.0-alpha.96` and Stable candidate `0.1.0` both pass archive validation, extracted app startup, disposable `user://` containment, seven route package checks, packaged XC embedded/portable sidecar checks, Velopack full package/feed validation, version/channel metadata checks, and SHA-256 checks.
- Alpha Windows ZIP: 179,099,708 bytes; SHA-256 `e4a1d883735bcd483c342add64ddb18908b214bc83a70cee5e1278e7e66b2a44`.
- Stable Windows ZIP: 179,099,567 bytes; SHA-256 `c015fe767895cfbfb1e69d5c3bca9d472ebe3f8b07f85db3caa91985a073cf5a`.
- The two Setup installers were generated and their icons/feed assets validated. They were not executed: [`windows-updater.md`](../../../docs/windows-updater.md) requires a disposable Windows profile or VM because Setup changes the account's shared Wodra uninstall registration and shortcuts. This host only provides the owner's interactive profile; no disposable VM/profile was available. Owner installation and data were preserved.

## Performance comparison

The corrected [common-window comparison](../controlled-window/README.md) contains four repeats per engine, with window and logical viewport guarded at 1152×648. Its pooled 12-rider results are:

| Road RideScreen phase | Godot 4.6.2 p50 / p95 | Godot 4.8 p50 / p95 | Median FPS, 4.6.2 → 4.8 |
|---|---:|---:|---:|
| Animated baseline | 30.56 / 36.11 ms | 30.56 / 35.71 ms | 32.73 → 32.73 |
| Skeletal sampling disabled | 28.57 / 35.71 ms | 30.56 / 38.10 ms | 35.00 → 32.73 |
| Animated restart, steer, coast | 30.00 / 34.72 ms | 33.33 / 39.82 ms | 33.33 → 30.00 |

| Pine Hill metric | Godot 4.6.2 | Godot 4.8 | Change |
|---|---:|---:|---:|
| Median FPS | 42.4 | 42.7 | +0.7% |
| p95 frame time | 26.30 ms | 24.71 ms | −6.0% |
| Peak renderer video memory | 222.3 MiB | 223.8 MiB | +0.7% |

Regular animated-baseline timing is unchanged. The steer/restart phase is consistently slower under 4.8 in all four repeats: p50 +11.1%, p95 +14.7%, and median FPS −10.0%, with a 41.3-point rise in frames at or above 33.33 ms. Treat this as an unresolved performance concern; the upgrade is not yet accepted for merge. Godot's render-video-memory counter is not total physical VRAM. Pine Hill completed three laps (3,976.2 m; 215 FIT samples; 3,980.2 m recorded) and passed 26 assertions. Generated FIT files stayed in D: temporary storage and are not committed.

## Production route evidence

- Road: [`road-12-riders/summary.txt`](road-12-riders/summary.txt) and full timing data in the adjacent CSV.
- Pine Hill: [`pine-render-performance-final.csv`](pine-hill/pine-render-performance-final.csv), [`pine-ride-298m.png`](pine-hill/pine-ride-298m.png), and lap seam captures.
- Gravel: representative [RideScreen view](gravel-1152x648-debug-False.png), [12000 m checkpoint](gravel-visual-checkpoint-12000m.png), and steering trace.
- MTB/XC: [`mtb-xc/`](mtb-xc/) contains route-browser and jump captures, three short chase videos, and motion data.
- Velodrome: both engines passed the expanded 267-assertion visible review. Matched window, viewport, content scale, and HUD geometry logs plus screenshots are in [`controlled-window/`](../controlled-window/).

## Acceptance review and remaining limitations

The visible regression is fixed. When the top HUD's content minimum grew beyond its scene size, the size update moved the top edge while preserving the lower edge. `HudController` now restores the panel's current position after applying the minimum height. The strict viewport-fit, no-overlap, and feedback-containment assertions pass on both engines. Before the fix, Godot 4.8 reported y = −19 px; after the fix both engines report `(798, 12)`, size `(344, 236)` at the 1280×720 window / 1152×648 viewport case.

The measured steering/restart slowdown remains an acceptance concern. Normal animated-baseline timing is unchanged, but the active steering phase is about 10% lower in median FPS. The PR remains draft and unmerged while the owner reviews whether that measured tradeoff is acceptable.

Setup installers were built and checked but not executed. `WindowsSandbox.exe` and Hyper-V `Get-VM` are unavailable in this session, and querying the Windows Sandbox optional feature requires elevation. No disposable Windows profile or VM was available. The documented safety rule prohibits running Setup against the owner's account because it changes shared uninstall registration and shortcuts. Installer execution is therefore not claimed.

Other graphical tests report renderer/GLES RID leak diagnostics at process teardown. The same category of headless renderer teardown diagnostics was present in 4.6.2 comparison runs. No changes to the Compatibility renderer or Windows driver were made.

The portable ZIPs differ by 141 bytes between candidates. No public tag, GitHub release, Alpha publication, or Stable promotion was created.
