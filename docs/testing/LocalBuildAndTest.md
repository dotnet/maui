# Local build and test: fresh worktrees and toolchain drift

Read this before building in a fresh clone or worktree, or after switching
branches that use different SDKs. It covers the recurring failures that agents
and contributors hit locally.

## Fresh worktree recipe

```bash
# 1. Provision the SDK and workloads pinned by global.json into ./.dotnet
./build.sh -restore            # .\build.cmd -restore on Windows

# 2. Restore local tools
dotnet tool restore

# 3. Build the MSBuild tasks (required before any other project)
./build.sh -restore -build -configuration Debug -projects $(PWD)/Microsoft.Maui.BuildTasks.slnf

# 4. Build or test only what you changed
dotnet build src/Core/src/Core.csproj -f net12.0
```

- Use the repo-local `./.dotnet/dotnet` when the global `dotnet` does not match
  `global.json`. `global.json` lists `.dotnet` before `$host$`.
- Do **not** symlink packs or workloads from another worktree, edit
  `global.json`, or patch the global SDK install. Re-run `./build.sh -restore`.
- Rebuild `Microsoft.Maui.BuildTasks.slnf` in every new worktree and after
  pulling changes under `src/Controls/src/Build.Tasks` or `src/SingleProject`.
  Stale tasks produce confusing XamlC, Resizetizer, or source-generator errors.

## Scope builds to what you changed

- For shared (non-platform) code, build and test the plain TFM, for example
  `-f net12.0`. Do not build every platform TFM to validate a shared change.
- Windows TFMs (`*-windows10.*`) cannot be built on macOS or Linux; skip them
  and state that in your validation notes.
- Apple TFMs need the Xcode version required by the branch (see
  [DevelopmentTips.md](../DevelopmentTips.md)). For a local-only diagnostic
  build against a newer Xcode, pass `-p:ValidateXcodeVersion=false`; never
  commit that.

## After switching SDKs or branches

```bash
dotnet build-server shutdown   # or pass /nodeReuse:false to dotnet build
```

Reused MSBuild nodes keep the old SDK's tasks loaded and fail with errors
that disappear on a clean process.

## Error → fix

| Symptom | Likely cause | Fix |
|---|---|---|
| `NETSDK1147` (workload must be installed) or `NETSDK1139` (unknown target platform) | Global SDK lacks the branch's workload manifests (for example, only net11 manifests on a .NET 12 branch) | `./build.sh -restore`, then use `./.dotnet/dotnet` |
| Missing `Xamarin.MacDev.Tasks` / Apple SDK tasks | Apple workload for this SDK band not provisioned | `./build.sh -restore`; do not copy packs from another worktree |
| `MSB6003` from MSIX/MakePri tooling | Building a Windows TFM on macOS/Linux | Build only non-Windows TFMs |
| `NU1605` package downgrade (SkiaSharp/HarfBuzzSharp) | A dependency bump outpaced pinned versions | Check `eng/Versions.props`; on a fresh `main`, assume it may be a pre-existing break and check recent commits before changing your code |
| `CS9362` unsafe member access | `MauiUpdatedMemorySafetyRules` is enabled | Use a safe API or a minimal `unsafe` context with a `// SAFETY:` comment. See [memory-safety instructions](../../.github/instructions/memory-safety.instructions.md); never suppress |
| XamlC / source-generator errors that make no sense for your change | Stale BuildTasks | Rebuild `Microsoft.Maui.BuildTasks.slnf` |
| Errors persist after changing SDK | Reused MSBuild node | `dotnet build-server shutdown` |
| CLI crashes in telemetry code | Preview SDK telemetry bug | `export DOTNET_CLI_TELEMETRY_OPTOUT=1` |

## Pre-existing breaks

If a fresh `main` checkout fails to build or test in code you did not touch,
confirm it on an unmodified checkout, then report it (or fix it in a separate
change). Do not fold unrelated fixes into your PR. On stacked branches, merge
the base branch first: a fix may already exist there.
