#!/usr/bin/env node
// Daily AI-credit and token usage report for the repository's gh-aw agentic workflows.
// See .github/docs/token-usage-report.md.
//
// Deterministic and agent-free: reads the `usage` artifact that every gh-aw run with an agent job uploads
// (per-call token_usage.jsonl written by the AWF API proxy), joins it with the REST run list, and renders one
// issue per day. No PR code is checked out or executed. Artifact content is treated as data: only numbers and a
// small set of validated strings reach the issue body.
//
// Usage:
//   node .github/scripts/token-usage-report.js [--date YYYY-MM-DD] [--repo owner/repo] [--out DIR]
//       [--publish] [--store]
// --date     Report day. The window is the 24 hours ending at 06:00 UTC on that day (default: today, UTC).
// --publish  Create or update the day's issue and close older reports (needs issues: write).
// --store    Save the day's snapshot to the memory/token-usage branch (needs contents: write).
// Without --publish/--store the report is only written to --out (default: ./token-usage-report).
'use strict';

const fs = require('fs');
const os = require('os');
const path = require('path');
const { execFileSync } = require('child_process');

const REPORT_LABEL = 's/token-usage-report';
const REPORT_LABEL_DESCRIPTION = 'Automated daily AI-credit and token usage report for agentic workflows';
const TITLE_PREFIX = '[MAUI token usage] ';
const MEMORY_BRANCH = 'memory/token-usage';
const WINDOW_END_HOUR_UTC = 6;
const HISTORY_DAYS = 28;
const PROXY_LOG = 'sandbox/firewall/logs/api-proxy-logs/token-usage.jsonl';
const PR_COST_DAYS = 7;
const MAX_PR_LOOKUPS = 150;
const BUDGET_ALERT_RATIO = 0.6;
const AIC_SPIKE_RATIO = 1.5;
const CALLS_SPIKE_RATIO = 2;
// Non-agentic helpers whose runs are counted (no tokens) because they drive the agentic loops.
const HELPER_WORKFLOWS = [
  'autopilot-readiness.yml',
  'autopilot-readiness-trigger.yml',
  'maui-expert-autopilot-watchdog.yml',
  'review-run-tests-dispatch.yml',
  'review-run-tests-results.yml',
  'review-trigger.yml',
  'review-trigger-recovery.yml',
  'pr-review-queue.yml',
];
// Labels whose application means an Autopilot loop finished; the first one counts as "ready".
const OUTCOME_LABELS = [
  's/autopilot-waiting-for-maintainer-review',
  's/autopilot-tests-fixed',
  's/autopilot-needs-maintainer-decision',
  's/autopilot-paused',
  's/ready-for-autopilot-run',
];

function parseArgs(argv) {
  const args = { publish: false, store: false, out: 'token-usage-report' };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--publish') args.publish = true;
    else if (a === '--store') args.store = true;
    else if (a === '--date' || a === '--repo' || a === '--out') args[a.slice(2)] = argv[++i];
    else throw new Error(`Unknown argument: ${a}`);
  }
  if (!args.date) args.date = new Date().toISOString().slice(0, 10);
  if (!/^\d{4}-\d{2}-\d{2}$/.test(args.date)) throw new Error(`--date must be YYYY-MM-DD, got ${args.date}`);
  args.repo = args.repo || process.env.GITHUB_REPOSITORY || 'dotnet/maui';
  if (!/^[\w.-]+\/[\w.-]+$/.test(args.repo)) throw new Error(`Invalid --repo ${args.repo}`);
  return args;
}

function reportWindow(date) {
  const end = new Date(`${date}T${String(WINDOW_END_HOUR_UTC).padStart(2, '0')}:00:00Z`);
  const start = new Date(end.getTime() - 24 * 3600 * 1000);
  return { start, end };
}

function addDays(date, days) {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

function githubToken() {
  if (process.env.GITHUB_TOKEN) return process.env.GITHUB_TOKEN;
  if (process.env.GH_TOKEN) return process.env.GH_TOKEN;
  return execFileSync('gh', ['auth', 'token'], { encoding: 'utf8' }).trim();
}

function createApi(token) {
  const base = process.env.GITHUB_API_URL || 'https://api.github.com';
  async function request(method, url, body, { raw = false, allow404 = false } = {}) {
    const full = url.startsWith('http') ? url : `${base}${url}`;
    for (let attempt = 1; ; attempt++) {
      let res;
      try {
        res = await fetch(full, {
          method,
          headers: {
            Authorization: `Bearer ${token}`,
            Accept: 'application/vnd.github+json',
            'X-GitHub-Api-Version': '2022-11-28',
            'User-Agent': 'maui-token-usage-report',
            ...(body ? { 'Content-Type': 'application/json' } : {}),
          },
          body: body ? JSON.stringify(body) : undefined,
        });
      } catch (e) {
        if (attempt >= 4) throw e;
        await sleep(2000 * attempt);
        continue;
      }
      if (allow404 && res.status === 404) return null;
      if ((res.status >= 500 || res.status === 429) && attempt < 4) {
        await sleep(2000 * attempt);
        continue;
      }
      if (!res.ok) throw new Error(`${method} ${full} -> HTTP ${res.status}: ${(await res.text()).slice(0, 300)}`);
      if (raw) return Buffer.from(await res.arrayBuffer());
      return { data: res.status === 204 ? null : await res.json(), link: res.headers.get('link') || '' };
    }
  }
  return {
    get: (url, opts) => request('GET', url, null, opts).then((r) => (r ? r.data : null)),
    send: (method, url, body) => request(method, url, body).then((r) => r.data),
    raw: (url) => request('GET', url, null, { raw: true }),
    // Yields every item of a paginated list; `key` selects the array in object responses.
    async *paginate(url, key) {
      let next = url;
      while (next) {
        const r = await request('GET', next, null);
        const items = key ? r.data[key] : r.data;
        for (const item of items || []) yield item;
        const m = /<([^>]+)>;\s*rel="next"/.exec(r.link);
        next = m ? m[1] : null;
      }
    },
  };
}

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms));
}

// Reads `max-ai-credits` from each gh-aw source so runs close to their per-run budget can be flagged.
function readBudgets(workflowDir) {
  const budgets = {};
  if (!fs.existsSync(workflowDir)) return budgets;
  for (const file of fs.readdirSync(workflowDir)) {
    if (!file.endsWith('.md')) continue;
    const text = fs.readFileSync(path.join(workflowDir, file), 'utf8');
    const m = /^max-ai-credits:\s*([0-9.]+)\s*([KkMm]?)\s*$/m.exec(text);
    if (!m) continue;
    const mult = { k: 1e3, m: 1e6 }[m[2].toLowerCase()] || 1;
    budgets[`.github/workflows/${file.replace(/\.md$/, '.lock.yml')}`] = Number(m[1]) * mult;
  }
  return budgets;
}

async function listWorkflows(api, repo) {
  const result = [];
  for await (const wf of api.paginate(`/repos/${repo}/actions/workflows?per_page=100`, 'workflows')) {
    const file = path.basename(wf.path);
    const agentic = file.endsWith('.lock.yml');
    if (agentic || HELPER_WORKFLOWS.includes(file)) result.push({ id: wf.id, name: wf.name, path: wf.path, agentic });
  }
  return result;
}

async function listRuns(api, repo, workflows, window) {
  const created = `${window.start.toISOString()}..${window.end.toISOString()}`;
  const runs = [];
  for (const wf of workflows) {
    const url = `/repos/${repo}/actions/workflows/${wf.id}/runs?per_page=100&created=${encodeURIComponent(created)}`;
    for await (const r of api.paginate(url, 'workflow_runs')) {
      runs.push({
        run_id: r.id,
        workflow: wf.name,
        workflow_path: wf.path,
        agentic: wf.agentic,
        event: r.event,
        status: r.status,
        conclusion: r.conclusion || r.status,
        attempt: r.run_attempt || 1,
        created_at: r.created_at,
        started_at: r.run_started_at || r.created_at,
        updated_at: r.updated_at,
        title: r.display_title || '',
        url: r.html_url,
      });
    }
  }
  return runs;
}

// Lists the repository's artifacts with this name newest-first until they predate the window by a safety margin
// (artifacts upload at the end of a run, so a run created in the window can upload after it ends).
async function listArtifacts(api, repo, name, window, runIds) {
  const stopBefore = new Date(window.start.getTime() - 6 * 3600 * 1000);
  const found = new Map();
  let olderPages = 0;
  for (let page = 1; page <= 200; page++) {
    const data = await api.get(`/repos/${repo}/actions/artifacts?name=${name}&per_page=100&page=${page}`);
    const items = data.artifacts || [];
    if (items.length === 0) break;
    let anyNewer = false;
    for (const a of items) {
      if (new Date(a.created_at) >= stopBefore) anyNewer = true;
      const runId = a.workflow_run && a.workflow_run.id;
      if (runId && runIds.has(runId) && !a.expired) {
        const prev = found.get(runId);
        if (!prev || new Date(a.created_at) > new Date(prev.created_at)) found.set(runId, a);
      }
    }
    olderPages = anyNewer ? 0 : olderPages + 1;
    if (olderPages >= 2) break;
  }
  return found;
}

function readJsonl(file) {
  if (!fs.existsSync(file)) return [];
  return fs
    .readFileSync(file, 'utf8')
    .split('\n')
    .filter((l) => l.trim())
    .map((l) => {
      try {
        return JSON.parse(l);
      } catch {
        return null;
      }
    })
    .filter(Boolean);
}

function num(v) {
  return typeof v === 'number' && Number.isFinite(v) ? v : 0;
}

// Sums per-call records. agent_usage.json's run-level `ai_credits` is 0 in gh-aw v0.86.2 while every call
// carries `ai_credits_this_response`, so the calls are the source of truth.
function summarizeCalls(records) {
  const s = { calls: 0, errors: 0, input: 0, cache_read: 0, cache_write: 0, output: 0, aic: 0, models: new Set() };
  for (const r of records) {
    if (r.event && r.event !== 'token_usage') continue;
    s.calls++;
    if (r.status && r.status !== 200) s.errors++;
    s.input += num(r.input_tokens);
    s.cache_read += num(r.cache_read_tokens);
    s.cache_write += num(r.cache_write_tokens);
    s.output += num(r.output_tokens);
    s.aic += num(r.ai_credits_this_response);
    if (typeof r.model === 'string' && /^[\w./:-]{1,80}$/.test(r.model)) s.models.add(r.model);
  }
  return s;
}

function parseUsageDir(dir) {
  // The `usage` artifact has agent/token_usage.jsonl; the `agent` artifact keeps the proxy's own log.
  const agentFile = [path.join(dir, 'agent', 'token_usage.jsonl'), path.join(dir, PROXY_LOG)].find((f) => fs.existsSync(f));
  const agent = summarizeCalls(agentFile ? readJsonl(agentFile) : []);
  const detection = summarizeCalls(readJsonl(path.join(dir, 'detection', 'token_usage.jsonl')));
  let ambient = 0;
  let blocked = 0;
  try {
    ambient = num(JSON.parse(fs.readFileSync(path.join(dir, 'agent_usage.json'), 'utf8')).ambient_context);
  } catch {}
  try {
    blocked = num(JSON.parse(fs.readFileSync(path.join(dir, 'activity', 'summary.json'), 'utf8')).firewall.blocked_requests);
  } catch {}
  return { agent, detection, ambient, blocked };
}

// Workflows whose gh-aw `conclusion` job is disabled (copilot-review-expert) upload no `usage` artifact, so
// their calls are read from the `agent` artifact; only the two usage files are extracted from it.
async function downloadUsage(api, artifact, tmpRoot) {
  const dir = path.join(tmpRoot, String(artifact.workflow_run.id));
  const zip = `${dir}.zip`;
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(zip, await api.raw(artifact.archive_download_url));
  const only = artifact.name === 'agent' ? ['agent_usage.json', PROXY_LOG, 'activity/summary.json'] : [];
  try {
    execFileSync('unzip', ['-qq', '-o', zip, ...only, '-d', dir], { stdio: ['ignore', 'ignore', 'pipe'] });
  } catch (e) {
    // unzip exits 11 when some of the requested files are absent; anything else is a real failure.
    if (e.status !== 11) throw e;
  }
  fs.rmSync(zip);
  // The artifact may nest its files under a `usage/` folder.
  return fs.existsSync(path.join(dir, 'usage')) ? path.join(dir, 'usage') : dir;
}

// Runs are attributed to a PR through the run name (e.g. "maui-expert-autopilot #12345"); see the run-name
// fields of the review workflows. Runs without one stay unattributed rather than guessed.
function prFromTitle(title) {
  const m = /#(\d{1,7})\b/.exec(title || '');
  return m ? Number(m[1]) : null;
}

function wasteClass(run) {
  if (run.conclusion === 'cancelled') return 'cancelled';
  if (['failure', 'timed_out', 'startup_failure'].includes(run.conclusion)) return 'failed';
  if (run.attempt > 1) return 'retried';
  return null;
}

function minutesBetween(a, b) {
  const ms = new Date(b) - new Date(a);
  return Number.isFinite(ms) && ms > 0 ? ms / 60000 : 0;
}

function round(v, digits = 1) {
  const f = 10 ** digits;
  return Math.round(v * f) / f;
}

function percentile(values, p) {
  if (values.length === 0) return 0;
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1)];
}

function median(values) {
  return percentile(values, 50);
}

// Effective Tokens from the GitHub blog post: uncached input + 0.1 x cache reads + 4 x output (model multiplier 1).
function effectiveTokens(r) {
  return Math.max(0, r.input - r.cache_read) + 0.1 * r.cache_read + 4 * r.output;
}

function buildRecords(runs, usageByRun, budgets) {
  return runs.map((run) => {
    const u = usageByRun.get(run.run_id);
    const rec = {
      ...run,
      pr: prFromTitle(run.title),
      wall_minutes: round(minutesBetween(run.started_at, run.updated_at)),
      has_usage: Boolean(u),
      calls: 0,
      errors: 0,
      input: 0,
      cache_read: 0,
      cache_write: 0,
      output: 0,
      aic: 0,
      detection_aic: 0,
      ambient: 0,
      firewall_blocked: 0,
      models: [],
    };
    if (u) {
      Object.assign(rec, {
        calls: u.agent.calls,
        errors: u.agent.errors,
        input: u.agent.input + u.detection.input,
        cache_read: u.agent.cache_read + u.detection.cache_read,
        cache_write: u.agent.cache_write + u.detection.cache_write,
        output: u.agent.output + u.detection.output,
        aic: round(u.agent.aic + u.detection.aic, 2),
        detection_aic: round(u.detection.aic, 2),
        ambient: u.ambient,
        firewall_blocked: u.blocked,
        models: [...new Set([...u.agent.models, ...u.detection.models])],
      });
    }
    rec.agent_ran = rec.calls > 0;
    rec.waste = wasteClass(rec);
    rec.budget = budgets[run.workflow_path] || null;
    return rec;
  });
}

function aggregateWorkflows(records) {
  const by = new Map();
  for (const r of records) {
    if (!by.has(r.workflow)) by.set(r.workflow, []);
    by.get(r.workflow).push(r);
  }
  const rows = [];
  for (const [workflow, rs] of by) {
    const agentRuns = rs.filter((r) => r.agent_ran);
    const sum = (k, list = rs) => list.reduce((a, r) => a + r[k], 0);
    const aic = sum('aic');
    const input = sum('input');
    rows.push({
      workflow,
      agentic: rs[0].agentic,
      runs: rs.length,
      agent_runs: agentRuns.length,
      no_agent_runs: rs.length - agentRuns.length,
      cancelled: rs.filter((r) => r.conclusion === 'cancelled').length,
      failed: rs.filter((r) => r.waste === 'failed').length,
      startup_failures: rs.filter((r) => r.conclusion === 'startup_failure').length,
      skipped: rs.filter((r) => r.conclusion === 'skipped').length,
      aic: round(aic, 1),
      aic_per_agent_run: agentRuns.length ? round(aic / agentRuns.length, 1) : 0,
      aic_p95: round(percentile(agentRuns.map((r) => r.aic), 95), 1),
      calls_per_agent_run: agentRuns.length ? round(sum('calls', agentRuns) / agentRuns.length, 1) : 0,
      calls_p99: percentile(agentRuns.map((r) => r.calls), 99),
      input,
      cache_read: sum('cache_read'),
      output: sum('output'),
      cache_pct: input ? round((100 * sum('cache_read')) / input, 1) : 0,
      tokens_per_call: sum('calls') ? Math.round(input / sum('calls')) : 0,
      effective_tokens: Math.round(rs.reduce((a, r) => a + effectiveTokens(r), 0)),
      wasted_aic: round(rs.filter((r) => r.waste).reduce((a, r) => a + r.aic, 0), 1),
      wall_minutes: round(sum('wall_minutes'), 0),
    });
  }
  return rows.sort((a, b) => b.aic - a.aic || b.runs - a.runs);
}

// Only agent runs are attributed: helper and pre-activation-only runs cost no AI credits.
function aggregatePrs(records) {
  const by = new Map();
  for (const r of records) {
    if (!r.pr || !r.agent_ran) continue;
    const p = by.get(r.pr) || { pr: r.pr, aic: 0, agent_runs: 0, runs: [] };
    p.aic += r.aic;
    if (r.agent_ran) {
      p.agent_runs++;
      p.runs.push(r.run_id);
    }
    by.set(r.pr, p);
  }
  for (const p of by.values()) p.aic = round(p.aic, 1);
  return [...by.values()].sort((a, b) => b.aic - a.aic);
}

async function prOutcomes(api, repo, prs, window) {
  const outcomes = {};
  for (const p of prs.slice(0, MAX_PR_LOOKUPS)) {
    let latest = null;
    try {
      for await (const ev of api.paginate(`/repos/${repo}/issues/${p.pr}/events?per_page=100`)) {
        if (ev.event !== 'labeled' || !ev.label || !OUTCOME_LABELS.includes(ev.label.name)) continue;
        const at = new Date(ev.created_at);
        if (at >= window.start && at < window.end && (!latest || at > latest.at)) latest = { label: ev.label.name, at };
      }
    } catch (e) {
      console.warn(`PR ${p.pr}: events unavailable (${e.message.slice(0, 120)})`);
      continue;
    }
    if (latest) outcomes[p.pr] = latest.label;
  }
  return outcomes;
}

async function loadHistory(api, repo, date) {
  const snapshots = [];
  for (let i = 1; i <= HISTORY_DAYS; i++) {
    const day = addDays(date, -i);
    const file = await api.get(`/repos/${repo}/contents/daily/${day}.json?ref=${encodeURIComponent(MEMORY_BRANCH)}`, {
      allow404: true,
    });
    if (!file || !file.content) continue;
    try {
      snapshots.push(JSON.parse(Buffer.from(file.content, 'base64').toString('utf8')));
    } catch {}
  }
  return snapshots;
}

function trendFor(history, days, pick) {
  const values = history.slice(0, days).map(pick).filter((v) => typeof v === 'number');
  return values.length ? values.reduce((a, b) => a + b, 0) / values.length : null;
}

function alerts(workflows, records, history) {
  const out = [];
  for (const w of workflows) {
    if (w.startup_failures >= 10) out.push(`${w.workflow}: ${w.startup_failures} runs failed at startup.`);
    if (!w.agent_runs) continue;
    const past = history
      .slice(0, 7)
      .map((s) => (s.workflows || []).find((x) => x.workflow === w.workflow))
      .filter((x) => x && x.agent_runs);
    if (past.length >= 3) {
      const medAic = median(past.map((x) => x.aic_per_agent_run));
      const medCalls = median(past.map((x) => x.calls_per_agent_run));
      if (medAic > 0 && w.aic_per_agent_run > AIC_SPIKE_RATIO * medAic)
        out.push(`${w.workflow}: ${w.aic_per_agent_run} AIC per agent run, ${round(w.aic_per_agent_run / medAic)}x its 7-day median of ${round(medAic)}.`);
      if (medCalls > 0 && w.calls_per_agent_run > CALLS_SPIKE_RATIO * medCalls)
        out.push(`${w.workflow}: ${w.calls_per_agent_run} model calls per run, ${round(w.calls_per_agent_run / medCalls)}x its 7-day median of ${round(medCalls)} (possible tool loop).`);
    }
  }
  for (const r of records) {
    if (r.budget && r.aic > BUDGET_ALERT_RATIO * r.budget)
      out.push(`${r.workflow} run ${r.run_id}: ${r.aic} AIC, ${Math.round((100 * r.aic) / r.budget)}% of its max-ai-credits budget of ${r.budget}.`);
  }
  return out;
}

function fmt(n) {
  if (n === null || n === undefined) return 'n/m';
  if (Math.abs(n) >= 1e6) return `${round(n / 1e6, 1)} M`;
  if (Math.abs(n) >= 1e4) return `${round(n / 1e3, 0)} K`;
  return n.toLocaleString('en-US', { maximumFractionDigits: 1 });
}

// AI credits are shown in full (rounded) so day-to-day differences stay visible.
function fmtAic(n) {
  if (n === null || n === undefined) return 'n/m';
  return Math.abs(n) >= 100 ? Math.round(n).toLocaleString('en-US') : n.toLocaleString('en-US', { maximumFractionDigits: 1 });
}

function pctChange(now, before) {
  if (before === null || before === undefined || before === 0) return 'n/m';
  const p = Math.round((100 * (now - before)) / before);
  return `${p >= 0 ? '+' : ''}${p}%`;
}

// Table cells only carry numbers, workflow names from the Actions API and fixed labels; escape the characters
// that would break a table or create mentions.
function cell(text) {
  return String(text).replace(/[|]/g, '&#124;').replace(/@/g, '&#64;').replace(/[\r\n]+/g, ' ');
}

function prLink(repo, pr) {
  // redirect.github.com links (as Dependabot uses) don't add a cross-reference to every PR every day.
  return `[PR ${pr}](https://redirect.github.com/${repo}/pull/${pr})`;
}

function runLink(repo, id) {
  return `[§${id}](https://github.com/${repo}/actions/runs/${id})`;
}

function render(ctx) {
  const { repo, date, window, totals, workflows, prs, outcomes, records, history, alertList, quality } = ctx;
  const y = history[0] ? history[0].overall.aic : null;
  const avg7 = trendFor(history, 7, (s) => s.overall.aic);
  const avg28 = trendFor(history, 28, (s) => s.overall.aic);
  const ready = prs.filter((p) => outcomes[p.pr] === OUTCOME_LABELS[0]);
  const readyCosts = ready.map((p) => p.cost7d);
  const wasteBy = {};
  for (const r of records) if (r.waste) wasteBy[r.waste] = round((wasteBy[r.waste] || 0) + r.aic, 1);
  const L = [];
  L.push(`### Summary — ${date}`);
  L.push('');
  L.push(`Window: ${window.start.toISOString().slice(0, 16)}Z → ${window.end.toISOString().slice(0, 16)}Z.`);
  L.push('');
  L.push(`- Total: **${fmtAic(totals.aic)} AIC (~$${(totals.aic / 100).toFixed(2)})** across ${totals.runs} runs, ${totals.agent_runs} of which ran an agent · ${fmt(totals.input)} input tokens (${totals.cache_pct}% cache reads) · ${fmt(totals.output)} output tokens · ${totals.calls} model calls`);
  L.push(`- Change: ${pctChange(totals.aic, y)} vs yesterday · ${pctChange(totals.aic, avg7)} vs the 7-day average · ${pctChange(totals.aic, avg28)} vs the 28-day average`);
  L.push(
    `- PRs that reached \`${OUTCOME_LABELS[0]}\`: **${ready.length}**` +
      (ready.length ? `, median **${fmtAic(round(median(readyCosts)))} AIC per PR** over its last ${PR_COST_DAYS} days (p90 ${fmtAic(round(percentile(readyCosts, 90)))})` : '')
  );
  const wasted = Object.values(wasteBy).reduce((a, b) => a + b, 0);
  L.push(
    `- Wasted AIC: **${fmtAic(round(wasted))}** (${totals.aic ? round((100 * wasted) / totals.aic) : 0}%)` +
      (Object.keys(wasteBy).length ? ` · ${Object.entries(wasteBy).map(([k, v]) => `${k} ${fmtAic(v)}`).join(' · ')}` : '')
  );
  L.push('');
  if (alertList.length) {
    L.push('> [!WARNING]');
    for (const a of alertList.slice(0, 15)) L.push(`> - ${cell(a)}`);
    if (alertList.length > 15) L.push(`> - … and ${alertList.length - 15} more (see the snapshot)`);
    L.push('');
  }
  if (quality.length) {
    L.push('> [!NOTE]');
    for (const q of quality) L.push(`> ${cell(q)}`);
    L.push('');
  }
  L.push('### By workflow');
  L.push('');
  L.push('| Workflow | Runs (agent) | AIC | AIC/agent run | p95 | Calls/run | Tokens/call | Cache % | Wasted AIC | Cancelled / failed | Δ AIC vs 7d |');
  L.push('|---|---|---|---|---|---|---|---|---|---|---|');
  for (const w of workflows.filter((x) => x.agentic)) {
    const past = trendFor(history, 7, (s) => ((s.workflows || []).find((x) => x.workflow === w.workflow) || {}).aic);
    L.push(
      `| ${cell(w.workflow)} | ${w.runs} (${w.agent_runs}) | ${fmtAic(w.aic)} | ${fmtAic(w.aic_per_agent_run)} | ${fmtAic(w.aic_p95)} | ${w.calls_per_agent_run} | ${fmt(w.tokens_per_call)} | ${w.cache_pct} | ${fmtAic(w.wasted_aic)} | ${w.cancelled} / ${w.failed} | ${pctChange(w.aic, past)} |`
    );
  }
  L.push('');
  const helpers = workflows.filter((x) => !x.agentic);
  if (helpers.length) {
    L.push('<details><summary>Helper workflows (no tokens)</summary>');
    L.push('');
    L.push('| Workflow | Runs | Skipped | Cancelled | Failed | Startup failures | Wall minutes |');
    L.push('|---|---|---|---|---|---|---|');
    for (const w of helpers) L.push(`| ${cell(w.workflow)} | ${w.runs} | ${w.skipped} | ${w.cancelled} | ${w.failed} | ${w.startup_failures} | ${fmt(w.wall_minutes)} |`);
    L.push('');
    L.push('</details>');
    L.push('');
  }
  L.push('<details><summary>Top PRs by AIC</summary>');
  L.push('');
  if (prs.length) {
    L.push(`| PR | Outcome in window | Agent runs | AIC today | AIC last ${PR_COST_DAYS} days | Runs |`);
    L.push('|---|---|---|---|---|---|');
    for (const p of prs.slice(0, 10))
      L.push(`| ${prLink(repo, p.pr)} | ${outcomes[p.pr] ? `\`${outcomes[p.pr]}\`` : '–'} | ${p.agent_runs} | ${fmtAic(p.aic)} | ${fmtAic(p.cost7d)} | ${p.runs.slice(0, 4).map((id) => runLink(repo, id)).join(' ')} |`);
  } else {
    L.push('No run in the window carried a PR number in its run name.');
  }
  const unattributed = records.filter((r) => r.agent_ran && !r.pr);
  L.push('');
  L.push(`Unattributed agent runs: ${unattributed.length} (${fmtAic(round(unattributed.reduce((a, r) => a + r.aic, 0)))} AIC).`);
  L.push('');
  L.push('</details>');
  L.push('');
  L.push('<details><summary>Top runs by AIC</summary>');
  L.push('');
  L.push('| Run | Workflow | PR | AIC | Calls | Input | Output | Conclusion |');
  L.push('|---|---|---|---|---|---|---|---|');
  for (const r of [...records].sort((a, b) => b.aic - a.aic).slice(0, 10))
    L.push(`| ${runLink(repo, r.run_id)} | ${cell(r.workflow)} | ${r.pr ? prLink(repo, r.pr) : '–'} | ${fmtAic(r.aic)} | ${r.calls} | ${fmt(r.input)} | ${fmt(r.output)} | ${cell(r.conclusion)} |`);
  L.push('');
  L.push('</details>');
  L.push('');
  const wasteRuns = records.filter((r) => r.waste && r.agent_ran).sort((a, b) => b.aic - a.aic);
  L.push(`<details><summary>Wasted agent runs (${wasteRuns.length})</summary>`);
  L.push('');
  if (wasteRuns.length) {
    L.push('| Run | Workflow | Class | AIC |');
    L.push('|---|---|---|---|');
    for (const r of wasteRuns.slice(0, 20)) L.push(`| ${runLink(repo, r.run_id)} | ${cell(r.workflow)} | ${r.waste} | ${fmtAic(r.aic)} |`);
  } else {
    L.push('None.');
  }
  L.push('');
  L.push('</details>');
  L.push('');
  L.push('<details><summary>Method</summary>');
  L.push('');
  L.push('- AIC (AI Credits, 1 AIC = $0.01) is the sum of `ai_credits_this_response` over every model call in the run\'s `usage` artifact (agent and threat detection). The run-level `ai_credits` in `agent_usage.json` is not used because it reads 0.');
  L.push('- Effective tokens = uncached input + 0.1 × cache reads + 4 × output. Today: ' + fmt(totals.effective_tokens) + '.');
  L.push('- "Wasted" covers runs that were cancelled (including superseded by a newer run), failed, or re-run (attempt > 1). Runs without a `usage` artifact never reached the agent and cost no AIC.');
  L.push(`- PRs come from the run name. "AIC last ${PR_COST_DAYS} days" adds the stored daily snapshots. The outcome is the last Autopilot result label applied in the window.`);
  L.push(`- Snapshot: \`${MEMORY_BRANCH}:daily/${date}.json\`. Built by \`.github/scripts/token-usage-report.js\`; see \`.github/docs/token-usage-report.md\`.`);
  L.push('');
  L.push('</details>');
  L.push('');
  L.push(`Label: \`${REPORT_LABEL}\` marks this automated daily AI-credit report. It is closed when the next day's report is published; no action is needed.`);
  return L.join('\n');
}

async function putFile(api, repo, filePath, content, message) {
  const existing = await api.get(`/repos/${repo}/contents/${filePath}?ref=${encodeURIComponent(MEMORY_BRANCH)}`, { allow404: true });
  await api.send('PUT', `/repos/${repo}/contents/${filePath}`, {
    message,
    branch: MEMORY_BRANCH,
    content: Buffer.from(content).toString('base64'),
    ...(existing && existing.sha ? { sha: existing.sha } : {}),
  });
}

async function ensureMemoryBranch(api, repo) {
  const ref = await api.get(`/repos/${repo}/git/ref/heads/${MEMORY_BRANCH}`, { allow404: true });
  if (ref) return;
  // An orphan branch: it shares no history with the default branch and is never merged.
  const blob = await api.send('POST', `/repos/${repo}/git/blobs`, {
    content: 'Daily snapshots written by .github/scripts/token-usage-report.js. Not for merging.\n',
    encoding: 'utf-8',
  });
  const tree = await api.send('POST', `/repos/${repo}/git/trees`, { tree: [{ path: 'README.md', mode: '100644', type: 'blob', sha: blob.sha }] });
  const commit = await api.send('POST', `/repos/${repo}/git/commits`, { message: 'Start the token usage history', tree: tree.sha, parents: [] });
  await api.send('POST', `/repos/${repo}/git/refs`, { ref: `refs/heads/${MEMORY_BRANCH}`, sha: commit.sha });
}

async function publishIssue(api, repo, date, body) {
  const label = await api.get(`/repos/${repo}/labels/${encodeURIComponent(REPORT_LABEL)}`, { allow404: true });
  if (!label) await api.send('POST', `/repos/${repo}/labels`, { name: REPORT_LABEL, color: 'ededed', description: REPORT_LABEL_DESCRIPTION });
  const title = `${TITLE_PREFIX}${date}`;
  const open = [];
  for await (const issue of api.paginate(`/repos/${repo}/issues?state=open&labels=${encodeURIComponent(REPORT_LABEL)}&per_page=100`)) {
    if (!issue.pull_request) open.push(issue);
  }
  let current = open.find((i) => i.title === title);
  const previous = open.filter((i) => i !== current && i.title.startsWith(TITLE_PREFIX) && i.title < title);
  const prevLink = previous.length ? `\n\nPrevious report: ${previous.sort((a, b) => (a.title < b.title ? 1 : -1))[0].html_url}` : '';
  if (current) {
    await api.send('PATCH', `/repos/${repo}/issues/${current.number}`, { body: body + prevLink });
  } else {
    current = await api.send('POST', `/repos/${repo}/issues`, { title, body: body + prevLink, labels: [REPORT_LABEL] });
  }
  for (const old of previous) {
    await api.send('POST', `/repos/${repo}/issues/${old.number}/comments`, { body: `Superseded by ${current.html_url}.` });
    await api.send('PATCH', `/repos/${repo}/issues/${old.number}`, { state: 'closed', state_reason: 'completed' });
  }
  return current.html_url;
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  const window = reportWindow(args.date);
  const api = createApi(githubToken());
  const quality = [];
  const repoRoot = path.resolve(__dirname, '..', '..');
  const budgets = readBudgets(path.join(repoRoot, '.github', 'workflows'));

  const workflows = await listWorkflows(api, args.repo);
  const runs = await listRuns(api, args.repo, workflows, window);
  console.log(`${runs.length} runs of ${workflows.length} workflows in the window`);

  const agenticIds = new Set(runs.filter((r) => r.agentic).map((r) => r.run_id));
  const artifacts = await listArtifacts(api, args.repo, 'usage', window, agenticIds);
  const withoutUsage = new Set([...agenticIds].filter((id) => !artifacts.has(id)));
  const agentArtifacts = await listArtifacts(api, args.repo, 'agent', window, withoutUsage);
  for (const [id, a] of agentArtifacts) artifacts.set(id, a);
  console.log(`${artifacts.size} usage artifacts (${agentArtifacts.size} read from the agent artifact)`);
  if (agentArtifacts.size)
    quality.push(`${agentArtifacts.size} runs uploaded no usage artifact (their gh-aw conclusion job is disabled); their calls come from the agent artifact's proxy log and exclude threat detection.`);
  const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'token-usage-'));
  const usageByRun = new Map();
  let failedDownloads = 0;
  for (const a of artifacts.values()) {
    try {
      usageByRun.set(a.workflow_run.id, parseUsageDir(await downloadUsage(api, a, tmpRoot)));
    } catch (e) {
      failedDownloads++;
      console.warn(`run ${a.workflow_run.id}: usage artifact unreadable (${e.message.slice(0, 120)})`);
    }
  }
  fs.rmSync(tmpRoot, { recursive: true, force: true });
  if (failedDownloads) quality.push(`${failedDownloads} usage artifacts could not be read; those runs count as 0 AIC.`);
  const inProgress = runs.filter((r) => r.status !== 'completed').length;
  if (inProgress) quality.push(`${inProgress} runs were still in progress at report time; their usage is not included.`);

  const records = buildRecords(runs, usageByRun, budgets);
  const history = await loadHistory(api, args.repo, args.date);
  if (history.length === 0) quality.push('No earlier snapshots were found, so trend columns read n/m.');

  const workflowRows = aggregateWorkflows(records);
  const prs = aggregatePrs(records);
  for (const p of prs) {
    p.cost7d = round(p.aic + history.slice(0, PR_COST_DAYS - 1).reduce((a, s) => a + ((s.prs || {})[p.pr] || 0), 0), 1);
  }
  const outcomes = await prOutcomes(api, args.repo, prs, window);
  if (prs.length > MAX_PR_LOOKUPS) quality.push(`Outcomes were looked up for the ${MAX_PR_LOOKUPS} most expensive of ${prs.length} PRs.`);

  const sum = (k) => records.reduce((a, r) => a + r[k], 0);
  const totals = {
    runs: records.length,
    agent_runs: records.filter((r) => r.agent_ran).length,
    calls: sum('calls'),
    aic: round(sum('aic'), 1),
    input: sum('input'),
    cache_read: sum('cache_read'),
    output: sum('output'),
    cache_pct: sum('input') ? round((100 * sum('cache_read')) / sum('input'), 1) : 0,
    effective_tokens: Math.round(records.reduce((a, r) => a + effectiveTokens(r), 0)),
    wasted_aic: round(records.filter((r) => r.waste).reduce((a, r) => a + r.aic, 0), 1),
  };
  const alertList = alerts(workflowRows, records, history);
  const body = render({ repo: args.repo, date: args.date, window, totals, workflows: workflowRows, prs, outcomes, records, history, alertList, quality });

  const snapshot = {
    schema: 'maui-token-usage/v1',
    date: args.date,
    window: { start: window.start.toISOString(), end: window.end.toISOString() },
    overall: totals,
    workflows: workflowRows,
    prs: Object.fromEntries(prs.map((p) => [p.pr, p.aic])),
    outcomes,
    alerts: alertList,
    data_quality: quality,
  };
  fs.mkdirSync(args.out, { recursive: true });
  fs.writeFileSync(path.join(args.out, 'report.md'), body);
  fs.writeFileSync(path.join(args.out, `${args.date}.json`), JSON.stringify(snapshot, null, 1));
  fs.writeFileSync(path.join(args.out, `runs-${args.date}.jsonl`), records.map((r) => JSON.stringify(r)).join('\n') + '\n');
  console.log(`Total ${totals.aic} AIC over ${totals.agent_runs} agent runs; report written to ${args.out}`);

  if (args.store) {
    try {
      await ensureMemoryBranch(api, args.repo);
      await putFile(api, args.repo, `daily/${args.date}.json`, JSON.stringify(snapshot, null, 1), `Token usage snapshot ${args.date}`);
      await putFile(
        api,
        args.repo,
        `runs/${args.date}.jsonl`,
        records.filter((r) => r.has_usage).map((r) => JSON.stringify(r)).join('\n') + '\n',
        `Token usage runs ${args.date}`
      );
    } catch (e) {
      // The workflow also uploads the snapshot as an artifact, so a blocked branch write loses no data.
      console.warn(`::warning::Could not store the snapshot on ${MEMORY_BRANCH}: ${e.message.slice(0, 200)}`);
    }
  }
  if (args.publish) console.log(`Published ${await publishIssue(api, args.repo, args.date, body)}`);
}

if (require.main === module) {
  main().catch((e) => {
    console.error(e.stack || String(e));
    process.exit(1);
  });
}

module.exports = { reportWindow, summarizeCalls, prFromTitle, wasteClass, effectiveTokens, aggregateWorkflows, render };
