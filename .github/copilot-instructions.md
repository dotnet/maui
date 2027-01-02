---
description: "Guidance for GitHub Copilot when working on the .NET MAUI repository."
---

# GitHub Copilot Development Environment Instructions

This document provides specific guidance for GitHub Copilot when working on the .NET MAUI repository. It serves as context for understanding the project structure, development workflow, and best practices.

## Select the pull request base first

| Requested work | Initial PR base |
| --- | --- |
| New features, API changes, or .NET 12 work, including .NET 12 fixes | `main` |
| .NET 11 servicing fixes | Literal `net11`, for review |
| Older servicing or coordinated release/infrastructure/documentation work | The explicitly applicable branch |

Start a new .NET 11 fix from `net11`, not next-major `main`. After approval,
only a maintainer retargets it to the active candidate lane and merges it after
CI validates that final base. Agents must not retarget or merge individual
fixes, and must not merge them directly into `net11`.

Read [AGENTS.md](../AGENTS.md) and [CONTRIBUTING.md](CONTRIBUTING.md). Resolve
current roles from `eng/release-rollover.json`; never guess from the highest
retained `netN.0` branch, confuse `net11.0` with `net11`, or hard-code an old
inflight SR. If the issue's intended release is unclear, ask a maintainer
before creating the PR. The selected branch's `global.json`, not its name or
planned migration, determines the SDK.

## Code Review Instructions

When performing a code review on PRs that change functional code, run the pr-finalize skill to verify that the PR title and description accurately match the actual implementation. This ensures proper documentation and helps maintain high-quality commit messages.

## Repository Overview

**.NET MAUI** is a cross-platform framework for creating mobile and desktop applications with C# and XAML. This repository contains the core framework code that enables development for Android, iOS, iPadOS, macOS, and Windows from a single shared codebase.

### Key Technologies

- **.NET SDK** - Version is **ALWAYS** defined in `global.json` at repository root
  - **`main`**: New features and .NET 12 work for the configured transition; read its `global.json` for the currently required SDK.
  - **`net11`**: .NET 11 servicing review branch. Historical `netN.0` branches are not a rule for choosing a PR base.
- **Cake build system** for compilation and packaging (`dotnet cake`)
- **MSBuild** with custom build tasks (must build `Microsoft.Maui.BuildTasks.slnf` first)
- **XAML** - On `main`, the XAML source generator (XSG) compiles XAML to C# at build time; runtime inflation remains available when selected.
- **Testing frameworks**:
  - **xUnit** - Unit tests (`*.UnitTests.csproj`)
  - **NUnit** - UI tests (`TestCases.Shared.Tests`)
  - **Appium WebDriver** - UI test automation

## Development Environment Setup

This guidance assumes:
- Repository is already cloned and tools are restored (`dotnet tool restore` completed)
- Build tasks are compiled (`Microsoft.Maui.BuildTasks.slnf` built successfully)
- Correct .NET SDK version installed (verify with `dotnet --version` against `global.json`)

In a fresh worktree, or when a build fails with workload, SDK, MSIX, or stale-task
errors, follow [docs/testing/LocalBuildAndTest.md](../docs/testing/LocalBuildAndTest.md)
before improvising: provision `.dotnet` with `./build.sh -restore` (`.\build.cmd -restore` on Windows), rebuild BuildTasks,
and never symlink packs from other worktrees or edit `global.json`.

### Platform-Specific Requirements

- **Android**: OpenJDK 21 + Android SDK (install via `dotnet maui android install` after `dotnet tool restore`)
- **iOS/macOS**: Xcode (current stable version)
- **Windows**: Windows SDK

## Project Structure

### Important Directories
- `src/Core/` - Core MAUI framework code
- `src/Controls/` - UI controls and components
- `src/Essentials/` - Platform APIs and essentials
- `src/ProfiledAot/` - Scenario code used for internal profile collection purposes. Do not remove it.
- `src/TestUtils/` - Testing utilities and infrastructure
- `docs/` - Development documentation
- `eng/` - Build engineering and tooling
- `.github/` - GitHub workflows and configuration

### Platform-Specific Code Organization
- **Android** specific code is inside folders labeled `Android`
- **iOS** specific code is inside folders labeled `iOS`
- **MacCatalyst** specific code is inside folders named `MacCatalyst`
- **Windows** specific code is inside folders named `Windows`

### Platform-Specific File Extensions

Platform-specific files use naming conventions to control compilation:

**File extension patterns**:
- `.windows.cs` - Windows TFM only
- `.android.cs` - Android TFM only
- `.ios.cs` - iOS and MacCatalyst TFMs (both)
- `.maccatalyst.cs` - MacCatalyst TFM only (does NOT compile for iOS)

Core/Controls use PascalCase (`.Android.cs`, `.iOS.cs`, `.Windows.cs`); Essentials uses lowercase.

**Important**: Both `.ios.cs` and `.maccatalyst.cs` files compile for MacCatalyst. There is no precedence mechanism that excludes one when the other exists.

**Example**: If you have both `CollectionView.ios.cs` and `CollectionView.maccatalyst.cs`, both will compile for MacCatalyst builds. The `.maccatalyst.cs` file won't compile for iOS, but the `.ios.cs` file will compile for both iOS and MacCatalyst.

### Handlers and Mappers

- Built-in controls declare their default handler with the internal `[ElementHandler]` attribute on the control class, not with DI registrations. `ConfigureMauiHandlers`/`AddHandler` are for app and library overrides.
- Controls-layer mapper changes run lazily from the control's `RemapForControls()` and use the internal `*ForControls` mapper helpers, not the public `AppendToMapping`/`ModifyMapping` customization APIs.
- When adding or changing a control's handler, its mapper remaps, or handler resolution, follow [`.github/instructions/handler-registration.instructions.md`](instructions/handler-registration.instructions.md) and [`docs/design/HandlerResolution.md`](../docs/design/HandlerResolution.md).

### Runtimes

- The only supported runtimes are CoreCLR and Native AOT. Mono support was removed in .NET 11;
  .NET 10 was the last release that supported it.
- Do not introduce Mono-specific code, workarounds, build settings or optimizations (for example
  `UseMonoRuntime` conditions or `.aotprofile` profiled AOT). Do not plan or ask about Mono
  scenarios from general background knowledge; check the repository first.
- Remove old Mono workarounds when you touch the code around them. Older servicing branches
  (.NET 10 and earlier) still support Mono, so keep it there.

### Memory Safety and Unsafe Code

- Preserve `MemorySafetyRulesVersion=2`; enable it in new C# projects. Fix diagnostics; don't disable or suppress.
- Prefer safe APIs and minimal contexts (`unsafe (expression)` for values; blocks for void/shared lifetimes); add `// SAFETY:` rationale.
- Classify interop declarations `safe`/`unsafe`; document caller obligations in `<safety>`. A member modifier doesn't make its body unsafe.
- Validate affected TFMs and source generators; see [full guidance](instructions/memory-safety.instructions.md).

### Sample Projects

- `src/Controls/samples/Controls.Sample` - Full gallery sample with all controls and features
- `src/Controls/samples/Controls.Sample.Sandbox` - Empty project for testing/reproduction (`Maui.Controls.Sample.Sandbox.csproj`)
- `src/Essentials/samples/Samples` (`Essentials.Sample.csproj`) - Essentials API demonstrations (non-UI MAUI APIs)
- `src/BlazorWebView/samples/` - BlazorWebView sample applications

## Development Workflow

### Testing

Major test projects:
- **Core**: `src/Core/tests/UnitTests/Core.UnitTests.csproj`
- **Essentials**: `src/Essentials/test/UnitTests/Essentials.UnitTests.csproj`
- **Controls**: `src/Controls/tests/Core.UnitTests/Controls.Core.UnitTests.csproj`
- **XAML**: `src/Controls/tests/Xaml.UnitTests/Controls.Xaml.UnitTests.csproj`

Find all tests: `find . -name "*.UnitTests.csproj"`

#### Runtime async and GC/leak tests

Runtime async is enabled for the current .NET TFM in `Directory.Build.targets`.
An async test frame can retain its target through a continuation after an
`await`; a `{ }` scope or assigning a local to `null` does not reliably remove
all such roots. A live `WeakReference` alone is not proof of a product leak.

- Create the target in a separate synchronous `[MethodImpl(MethodImplOptions.NoInlining)]`
  helper returning only weak references. If setup must await, isolate it in a
  helper that completes before collection; do not keep the target in the async
  method performing the leak assertions.
- Call `GC.KeepAlive` on intended long-lived sources/owners **after** the leak
  assertions (e.g. commands, shared collections, or the containing window).
  Otherwise, collecting the source can make a real leak test pass incorrectly.
  Do not keep the target itself alive.
- Pass mutable structs by `ref` when a setup helper must modify the caller's
  instance. Assert setup/removal actually occurred; mutating a copy can produce
  a vacuous passing test.
- Validate with runtime async enabled in both Debug and Release. An opt-out is
  a diagnostic comparison, not a fix or proof that production code cannot leak.
  Do not mask failures with longer delays or more GC retries.
- Verify the test catches the real retention path (e.g. fails without the
  product fix or with a deliberately retained reference). For unexplained
  failures, inspect GC roots to distinguish test-frame roots from product roots.

Examples: [WeakEventProxyTests](../src/Controls/tests/Core.UnitTests/WeakEventProxyTests.cs),
[SetterSpecificityListTests](../src/Controls/tests/Core.UnitTests/SetterSpecificityListTests.cs),
and [NavigationUnitTest](../src/Controls/tests/Core.UnitTests/NavigationUnitTest.cs).

### CI Pipelines (Azure DevOps)

When referencing or triggering CI pipelines, use these current pipeline names:

| Pipeline | Name | Purpose |
|----------|------|---------|
| Overall CI | `maui-pr` | Full PR validation build |
| Device Tests | `maui-pr-devicetests` | Device tests run directly with `dotnet test` on pipeline agents |
| UI Tests | `maui-pr-uitests` | Appium-based UI tests |

**⚠️ Old pipeline names** (e.g., `MAUI-UITests-public`, `MAUI-public`) are **outdated** and should NOT be used. Always use the names above.

### Investigating CI Failures

For other CI investigations or merge-readiness assessments, **always use the
`azdo-build-investigator` skill**. It reads AzDO build evidence directly and applies
MAUI-specific corrections (correct pipeline names, direct `dotnet test` results, binlog guidance).
The `ci-analysis` skill is not available in this repository.

As of November 28, 2026, MAUI no longer runs tests on Helix or with XHarness: unit
and device tests run directly with `dotnet test` in Azure DevOps jobs and publish
TRX results there.
For historical builds from before that date, use the Helix log readers described
in `.github/skills/run-helix-tests/SKILL.md`, not the unavailable
`helix-investigation` skill.

Do NOT rely solely on `gh pr checks` pass/fail counts.

**When to use it:**
- "How does CI look?" / "Is CI green?" / "Can we merge?"
- "What's failing?" / "Are these known failures?"
- "Is this PR safe to merge?" / "Any CI concerns?"
- After any PR push to verify the build

**Verifying specific tests:** When asked "did test X pass?" or "did the new test run?", query the **actual AzDO test results** — do NOT infer whether a test ran by inspecting code attributes. Class-level traits, base class categories, and assembly-level attributes can all cause a test to run even when the method itself has no visible category. Check the evidence, not the code.

**Anti-pattern:** Writing ad-hoc scripts to parse AzDO build timelines. Follow the data sources, test-count deduplication and baseline comparison in `.github/docs/maui-ci-facts.md`.

### Gradle / Maven Dependency Failures (CFSClean)

The official CI build uses CFSClean network isolation which blocks `repo.maven.apache.org`. All Gradle/Maven dependencies resolve through the `dotnet-public-maven` Azure Artifacts feed.

**If CI fails with Gradle 401 errors** like `"No local versions of package"` or `"Please provide authentication to save package from upstream"`, it means a Maven package hasn't been ingested into the feed yet. **Fix:** run `./eng/ingest-maven-deps.sh` locally to pre-populate the feed. See `src/Core/AndroidNative/settings.gradle` for details.

**Gradle is pinned to 8.x** (`gradle-wrapper.properties`). Gradle 9.x needs an Android workload that includes `dotnet/android#10738`; verify before upgrading.

### Code Formatting

Always format code before committing:

```bash
dotnet format Microsoft.Maui.sln --no-restore --exclude Templates/src --exclude-diagnostics CA1822
```

## Contribution Guidelines

### Handling Existing PRs for Assigned Issues

**🚨 CRITICAL REQUIREMENT: Always develop your own solution first, then compare with existing PRs.**

1. **Develop your own solution first** - Analyze the issue independently and design your approach without looking at existing PRs
2. **Search for existing PRs** - After developing your solution, search for open PRs addressing the same issue
3. **Compare and evaluate** - Examine existing PR approaches and decide which solution better addresses the issue
4. **Document your decision** - In your PR description, compare your solution to existing PRs and explain why you chose your approach, including concerns with alternatives
5. **Improve either solution** - Whether using your solution or an existing one, enhance with better tests, code quality, error handling, or documentation

### Auto-Generated Files (Never Commit)

These files are auto-generated and must NOT be committed:
- `cgmanifest.json` - Generated during CI builds
- `templatestrings.json` - Auto-generated localization

**For AI agents:** Always reset changes to these files before committing.

### PublicAPI.Unshipped.txt File Management

When working with public API changes:
- **Never disable analyzers** to bypass PublicAPI.Unshipped.txt issues
- **Always add correct API entries** to PublicAPI.Unshipped.txt files
- **Use `dotnet format analyzers`** if having trouble
- **If files are incorrect**: Revert all changes, then add only the necessary new API entries

### Trimming and Native AOT Warnings (IL2XXX / IL3XXX)

MAUI libraries must work in apps published with trimming or Native AOT. `IL2XXX` and `IL3XXX` warnings flag code that may fail at runtime; suppressing them only hides the risk.

- Suppression is almost always wrong. Never suppress these warnings or disable analyzers without explicit, informed developer guidance. Document why the specific code is safe in a `Justification`.
- First seek a trim/AOT-safe approach, and propose it even if suppression is approved. Prefer analyzable code (generics, direct references, source generators), correct annotations, or feature switches; use `[RequiresUnreferencedCode]` / `[RequiresDynamicCode]` when appropriate.
- If no safe approach works, explain the warning and alternatives, then let the developer decide. Do not suppress as a workaround.

### Branching
- Follow the configured roles in `eng/release-rollover.json` and `docs/ReleaseBranchWorkflow.md`, not the highest retained `netN.0` name.
- Open .NET 11 fix PRs against literal `net11` for review. After approval, a maintainer manually retargets the PR to the active candidate branch (`candidate/<band>-srN`) and merges it directly there; there are no inflight lanes. Do not merge individual fixes directly into `net11`.
- Agents must not automatically retarget or merge fix PRs. Required CI validates the final inflight base.
- `main` is the next-major feature/API branch for the configured .NET 12 transition. Historical servicing and explicitly coordinated release work retain their own targets.
- `net11` receives selected contents through the separate candidate integration before a release cut.

### Git Workflow (Copilot CLI Rules)

**🚨 CRITICAL Git Rules for Copilot CLI:**

1. **NEVER commit directly to `main`** - Always create a feature branch for your work. Direct commits to `main` are strictly prohibited.

2. **When amending an existing PR, work on the PR's branch directly** - Do NOT create a separate branch off a PR branch. The PR branch already IS a feature branch. Creating a new branch off it means CI won't run on the original PR, defeating the purpose. Use `gh pr checkout` to switch to the PR branch, make your changes, commit, **then** ask before pushing so the user can review locally first.

3. **Do NOT rebase, squash, or force-push** unless explicitly requested by the user. These operations rewrite git history and can cause problems for other contributors. Default behavior should be regular commits and pushes.

**Safe Git Workflow:**
```bash
# Create a feature branch (NEVER work directly on main)
git checkout -b feature/issue-12345

# Make commits normally
git add .
git commit -m "Fix: Description of the change"

# Push to remote (for new branches)
git push -u origin feature/issue-12345

# For subsequent pushes on the same branch
git push
```

**When asked to update an existing PR:**
```bash
# Check out the PR branch directly (do NOT create a new branch off it)
gh pr checkout 12345

# Make fixes and commit to the PR branch
git add .
git commit -m "Fix: Description of the change"
```
1. **STOP and ask the user** before pushing: "Changes are committed locally. Would you like me to push these changes to the PR?"
2. Exception: If the user's instructions explicitly include pushing (for example "push and open a PR"), proceed without asking; this overrides every ask-before-pushing rule in this section.

**Stacked branches:** before debugging a failure on a branch stacked on another PR, merge the latest base branch. The fix may already be there; do not re-fix it independently.

**PR assessment:** after pushing new commits, refresh the Agent assessment's `Assessed revision` to the new head SHA (and reassess) rather than leaving a stale revision.

### Agent tool tips

- Verify a path exists (glob) before `view`ing it; don't guess paths from other docs. CI facts live in `.github/docs/maui-ci-facts.md`.
- The default grep/ripgrep engine has no look-around; avoid `(?=`/`(?<=` or pass `-P`.
- `write_agent`/`read_agent` work only with background agents; sync task results are final.
- Respect tool limits: `read_bash` waits at most 600 seconds; stop processes with
  `kill <numeric PID>`, never `pkill`/`killall`; the local session store uses SQLite syntax.
- A shell tool can report success while its command exits nonzero. Check the exit code.
- If a command or dependency is missing, probe once and change strategy; do not retry it.

### Evidence before claims

- Mark each non-trivial claim as **verified**, citing the command, test or link, or as a **hypothesis**.
- "No behaviour change", "safe", "stuck" and "cannot pass" need a concrete check. If you cannot check, say so.
- A clean diff, a quiet session or repeated idle notifications do not prove a stall. Check recent
  activity and child sessions first. Ignore repeated idle notifications that contain nothing new.
- Reproduce the behaviour before criticising code or a test, and verify a result where the user
  will see it, against every stated requirement.

### Performance measurements

- Before an A/B comparison, record the experiment contract: baseline and candidate commits, build
  configuration and arguments, SDK, workload, device serial and host load. Build the baseline from
  the baseline commit.
- Unless the user names another baseline, compare the change against current `main`. "Against the
  previous version" means the previous released version, built from its release branch, not an
  older `main` commit.
- Compare builds that use the same code-generation mode, and record the mode in the contract.
  Startup profiles (`.mibc`) are recorded from existing code, so they do not cover methods a change
  adds; with partial ReadyToRun the candidate JIT-compiles those methods while the baseline does not.
  Use the first of these modes that is possible, for both builds:
  1. Matched profiles (preferred): record a startup profile on each build and build each with its
     own profile. By default, profile the startup of the app being benchmarked, usually the
     `dotnet new maui --sample-content` app.
  2. Full ReadyToRun: every method precompiled.
  3. JIT only (last resort): `PublishReadyToRun=false`; framework libraries keep their prebuilt
     ReadyToRun code. We do not ship or optimise for this mode, so state it next to the results.

  Do not compare partial ReadyToRun builds that share a profile recorded before the change.
- Compare only runs whose contracts match; otherwise rerun. Measure the population or time window
  the user requested, and ask before substituting another.
- Tie each optimisation to the trace frame or metric that motivated it. Keep the host otherwise
  idle, discard interrupted runs, and report inconclusive results as inconclusive.
- On Android, select the device in every layer (`adb -s <serial>` and MSBuild `-p:Device=<serial>`, which sets `AdbTarget`;
  `ADB_TARGET` alone is not enough), then verify which device ran.
- Check free disk and emulator storage before long builds, traces or installs. Delete only outputs you created.
- For allocation work, read [docs/design/MeasuringAllocations.md](../docs/design/MeasuringAllocations.md)
  (trace pitfalls, regression tests) and the `allocations`, `controls-core-performance`,
  `performance-hotpaths`, `android` and `sourcegen-performance` instructions.

### Delegation

- Quote the user's requirements and exclusions word for word in delegated prompts, and pass on
  known failing-test names.
- Before publishing a child's work, compare its diff with those exclusions and with sibling PRs.

### Documentation
- Update XML documentation for public APIs
- Follow existing code documentation patterns
- Update relevant docs in `docs/` folder when needed

### Code Comments
- **Do NOT emit "fake region" banner/separator comments** — e.g. lines like
  `// -----------------------------`, or a three-line block of dashes wrapping a section
  label (`// ----` / `// Helpers` / `// ----`). These are `#region`/`#endregion` in disguise,
  add noise, and are not wanted. Let the code structure speak for itself; use a plain one-line
  `//` comment only where a specific piece of logic genuinely needs clarification.
- Prefer XML doc comments (`///`) for public/internal members over banner comments.

### Opening PRs

All PRs are required to have this at the top of the description:

```
<!-- Please let the below note in for people that find this PR -->
> [!NOTE]
> Are you waiting for the changes in this PR to be merged?
> It would be very helpful if you could [test the resulting artifacts](https://github.com/dotnet/maui/wiki/Testing-PR-Builds) from this PR and let us know in a comment if this change resolves your issue. Thank you!
```

Always put that at the top, without the block quotes. Without it, users will NOT be able to try the PR and your work will have been in vain!

#### Before / after visual comparison (required)

Every PR description must fill in the template's **Before / After Visual Comparison**
section. PRs without it will not be accepted. It proves the change was validated by
running it, not only generated and pushed.

- Reproduce the issue on a simulator, emulator or device **before** changing code, and
  record it. Record the same steps again **after** the fix on the same target.
- Prefer videos; use screenshots only when a video is not possible. Include a row per
  platform changed or tested.
- Never fabricate, reuse or describe media you did not capture. If you cannot run the
  affected platform, state that explicitly, ask a human to supply the comparison, and
  keep the PR in draft until it is present.
- There are no exceptions and "N/A" is not accepted. For a change without UI, capture
  the observable before and after behavior (app, terminal, build or test output).



## Custom Agents and Skills

The repository includes specialized custom agents and reusable skills for specific tasks.

### Skills vs Agents

| Aspect | Skills | Agents |
|--------|--------|--------|
| **Invoke** | `/skill-name` or direct request | Delegate to agent |
| **Output** | Analysis, recommendations | Actions, changes applied |
| **Interaction** | Interactive discussion | Autonomous workflow |
| **Example** | `/learn-from-pr` → recommendations | learn-from-pr agent → applies changes |

### Available Custom Agents

1. **write-tests-agent** - Agent for writing tests. Determines test type (UI vs XAML) and invokes the appropriate skill (`write-ui-tests`, `write-xaml-tests`)
   - **Use when**: Creating new tests for issues or PRs
   - **Capabilities**: Test type determination (UI and XAML), skill invocation, test verification
   - **Trigger phrases**: "write tests for #XXXXX", "create tests", "add test coverage"

2. **sandbox-agent** - Specialized agent for working with the Sandbox app for testing, validation, and experimentation
   - **Use when**: User wants to manually test PR functionality or reproduce issues
   - **Capabilities**: Sandbox app setup, Appium-based manual testing, PR functional validation
   - **Trigger phrases**: "test this PR", "validate PR #XXXXX in Sandbox", "reproduce issue #XXXXX", "try out in Sandbox"
   - **Do NOT use for**: Code review (use pr-review skill), writing automated tests (use write-tests-agent)

3. **learn-from-pr** - Extracts lessons from PRs and applies improvements to the repository
   - **Use when**: After complex PR, want to improve instruction files/skills based on lessons learned
   - **Capabilities**: Analyzes PR, identifies failure modes, applies improvements to instruction files, skills, code comments
   - **Trigger phrases**: "learn from PR #XXXXX and apply improvements", "improve repo based on what we learned", "update skills based on PR"
   - **Output**: Applied changes to instruction files, skills, architecture docs, code comments
   - **Do NOT use for**: Analysis only without applying changes → Use `/learn-from-pr` skill instead

4. **release-readiness-agent** - Assesses ship-readiness for a .NET MAUI release branch — both **SR** (`release/*-srN`) and **Preview** (`release/*-previewN`)
   - **Use when**: A release (SR or Preview) is approaching ship date and you need a synthesized verdict with WorkIQ/MCP enrichment on top of the deterministic report — **or** for a portfolio question across all active releases ("status on releases", "what needs attention across releases") where the user may not know which releases exist
   - **Capabilities**: Resolves the branch (SR or Preview) from natural language, picks the right script (`Get-ReleaseReadiness.ps1` for SR, `Get-PreviewReadiness.ps1` for Preview), enriches `rejected-from-sr` candidates with WorkIQ context (SR lane), patches `UNKNOWN` ship-check rows via MCP (`maestro_default_channels`, `maestro_builds`), presents an overall verdict
   - **Trigger phrases**: "is SR7 ready to ship", "release readiness for release/10.0.1xx-sr7", "survey the SR8 branch", "how does net11 preview6 look", "is preview6 ready to cut", "release readiness for release/11.0.1xx-preview6" — **plus portfolio / cross-release questions with no specific release named**: "give me a status on releases", "release status overview", "what's the status across all releases", "what needs attention across releases", "what's next for MAUI releases"
   - **Output**: Verdict (Ready / Conditionally Ready / Not Ready) + per-candidate classification (SR) or per-section table (Preview) + actionable next steps
   - **Do NOT use for**: Programmatic / scripted consumers that just need the raw JSON — use the `release-readiness` skill directly. Reviewing a single PR (use **pr-review**). Running tests manually (use **sandbox-agent**).

### Reusable Skills

Skills are modular capabilities that can be invoked directly or used by agents. Located in `.github/skills/`:

#### User-Facing Skills

1. **pr-review** (`.github/skills/pr-review/SKILL.md`)
   - **Purpose**: End-to-end PR review orchestrator — 3 phases: pr-preflight, try-fix, pr-report. Gate runs separately before this skill via Review-PR.ps1.
   - **Trigger phrases**: "review PR #XXXXX", "work on PR #XXXXX", "fix issue #XXXXX", "continue PR #XXXXX"
   - **Capabilities**: Multi-model fix exploration, alternative comparison, PR review recommendation
   - **Do NOT use for**: Just running tests manually → Use `sandbox-agent`
   - **Phase instructions** (in `.github/pr-review/`):
     - `pr-preflight.md` — Context gathering from issue/PR
     - `pr-report.md` — Final recommendation
   - **Phase skill**: `try-fix` — Multi-model fix exploration
   - **Note**: Gate (test verification) runs as a script step in `Review-PR.ps1` before this skill is invoked. Gate result is passed in the prompt.

2. **issue-triage** (`.github/skills/issue-triage/SKILL.md`)
   - **Purpose**: Query and triage open issues that need milestones, labels, or investigation
   - **Trigger phrases**: "find issues to triage", "show me old Android issues", "what issues need attention"
   - **Scripts**: `init-triage-session.ps1`, `query-issues.ps1`, `record-triage.ps1`

3. **find-reviewable-pr** (`.github/skills/find-reviewable-pr/SKILL.md`)
   - **Purpose**: Finds open PRs in dotnet/maui and dotnet/docs-maui that need review
   - **Trigger phrases**: "find PRs to review", "show milestoned PRs", "find partner PRs"
   - **Scripts**: `query-reviewable-prs.ps1`
   - **Categories**: P/0, milestoned, partner, community, recent, docs-maui

4. **pr-finalize** (`.github/skills/pr-finalize/SKILL.md`)
   - **Purpose**: Verifies PR title and description match actual implementation, AND performs code review for best practices before merge.
   - **Trigger phrases**: "finalize PR #XXXXX", "check PR description for #XXXXX", "review commit message"
   - **Used by**: Before merging any PR, when description may be stale
   - **Note**: Does NOT require agent involvement or session markdown - works on any PR
   - **🚨 CRITICAL**: NEVER use `--approve` or `--request-changes` - only post comments. Approval is a human decision.

5. **code-review** (`.github/skills/code-review/SKILL.md`)
   - **Purpose**: Reviews PR code changes for correctness, safety, and consistency with MAUI conventions. Walks through a MAUI-specific checklist covering handler lifecycle, platform code, safe area, threading, public API, and test patterns.
   - **Trigger phrases**: "review code for PR #XXXXX", "code review PR #XXXXX", "review this PR's code"
   - **Note**: Standalone skill — uses independence-first assessment (reads code before PR description to avoid anchoring bias). Can be used by any agent or invoked directly.
   - **🚨 CRITICAL**: NEVER use `--approve` or `--request-changes` — only post comments. Approval is a human decision.

6. **learn-from-pr** (`.github/skills/learn-from-pr/SKILL.md`)
   - **Purpose**: Analyzes completed PR to identify repository improvements (analysis only, no changes applied)
   - **Trigger phrases**: "what can we learn from PR #XXXXX?", "how can we improve agents based on PR #XXXXX?"
   - **Used by**: After complex PRs, when agent struggled to find solution
   - **Output**: Prioritized recommendations for instruction files, skills, code comments
   - **Note**: For applying changes automatically, use the learn-from-pr agent instead

7. **write-ui-tests** (`.github/skills/write-ui-tests/SKILL.md`)
   - **Purpose**: Creates UI tests for GitHub issues and verifies they reproduce the bug
   - **Trigger phrases**: "write UI tests for #XXXXX", "create UI test for issue", "add UI test coverage"
   - **Output**: Test files that fail without fix, pass with fix

8. **write-xaml-tests** (`.github/skills/write-xaml-tests/SKILL.md`)
   - **Purpose**: Creates XAML unit tests for XAML parsing, compilation, and source generation
   - **Trigger phrases**: "write XAML tests for #XXXXX", "test XAML source generation", "reproduce XAML parsing bug"
   - **Output**: Test files for Controls.Xaml.UnitTests

9. **verify-tests-fail-without-fix** (`.github/skills/verify-tests-fail-without-fix/SKILL.md`)
   - **Purpose**: Verifies tests catch the bug before fix and pass with fix. Auto-detects test type (UI, device, unit, XAML) and dispatches to the appropriate runner.
   - **Two modes**: Verify failure only (test creation) or full verification (test + fix)
   - **Used by**: After creating tests, before considering PR complete

10. **run-integration-tests** (`.github/skills/run-integration-tests/SKILL.md`)
   - **Purpose**: Build, pack, and run .NET MAUI integration tests locally
   - **Trigger phrases**: "run integration tests", "test templates locally", "run macOSTemplates tests", "run RunOniOS tests"
   - **Categories**: Build, WindowsTemplates, macOSTemplates, Blazor, MultiProject, Samples, AOT, RunOnAndroid, RunOniOS
   - **Note**: **ALWAYS use this skill** instead of manual `dotnet test` commands for integration tests

11. **dependency-flow** (`.github/skills/dependency-flow/SKILL.md`)
    - **Purpose**: MAUI-specific dependency flow rules, channel conventions, and feed lookup workflows
    - **Trigger phrases**: "feeds for .NET MAUI X.Y.Z", "where is MAUI build", "promote build to public feed", "what channels is MAUI on", "subscription health for MAUI"
    - **Wraps**: `maestro-cli` skill (from `dotnet-codeflow@dotnet-arcade-skills` plugin) and maestro MCP tools
    - **Note**: Provides MAUI-specific guardrails on top of core Maestro/darc operations — channel naming, safety deny-list, input validation, and prompt injection defense

12. **release-readiness** (`.github/skills/release-readiness/SKILL.md`)
    - **Purpose**: Deterministic ship-readiness engine for .NET MAUI release branches — both **SR** (`release/*-srN`) and **Preview** (`release/*-previewN`). Surveys CI, computes what's actually shipping, classifies open regressions, identifies port candidates and rejected backports
    - **Trigger phrases**: "release readiness for SRN", "is SR7 ready to ship", "survey the SR branch", "release readiness for preview6", "how does preview6 look (deterministic)", "status across all releases" (reads the live `[Release Readiness]` tracker issues by body marker — no survey re-run needed)
    - **Scripts**: `Get-ReleaseReadiness.ps1` (SR lane), `Get-PreviewReadiness.ps1` (Preview lane), `Find-ReleaseReadinessTrackers.ps1` (tracker discovery)
    - **Output**: JSON + Markdown report, list of source PRs, classification of regression issues (in-sr-active, rejected-from-sr, no-fix-yet, etc.)
    - **Note**: Deterministic and reproducible — no MCP, no LLM judgment. Use **this skill directly** when you need raw output for a script, dashboard, cron job, or programmatic consumer. For natural-language verdict synthesis with WorkIQ enrichment, use the **`release-readiness-agent`** instead.

#### Internal Skills (Used by Agents)

13. **try-fix** (`.github/skills/try-fix/SKILL.md`)
   - **Purpose**: Proposes ONE independent fix approach, applies it, tests, records result with failure analysis, then reverts
   - **Used by**: pr-review skill (try-fix phase); rarely invoked directly

### Using Custom Agents

**Delegation Policy**: When user request matches agent trigger phrases, **ALWAYS delegate to the appropriate agent immediately**. Do not ask for permission or explain alternatives unless the request is ambiguous.

**Examples of correct delegation**:
- User: "Review PR #12345" → Immediately invoke the **pr-review** skill
- User: "Test this PR" → Immediately invoke **sandbox-agent**
- User: "Fix issue #67890" (no PR exists) → Suggest using `/delegate` command
- User: "Write tests for issue #12345" → Immediately invoke **write-tests-agent**
- User: "Is SR7 ready to ship?" → Immediately invoke **release-readiness-agent**
- User: "How does net11 preview6 look?" → Immediately invoke **release-readiness-agent**
- User: "Give me a status on releases / what needs attention across releases?" → Immediately invoke **release-readiness-agent** (portfolio mode — it enumerates active releases by reading the `[Release Readiness]` tracker issues; don't ask "which release?")
- User: "Give me the raw release-readiness JSON for SR8" → Use the **release-readiness** skill directly (no enrichment needed)

**When NOT to delegate**:
- User asks "What does PR #12345 do?" → Informational query, handle yourself
- User asks "How do I test PRs?" → Documentation query, handle yourself
- User has follow-up questions after agent completes → Continue the conversation yourself