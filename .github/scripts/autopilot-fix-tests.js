// MAUI Autopilot fix-tests mode: `/review autopilot fix-tests` (.github/workflows/maui-expert-autopilot.md).
// The loop skips the MAUI expert review and review threads and only makes the PR's failing tests pass:
// tests -> fix -> tests ... until they pass, then labels the PR s/autopilot-tests-fixed so a maintainer can start
// the full `/review autopilot`. Kept out of the workflow's inline script, which is near GitHub's 21 KB limit.
// See .github/docs/maui-expert-autopilot.md.

// Group 1 is set for the fix-tests mode.
const COMMAND = /^\s*\/review\s+autopilot(?:\s+(fix-tests))?\s*$/i;
// On the loop's Started comment, so steps dispatched without a command comment keep the mode.
const MARK = '<!-- maui-expert-autopilot-mode: fix-tests -->';
const LABEL = 's/autopilot-tests-fixed';
const ROUNDS = 6;

const isBot = c => c.user?.login === 'github-actions[bot]';
const isStart = c => (c.user?.type === 'User' && COMMAND.test(c.body || '')) ||
  (isBot(c) && (c.body || '').startsWith('## MAUI Autopilot — Started'));

// Whether the newest loop start (a /review autopilot command or a Started comment) is fix-tests.
const isFixTests = comments => {
  const start = comments.filter(isStart).sort((a, b) => (a.created_at < b.created_at ? -1 : a.created_at > b.created_at ? 1 : 0)).pop();
  return !!start && (!!COMMAND.exec(start.body || '')?.[1] || (isBot(start) && (start.body || '').includes(MARK)));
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
const done = ({ pr, head, tests, results, comments }) => {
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
  return ['## MAUI Autopilot — Tests fixed', '', `${headline} A maintainer can now start \`/review autopilot\` for the full MAUI expert review loop.`, '',
    '<details><summary>Results</summary>', '', '| | |', '|---|---|',
    `| Tests | ${none ? `[No UI or device tests affected](${tests.html_url})` : selectionOnly ? `[Selected](${tests.html_url}); this repository can't run them` : `[Passed](${tests.html_url})`} on ${commitLink(pr, head)} |`,
    `| Fix rounds | ${fixed} |`,
    '| Expert review | Not run in this mode |',
    '', '</details>'].join('\n');
};

// Result comment after ROUNDS fix rounds with tests still failing.
const stopped = ({ pr, head, tests, requester }) => ['## MAUI Autopilot — Stopped', '',
  `@${requester} ❌ Stopped after ${ROUNDS} fix rounds with failing tests left. Decide how to continue, or push a fix and comment \`/review autopilot fix-tests\`.`, '',
  '<details><summary>Results</summary>', '', '| | |', '|---|---|',
  `| Tests | ${tests ? `[Failed](${tests.html_url})` : 'Not run'} on ${commitLink(pr, head)} |`,
  `| Fix rounds | ${ROUNDS} |`,
  '', '</details>'].join('\n');

module.exports = { COMMAND, MARK, LABEL, ROUNDS, isFixTests, round, done, stopped };
