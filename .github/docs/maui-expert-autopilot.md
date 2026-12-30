# maui-expert-autopilot

Its comments are titled **MAUI Autopilot**.

Contributors can let the MAUI agent finish their pull request instead of going through more rounds of review
themselves. The PR template has one checkbox, ticked by default:

> - [x] **Let the MAUI agent address review feedback and fix remaining issues on this PR.**

Leaving it ticked tells maintainers the author wants this; authors who prefer to address feedback themselves untick it. **One `/review autopilot` comment from a maintainer** drives any PR,
ticked or not, until the MAUI expert reviewer has
no blocking findings and the relevant tests pass. Maintainers still decide whether the PR is merged.

The command comment is hidden as resolved once it's processed, like the other `/review` commands. `/review autopilot`
is excluded from the full `/review` trigger and from missed-command recovery.

A new `/review autopilot` command rechecks the PR even if the head is unchanged or the previous loop finished
or stopped. There is no need to remove a result label. It checks mergeability, the expert review on the current
head, unresolved review threads, and test status to choose the next step. It can reuse a current-head review or
test result, but replies from a previous loop do not count as answers to still-open threads. Automatic continuations
of the same loop still count replies posted during that loop.

## The loop

```mermaid
flowchart TD
    A["/review autopilot<br/>(maintainer)"] --> R["MAUI expert review<br/>copilot-review-expert"]
    R -- "blocking findings" --> F["Fix round<br/>GPT-6.2 Sol, up to 6 rounds"]
    F -- "pushed" --> R
    R -- "no blocking findings" --> T["/review run-tests<br/>GPT-6.2 Sol + MAI Code 2 select tests"]
    T -- "failing tests" --> F
    T -- "pass" --> FR["Full expert review<br/>(if the last one was a re-review)"]
    FR -- "no critical findings" --> D["Done: ready for maintainer review"]
    FR -- "findings" --> F
    F -- "nothing fixable" --> S["Stopped"]
```

[`maui-expert-autopilot`](../workflows/maui-expert-autopilot.md) is the single state machine. Each time it's started, it looks at the PR
head and does the next step:

| State of the PR head | Next step |
|---|---|
| `/review autopilot` on a PR whose readiness verdict is not ready (`s/readiness-failed`) | Fix the failing tests first, then continue below (see [Readiness failures first](#readiness-failures-first-one-review-autopilot)) |
| No `## Expert Review` | Request one from [`copilot-review-expert`](../workflows/copilot-review-expert.md), the same reviewer as `/review expert-review` |
| Expert review assessed none of its dimensions (`Source assessment incomplete (0/N dimensions)`) | It reviewed nothing, so it isn't clean: request the review again. A second such review on the same head stops the loop for a maintainer |
| Expert review has blocking findings | **Fix round**. After 6 fix rounds the loop **stops** with `s/autopilot-needs-maintainer-decision`: its comment says what is left (blocking findings, failing tests or unanswered threads) and links the review, the test run and each open thread. Rounds count from the last `/review autopilot` or the previous loop's result, so a loop that resumes (for example after the readiness gate's test run fails) gets its own 6 rounds. Every expert review with blocking findings and every failed test run counts as a round (and a round for unanswered threads), so tests rounds after a non-blocking review are capped too |
| Expert review has no blocking findings, no test run yet | Request [`/review run-tests`](../workflows/copilot-review-run-tests.md). GPT-6.2 Sol and MAI Code 2 each select the relevant UI and device tests, and the union runs in `maui-pr-uitests` / `maui-pr-devicetests`. The whole `maui-pr` pipeline runs too, so failures in its unit tests and builds reach the fix rounds |
| Tests running | Wait |
| Tests failed | **Fix round** for the failures this PR causes. When GPT-6.2 Sol judges every failure unrelated, with concrete evidence for each to the PR (and no base build break kept the tests from running), the loop finishes as **Ready for maintainer review** with the triage table. Otherwise, if it publishes nothing, the loop stops for a maintainer decision |
| Tests passed (or nothing to run), last review was a re-review | Request one full expert review of the whole PR |
| Tests passed (or nothing to run), last review was full | Done: comment, remove the label |
| Review or tests needed, but a run for this PR is already reviewing it, or selecting or queuing the tests | Wait for that run; it continues the loop, so nothing is requested twice |
| Test run could not complete (nothing queued, error or canceled) | Request the tests again, for up to 3 hours after the loop started. Unverified tests never finish the loop as ready |
| Test run still could not complete after 3 hours | Stop for a maintainer decision |
| Tests on the current head fail after the loop finished as ready (for example a later `/review run-tests` after new commits) | The loop reopens: `s/autopilot-running` comes back and it fixes the failures |

Each step starts `maui-expert-autopilot` again when it finishes, while the PR has `s/autopilot-running`:

- the expert reviewer's `autopilot_next` job,
- `review-run-tests-dispatch` after it queues the tests,
- `review-run-tests-results` when the run finishes,
- `maui-expert-autopilot`'s own `next_round` after a fix is pushed.

A loop runs at most 6 fix rounds. When the next round would be the 7th and it is for failed tests, it runs as a
**triage-only** round: it changes nothing, and judges each failure like any tests round. If every failure is unrelated
to the PR (for example it also fails on the base branch or on other PRs), the loop finishes as **Ready for maintainer
review**; otherwise it stops with the triage table. The one exception is a compile or analyzer error in lines
Autopilot's own commits wrote: the triage-only round fixes that error (and nothing else) and publishes, instead of
ending the loop on its own build break (#41013). So a loop whose rounds went to review findings can still finish
when the only failures left are not the PR's. Before each fix round the loop also measures how much this loop's fix
commits (authored by `github-actions[bot]`, merges excluded) grew the PR, and stops for a maintainer to check the
approach when they added 1,000 or more net lines, or when the PR is 3x or more its size before them (lines changed)
and they added at least 200 net lines, so a small fix that gains its UI test can still finish. Fixes that keep
growing the PR (new modes, switches, special cases) are a design question, not more rounds (#39495 grew by 1,800
lines in one loop and 19,000 over seven; #41863 about tripled). The scheduled quota monitor still stops
running loops at 50% usage.

The loop stops when:

- the tests pass,
- a fix round finds nothing it can fix,
- a maintainer removes the `s/autopilot-running` label,
- the PR is closed. A PR merged while a fix round is still running deletes its branch; the push is then skipped
  rather than failed, so no workflow-failure issue is filed,
- the maintainer who started the loop loses write access.

### Errors are reported on the PR

Whenever a step fails, the loop posts a status comment that pings the maintainer who commented `/review autopilot`,
links the run, and shows the error lines from the failed jobs in a collapsed **Error** section:

- **Retrying**: a step failed once and is retried. A fix round that publishes nothing because a model was unavailable,
  a helper did not finish, or runner validation could not start counts as an incomplete attempt, not "nothing fixable".
  The loop reads the `MAUI_AUTOPILOT_INCOMPLETE` message accepted by the safe-output job. When the round recorded no
  `noop`, it reads the round's own comment instead, so a comment reporting an incomplete attempt also gets the retry.
  If the retry is also
  incomplete, it reports the blocker and stops instead of saying there was nothing left to fix.
- **Waiting for the Copilot API rate limit**: a 429 (`429 Too Many Requests` or `429 quota exceeded`). Later waits update this comment instead of pinging again.

When GitHub's secondary rate limit on content creation (`"code":"abuse"`) is the only reason safe outputs failed, the
round's fix was already published and only some thread replies were lost. The loop posts no comment and doesn't retry
the fix round; it waits 15 minutes and continues.
- **Stopped**: a step failed twice, the round found nothing to fix, or the tests couldn't run.
- **Stopped because the base branch is broken**: fix-round build failures and CI restore/build failures that
  prevent selected tests from running use the same triage. The round verifies the same causal diagnostic at the
  merge base. If the PR also has its own items (findings, threads, or failures caused by the PR), the round still
  fixes and publishes those, so they don't wait for the base fix. Once only the break is left, the round reports
  `MAUI_AUTOPILOT_BASE_BROKEN` and stops without a retry. The status comment links the
  existing fix or a fix PR that the workflow opens as `github-actions` from `autopilot/base-fix-pr-<n>` into `main`
  (or `net11` for .NET 11 servicing bases). The pull request safe output diffs against the same lane, so a `net11`
  fix isn't diffed against `main`. The branch is written with `AUTOPILOT_PUSH_TOKEN`: `GITHUB_TOKEN` can't create a
  branch whose workflow files differ from `main`, as every `net11` branch does. A base-fix PR may change `src/` or, for a dependency version conflict,
  version properties in `eng/Versions.props`; other build infrastructure remains maintainer work.
  When Autopilot opens a fix PR, or finds an existing open or merged one, it labels the blocked PR
  `s/autopilot-waiting-for-unblock-pr` and links the fix. When that PR merges, the watchdog (on the merge, and every
  30 minutes) resumes the loop once, which first merges the base into a PR branch it can update. A branch it can't
  update resumes too, because test runs build the PR merged into the current base; after that one resume, it resumes
  again only once it contains the fix. A resumed loop reruns the tests instead of reusing results from before the fix.
  When the base can't be built on the Linux runner (for example an iOS or Mac Catalyst target framework), the round
  can still prove a base break from source identity: the failing file and lines are identical at the merge base
  and the PR head, the PR changes nothing that failing project builds from, and a trusted CI run of another PR or
  of the base branch shows the same diagnostic at the same location. For binary linker diagnostics without a
  source line, compare the assembly and member, failing project and target framework, and unchanged build inputs.
  The evidence collector includes matching raw logs from recent independent runs when available. Otherwise, the round
  stops as incomplete, but its comment names any open PR that fixes the same diagnostic in the same file.
- **Base test failures:** a screenshot test that fails the same way on the base branch (same environment and the
  same `% difference` in the base's own latest CI builds) is `unrelated` and doesn't hold up the PR, but the round also
  opens a fix PR from `autopilot/base-test-fix-pr-<n>` into `main` or `net11`. That PR updates only the failing
  baselines, using the base build's own screenshots, and names the base commit that intentionally changed the
  rendering; a diff that looks like a defect gets no new baseline. The round links an existing open fix for the same
  baseline instead of opening another. If two rounds race, the workflow closes the newer PR as a duplicate of the
  older one that changes the same files. The PR's result comment links the fix. Other base test failures are named in
  the triage table, without a fix PR.

### Labels show where the PR is

While the loop runs, the PR has `s/autopilot-running` plus exactly one phase label. The phase label updates as
the loop moves:

| Label | Meaning |
|---|---|
| `s/autopilot-reviewing` | The MAUI expert review is running |
| `s/autopilot-fixing` | A fix round (GPT-6.2 Sol) is running |
| `s/autopilot-testing` | `/review run-tests` is selecting or running the relevant tests |
| `s/autopilot-waiting-for-maintainer-review` | Ready to merge: no blocking findings, and the relevant tests pass or fail only for reasons unrelated to this PR. Autopilot never applies it otherwise; a loop that ends with anything left (round cap, tests that can't run on the base) gets `s/autopilot-needs-maintainer-decision` |
| `s/autopilot-tests-fixed` | `/review autopilot fix-tests` finished: the relevant tests (and `maui-pr`) pass, or fail only for reasons unrelated to this PR. A maintainer can start `/review autopilot` for the full loop |
| `s/autopilot-replacement-pr` | Autopilot opened this PR to carry another PR forward (a readiness-failed PR, or a fork PR maintainers can't push to) with the author's changes plus fixes; its comment links the original |
| `s/autopilot-superseded` | Autopilot continues this PR in a replacement PR (linked in its comment); the readiness gate skips it. A readiness-failed original stays open until the replacement merges, then the watchdog closes it; a fork original is closed right away |
| `s/autopilot-queued` | 20 loops were already running when `/review autopilot` was posted. The watchdog starts it when a slot frees up; remove the label to cancel |
| `s/autopilot-needs-maintainer-decision` | Stopped: nothing more the loop can fix, a step failed twice, or the tests couldn't run. A maintainer decides how to continue |

A `resolve-conflicts` loop (see [Merge-conflict resolution](#merge-conflict-resolution)) uses `s/conflicts-*` result
labels instead.
| `s/autopilot-paused` | `s/autopilot-running` was removed while the loop was reviewing, fixing or testing. The next step stops the loop, posts **Paused** and leaves this label; comment `/review autopilot` to resume. The watchdog also marks PRs that kept a step label (reviewing, fixing, testing, ...) after `s/autopilot-running` was removed |
| `s/autopilot-rate-limited` | The Copilot API rate limit was hit. The loop waits 15 minutes and tries again, for up to 6 hours after it started; this doesn't count as a failed step |
| `s/autopilot-waiting-for-registry` | The agent's container images could not be pulled from ghcr.io, so the step never started. The loop waits 15 minutes and tries again, for up to 6 hours after it started; this doesn't count as a failed step |
| `s/autopilot-retrying` | An expert review, fix round or test selection failed once and is being retried. A second failure in a row stops the loop |

Stopping the loop clears the running and in-progress labels. A new `/review autopilot` needs no manual cleanup
of the previous result label. Missing labels are created automatically.

### Fix rounds

GPT-6.2 Sol writes down the items, fixes them on the PR branch, then reviews its own change once as an adversary
(bugs, missed cases, weak tests, changes beyond the item) and fixes what holds up. It runs the unit tests it can and
commits one commit per item. Fix rounds used to run a second model (MAI Code 2) that proposed its own fix and
critiqued the other; that roughly doubled each round's cost for little difference in the kept fix.

Runner setup creates private .NET runtime and CLI-home directories under `/tmp/gh-aw/autopilot`, so first-run
initialization does not depend on the host's `/run/user/<uid>` directory existing inside the agent container.
Runner setup also provisions the Android workload into that SDK with the repository's own
`src/DotNet/DotNet.csproj`, run from a separate worktree of the trusted base branch, never from PR code. Without it
the bare SDK stops every Android target framework with NETSDK1147, which misleadingly names `wasm-tools`: the SDK's
current band ships only the emscripten and mono toolchain manifests, so it can't find the Android one. The same
step points `JAVA_HOME` at JDK 21 and builds the base's `Controls.Maps` for Android once, filling
`GRADLE_USER_HOME` and `XamarinBuildDownloadDir` under `/tmp/gh-aw/autopilot` with the Gradle distribution, Maven
artifacts and Google Play Services files that the agent firewall would otherwise block. Rounds can then compile
Android target frameworks, including the Android device-test projects after building
`Microsoft.Maui.BuildTasks.slnf`. Measured on `ubuntu-latest`, this adds about two and a half minutes and 3 GB of
disk. iOS and Mac Catalyst workloads can't be installed on Linux, so those target frameworks still don't build,
and no device or UI test runs here. The step is best effort: if it fails, rounds keep the plain SDK.
For `SourceGen.UnitTests` the prompt gives a recipe that avoids platform target frameworks: restore it
for the .NET TFM only, restore its netstandard2.0 generators separately, then run `dotnet test --no-restore`.
Restore CodeFixes only if its project exists in the candidate checkout. Enable metadata updates for Hot Reload
tests. Pass the private restore cache as `NuGetPackageRoot` to the test and reference diagnostic so MSBuild
imports the .NET Standard references from the same directory NuGet restored to.
An environment failure that also occurs at the merge base is incomplete validation, not a base-branch code
defect. An incomplete comparison or blocked validation never justifies resolving an expert finding as fixed.

The items come from:

- the expert review: its blocking findings, critical and major (critical only in the final full review). Moderate and
  minor findings are posted as suggestions for the author, marked "Suggestion; doesn't block MAUI Autopilot."; the
  loop doesn't fix or answer them,
- **Behavioral Change Disclosure findings are maintainer decisions, not code.** Whether existing apps should get a
  behavior change by default, or need an opt-in or opt-out, is a product decision. The round never adds an
  `AppContext` switch, `RuntimeFeature` flag or other compatibility mode on its own (for any item, unless a maintainer
  asked for one in the PR). It answers the thread `❌ Needs a maintainer decision.` with the question and leaves it
  open. After the round, `next_round` lists each such finding, with its question and thread link, in a marked
  **Behavioral changes** section of the PR description (`<!-- maui-autopilot-behavioral-changes -->`); the job
  writes it, not the agent, and replaces only that section. The rulebook reports a change the description
  already discloses at `moderate` at most, so the next review doesn't block on it and the loop can finish, with
  the open question listed under **Needs a decision**. Before this rule, fix rounds answered these findings with
  new switches, and later reviews found edge cases in the new opt-in paths (on #39495, 7 new feature switches),
- **UI test screenshots**: for a screenshot failure (`Baseline snapshot not yet created` or `Snapshot different than
  baseline`) the round downloads the new screenshot from the build's `uitest-snapshot-results-*` artifact. If the PR
  causes the visual change, it commits the screenshot as the baseline. A new screenshot test has no baseline until
  that run, so the reviewer doesn't report it as missing, and a fix round before the tests answers such a finding
  and moves on instead of stopping (#42635 stopped there),
- failing tests the PR causes. Before fixing anything, GPT-6.2 Sol judges every failure as `related`, `unrelated`
  (infrastructure, flaky, or already broken on the base branch) or `unsure`, using the failed jobs and error lines
  collected from Azure DevOps. An `unsure` with a credible link to the PR counts as `related`. Only related failures
  are fixed, and the round's comment shows the verdict and evidence per failure,
- **every earlier suggestion that's still open**, from maintainers, earlier MAUI expert reviews, MauiBot and Copilot
  code review, on any head, outdated or not. Each one is checked against the current code: it's fixed, answered
  "✅ Already addressed" or "✅ No longer applies" and resolved, or answered "❌ Not changed" with why and left
  open for a maintainer. Unanswered threads start a fix round before the tests run, and a round that pushes nothing
  but answers every thread moves the loop on. A round answers at most 100 threads; with more, it takes the oldest
  100 and the next round continues with the rest. **Each `/review autopilot` starts fresh**: replies from an earlier run don't
  count, so every open thread is reconsidered and answered again,
- open maintainer requests.

How the fixes are published:

- **Same-repository PRs:** the round pushes to the PR branch. If the PR already changes files outside `src/`, or its history has a merge commit (which
  can bring them in even when the net diff doesn't), gh-aw's
  push (which checks every file the branch changed since the base) would refuse it, so `publish_direct` pushes the
  round's commits instead, checking only those commits stay under `src/`.
- **Fork PRs whose author allows edits by maintainers** (and whose branch isn't the fork's default branch): the round
  commits on the PR head, and the `publish_direct` job pushes the commits to the contributor's branch with
  `AUTOPILOT_PUSH_TOKEN`. gh-aw can't push to contributor forks itself.
- **Findings without an inline anchor:** the expert review lists them in its body (under "findings without an
  inline anchor") instead of only in run artifacts. The fix round reads the latest review body and fixes them too.
  For older reviews that only link the run, setup appends them from that run's `expert-publication-<run>` artifact.
- **Failed test evidence:** for a tests fix round, setup lists every failed test of each linked build (Azure DevOps
  `resultsbybuild`, then each result's own record) with its message and the top of its stack trace. It also adds a
  **Failed test history** table from `.github/scripts/Get-RunTestsFailureEvidence.sh` (`HISTORY_ONLY=true`, run from
  the trusted checkout): whether each failed test also failed in the latest builds of the PR's base branch (`net11`
  for .NET 11 PRs) and in other PRs' failed builds, evidence that the failure isn't the PR's.
- **One NuGet package root:** setup and the agent share `NUGET_PACKAGES` under `$DOTNET_CLI_HOME`, so the
  agent reuses the packages setup restored and MSBuild can't read a different root than restore wrote.
- **Stalled loops:** each step starts the next with one `workflow_dispatch`. When GitHub loses that run (left queued, or
  `startup_failure`), [`maui-expert-autopilot-watchdog`](../workflows/maui-expert-autopilot-watchdog.yml) resumes it: every 30 minutes
  it dispatches the loop again for PRs with `s/autopilot-running` and no Autopilot activity for 2.5 hours. A selected
  test run still in Azure DevOps is not a stall.
- **Starting:** `/review autopilot` on a PR that changes no file under `src/` doesn't start a loop (fixes may only
  touch `src/`); it posts **Not started** with `s/autopilot-needs-maintainer-decision`. At most 20 loops run at once,
  because more trip GitHub's secondary rate limits and waste rounds. A command past that limit posts **Queued** with
  `s/autopilot-queued`, and the watchdog starts queued PRs, oldest first, as slots free up.
- **Expert review cost:** the collector blames only the merge-base lines around each changed hunk (±15 lines,
  `--porcelain`, 256 KB in total) instead of whole files, and writes each routed dimension's rulebook slice to
  `rules/dimension-{id}.md`, so a dimension worker reads its own rules, not all 32. A re-review that Autopilot requests
  after a fix round re-runs only the dimensions with findings in the previous review plus those the changes since it
  route to (always including 5 and 6), and those workers review `delta.diff`, the change since the previous review,
  not the whole PR again; the review says which dimensions it re-checked. When the previous review was partly incomplete (some
  dimension workers didn't finish), it lists them under "Dimensions that didn't finish", and the re-review runs those
  again and stays scoped. Before, any incomplete review made the next one a full review, which reopened the whole PR
  every round (on #41953 a full review after a fix round raised 7 new blocking findings). The first review of a loop, the full review
  before the loop finishes as ready, and any review where the scope can't be worked out cover every routed dimension
  on the whole PR. Complexity Reduction (16) runs only when a PR adds 300 or more lines of shipped source, Trimming/AOT
  (18) only for `[ElementHandler]`, reflection or trimming-annotation changes, Public API (7) only for `PublicAPI.*.txt`
  changes, and Input and Path Correctness (31) only for its paths and diff patterns. Across 42 reviews (Dec 12–16,
  2026) those four ran 159 times and found 5 issues.
- Reviews converge. On 7 PRs before this rule, every review raised new moderate findings or reworded ones a fix
  round had declined, so loops took 16–22 reviews and ended at the round cap (on #36702 the same declined
  custom-renderer finding came back in all 7 reviews). Now:
  - only `critical` and `major` findings block, and the final full review before "ready" blocks only on `critical`;
    the review header says how many block (`## Expert Review — 7 findings (2 blocking)`);
  - the publisher doesn't post a non-critical finding within 10 lines of one that a fix round answered
    `❌ Not changed` in the same file; the review links the earlier thread instead;
  - the rulebook's blocking bar keeps hypothetical custom-handler scenarios, hardening and behavior that UI or
    device tests cover at `moderate` or below.
  The expert review, its dimension workers and the threat detector run on GPT-6.2 Sol, like the fix rounds.
- **Compile before every push:** a round publishes only changes that compile, with analyzers on, for every target
  framework the changed files build for that the Linux runner can build: the .NET and `netstandard2.0` TFMs, Android,
  and Windows for projects without WinUI XAML (Graphics, Essentials; built with `EnableWindowsTargeting` and PRI
  generation off). Core and Controls need the Windows-only WinUI XAML compiler for their Windows TFM, and iOS and
  Mac Catalyst need macOS: those changes are checked statically and published, and the next tests round validates
  them in CI (`maui-pr` and the UI and device test builds). A missing local build for those doesn't stop the round.
- **UI tests:** new tests use the repository's helpers, for example `App.TapDisplayAlertButton(...)` for alert and
  action-sheet buttons (the `action-button--NNN` ids on Mac Catalyst), not XPath `@title` lookups.
- **Behind the base:** before an expert review, a test run, or any fix round (results from an older base say little
  about the PR, and a fix round on an old base rediscovers base breaks already fixed upstream), a PR branch that is behind its base (and has no
  conflicts) is rebased onto the latest base with GitHub's update-branch, or merged if the rebase can't apply, using
  `AUTOPILOT_PUSH_TOKEN`. The loop then runs again on the new head and posts an Updated comment. This happens at most
  twice per `/review autopilot`, so a busy base doesn't keep restarting the review. A head that already has a failed
  test run isn't updated: the fix round uses that result instead of discarding it and running every test again. A fork PR maintainers can't push
  to (**Allow edits by maintainers** is off) continues in an `[autopilot]` follow-up PR from `autopilot/pr-<number>`
  instead: one commit with its net change on the latest base (GitHub's test-merge tree), authored by the contributor
  with `Co-authored-by` credits. The original gets a "Superseded by" comment and is closed, and the loop moves to the
  follow-up. Only PRs that change nothing outside `src/` get one. The readiness gate uses the same code
  (`.github/scripts/autopilot-follow-up.js`).
- **Merge conflicts:** the round merges the base into the PR branch, the agent resolves the conflicts
  (`PublicAPI.Unshipped.txt` entries are combined automatically), and `publish_direct` pushes the merge commit to the PR,
  same-repository or fork. A merge brings in the base's workflow changes, which `GITHUB_TOKEN` can't push.
  Conflicts outside `src/` (solution files, docs, build files) are resolved the same way. Files the round may not author
  (`global.json`, `NuGet.Config`, `.github/`, `eng/common/`, `eng/Version.Details.xml` and the other protected files)
  take the base's version, and `publish_direct` rejects the merge unless they match the base exactly and every other
  file changed outside `src/` was one Git reported as conflicting.
- **Any other fork PR**, or any PR when `AUTOPILOT_PUSH_TOKEN` is missing: the round opens an `[autopilot]` follow-up PR. That PR
  carries the contributor's changes, squashed into one commit with the same net change and a `Co-authored-by` trailer
  for each of their commit authors (publication re-creates commits under the push token's identity, and the patch may
  only change `src/` and `PublicAPI.Unshipped.txt`). The loop moves to it, and the original PR is closed with a
  **Superseded by** comment that credits its author. A conflicts round there applies
  the PR's changes onto the base tip as one commit. `publish_direct` writes the `autopilot/pr-<n>` branch and opens
  the PR, not gh-aw: the patch carries the contributor's whole change, and a UI-test PR's screenshot baselines
  exceed gh-aw's 10 MB patch limit. Threat detection reviews that whole patch, and `publish_direct` publishes only
  linear commits on the base whose regenerated patch matches it byte for byte and that change only `src/`.

`AUTOPILOT_PUSH_TOKEN` is a secret in the `copilot-pat-pool` environment: a classic PAT of a maintainer with the
`public_repo` and `workflow` scopes (fine-grained tokens can't write to other users' forks). Pushes made with it
show that maintainer as the pusher. Only `pre_activation` (to know whether it exists, and to update a branch that
is behind its base), `publish_direct` and the
`safe_outputs` branch write of a base-fix PR (after gh-aw's allowed-files and protected-files checks) use
it; the PR is still opened with `GITHUB_TOKEN`, and the agent job never sees the token. Before pushing, `publish_direct` requires that threat detection reviewed the change the
agent authored and passed, and that this change only touches `src/` and no protected files: plain commits on the PR
head, or exactly one merge of a base commit into the PR head whose files outside `src/` are what Git merges on its own.
The push to a PR's own branch is never forced; the follow-up branch is re-created on each publication.

### The conversation happens in the review threads

The top level of the PR stays quiet. It gets two comments:

- a **start** comment, "MAUI Autopilot — Started", with collapsed **Models** and **Info** (what each label means) sections,
- a **finish** comment, "MAUI Autopilot — Ready for maintainer review", with collapsed **Results** (the clean
  expert review commit, the test result, review threads resolved) and, when needed, **Needs a decision** (threads
  left unchanged, by title).

Every comment that comes with a result label (ready, stopped, waiting for an unblock PR, paused) says why and ends with
the label it applied, for example ``Label: `s/autopilot-needs-maintainer-decision` ``.

Only the newest Autopilot comment stays visible. Before Autopilot posts a status or result comment (from the loop,
the expert review, run-tests or the watchdog), it hides as resolved every earlier one that is still shown:
start, status, branch-update, finish and fix-round comments, including those from earlier loops. After each fix round
it hides all but that round's comment. Run-tests comments and human comments are left alone. Commits, expert reviews,
and test runs show up as normal timeline events. When maui-expert-autopilot runs the tests,
the run-tests comment leaves out its requester line.

In each review thread it handled, a fix round replies with one of:

- `✅ Fixed in <sha> <commit title>`: what changed, the test that proves it (fails before, passes after), and which
  model's fix was kept over the other model's, with the reason. The thread is then **resolved**, whoever started it.
- `❌ Not changed`: why. For example, the finding was wrong, an optional nit matching the file's style, would change
  the author's approach, or couldn't be reproduced. The thread stays open for a maintainer to decide.

If GitHub fails to resolve a thread, `next_round` and the finish step retry. Failing tests have no thread, so a fix
round for tests posts one short top-level comment. So does a round that published nothing, to explain why. The only
emojis in these comments are ✅ and ❌.

There are no footers, firewall notices, or "Commit pushed" comments. Commits are pushed unsigned with plain `git push`,
so the SHA in each reply matches the commit on the PR.

## Readiness failures first: one `/review autopilot`

On a PR the readiness gate labelled `s/readiness-failed` (see below), a single `/review autopilot` first makes the
failing tests the PR causes pass, then continues as the full loop. The loop starts in this **fix-tests phase** when the
gate's latest verdict for the PR is not-ready and no Autopilot loop has run since. Its **Started (failing tests
first)** comment says so. A maintainer can also ask for the phase alone with `/review autopilot fix-tests`.

**The loop runs on a replacement PR.** `/review autopilot` on a readiness-failed PR always opens a new PR, whether or
not maintainers can push to the original, and never pushes to the original. It reuses the fork follow-up machinery
(`.github/scripts/autopilot-follow-up.js`): branch `autopilot/pr-<number>`, one commit with the PR's net change on the
latest base (GitHub's test-merge tree), authored by the contributor with `Co-authored-by` credits, title
`[autopilot] <title>`, body "Supersedes #N", ready for review. `github-actions[bot]` opens the PR; the branch itself is
pushed with `AUTOPILOT_PUSH_TOKEN` so CI runs on it. The new PR gets `s/autopilot-replacement-pr` and a
**Replacement PR** comment; the original gets `s/autopilot-superseded` (its other `s/autopilot-*` and readiness labels
are removed) and a **Continued in #M** comment: it stays open until #M merges, when the watchdog closes it with a
**Merged in #M** comment (on the merge, and every 30 minutes for merges whose event was missed). The loop, in the same
phase, continues on the new PR and reads the original's readiness triage. When no replacement can be opened (the PR
changes files outside `src/` or a protected file, it conflicts with its base, or GitHub hasn't computed its test merge),
a **Continuing on this PR** comment says why and the loop runs on the original as before.

```mermaid
flowchart TD
    A["/review autopilot<br/>(readiness verdict: not ready)"] --> T{"/review run-tests<br/>on the head"}
    A2["/review autopilot fix-tests<br/>(maintainer option)"] --> T
    T -- "none yet" --> R["/review run-tests<br/>AI-selected UI and device tests + full maui-pr"]
    R --> T
    T -- "failed" --> F["Fix round (GPT-6.2 Sol)<br/>only failures this PR causes"]
    F -- "pushed" --> T
    F -- "every failure unrelated" --> D
    T -- "passed" --> D{"How it started"}
    D -- "/review autopilot" --> FL["Tests fixed, continuing:<br/>the full loop (expert review, fix rounds, tests)<br/>until s/autopilot-waiting-for-maintainer-review"]
    D -- "/review autopilot fix-tests" --> TF["Done: s/autopilot-tests-fixed"]
    F -- "nothing fixable / 6 rounds" --> S["Stopped: s/autopilot-needs-maintainer-decision"]
```

- **No expert review and no review threads while fixing the tests.** The fix round only triages and fixes failing
  tests (and resolves merge conflicts first, so the tests can run). It doesn't reply to or resolve threads; the full
  loop handles them afterwards.
- **It starts from the readiness gate's run.** The gate's `/review run-tests` comment on the current head is reused,
  so the first fix round starts without a new run, and the gate's triage comment is added to the fix round's evidence.
  The fixer still judges every failure itself: only failures this PR causes are fixed; unrelated, flaky and base
  branch failures are never "fixed" in the PR (a base break uses the usual unblock-PR path).
- **Each re-run also runs the whole `maui-pr` pipeline** (`origin: autopilot`), like the readiness gate and the full loop, so a
  failure in a unit test or build that only `maui-pr` covers is verified too.
- **Up to 6 fix rounds**, counted from the command (or the loop's last result): branch updates, retries and test
  runs don't count. Tests still failing after the sixth round stop the loop with `s/autopilot-needs-maintainer-decision`.
- **When the tests pass** (or the AI finds none to run), or the fixer judges every remaining failure unrelated with
  concrete evidence:
  - after `/review autopilot`, a **Tests fixed, continuing with the full review** comment marks the switch
    (`<!-- maui-expert-autopilot-mode: full -->`) and the same loop continues with the MAUI expert review, fix rounds
    and tests, with its own 6 rounds, until `s/autopilot-waiting-for-maintainer-review` as usual;
  - after `/review autopilot fix-tests`, the loop stops with `s/autopilot-tests-fixed` and a **Tests fixed** comment;
    a maintainer comments `/review autopilot` for the full loop, which removes the label. If tests on the head fail
    again later, that loop reopens in fix-tests mode.
  The comment says when updating the branch to the latest base is what cleared the failures.
- **The mode sticks to the loop**: the Started comment carries `<!-- maui-expert-autopilot-mode: readiness -->` or
  `<!-- maui-expert-autopilot-mode: fix-tests -->`, so steps that continue it keep the phase. A fix-tests loop's Stopped or
  Paused comments suggest `/review autopilot fix-tests` again.
- **Fork PRs maintainers can't push to** keep the follow-up path in every loop: Autopilot opens an `[autopilot]`
  follow-up PR from `autopilot/pr-<number>`, links it from the original ("Superseded by"), closes the original, and the
  same loop, in the same phase, continues on the follow-up. The same two labels apply: `s/autopilot-replacement-pr` on
  the follow-up and `s/autopilot-superseded` on the original.
- PRs by simonrozsival are skipped, as the readiness gate skips them.

## Readiness gate: `s/ready-for-autopilot-run`

Before an Autopilot loop runs on a PR, the readiness gate (`autopilot-readiness.yml`, logic in
`.github/scripts/autopilot-readiness.js`) checks its tests, then starts Autopilot by
commenting `/review autopilot` as the `AUTOPILOT_PUSH_TOKEN` maintainer.

```mermaid
flowchart TD
    S["PR opened or marked ready, new commit,<br/>/review readiness, or 30-minute sweep"] --> E{"Eligible?"}
    E -- "yes" --> T["/review run-tests on the latest commit (origin: readiness):<br/>AI-selected UI and device tests + full maui-pr"]
    T -- "all passed" --> L["s/ready-for-autopilot-run"]
    T -- "failures" --> A["AI triage<br/>two GPT-6.2 Sol passes"]
    A -- "every failure unrelated" --> L
    A -- "a failure is the PR's" --> N["s/readiness-failed<br/>comment for the author"]
    A -- "base branch break" --> B["s/readiness-blocked"]
    L & N & B --> R["/review autopilot"]
    P["New commit"] -. "stops the old run,<br/>removes the label" .-> E
```

- **Which PRs:** open, changing files under `src/`, targeting a branch whose `maui-pr-uitests` pipeline
  builds run-tests dispatches (today `main`). Drafts aren't tested automatically, but `/review readiness` (or a forced
  `workflow_dispatch`) tests any PR, draft or not. A PR with merge conflicts is skipped until a new push resolves them,
  because `/review run-tests` builds the PR's test-merge commit. GitHub recomputes that commit only when the PR head
  changes, so when the target branch has moved since, the dispatch merges the same head into the current tip itself (unless
  the PR changes a file the target branch changed since; then it builds GitHub's merge). Bots, `[autopilot]` follow-ups and PRs by simonrozsival are skipped,
  as are PRs MAUI Autopilot has run on (any `s/autopilot-*` label or Autopilot status comment): Autopilot runs their
  tests itself. When a maintainer comments `/review autopilot` (or `/review autopilot fix-tests`), the gate stops its runs for the PR, removes its labels
  and hides its comments. A fork PR runs automatically only when its author has write access
  or `maui-pr` already ran on its head; otherwise a maintainer comments `/review readiness`.
- **When it runs:** as soon as a PR is opened ready for review, marked ready, reopened, or gets a new commit.
  `autopilot-readiness-trigger.yml` (`pull_request`, no privileges) records the PR number and waits a minute so
  quick follow-up pushes supersede it; `autopilot-readiness.yml` runs on its completion (`workflow_run`), treats the
  number as untrusted, and acts only if that PR's head is the commit the event ran for. `pull_request_target` runs
  currently fail at startup repo-wide, which is why it isn't used. A sweep every 30 minutes catches PRs an event
  missed (for example ones held back by the in-flight limit).
- **What runs:** `/review run-tests` with `origin: readiness`, which runs the AI-selected UI tests
  (`maui-pr-uitests`), the AI-selected device tests (`maui-pr-devicetests`), and the **whole `maui-pr` pipeline**. All
  three go through the same dispatch commits (`run-tests/*`, `run-devicetests/*`, `run-mauipr/*`) and appear as
  sections of one run-tests comment. `maui-pr` dispatch builds get no MAUI variable group secrets and count their
  `OfficialBuildId` per branch, so they can't use up `maui-pr`'s daily counter. A target branch whose `ci.yml` doesn't
  build `run-mauipr/*` yet runs the other two suites and says so in a note.
- **Tests run on the latest target branch.** Before it starts a run (on any trigger, including `/review readiness`),
  the gate brings a PR that is behind its target branch up to date, the way MAUI Autopilot does, because the target
  branch may already fix failures the PR would hit:
  - a branch maintainers can push to is rebased and force-pushed (GitHub's "Update branch" with
    `AUTOPILOT_PUSH_TOKEN`), or the target branch is merged in when the rebase conflicts;
  - a fork PR with "Allow edits by maintainers" off continues in an `[autopilot]` follow-up PR from
    `autopilot/pr-<number>`: one commit with the PR's net change on the latest target branch (GitHub's test-merge
    tree), authored by the contributor with `Co-authored-by` credits. The original PR gets a "Superseded by" comment
    and is closed, and the follow-up is tested instead. Only PRs that change nothing outside `src/` (and no protected
    file) get a follow-up; others, and PRs that conflict, are tested on GitHub's merge with the latest target branch,
    and the comment says why.
  Existing `/review run-tests` results are only reused for a head that isn't behind.
- **Only the latest commit is tested.** When a new commit arrives, the gate removes the verdict label, cancels the
  readiness runs for the old commit, deletes the dispatch branches it created for it, and tests the new commit. An
  Azure DevOps build already running for the old commit is not cancelled (GitHub has no Azure DevOps credentials),
  but its results are ignored.
- **`/review readiness`** (maintainers) does the same on demand: stops the run for older commits and tests the
  latest commit now, skipping the fork check.
- **A `/review run-tests` comment that already exists for the head is reused**, so a maintainer's run isn't repeated.
- **Green:** every suite `PASSED` or `NOTHING TO RUN` labels the PR without AI.
- **Not queued:** when every suite that ran `PASSED` and another could not be queued (for example, its pipeline is
  disabled), the PR gets `s/readiness-incomplete` without a retry, because a retry would run the passed suites again.
  Other runs that end without results are retried once.
- **Failures:** `copilot-autopilot-readiness-triage` gets the evidence Autopilot's test rounds use (failed jobs, error
  lines, failed tests, comparison logs for trim diagnostics, screenshots) from
  `.github/scripts/Get-RunTestsFailureEvidence.sh`, plus each failed test's history in the latest builds of the PR's base branch (`BASE_BRANCH`, default `main`) and
  other PRs' failed builds. Two independent GPT-6.2 Sol passes judge each failure; a failure is unrelated
  only when both say so.
- **Every verdict gets a label** and a comment laid out like Autopilot's (a headline, then collapsed
  **Results** and **Triage** sections): `ready-unrelated` → `s/ready-for-autopilot-run`; `not-ready` →
  `s/readiness-failed` (the comment pings the author; `/review autopilot` fixes those failures first, then runs the full loop); `blocked-base` → `s/readiness-blocked`; `incomplete` →
  `s/readiness-incomplete` (`/review readiness` retries). A new commit removes the verdict label.
- **Every verdict starts Autopilot**, `s/readiness-incomplete` included: Autopilot fixes the PR's own failures, opens
  unblock PRs for base branch breaks, and runs its own tests. The gate comments `/review autopilot` once per head, and
  not when a maintainer already did or an `s/autopilot-*` label is present. The sweep retries a comment that failed.
  A maintainer still starts it on PRs by mmitche, on PRs into branches other than `main` and `net<N>`, and on every PR
  when `AUTOPILOT_PUSH_TOKEN` is missing or `vars.AUTOPILOT_READINESS_AUTO_START` is `false`.
- **State** is one bot comment per PR with hidden `autopilot-readiness-*` markers (head SHA, state, run ids).
  `s/readiness-testing` marks a PR with a check in flight; it and the verdict labels stay outside
  `s/autopilot-*` on purpose, because every Autopilot stop path removes those labels.
- **Limits and switches:** at most 5 new runs per sweep (`vars.AUTOPILOT_READINESS_MAX_DISPATCH`) and 10 in flight
  (`vars.AUTOPILOT_READINESS_MAX_IN_FLIGHT`); an optional quiet period `vars.AUTOPILOT_READINESS_QUIET_MINUTES`
  (default 0). The events and the sweep only run when `vars.AUTOPILOT_READINESS_ENABLED` is `true` (it is); `vars.AUTOPILOT_READINESS_DISABLED` turns off
  everything, and `vars.AUTOPILOT_READINESS_DRY_RUN` (or the `dry_run` dispatch input) logs decisions only.
  Readiness runs count toward the run-tests workflows' daily AI credit caps.

## Merge-conflict resolution

When `main` or `net11` moves, open PRs targeting it that now conflict, drafts included, are rebased onto it
(`autopilot-conflicts.yml`, logic in `.github/scripts/autopilot-conflicts.js`). A maintainer can also comment
`/review resolve-conflicts` on any PR.

```mermaid
flowchart TD
    S["push to main/net11, hourly sweep,<br/>or /review resolve-conflicts"] --> E{"Eligible and<br/>conflicting?"}
    E -- "yes" --> M["Replay each commit onto the base with git merge-tree<br/>(or squash the net change), combining PublicAPI.Unshipped.txt"]
    M -- "clean" --> P{"Maintainers can push?"}
    M -- "conflicts only under src/" --> A["One-shot MAUI Autopilot round (GPT-6.2 Sol),<br/>resolve-conflicts mode"]
    M -- "conflicts outside src/" --> U["s/conflicts-unresolved"]
    A --> P
    P -- "yes" --> F["force-push with lease,<br/>conflicts labels removed"]
    P -- "no" --> FU["[autopilot] follow-up PR, original superseded and closed"]
```

- **Eligible automatically:** open (drafts included), targeting `main` or `net11`, updated in the last 30 days
  (`vars.AUTOPILOT_CONFLICTS_STALE_DAYS`), not by a bot (Autopilot's own `autopilot/pr-<n>` follow-ups excepted),
  not running an Autopilot loop (the loop resolves conflicts first) and not superseded. Every author is handled. A head that
  couldn't be resolved is tried again whenever its target branch has moved since that attempt (a push to it, or the
  hourly sweep), when the head changes, or when a maintainer comments `/review resolve-conflicts`. Resolution can run
  on the same PR any number of times.
- **Without AI first.** Each PR commit is replayed onto the latest target branch with `git merge-tree`, keeping its
  author, date and message. `PublicAPI.Unshipped.txt` conflicts are combined as in Autopilot's conflicts round (the
  base's entries, plus the PR's added ones, minus its removed ones). If a commit conflicts on its own, or the PR has
  merge commits, its net change is squashed into one commit by its first author, crediting the others. The result may
  only change files the PR changes. No PR code is checked out or run: git reads the commits in a bare clone.
- **AI for the rest.** Conflicts that remain, all under `src/`, start a one-shot MAUI Autopilot loop in
  `resolve-conflicts` mode (`<!-- maui-expert-autopilot-mode: resolve-conflicts -->` on its Started comment): one
  conflicts round squashes the PR's net change onto the base, has GPT-6.2 Sol resolve the conflicts and build what it
  can, and `publish_direct` force-pushes it (`publish: rebase`; files outside `src/` must be what Git merges on its
  own or the base's version). The loop then stops; it runs no expert review and no tests, and needs a free loop slot
  (20). Conflicts outside `src/` (solution files, `eng/`, workflows) are left to the author.
- **Pushing.** A PR maintainers can push to (this repository, or a fork with **Allow edits by maintainers**) is
  force-pushed with `AUTOPILOT_PUSH_TOKEN`, with a lease on the head that was evaluated, so CI and the readiness gate
  run on the new commit. Otherwise its net change continues in an `[autopilot]` follow-up PR from `autopilot/pr-<n>`
  (`s/autopilot-replacement-pr`), and the original is superseded and closed, as Autopilot does.
- **Labels** only mark a PR that has merge conflicts now, each with a `Merge conflicts` (or `MAUI Autopilot`)
  comment that explains it. A resolved PR gets a `Merge conflicts — Resolved` comment and no label, and each sweep
  removes `s/conflicts-unresolved` from PRs that no longer conflict:

  | Label | Meaning |
  |---|---|
  | `s/conflicts-resolving` | The PR conflicts, and the resolve-conflicts Autopilot round is running |
  | `s/conflicts-unresolved` | The PR conflicts, and the last attempt couldn't resolve it; the comment says why |

- **Readiness and Autopilot.** The readiness gate still skips conflicting PRs and ignores the resolve-conflicts
  loop's labels and comments, so it tests the rebased commit. `/review autopilot` keeps resolving conflicts as its
  first round (by merging the base in).
- **Limits and switches:** at most 10 rebases (`vars.AUTOPILOT_CONFLICTS_MAX_MECHANICAL`) and 3 AI rounds
  (`vars.AUTOPILOT_CONFLICTS_MAX_AI`) per run. Pushes and the hourly sweep only run when
  `vars.AUTOPILOT_CONFLICTS_ENABLED` is `true`; `vars.AUTOPILOT_CONFLICTS_DISABLED` turns off everything, and
  `vars.AUTOPILOT_CONFLICTS_DRY_RUN` (or the `dry_run` dispatch input) logs decisions only.

## Security

- Every step acts on behalf of the maintainer who commented `/review autopilot` (`requested_by`). maui-expert-autopilot, the expert
  reviewer (`Review-Expert.ps1`), and run-tests (`Invoke-RunTests.ps1`) each re-check that maintainer's write
  access. Only workflows in this repository can start a step as `github-actions[bot]`.
- The readiness gate dispatches `/review run-tests` as `github-actions[bot]` with `origin: readiness` and no
  requester, so no maintainer is checked or mentioned. Its own logic is deterministic and never checks out PR code;
  the triage agent has read-only permissions, reads the PR as data from the trusted default-branch checkout, and
  reports one verdict through a safe output that `autopilot-readiness.yml` applies only if the PR head is unchanged.
- The agent job has read-only GitHub permissions. Pushes, PRs, and comments go through gh-aw safe outputs, or for
  fork commits and conflict merges through `publish_direct`, and target only the PR being driven. Threat detection
  checks the patch first. For follow-ups, it checks the current PR number and verified head ref from the workflow,
  not the original PR number embedded in the branch name. The agent only changes files under
  `src/`, and it never merges, approves, retargets, or closes PRs.
- The Copilot CLI loads `.github/` and `AGENTS.md` from the trusted base checkout, overlaid on the PR checkout and
  hidden from git. A PR cannot change the agent's instructions.
- Commits pushed by gh-aw use `GITHUB_TOKEN`, so they don't start the full CI by themselves. The loop runs the selected tests
  through `/review run-tests`.
