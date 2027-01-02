// MAUI Autopilot fix-tests phase (.github/workflows/maui-expert-autopilot.md). The loop skips the MAUI expert review
// and review threads and only makes the PR's failing tests pass: tests -> fix -> tests ... until they pass. Modes:
// - 'readiness': `/review autopilot` on a PR whose latest readiness verdict is not-ready (s/readiness-failed). Once the
//   tests pass, the same loop continues with the full expert review loop.
// - 'fix-tests': `/review autopilot fix-tests`. Once the tests pass, the loop stops with s/autopilot-tests-fixed.
// Kept out of the workflow's inline script, which is near GitHub's 21 KB limit. See .github/docs/maui-expert-autopilot.md.

// Group 1 is set for the fix-tests mode.
const COMMAND = /^\s*\/review\s+autopilot(?:\s+(fix-tests))?\s*$/i;
// On the loop's Started comment (fix-tests, readiness) or its switch to the full loop (full), so steps dispatched
// without a command comment keep the mode.
const MARK = '<!-- maui-expert-autopilot-mode: fix-tests -->';
const FULL_MARK = '<!-- maui-expert-autopilot-mode: full -->';
const MODE = /<!-- maui-expert-autopilot-mode: ([a-z-]+) -->/;
const LABEL = 's/autopilot-tests-fixed';
const ROUNDS = 6;

const isBot = c => c.user?.login === 'github-actions[bot]';
const isStart = c => (c.user?.type === 'User' && COMMAND.test(c.body || '')) ||
  (isBot(c) && ((c.body || '').startsWith('## MAUI Autopilot — Started') || MODE.test(c.body || '')));
const byTime = (a, b) => (a.created_at < b.created_at ? -1 : a.created_at > b.created_at ? 1 : 0);

// Whether the readiness gate's latest verdict before `at` is not-ready, and no Autopilot loop ran since: a loop that
// already ran owns the PR's tests, so a later /review autopilot is the full loop.
const readinessFailed = (comments, at) => {
  const verdict = comments.filter(c => isBot(c) && (c.body || '').includes('<!-- autopilot-readiness -->') && (c.created_at || '') <= at).pop();
  if (!verdict || !(verdict.body || '').includes('<!-- autopilot-readiness-state: not-ready -->')) return false;
  const decided = verdict.updated_at || verdict.created_at;
  // Any Autopilot activity counts: a loop started from the queue posts no Started comment.
  const ran = c => (c.user?.type === 'User' && COMMAND.test(c.body || '')) || (isBot(c) &&
    ((c.body || '').startsWith('## MAUI Autopilot — Started') || /<!-- maui-expert-autopilot-(status|result|updated|mode: [a-z-]+) -->/.test(c.body || '')));
  return !comments.some(c => ran(c) && c.created_at > decided && c.created_at < at);
};

// The comment that judged every failed test on `head` unrelated before the loop switched to the full loop.
const UNRELATED = head => `<!-- maui-expert-autopilot-unrelated: ${head} -->`;
const unrelatedAt = (comments, head) => comments.filter(c => isBot(c) && (c.body || '').includes(UNRELATED(head))).pop();

// The mode of the newest loop start (a /review autopilot command, a Started or mode-switch comment): 'fix-tests',
// 'readiness' or '' (full loop); null when the PR has no loop start (a follow-up PR continues its original's loop).
const mode = comments => {
  const start = comments.filter(isStart).sort(byTime).pop();
  if (!start) return null;
  if (isBot(start)) { const m = MODE.exec(start.body || '')?.[1] || ''; return m === 'full' ? '' : m; }
  return COMMAND.exec(start.body || '')?.[1] ? 'fix-tests' : readinessFailed(comments, start.created_at) ? 'readiness' : '';
};

// The loop's rounds count from the last command, result or Stopped comment, as in the full loop, so a loop that
// reopens or restarts gets its own rounds.
const since = comments => comments.filter(c => (c.user?.type === 'User' && COMMAND.test(c.body || '')) ||
  (isBot(c) && /<!-- maui-expert-autopilot-result -->|^## MAUI Autopilot — Stopped/.test(c.body || ''))).map(c => c.created_at).sort().pop() || '';

// Fix rounds that ran: a tests round always posts its triage table (or why it published nothing) as a comment.
// Rebasing the branch, retries and test runs don't count.
const fixRounds = comments => {
  const from = since(comments);
  return comments.filter(c => isBot(c) && (c.created_at || '') > from && /gh-aw-agentic-workflow: maui-expert-autopilot,/.test(c.body || '')).length;
};

// The number of the next fix round.
const round = comments => fixRounds(comments) + 1;

const commitLink = (pr, head) => `[\`${head.slice(0, 7)}\`](${pr.html_url}/commits/${head})`;

// Result comment when every selected test passes (or the AI found none to run) on the head.
// `full`: the readiness mode continues with the full loop instead of stopping.
const done = ({ pr, head, tests, results, comments, full = false }) => {
  const none = results.length && results.every(r => r === 'NOTHING TO RUN');
  const selectionOnly = results.includes('SELECTION ONLY');
  const fixed = fixRounds(comments);
  const from = since(comments);
  // Autopilot rebased (or merged) the branch onto its latest base during this loop.
  const update = comments.find(c => isBot(c) && (c.created_at || '') > from && (c.body || '').includes('<!-- maui-expert-autopilot-updated -->'));
  const updated = !!update;
  // A failed test run before the update (usually the readiness gate's) is what the update cleared.
  const cleared = updated && comments.some(c => isBot(c) && (c.created_at || '') < update.created_at && /<!-- review-run-tests-head: [0-9a-f]{40} -->/.test(c.body || '') &&
    /<!-- run-tests-result: FAILED -->|alt="Result FAILED"/.test(c.body || ''));
  const base = `\`${pr.base?.ref || 'base'}\``;
  const headline = fixed
    ? `The tests that failed on this PR now pass, after ${fixed} fix round${fixed === 1 ? '' : 's'}${updated ? ` and an update of the branch to the latest ${base}` : ''}.`
    : cleared
    ? `The tests pass after Autopilot updated the branch to the latest ${base}, which cleared the earlier failures; no fix round was needed.`
    : 'The relevant tests already pass on this PR; nothing needed fixing.';
  return [`## MAUI Autopilot — Tests fixed${full ? ', continuing with the full review' : ''}`, '',
    `${headline} ${full ? 'The loop continues with the MAUI expert review, fix rounds and tests until the PR is ready for maintainer review.' : 'A maintainer can now start `/review autopilot` for the full MAUI expert review loop.'}`, '',
    '<details><summary>Results</summary>', '', '| | |', '|---|---|',
    `| Tests | ${none ? `[No UI or device tests affected](${tests.html_url})` : selectionOnly ? `[Selected](${tests.html_url}); this repository can't run them` : `[Passed](${tests.html_url})`} on ${commitLink(pr, head)} |`,
    `| Fix rounds | ${fixed} |`,
    `| Expert review | ${full ? 'Next' : 'Not run in this mode'} |`,
    '', '</details>', ...(full ? ['', FULL_MARK] : [])].join('\n');
};

// Result comment after ROUNDS fix rounds with tests still failing.
const stopped = ({ pr, head, tests, requester, command = '/review autopilot fix-tests' }) => ['## MAUI Autopilot — Stopped', '',
  `@${requester} ❌ Stopped after ${ROUNDS} fix rounds with failing tests left. Decide how to continue, or push a fix and comment \`${command}\`.`, '',
  '<details><summary>Results</summary>', '', '| | |', '|---|---|',
  `| Tests | ${tests ? `[Failed](${tests.html_url})` : 'Not run'} on ${commitLink(pr, head)} |`,
  `| Fix rounds | ${ROUNDS} |`,
  '', '</details>'].join('\n');

// A /review autopilot on a readiness-failed PR continues in a replacement PR on the latest base (autopilot-follow-up.js
// with `replace`), so Autopilot never pushes to the original. Returns the replacement's number, or 0 when the loop
// continues on the original: GitHub refused or hasn't computed the test merge, or the PR changes files outside src/.
// That is said once per loop, and not tried again.
const NO_REPLACEMENT = '<!-- maui-expert-autopilot-replacement: none -->';
const replace = async ({ github, push, repo, pr, since, core, comment }) => {
  const comments = await github.paginate(github.rest.issues.listComments, { ...repo, issue_number: pr.number, per_page: 100 });
  if (comments.some(c => isBot(c) && (c.created_at || '') >= since && (c.body || '').includes(NO_REPLACEMENT))) return 0;
  const followUp = require('./autopilot-follow-up.js');
  let result = {};
  for (let attempt = 0, p = pr; attempt < 4; attempt++) {
    result = await followUp({ github, push, repo, pr: p, behind: 0, title: 'MAUI Autopilot', why: 'Autopilot',
      marker: `<!-- maui-expert-autopilot-follow-up: ${pr.number} -->`, replace: true, core });
    if (!result.pending) break;
    await new Promise(r => setTimeout(r, 5000));
    p = (await github.rest.pulls.get({ ...repo, pull_number: pr.number })).data;
  }
  if (result.followUp) return result.followUp.number;
  await comment(`## MAUI Autopilot — Continuing on this PR\n\nAutopilot couldn't open a replacement PR (${result.reason || 'GitHub hasn\'t computed the PR\'s test merge yet'}), so it fixes the failing tests on this PR instead.\n\n${NO_REPLACEMENT}`);
  return 0;
};

module.exports = { COMMAND, MARK, FULL_MARK, LABEL, ROUNDS, mode, round, done, stopped, unrelatedAt, replace };
