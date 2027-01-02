# CodeQL in the .NET MAUI pipelines

The official pipeline (`dotnet-maui`,
[`eng/pipelines/ci-official.yml`](../eng/pipelines/ci-official.yml)) scans this
repo with CodeQL. It uses the CodeQL 3000 task of the 1ES Pipeline Templates
(`CodeQL3000Init@0` and `CodeQL3000Finalize@0`). There is no CodeQL workflow in
`.github/workflows`, and the pull request and CI pipelines turn CodeQL off (see
[What is not scanned](#what-is-not-scanned)).

Every scan makes a CodeQL database and uploads it. In the log of the `CodeQL
Finalize` step, the `database uploaded` row of the status table links to the job
in the CodeQL portal.

## The scans

| Scan           | Stage           | Languages                                     | Builds the code? | Needs `Pack`?     |
|----------------|-----------------|-----------------------------------------------|------------------|-------------------|
| SDL Sources    | `SDLSources`    | Actions, JavaScript, PowerShell, Python, Ruby | no               | no                |
| CodeQL Windows | `CodeQL`        | C#, Java                                      | yes, traced      | yes, `Pack macOS` |
| CodeQL Linux   | `CodeQLNoBuild` | C#, Java                                      | no               | no                |

All scans only scan `main`. The `SDLSources` stage is part of every official
build. The `CodeQL` and `CodeQLNoBuild` stages only exist in the scheduled
(05:00 UTC) and manual builds of `main`. A scan only starts when its 72 hour
window is open (see [Cadence](#cadence)), so on most nights the scans do
nothing.

### SDL Sources: the languages that need no build

The 1ES template adds the stage `SDLSources` to every official pipeline. Its
job, `SDL Sources Analysis (self)`, scans the languages that need no build,
with build mode `none` (`BuildIdentifier` `SDLSources_SDLSources`).

`ci-official.yml` keeps it on with
`sdl.codeql.runSourceLanguagesInSourceAnalysis` and
`sdl.codeql.interpreted.enabled`. The second one is needed because 1ES turns
the interpreted scan off together with the compiled scan, and `ci-official.yml`
turns the compiled scan off (see
[Why are there several scans?](#why-are-there-several-scans)).

### CodeQL Windows: C# and Java from a traced build

The job `CodeQL Windows` of the stage `CodeQL` builds the shipping projects
between explicit `CodeQL3000Init@0` and `CodeQL3000Finalize@0` tasks, and CodeQL
traces that build to make the database. Its steps are: checkout, the
provisioning of `Pack Windows`, the download of the `MacNativeArtifacts`
artifact, the SDK and workload provisioning, `CodeQL Initialize`
(`BuildIdentifier` `CodeQL_build_Windows`), the build, and `CodeQL Finalize`.
There is no pack, signing, workload build or publishing.

- The build only covers the packable projects
  (`eng/Microsoft.Maui.Packages.slnf`, selected by
  `/p:BuildPackageProjects=true` in `eng/Build.props`), so tests, samples and
  templates are not in the database. Java is traced through the Gradle build of
  `src/Core/AndroidNative`, which the Android build of
  `src/Core/src/Core.csproj` runs.
- The stage depends on `Pack` and runs whatever the result of `Pack` is, so a
  failure in a step that it doesn't need (the workload signing or the check for
  banned P/Invokes in `Pack Windows`, for example) doesn't stop it. It only
  needs the artifact of `Pack macOS` (the runtime manifest packages that the
  provisioning restores, see [#40320]). When `Pack macOS` fails, the job fails
  at "Download Mac Native Binaries", before CodeQL starts, so it doesn't use up
  the 72 hour window.
- It is a separate stage, so a failure or a slow run can't hold up the
  publishing.
- The databases are more complete than the ones of the Linux scan. The code is
  built, so generated code (for example the output of the XAML source
  generator) is part of them.

### CodeQL Linux: C# and Java without a build

The stage `CodeQLNoBuild` has one Linux job for each language, `CodeQL csharp
Linux (no build)` and `CodeQL java Linux (no build)`. Each job checks out the
repo and runs `CodeQL Initialize` and `CodeQL Finalize` with build mode `none`
(`BuildIdentifier` `CodeQL_nobuild_<language>_Linux`). The stage has no
dependencies. The pool is the `CodeQLLinuxPool` parameter of `ci-official.yml`
(`NetCore1ESPool-Internal`, image `1es-ubuntu-2204`). It is not the `LinuxPool`
parameter, which is the pool of the `DevSkim` stage.

- In build mode `none`, `CodeQL Initialize` reads the source files and makes the
  database (this is where the time goes), and `CodeQL Finalize` uploads it. The
  status table of `CodeQL Initialize` says `database created`, not `database
  initialized`.
- The databases are less complete than the ones of the Windows scan. There is no
  generated code. The restore fails for the projects that target .NET 12 when
  the SDK can't target it (the .NET 10 SDK did on a local run), so the types
  from NuGet packages and the platform bindings are unresolved. The scan also
  reads the test, sample and template projects. Measured on a local clean clone
  on 2026-12-02: 15% of the expressions and 28% of the calls in the shipping C#
  code had no resolved type or target (Java: 5% of the expressions).
- Each language has its own job because `CodeQL Finalize` uploads none of the
  databases of a job when one of them fails to finalize. Locally, Java without a
  JDK failed that way while the C# database was fine.

## Why are there several scans?

1. **Interpreted and compiled languages need different things.** Interpreted
   languages need no build (SDL Sources). C# and Java need a database that comes
   from a build, or from the source files alone.
2. **The scan that 1ES injects into every job was unreliable.** 1ES starts
   CodeQL right after the checkout of every job, and CodeQL drops its database
   when the job fails later, whichever step failed. In `Pack Windows`, 11 of the
   24 scans that were due between 2026-09-01 and 2026-11-18 failed, none of them
   while compiling the code ([#40385]). In the jobs that compile nothing
   (`OneLocBuild`, `Publish Assets` and others) it always ended with "Database
   failed to finalize or no source code was built!". So `ci-official.yml` turns
   the injected compiled scan off (`sdl.codeql.compiled.enabled: false`) and
   runs CodeQL explicitly, where it makes sense.
3. **A failed scan counts.** CodeQL scans a language at most every 72 hours, and
   a failed scan blocks the next one for the whole window. So the Windows scan
   has its own job, starts CodeQL after the provisioning, and builds only the
   shipping projects. Only the build can make it fail.
4. **The Windows scan needs `Pack macOS` and a `main` that compiles.** It
   downloads the artifacts of `Pack macOS`, and it compiles the product for
   every platform. When `Pack macOS` fails, for example when `main` doesn't
   compile for iOS, it can't scan. From 2026-12-01 to 2026-12-03, `Pack macOS`
   failed in 24 official builds of `main` in a row, and the nightly builds of
   2026-12-02 and 2026-12-03 didn't scan. `main` compiled again on 2026-12-03.
   Up to 2026-12-09, `Pack macOS` has not failed again, and the Windows scan ran
   in the nightly builds of 2026-12-04 and 2026-12-07. Between 2026-09-01 and
   2026-12-09, `Pack macOS` succeeded in 94 of the 100 nightly builds, and it
   was never red for more than 2 nights in a row. The Linux scan only reads the
   source files, so it scans whatever the state of `main` is, with less complete
   databases ([#41155]).
5. **Each language of the Linux scan has its own job.** See
   [CodeQL Linux](#codeql-linux-c-and-java-without-a-build).

## Keeping both the Windows and the Linux scan

Both are kept on purpose. The Windows scan has the more complete databases, and
the Linux scan always runs. They scan the same languages with different
`BuildIdentifier`s, so CodeQL could report the same finding twice. That has not
been seen so far. If it happens, decide which of the two to keep:

- To remove the Windows scan, delete the `CodeQL` stage and the
  `BuildPackageProjects` condition in `eng/Build.props`.
- To remove the Linux scan, delete the `CodeQLNoBuild` stage and the
  `CodeQLLinuxPool` parameter.

## What is not scanned

- Branches other than `main`. 1ES only runs its CodeQL tasks on the default
  branch, and the `CodeQL` and `CodeQLNoBuild` stages are limited to
  `refs/heads/main`.
- Pull requests and the CI pipelines. `eng/pipelines/common/variables.yml` sets
  `Codeql.Enabled` to `false` (the explicit CodeQL tasks of the official
  pipeline override that, see [Reading a run](#reading-a-run)), and Arcade's job
  template sets `Codeql.SkipTaskAutoInjection` in the public project.
  `ci-copilot.yml` sets both. The release pipeline (`ci-official-release.yml`)
  has no CodeQL tasks of its own, and it doesn't build the code.
- Swift. The two Swift files in `src/Core/AppleNative` need a traced build on a
  Mac, and none of the scans asks for Swift.

## Cadence

CodeQL scans each repository, branch, language and `BuildIdentifier` at most
every 72 hours. A scan that fails counts as well, and a job that fails before
`CodeQL Initialize` doesn't use up the window. Each scan above has its own
`BuildIdentifier`, so their windows are separate. A new `BuildIdentifier` has no
history, so its first scan is due at once. The `CodeQL Initialize` log says when
the next scan can happen.

## Reading a run

- **A green job doesn't mean that a scan happened.** Read the
  `|Language|Status|Message|` table in the log of the `CodeQL Initialize` step.
  `database initialized` (traced build) or `database created` (build mode
  `none`) means that a scan started. `skipped` with "Last csharp database from
  ..." means that no scan was due.
- In the `CodeQL Finalize` log, `database finalized` and `database uploaded`
  mean that the database is in the CodeQL portal. A `failed` row says why not.
- In a traced build, when any step between `CodeQL Initialize` and `CodeQL
  Finalize` fails, CodeQL drops the database ("Pipeline failed or was canceled;
  cannot create database for compiled language"). That's why the build is the
  only step between the two tasks in the Windows job.
- The tasks read `Codeql.<Name>` variables, and a task input with the same name
  overrides the variable. `variables.yml` sets `Codeql.Enabled` to `false`, so
  every explicit `CodeQL Initialize` passes `Enabled: true`.

Common failures:

- `CodeQL Windows` fails at "Download Mac Native Binaries" with "Artifact
  MacNativeArtifacts was not found". `Pack macOS` failed. No scan started, and
  no window was used. "Verify output meets non-production criteria" fails after
  it, because the logs folder doesn't exist.
- `CodeQL Finalize` says "Database failed to finalize or no source code was
  built!". The database is empty, for example in a job that compiles nothing.

## Changing the setup

- Expand the pipeline without queueing a build, with the Azure DevOps preview
  API: `POST https://dev.azure.com/dnceng/internal/_apis/pipelines/1095/preview?api-version=7.1`
  with `previewRun: true`, `resources.repositories.self.refName` and, for YAML
  that isn't in the internal mirror yet, `yamlOverride` (this needs the
  `EditBuild` permission on the pipeline). Count the `CodeQL3000Init@0` and
  `CodeQL3000Finalize@0` tasks before and after. Templates that the YAML
  references with `@self` are read from the mirror, so put a new stage inline in
  the YAML that you pass. The preview doesn't check that a pool or image exists.
- To see a new scan early, queue a manual build of `main` once the change is in
  the mirror.

## Related changes

- [#40385]: the `CodeQL` stage (Windows), and turning off the injected compiled
  scan.
- [#40320]: the runtime manifest packages that `Pack macOS` publishes.
- [#41155]: the `CodeQLNoBuild` stage (Linux). It scans without a build in the
  same way as [`dotnet/macios#27366`](https://github.com/dotnet/macios/pull/27366).

[#40320]: https://github.com/dotnet/maui/pull/40320
[#40385]: https://github.com/dotnet/maui/pull/40385
[#41155]: https://github.com/dotnet/maui/pull/41155
