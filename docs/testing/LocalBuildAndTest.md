# Local build and test: fresh worktrees and toolchain drift

Read this before building in a fresh clone or worktree, or after switching
branches that use different SDKs. It covers the recurring local failures on
macOS, Linux, and Windows.

## Fresh worktree recipe

macOS / Linux (bash or zsh):

```bash
# 1. Provision the SDK and workloads pinned by global.json into ./.dotnet
./build.sh -restore

# 2. Restore local tools
dotnet tool restore

# 3. Build the MSBuild tasks (required before any other project)
./build.sh -restore -build -configuration Debug -projects "$PWD/Microsoft.Maui.BuildTasks.slnf"

# 4. Build or test only what you changed
./.dotnet/dotnet build src/Core/src/Core.csproj -f net12.0
```

Windows (PowerShell):

```powershell
# 1. Provision the SDK and workloads pinned by global.json into .\.dotnet
.\build.cmd -restore

# 2. Restore local tools
dotnet tool restore

# 3. Build the MSBuild tasks (required before any other project)
.\build.cmd -restore -build -configuration Debug -projects "$PWD\Microsoft.Maui.BuildTasks.slnf"

# 4. Build or test only what you changed
.\.dotnet\dotnet.exe build src\Core\src\Core.csproj -f net12.0
```

- Use the repo-local `.dotnet` when the global `dotnet` does not match
  `global.json`; `global.json` lists `.dotnet` before `$host$`.
- `-projects` needs an absolute path: `$PWD` works in bash, zsh, and
  PowerShell, but not in `cmd.exe` (use `%CD%` there).
- Do **not** symlink or copy packs or workloads from another worktree, edit
  `global.json`, or patch the global SDK install. Re-run the restore step.
- Rebuild `Microsoft.Maui.BuildTasks.slnf` in every new worktree and after
  pulling changes under `src/Controls/src/Build.Tasks` or `src/SingleProject`.
  Stale tasks produce confusing XamlC, Resizetizer, or source-generator errors.

The restore bootstrap provisions workloads before evaluating Arcade's SDK
orchestration projects, which would otherwise cache the manifests being
replaced. The provisioning child build disables node reuse so those cached
SDK resolutions do not reach subsequent builds. `SkipInitInternalTooling=true`
still skips provisioning. Keep SDK-bundled manifests that provisioning does
not replace.

## Scope builds to what you changed

- For shared (non-platform) code, build and test the plain TFM, for example
  `-f net12.0`. Do not build every platform TFM to validate a shared change.
- Which platform TFMs you can build depends on the host OS:

  | Host | Android | iOS / Mac Catalyst | Windows |
  |---|---|---|---|
  | macOS | Yes | Yes (needs the branch's Xcode) | No |
  | Windows | Yes | Compile only; building and running apps needs a paired Mac | Yes (needs the Windows SDK) |
  | Linux | Yes | No | No |

- Windows TFMs are included automatically only on Windows
  (`IncludeWindowsTargetFrameworks` in `Directory.Build.props`), or when
  packing. On macOS/Linux, don't pass `-f *-windows*` or `-p:Packing=true`;
  state in your validation notes that Windows was not built.
- When a change touches `.windows.cs` or `Platform/Windows` code and you are not
  on Windows, say so explicitly and rely on CI for that TFM; the reverse applies
  to `.ios.cs`/`.maccatalyst.cs` changes made on Windows.
- Apple TFMs need the Xcode version required by the branch (see
  [DevelopmentTips.md](../DevelopmentTips.md)). For a local-only diagnostic
  build against a newer Xcode, pass `-p:ValidateXcodeVersion=false`; never
  commit that.

## After switching SDKs or branches

```bash
dotnet build-server shutdown   # or pass /nodeReuse:false to dotnet build
```

Reused MSBuild nodes keep the old SDK's tasks loaded and fail with errors
that disappear on a clean process. On Windows they also hold file locks on
`artifacts\` and `bin\` outputs, causing `MSB3027`/`MSB3021` copy failures;
the same command releases them.

## Windows-specific notes

- WinUI style `{Binding}` paths must have `x:DataType` for their actual source and
  trim-safe accessors, for example `WinRT.GeneratedBindableCustomProperty` on the
  model. Annotate nested data-context changes and explicit binding sources
  separately. A clean non-Windows build cannot validate these paths: check
  WMC1510 diagnostics in both Debug and Release Windows builds. Do not use
  `x:SuppressXamlTrimWarnings`; use `TemplateBinding`, or set values from code
  or an attached property when no bindable source type is available.
  Use `TemplateBinding` only when the source and target types are compatible.
  The slider thumb uses a WinUI `Binding` to the native `Tag` dependency
  property from its attached property so WinUI still converts the image source.
  An internal model in another assembly cannot be used as `x:DataType`.
  Bind the whole object (with no property path) to an attached property and
  read its members from typed code; detach notifications on unload and
  restore them on reload. Image-source observers must also handle in-place
  mutations and cancel obsolete loads, not just compare source references.
  Do not add WinUI's `Bindable` attribute to large public types: the XAML
  compiler then generates `XamlTypeInfo.g.cs` metadata for the whole reachable
  property graph, which produced invalid C# for MAUI's controls. Instead make
  the type `partial` and list only the bound properties, for example
  `[WinRT.GeneratedBindableCustomProperty(["Title"], [])]`. Inherited properties
  may be named. The generated implementation is inherited and replaces
  reflection even in JIT builds, so it hides properties that application
  subclasses add; bind such properties through their own annotated types.
  Exercise the bindings on Windows (ideally in a Native AOT app); a clean
  WMC1510 count alone does not establish runtime trim safety.
- Enable long paths (`git config --global core.longpaths true` and the
  `LongPathsEnabled` registry setting). Worktree paths plus generated
  intermediate paths can exceed `MAX_PATH` and fail with misleading
  "could not find file" errors.
- Prefer PowerShell over `cmd.exe`; repo scripts under `eng/` and
  `.github/skills/` are `pwsh` scripts.
- Set environment variables with `$env:NAME = "value"` in PowerShell
  (`export NAME=value` in bash).

## Error → fix

| Symptom | Likely cause | Fix |
|---|---|---|
| `NETSDK1147` (workload must be installed) or `NETSDK1139` (unknown target platform) | Global SDK lacks the branch's workload manifests (for example, only net11 manifests on a .NET 12 branch) | Run the restore step, then use the repo-local `.dotnet` |
| Missing `Xamarin.MacDev.Tasks` / Apple SDK tasks | Apple workload for this SDK band not provisioned | Run the restore step; do not copy packs from another worktree |
| `MSB6003` from MSIX/MakePri tooling | Building a Windows TFM on macOS/Linux | Build only the TFMs your host supports (table above) |
| Windows SDK / `TargetPlatformVersion` not found (on Windows) | Windows SDK version required by `Directory.Build.props` not installed | Install the Windows SDK matching `WindowsTargetFrameworkVersion` in `Directory.Build.props` (via the Visual Studio installer) |
| `MSB3027` / `MSB3021` file in use (on Windows) | MSBuild node or IDE holds the output | `dotnet build-server shutdown`; close VS if it has the solution open |
| Path-too-long / "could not find a part of the path" (on Windows) | `MAX_PATH` exceeded | Enable long paths (see above) or use a shorter worktree root |
| `NU1605` package downgrade (SkiaSharp/HarfBuzzSharp) | A dependency bump outpaced pinned versions | Check `eng/Versions.props`; on a fresh `main`, assume it may be a pre-existing break and check recent commits before changing your code |
| `CS9362` unsafe member access | `MemorySafetyRulesVersion` is `2` | Use a safe API or a minimal `unsafe` context with a `// SAFETY:` comment. See [memory-safety instructions](../../.github/instructions/memory-safety.instructions.md); never suppress |
| XamlC / source-generator errors that make no sense for your change | Stale BuildTasks | Rebuild `Microsoft.Maui.BuildTasks.slnf` |
| Errors persist after changing SDK | Reused MSBuild node | `dotnet build-server shutdown` |
| CLI crashes in telemetry code | Preview SDK telemetry bug | Set `DOTNET_CLI_TELEMETRY_OPTOUT=1` |

## Pre-existing breaks

If a fresh `main` checkout fails to build or test in code you did not touch,
confirm it on an unmodified checkout, then report it (or fix it in a separate
change). Do not fold unrelated fixes into your PR. On stacked branches, merge
the base branch first: a fix may already exist there.
