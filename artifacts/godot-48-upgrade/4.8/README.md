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

| Scenario | Godot 4.6.2 baseline | Godot 4.8 | Change |
|---|---:|---:|---:|
| Road RideScreen, 12 visible imported riders, animated median frame time | 29.19 ms | 33.33 ms | +14.2% |
| Road RideScreen, skeletal sampling disabled, median frame time | 27.78 ms | 31.48 ms | +13.3% |
| Road RideScreen, restart/steer/coast, median frame time | 29.63 ms | 33.33 ms | +12.5% |
| Pine Hill, median FPS | 42.4 | 42.7 | +0.7% |
| Pine Hill, p95 frame time | 26.30 ms | 24.71 ms | −6.0% |
| Pine Hill, peak renderer video memory | 222.3 MiB | 223.8 MiB | +0.7% |

Three Godot 4.8 road runs completed the same live 12-rider scenario. The original harness requested a 1500×900 window; Godot reported actual windows of 1177×670 and 1280×720 in those runs. Even when the harness was temporarily changed to request 1152×648, application window settings kept the reported size at 1280×720. The 4.6.2 evidence records 1152×648, so the 12–14% higher medians are a warning for follow-up, not a strictly resolution-matched regression measurement. The [repeated run](road-12-riders/repeat-2/summary.txt) and [1152×648-request run](road-12-riders/window-request-1152/summary.txt) preserve that evidence. Godot's render-video-memory counter is not total physical VRAM. Pine Hill completed three laps (3,976.2 m; 215 FIT samples; 3,980.2 m recorded) and passed 26 assertions. Generated FIT files stayed in D: temporary storage and are not committed.

## Production route evidence

- Road: [`road-12-riders/summary.txt`](road-12-riders/summary.txt) and full timing data in the adjacent CSV.
- Pine Hill: [`pine-render-performance-final.csv`](pine-hill/pine-render-performance-final.csv), [`pine-ride-298m.png`](pine-hill/pine-ride-298m.png), and lap seam captures.
- Gravel: representative [RideScreen view](gravel-1152x648-debug-False.png), [12000 m checkpoint](gravel-visual-checkpoint-12000m.png), and steering trace.
- MTB/XC: [`mtb-xc/`](mtb-xc/) contains route-browser and jump captures, three short chase videos, and motion data.
- Velodrome: [the initial road/ghost view](../../baseline/velodrome/) remains the matched 4.6.2 evidence. The full Godot 4.8 visible review failed on a HUD layout check described below; the headless Velodrome production regression passes.

## Unresolved regression and limitations

The visible Velodrome review passes the road-route and ghost-time checks, then fails when its 1280×720 layout step runs on this 1152×648 display. Under 4.6.2 the same harness and machine pass with the top HUD at `(798, 12)` and size `(344, 236)`. Under 4.8 the panel is `(796, -19)` at the reported 1152×648 viewport, putting 19 pixels above the top edge. The scene and HUD source/resource are unchanged in this upgrade. This is a newly observed 4.8 visible-layout regression and remains unresolved; the engine-upgrade PR must stay unmerged until it is investigated or a supported test environment demonstrates it is not user-visible.

Other graphical tests report renderer/GLES RID leak diagnostics at process teardown. The same category of headless renderer teardown diagnostics was present in 4.6.2 comparison runs. No changes to the Compatibility renderer or Windows driver were made.

The portable ZIPs differ by 141 bytes between candidates. No public tag, GitHub release, Alpha publication, or Stable promotion was created.
