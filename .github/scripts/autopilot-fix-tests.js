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

const testsComments = comments => comments.filter(c => isBot(c) && /<!-- review-run-tests-head: [0-9a-f]{40} -->/.test(c.body || ''));
const failed = c => /<!-- run-tests-result: FAILED -->|alt="Result FAILED"/.test(c.body || '');

// Failed test runs of this loop: each one gets a fix round. The run the loop started from (usually the readiness
// gate's, posted before the command) counts too.
const loopFailures = (comments, since) => {
  const all = testsComments(comments);
  const before = all.filter(c => (c.created_at || '') < since).pop();
  return all.filter(c => failed(c) && ((c.created_at || '') >= since || c === before));
};

// The number of the fix round for the current failed run.
const round = (comments, since) => loopFailures(comments, since).length || 1;

const commitLink = (pr, head) => `[\`${head.slice(0, 7)}\`](${pr.html_url}/commits/${head})`;

// Result comment when every selected test passes (or the AI found none to run) on the head.
const done = ({ pr, head, tests, results, comments, since }) => {
  const none = results.length && results.every(r => r === 'NOTHING TO RUN');
  const selectionOnly = results.includes('SELECTION ONLY');
  const fixed = loopFailures(comments, since).length;
  const headline = fixed
    ? `The tests that failed on this PR now pass, after ${fixed} fix round${fixed === 1 ? '' : 's'}.`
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
