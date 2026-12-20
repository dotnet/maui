# Token usage report

`.github/workflows/token-usage-report.yml` publishes a daily issue, **`[MAUI token usage] YYYY-MM-DD`**, about the
AI credits (AIC) and tokens that the repository's gh-aw agentic workflows used. Those include MAUI Autopilot, the
standalone expert review, `/review run-tests` (GPT-6.2 Sol and MAI Code 2), readiness triage, issue triage, the CI
fixers and the leak hunters.

The report itself uses no AI. `.github/scripts/token-usage-report.js` is a deterministic Node script, and the
workflow checks out no PR code and runs none.

## Label

| Label | Meaning |
|---|---|
| `s/token-usage-report` | Marks the automated daily AI-credit report. Publishing the next day's report closes the previous one; no action is needed |

## What the report contains

- **Totals for the window**: the 24 hours ending at 06:00 UTC on the report day. It shows AIC (1 AIC = $0.01), input
  tokens with their cache-read share, output tokens, model calls, and runs (all runs and runs that reached the
  agent), compared with yesterday and the 7- and 28-day averages.
- **By workflow**: AIC, AIC per agent run, p95, model calls per run, tokens per call, cache-read %, wasted AIC,
  cancelled and failed runs, and the change against the 7-day average. Helper workflows (readiness gate, watchdog,
  trigger and dispatch workflows) are listed with run counts only, because they use no tokens.
- **Top PRs** (from the run name, see below): AIC that day and over the last 7 days, and the Autopilot result
  label applied during the window. The cost of PRs that reached `s/autopilot-waiting-for-maintainer-review` is
  summarized at the top.
- **Top runs**, and **wasted runs**: runs that were cancelled (including runs superseded by a newer run), failed or
  were re-run.
- **Alerts**:
  - a workflow whose AIC per agent run is more than 1.5 times its 7-day median;
  - a workflow whose model calls per run are more than 2 times its median (a likely tool loop);
  - a run above 60 % of its `max-ai-credits`;
  - ten or more startup failures.

## How the numbers are collected

1. The REST API lists every run created in the window. It covers each gh-aw workflow (`*.lock.yml`) and the helper
   workflows that drive them.
2. Each gh-aw run with an agent job uploads a `usage` artifact. Its `agent/token_usage.jsonl` is written by the AWF
   API proxy and has one line per model call: model, input, cache-read, cache-write and output tokens, and
   `ai_credits_this_response`.
   - AIC is the **sum of the per-call values**, not the run-level field in `agent_usage.json`.
   - The standalone expert review disables its gh-aw `conclusion` job, so it uploads no `usage` artifact. For runs
     like that, the same per-call log is read from the `agent` artifact
     (`sandbox/firewall/logs/api-proxy-logs/token-usage.jsonl`). Threat detection isn't included for those runs.
3. Runs are attributed to a PR through their run name. The review workflows (`maui-expert-autopilot`,
   `copilot-review-expert`, `copilot-review-run-tests`, `copilot-review-run-tests-mai` and
   `copilot-autopilot-readiness-triage`) set `run-name: "<workflow> #<PR>"`. Runs without a PR number are reported as
   unattributed, never guessed.
4. Effective tokens follow the GitHub blog post: uncached input + 0.1 × cache reads + 4 × output.

Anything that could not be measured, such as an unreadable artifact or a run still in progress, is listed under
the summary. It is not counted as zero.

## Where the history is kept

Each day's snapshot is saved to the orphan branch **`memory/token-usage`**, which is never merged:

- `daily/YYYY-MM-DD.json`: totals, per-workflow rows, per-PR AIC, outcomes and alerts. The trend columns and the
  7-day PR cost read these snapshots.
- `runs/YYYY-MM-DD.jsonl`: one record for each run with usage.

The workflow also uploads the snapshot as the `token-usage-report` artifact, kept for 90 days, so a blocked branch
write loses nothing.

## Running it by hand

- **Backfill or rerun a day**: dispatch **Token usage report** with `date` set to `YYYY-MM-DD`. A rerun updates
  that day's issue instead of opening a second one. Clear `publish` to produce only the artifact.
- **Locally** (read-only):
  `node .github/scripts/token-usage-report.js --date YYYY-MM-DD --out /tmp/report` uses `gh auth token` and writes
  `report.md`, the snapshot and the run records. `--publish` and `--store` write to the repository.

## Using the numbers

Compare runs of the same workflow over several days before you conclude anything. Workload varies (a five-line PR
against a 200-line one), so use calls per run together with tokens per call:

- Steady calls per run and falling tokens per call mean the workflow got more efficient.
- Both falling together may only mean it did less work.

A change that lowers AIC but changes verdicts or labels on comparable PRs is a regression.
