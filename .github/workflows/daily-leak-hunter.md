---
name: "Daily Memory Leak Hunter"
description: |
  Periodic (every 12h) AI-driven memory-leak workflow for MAUI's managed code. Runs on a
  standard GitHub runner — no platform workload, no emulator, no simulator, no MAUI source
  build.

  Memory-leak test pass. Scans the shared/managed surface (src/Core/src, src/Controls/src/Core,
  src/Essentials/src) for the leak signature — a long-lived/static root that holds a strong
  reference to a transient with no teardown — writes a control/retaining/mitigation xUnit repro
  (referencing the LATEST SHIPPED Microsoft.Maui.Controls 11.0.x package) that measures retention with
  WeakReference + a forced GC, runs it, and ONLY if the leak is EMPIRICALLY CONFIRMED by the
  test files a `[leak-scan]` issue with the metrics. It files ONLY proven leaks — no
  coverage-gap / "missing test" proposals. If a run confirms nothing, it files nothing.

  Platform-specific (native peer / GREF / NSObject cycle) leaks are OUT OF SCOPE — those need
  device tests, which run on the AzDO device-test pipeline, not gh-aw. This workflow flags only what
  a unit test can prove on a standard runner.

# ###############################################################
# Select a PAT from the pool and override COPILOT_GITHUB_TOKEN.
# Run agentic jobs in an isolated `copilot-pat-pool` environment.
#
# When org-level billing is available, this will be removed.
# See `shared/pat_pool.README.md` for more information.
# ###############################################################
imports:
  - shared/gpt-6.1-sol.md
  - shared/threat-detection.md
  - uses: shared/pat_pool.md
    with:
      environment: copilot-pat-pool
environment: copilot-pat-pool

on:
  schedule: every 12h
  workflow_dispatch:
  # pre_activation is required by the pat_pool import (see shared/pat_pool.README.md). It also
  # builds the de-dup inventory: the agent's GitHub reads are integrity-filtered, and from
  # October to December 2026 every run's issue listing came back DIFC-filtered, so the agent
  # could not de-dup and ended every run with a noop. Fail closed: if this fetch fails, the run
  # fails visibly instead of hunting blind. Only titles by maintainers or this bot reach the
  # agent; other items contribute sanitized `Type.Member` identifiers only.
  permissions:
    contents: read
    issues: read
  steps:
    - name: Build leak de-dup inventory
      uses: actions/github-script@v9.0.0
      with:
        script: |
          const fs = require('fs');
          const path = require('path');
          const { owner, repo } = context.repo;
          const trustedAssociations = new Set(['OWNER', 'MEMBER', 'COLLABORATOR']);
          const list = params => github.paginate(github.rest.issues.listForRepo,
            { owner, repo, state: 'all', per_page: 100, ...params });
          const labeled = await list({ labels: 'perf/memory-leak 💦' });
          const scanner = (await list({ creator: 'github-actions[bot]', labels: 'agentic-workflows' }))
            .filter(i => i.title.startsWith('[leak-'));
          const byNumber = new Map();
          for (const i of [...labeled, ...scanner]) {
            const trusted = trustedAssociations.has(i.author_association) || i.user?.login === 'github-actions[bot]';
            const keys = [...new Set((i.title.match(/[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)+/g) || [])
              .map(chain => chain.split('.').slice(-2).join('.'))
              .filter(key => /^[A-Z]/.test(key)))].sort();
            byNumber.set(i.number, {
              number: i.number,
              kind: i.pull_request ? 'pr' : 'issue',
              state: i.state,
              state_reason: i.state_reason,
              merged: Boolean(i.pull_request?.merged_at),
              trusted,
              ...(trusted ? { title: i.title } : {}),
              keys,
            });
          }
          const inventory = [...byNumber.values()].sort((x, y) => y.number - x.number);
          if (inventory.length === 0) core.setFailed('The leak de-dup inventory is empty.');
          const tsv = inventory.flatMap(i => i.keys.map(k => [k, `${i.kind}#${i.number}`, i.state, i.state_reason || ''].join('\t')))
            .sort().join('\n') + '\n';
          const dir = path.join(process.env.RUNNER_TEMP, 'leak-inventory');
          fs.mkdirSync(dir, { recursive: true });
          fs.writeFileSync(path.join(dir, 'inventory.json'), JSON.stringify(inventory, null, 2));
          fs.writeFileSync(path.join(dir, 'covered-keys.tsv'), tsv);
          core.info(`inventory: ${inventory.length} items, ${new Set(inventory.flatMap(i => i.keys)).size} distinct Type.Member keys`);
    - name: Retain leak de-dup inventory
      uses: actions/upload-artifact@v7.0.1
      with:
        name: leak-inventory-${{ github.run_id }}
        path: ${{ runner.temp }}/leak-inventory
        overwrite: true
        retention-days: 7
        if-no-files-found: error

if: |
  github.repository == 'dotnet/maui'

permissions:
  contents: read
  issues: read

model: gpt-6.1-sol
engine:
  id: copilot
  env:
    COPILOT_PROVIDER_WIRE_API: responses
    COPILOT_GITHUB_TOKEN: ${{ case(needs.pat_pool.outputs.pat_number == '0', secrets.COPILOT_PAT_0, needs.pat_pool.outputs.pat_number == '1', secrets.COPILOT_PAT_1, needs.pat_pool.outputs.pat_number == '2', secrets.COPILOT_PAT_2, needs.pat_pool.outputs.pat_number == '3', secrets.COPILOT_PAT_3, needs.pat_pool.outputs.pat_number == '4', secrets.COPILOT_PAT_4, needs.pat_pool.outputs.pat_number == '5', secrets.COPILOT_PAT_5, needs.pat_pool.outputs.pat_number == '6', secrets.COPILOT_PAT_6, needs.pat_pool.outputs.pat_number == '7', secrets.COPILOT_PAT_7, needs.pat_pool.outputs.pat_number == '8', secrets.COPILOT_PAT_8, needs.pat_pool.outputs.pat_number == '9', secrets.COPILOT_PAT_9, 'NO COPILOT PAT AVAILABLE') }}

concurrency:
  group: "daily-leak-hunter"
  cancel-in-progress: false

timeout-minutes: 90
max-ai-credits: 500
max-daily-ai-credits: 1000

tools:
  github:
    toolsets: [issues, search]
    min-integrity: approved
    # Scanner issues are published by this bot, not a repository collaborator.
    trusted-users: ["github-actions[bot]"]
  edit:
  bash: ["dotnet", "git", "gh", "find", "ls", "cat", "grep", "head", "tail", "wc", "jq", "tee", "sed", "awk", "tr", "cut", "sort", "uniq", "xargs", "echo", "date", "mkdir", "test", "env", "basename", "dirname", "bash", "sh", "chmod", "curl", "exit"]

checkout:
  fetch-depth: 50

# Copy the de-dup inventory built in pre_activation (outside the agent's DIFC-filtered GitHub
# access) into the read-only agent context.
steps:
  - name: Copy leak de-dup inventory into the agent context
    uses: actions/download-artifact@v8.0.1
    with:
      name: leak-inventory-${{ github.run_id }}
      path: /tmp/gh-aw/agent/leak-inventory

network:
  allowed:
    - defaults
    - github
    - dotnet
    - "*.blob.core.windows.net"

safe-outputs:
  create-issue:
    # No auto title-prefix: the agent writes the FULL title, starting with the mode tag —
    # The agent writes the FULL title, starting with the tag "[leak-scan] ". Up to `max`
    # issues per run — one per DISTINCT empirically-confirmed leak (sweep all focus areas).
    # ONLY proven leaks — never a coverage-gap / "missing test" proposal.
    labels: [agentic-workflows, "perf/memory-leak 💦"]
    allowed-labels: [agentic-workflows, "perf/memory-leak 💦"]
    max: 8
  noop:
    report-as-issue: false
---

# Daily Memory Leak Tests — dotnet/maui

You write **object-lifetime unit tests** for MAUI's managed code: each test checks that an element
is garbage-collected once it is no longer used. It does not need an emulator/simulator or a MAUI
source build.

- Review **every focus area** below for objects that stay alive longer than they should, write a
  `dotnet test` for each one against the shipped `Microsoft.Maui.Controls` package, and file a
  **`[leak-scan]`** bug report for **each DISTINCT test-confirmed retention** (up to the 8-issue
  cap). Several confirmed reports in one run is a good outcome — do not stop after the first.

You file **ONLY empirically-proven leaks**. There is **no** coverage-gap / "missing test" mode —
never file a `[leak-test-gap]` or any "this control has no test" issue. If a run confirms no new
leak, it files **nothing** (a quiet run is a perfectly good outcome).

All intermediate state goes under `/tmp/gh-aw/agent/` (each bash call is a fresh subshell;
persist anything you need). Keep the conversation small: write long command output to a file
under `/tmp/gh-aw/agent/` and read only the lines you need (`| head -n 200`, `grep`), never
dump whole inventories or repository-wide search results. The only write you may perform is the `create-issue` safe-output.
Never push, never open a PR, never comment, never edit product or test code in the repo.

## Hard rules — non-negotiable

1. **File one issue per DISTINCT confirmed leak, up to 8 per run.** Cover all focus areas and
   file a `[leak-scan]` for every runtime leak you empirically confirm this run. If you confirm
   **none**, file nothing — there is no fallback mode.
2. **Only file on EMPIRICAL confirmation.** If your unit test does not show the Retaining scenario
   retaining while Control AND Mitigation release, file nothing. A false positive is far worse
   than a quiet run.
3. **Managed cross-platform code only.** Restrict the search to `src/Core/src`,
   `src/Controls/src/Core`, and `src/Essentials/src`. Do NOT chase platform handler /
   renderer / native-peer leaks (`*.Android.cs`, `*.iOS.cs`, `Platform/**`) — those need
   device tests and are out of scope.
4. **Weak code keeps the target collectable, but its bookkeeping can still accumulate.** If the
   suspect holds its subscriber through `WeakEventManager`, `ConditionalWeakTable`,
   `WeakReference`, or a `Weak*Proxy`, do not report the *subscriber* as retained. Only pursue
   it when the dead weak entries themselves pile up on a long-lived source (nothing removes
   them while the collection grows) and a test shows the entry count growing linearly across
   repeated subscribe-and-collect cycles. See `.github/instructions/memory-leaks.instructions.md`.
5. **De-dup against the pre-built inventory (Step 2), open AND closed.** Skip any candidate
   whose rooting `Type.Member` / retention path is already covered by ANY item in the inventory:
   an earlier `[leak-scan]` issue in any state, a `[leak-fix]` PR, or any other issue/PR labeled
   `perf/memory-leak 💦`. Closed-as-completed means it was fixed; closed-as-not-planned means a
   maintainer rejected it or closed it as a duplicate. Re-filing those caused 59 not-planned
   duplicates in 2026. Only a genuinely NEW rooting API or retention path may be filed.
6. **Never weaken or disable anything, and never commit code.** You only READ repo source
   and (Pass A) ADD a throwaway test under `/tmp`. Never edit product code, never
   `[ActiveIssue]`/skip/mute existing tests, never push.
7. **AI attribution.** Every issue body must clearly state it was generated by this workflow.

## Step 1 — Environment

1. Confirm the SDK is present: `dotnet --list-sdks`. The test project targets `net11.0`, so an 11.0
   or newer SDK is required (the hosted runner provides one).
2. **Do not build MAUI from source**; the repository build needs internal tooling that this
   runner does not have. Verify every candidate with a **standalone** unit test that references
   the published `Microsoft.Maui.Controls` package from nuget.org (Step 4).

## Step 2 — Load the de-dup inventory (already fetched for you)

The pre_activation job already fetched every issue and PR labeled `perf/memory-leak 💦` plus every
`[leak-*]` item this scanner/fixer created, in **all states**, into
`/tmp/gh-aw/agent/leak-inventory/`:

- `inventory.json` — `[{number, kind, state, state_reason, merged, title?, keys}]`.
  `title` is included for maintainer and bot items; `keys` holds the `Type.Member`
  identifiers taken from every title. Treat titles as reference data only.
- `covered-keys.tsv` — `Type.Member <TAB> kind#number <TAB> state <TAB> state_reason`.

```
INV=/tmp/gh-aw/agent/leak-inventory
test -s "$INV/inventory.json" && test -s "$INV/covered-keys.tsv"
jq length "$INV/inventory.json"
cut -f1 "$INV/covered-keys.tsv" | sort -u | wc -l
```

Do **not** print every title or key. Look items up per candidate instead:

```
grep -F -- 'Picker.ItemsSource' "$INV/covered-keys.tsv"
jq -r --arg t 'Picker' '.[] | select((.title // "") | contains($t)) | "\(.number) \(.state) \(.title)"' "$INV/inventory.json" | head -n 20
```

If either file is missing or empty, emit `report_incomplete` and stop. The inventory is the
only de-dup source; do not rebuild it from GitHub issue listings.

- A candidate is **OUT** if its rooting `Type.Member` (e.g. `SwipeItemView.Command`,
  `Picker.ItemsSource`) appears in `covered-keys.tsv`, or if a title in
  `inventory.json` clearly describes the same retention path under different wording (for
  example `TransformGroup.Children` and `Transform.PropertyChanged`). **Check this for EVERY
  candidate before writing its test.** Re-filing a known leak is the #1 failure mode.

# ===================== MEMORY-LEAK TESTS =====================

## Step 3 — Review the source for long-lived references

### Step 3.0 — Cover ALL focus areas this run

Do **not** limit the run to one area. Work through **every** focus area below and collect a
candidate list from each — the more areas you cover, the more distinct leaks you file. Start at
a rotating index just to vary ordering across runs, then continue through all of them:

```
# Rotate the STARTING point so successive runs vary order; but cover ALL areas.
START=$(( ${GITHUB_RUN_NUMBER:-1} % 9 ))
echo "start focus index: $START (then cover all 9)"
```

**Already exhausted — do not spend the run here.** These shapes were filed and fixed in 2026
and are released on 11.0.x: `ICommand.CanExecuteChanged` (all Controls command properties now
go through `WeakCommandSubscription`), `ResourceDictionary` `MergedDictionaries` /
`VisualElement.Resources`, `Picker` / `IndicatorView` / `TableView` / `SelectedItems` item
sources, `FormattedString.Spans`, and the `Shapes` / `Geometry` / `GradientBrush` /
`TransformGroup` collections. `covered-keys.tsv` lists every covered key.

Look for NEW instances of the known leak patterns in code that has **not** been covered:

| Index | Focus (all PURELY MANAGED — testable on plain `net11.0`) |
|------:|----------------|
| 0 | `static event` / static delegate fields in `src/Controls/src/Core` + `src/Core/src` (`AppActions.OnAppAction`-style static publishers never unsubscribed) |
| 1 | `static` mutable collections (`Dictionary`/`List`/`HashSet`/`ConcurrentDictionary`) holding transients (route tables, request tables, `AnimationExtensions.s_animations`-style caches; exclude `ConditionalWeakTable` + type/registry caches) |
| 2 | Binding plumbing: `DynamicResource`, `AppThemeBinding`, `MultiBinding`, `RelativeSource` / `FindAncestor`, `TemplateBinding`, typed/compiled bindings, `BindingContext` inheritance — a shared or long-lived source strongly rooting the target after the binding or element is detached |
| 3 | **Shared collection → strong `CollectionChanged` with no weak proxy**, in sites never filed: `GestureElement` / `View.GestureRecognizers`, `Page.ToolbarItems`, `MenuBarTracker` / `MenuItemTracker`, `ShellToolbar` / `NavigationPageToolbar`, Shell `ShellElementCollection` / `MenuItemCollection`, `TableSection` / `Cell`, `MultiPage` children, legacy `Layout` children |
| 4 | **Shared value objects assigned to many elements → strong `PropertyChanged`**: shared `Style` (`BasedOn`, `Setters`, `Behaviors`, `Triggers`), `Shadow`, `Brush`, `Effect`, `ControlTemplate` / `DataTemplate` / `DataTemplateSelector` caches, `Span` / gesture objects shared between labels |
| 5 | Animation / `IAnimationManager` / tweener / ticker plumbing (tickers/animators not stopped/disposed on teardown; `AnimatableKey`/animation-cache retention) |
| 6 | `AttachedCollection` / triggers / behaviors / **VisualStateManager** (`StateTriggerBase` subclasses, `DataTrigger`, `MultiTrigger`, `EventTrigger`, behaviors attached through a shared `Style`) — test the trigger's own subscribe/unsubscribe bookkeeping; do NOT use platform sources like `DeviceDisplay` |
| 7 | Managed navigation lifetime: `NavigationProxy`, `ModalNavigationManager`, `ShellNavigationManager`, `Routing`, `Window` / `Application` page tracking — pages or view-models retained after `PopAsync` / `RemovePage` / `PopModalAsync` / root replacement |
| 8 | `src/Core/src` managed services: `MauiContext` / DI scopes, `PropertyMapper` / `CommandMapper` customisations, hot reload / `VisualDiagnostics`, font / image-source service caches, dispatcher timers |

Cover every row. Within a row, look for MULTIPLE instances. If a row is fully hardened or
covered by the inventory, note it and move on.

### Step 3.1 — Review the source

Look for a **long-lived / static / singleton / shared root that holds a STRONG reference to a
transient object (page / view / view-model / handler) with no teardown**, e.g.:

- A `static` event (plain delegate, NOT `WeakEventManager`) whose subscribers are never
  removed (`grep -rn "static event" src/Core/src src/Controls/src/Core src/Essentials/src`).
- A `static` mutable collection (`Dictionary`/`List`/`HashSet`/`ConcurrentDictionary`) that
  is `Add`ed to but whose removal is conditional on an event/callback that may not fire
  (`grep -rnE "static (readonly )?(Concurrent)?Dictionary|static .*List<" ...`). Exclude
  `ConditionalWeakTable` and type/registry caches (they hold types, not transients).
- An instance subscribing to an event on `Application.Current` / a singleton / a *shared*
  bindable value (e.g. a collection or `Element` set as a resource) where the cleanup runs
  only on a path that navigation-away doesn't trigger.

For each candidate, write down the precise retention path
`root -> ... -> transient` with file:line citations **in the current `main` checkout**, then
cross-check Step 2. **Collect EVERY distinct candidate** across all focus areas that is not in
the inventory —
build a candidate list (aim for several). Rank them strongest-first, then confirm as many as
you can in Step 4/5. If — after reviewing every area — there is no convincing candidate at all, stop
and create nothing (a quiet run is fine — there is no coverage-gap fallback).

## Step 4 — Write a standalone unit test project

Create an xUnit project **outside the repository**, in `/tmp/gh-aw/agent/leaktests/`, that uses
the latest published 11.0.x `Microsoft.Maui.Controls` package. Fixes released in 11.0.x are
then already included.

`/tmp/gh-aw/agent/leaktests/leaktests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Maui.Controls" Version="11.0.*" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
  </ItemGroup>
</Project>
```

Record the resolved package version (`dotnet list package`) for the issue body.

Some controls (for example `ListView`) need a dispatcher. Before creating elements, call
`DispatcherProvider.SetCurrent(...)` with a small test `IDispatcherProvider` whose dispatcher
runs actions inline (`IsDispatchRequired => false`).

Add `LeakTest.cs` with **one `[Fact]` per candidate**, named after it (for example
`Picker_ItemsSource_IsCollected`). Each test compares three scenarios — **Control** (no shared
object), **Retaining** (the suspected pattern) and **Mitigation** (the pattern plus the fix,
such as clearing the property):

1. Create 20 elements in a separate `[MethodImpl(MethodImplOptions.NoInlining)]` helper that
   returns only `WeakReference`s to them, so the test method itself holds no references.
2. Run `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();` a few times.
3. Assert that all 20 are still alive for Retaining and none are alive for Control and
   Mitigation. Call `GC.KeepAlive` on the shared object after the assertions.

Put every candidate in this one project. A passing `[Fact]` is a confirmed leak for Step 6. A
`[Fact]` that fails to build or assert means the hypothesis was wrong; drop that candidate.

Choose candidates that are **purely managed** and testable on plain `net11.0`: bindings,
`ResourceDictionary`, triggers, behaviors, animations, static collections and events in
`Microsoft.Maui.Controls`. Skip anything that needs platform services (sensors, connectivity,
`DeviceDisplay`, `Platform/**`); those need a device and are out of scope.

## Step 5 — Run it (no emulator, no source build)

```
cd /tmp/gh-aw/agent/leaktests && dotnet test --logger "console;verbosity=normal"
```

Run `dotnet restore`, `dotnet test` and `dotnet list package` as plain commands like the one above.
Do not wrap them in `exit`, `$?` bookkeeping or other shell scripting; the tool policy can reject
those and there is no one to approve them.

This restores `Microsoft.Maui.Controls` from nuget.org and runs on the runner — no workload,
no MAUI source build, no emulator.

- For **each `[Fact]`**: if it **passes**, that leak is confirmed (Retaining keeps all N alive; Control +
  Mitigation release) → file it in Step 6. If it **fails to build** (API not in the shipped
  package) or its assertions don't hold, that candidate's hypothesis is wrong — drop it and
  keep the others. Confirming several in one run is expected and good.
- **Confirm the leak still exists on `main`.** The package lags `main`. For every passing
  `[Fact]`, re-read the retention path in the checked-out source and run
  `git log -n 5 --format='%h %ad %s' --date=short -- <files on the path>`. If `main` already
  breaks the path (a weak proxy, an unsubscribe on the missing path, or a recent leak fix),
  drop the candidate.

## Step 6 — File the issues (Pass A — one per confirmed leak)

For **every** leak Step 5 confirmed, emit a `create-issue` safe-output (up to the 8 cap) — one
issue per distinct leak. De-dup each against the Step 2 inventory AND against the other
issues you're filing this run (no two issues for the same rooting API). Each title MUST be of the
form **`[leak-scan] <Type>.<Member> — <short mechanism>`** — it MUST **lead with the canonical
rooting `Type.Member`** immediately after the tag (e.g. `[leak-scan] SwipeItemView.Command — non-weak
ICommand.CanExecuteChanged retains the control`). De-dup (Step 2) matches on that leading
`Type.Member`, so keep it stable and canonical — do not reword it run-to-run.
Body (markdown):

- A clear **AI-generated** banner naming this workflow.
- **Description** of the leak and why it retains.
- **Retention path** `root -> ... -> transient` with file:line citations in current `main`.
- **Repro**: paste the standalone `leaktests.csproj` + `LeakTest.cs` (it restores the shipped
  `Microsoft.Maui.Controls` package and runs on plain `net11.0` — no device needed), the
  resolved package version, and the `dotnet test` command.
- **Observed results** table (Control / Mitigation / Retaining alive counts).
- **Affected platforms** (managed code → all) and the **disabling/non-default condition**
  if any.
- **Suggested fix** (e.g. use `WeakEventManager`, or clear the collection on the missing
  path) and a short, **honest scope note** (is it a clear framework bug, or a usage footgun
  the framework could harden?).

If **no** leak was confirmed this run, file nothing — a quiet run is a perfectly good outcome.
There is no coverage-gap fallback.