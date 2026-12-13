# Windows development environment

On this workstation, use `D:\wodra_dev` as the Wodra development root and `D:\wodra_dev\wodra` as the primary Git checkout. Keep Wodra-only toolchains, configuration, external source assets, package output, user data, caches, temporary files, and manually created linked worktrees below that root:

```text
D:\wodra_dev\
  wodra/                 Git checkout
  wodra_bikes/           owner-supplied source assets and reference photos
  wodra_publish/         verified local package output
  asset-library/         optional external authoring assets
  toolchains/            Godot and licensed EOS SDK inputs
  config/                local EOS client configuration (not committed)
  userdata/              local game profile and runtime data
  .dotnet/ .nuget/ temp/ per-root caches and temporary files
  worktrees/             explicitly created Wodra linked worktrees
```

From the checkout or a linked Wodra worktree, dot-source the project setup script in each PowerShell session:

```powershell
. .\tools\Enter-WodraDevelopmentEnvironment.ps1
dotnet build .\wodra.sln -c Debug -m:1 -p:EnableEpicOnlineServices=false -p:NuGetAudit=false
```

The script discovers the development root, sets process-scoped tool and cache paths, and creates needed cache folders. It does not change user-wide environment variables, Git settings, Codex settings, or settings for other repositories. EOS SDK and client configuration are optional for builds that disable EOS; for packaging that requires EOS, use `. .\tools\Enter-WodraDevelopmentEnvironment.ps1 -RequireEpicOnlineServices`. Keep the approved client config outside the Git checkout at `config/eos-client.json` or set `EOS_CLIENT_CONFIG_PATH`. Never commit credentials.

Launch the game with `tools/Start-WodraGame.ps1`. It redirects the launched game's `APPDATA` and `LOCALAPPDATA` to `userdata/`, keeping its local state separate from other applications. The installed .NET SDK, Visual Studio Build Tools, Blender, ANTware, USB drivers, and Windows device APIs remain machine-installed dependencies. ANT+ runtime DLLs remain versioned under `src/IndoorCycling.Trainer.Windows/AntSdk`; BLE, ANT+, steering, and trainer integrations also rely on the relevant Windows drivers and hardware when exercised.

Godot 4.8 .NET editor settings and export templates are stored under the D: development root at `userdata/Roaming/Godot` and `toolchains/Godot-4.8`. Retain the previous `toolchains/Godot-4.6.2` installation for rollback and baseline comparisons. The setup script scopes `APPDATA`, `LOCALAPPDATA`, and caches to the Wodra development root. Keep the licensed EOS SDK under `toolchains/EOS-SDK`. Set `WODRA_ASSET_ROOT` to the sibling `wodra_bikes` directory for authoring tools that use owner-supplied source material; the repository's checked-in runtime assets are used for normal builds.

The release script writes to `../wodra_publish` by default and stages temporary work under `temp/`. Pass `-PublishRoot` to choose a different output. Local packaging requires approved EOS inputs and does not publish a release unless separately authorized.

Create an isolated Wodra worktree explicitly under the development root; do not change Codex's global worktree root:

```powershell
. .\tools\Enter-WodraDevelopmentEnvironment.ps1
$taskPath = Join-Path $env:WODRA_DEV_ROOT 'worktrees/<task-name>'
git worktree add $taskPath -b <branch-name> origin/main
```
