// Round accounting for maui-expert-autopilot's state step, kept out of the inline script because GitHub limits an
// expression value (the whole github-script body) to about 21 KB.
'use strict';

const BOT = 'github-actions[bot]';
const isExpertReview = r => r.user?.login === BOT && (r.body || '').startsWith('## Expert Review');

/** A review whose dimension workers all failed assessed nothing; it is not a clean review. */
const unassessed = r => /Source assessment incomplete \(0\/\d+ dimensions\)/.test(r?.body || '');

/** How many unassessed expert reviews the loop has received on this head since it started. */
function unassessedTries({ reviews, head, loopStart }) {
  return reviews.filter(r => isExpertReview(r) && r.commit_id === head && unassessed(r) && (r.submitted_at || '') >= loopStart).length;
}

/**
 * Fix rounds since the last `/review autopilot` or the previous loop's result: every expert review with blocking
 * findings, every failed test run (each starts a tests round), and a threads round. Counting only blocking reviews
 * left tests rounds after a non-blocking review uncapped.
 *
 * The 7th round, when it is for failed tests, is triage-only: it publishes no fix, but failures the PR doesn't cause
 * can still finish the loop as ready. Any later round is past the cap and stops.
 *
 * @returns {{ round: number, triageOnly: boolean, capped: boolean }}
 */
function countRounds({ reviews, comments, source, blocking, cap = 6 }) {
  const since = loopSince(comments);
  let round = reviews.filter(r => r.user?.login === BOT && (r.submitted_at || '') > since && blocking(r.body) > 0).length;
  round += comments.filter(c => c.user?.login === BOT && (c.created_at || '') > since &&
    /<!-- review-run-tests-head: [0-9a-f]{40} -->/.test(c.body || '') &&
    /<!-- run-tests-result: FAILED|alt="Result FAILED"/.test(c.body || '')).length;
  if (source === 'threads') round++;
  const triageOnly = round === cap + 1 && source === 'tests';
  return { round, triageOnly, since, capped: round > cap && source !== 'conflicts' && !triageOnly };
}

/** When this loop's rounds started: the last `/review autopilot`, the previous loop's result, or the switch from the
 * fix-tests phase to the full loop (autopilot-fix-tests.js). */
function loopSince(comments) {
  return comments
    .filter(c => (c.user?.type === 'User' && /^\s*\/review\s+autopilot\s*$/i.test(c.body || '')) ||
      (c.user?.login === BOT && /<!-- maui-expert-autopilot-(result|mode: full) -->|^## MAUI Autopilot — Stopped/.test(c.body || '')))
    .map(c => c.created_at).sort().pop() || '';
}

/**
 * How much the fix rounds of this loop grew the PR: non-merge commits authored by github-actions[bot] since the loop
 * started (a rebase keeps the author date). Fixes that keep growing the PR (new modes, switches, special cases) are a
 * design question for a maintainer, not more rounds, so the loop stops before another round once either holds:
 * - its fix commits added MAX_NET or more net lines (additions minus deletions), or
 * - the PR is GROWTH_FACTOR times or more its size before them (lines changed, PR additions plus deletions), and the
 *   fixes added at least MIN_GROWTH net lines, so a small fix that gains its UI test (a test page and an NUnit test,
 *   usually under 200 lines) can still finish.
 * #39495 grew by 19,000 lines over its loops, #41953 by 2,000 and #41863 by about 3x; the other PRs that stopped at
 * the round cap stayed under 1,200.
 * @returns {Promise<{ net: number, before: number, total: number, stop: string }>} `stop` says why, or is ''.
 */
const MAX_NET = 1000;
const GROWTH_FACTOR = 3;
const MIN_GROWTH = 200;
async function growth({ github, repo, number, since, pr }) {
  const commits = await github.paginate(github.rest.pulls.listCommits, { ...repo, pull_number: number, per_page: 100 });
  const fixes = commits.filter(c => c.parents.length === 1 && c.commit.author?.name === BOT && (c.commit.author?.date || '') > since);
  let net = 0, changed = 0;
  for (const c of fixes) {
    const stats = (await github.rest.repos.getCommit({ ...repo, ref: c.sha })).data.stats || {};
    net += (stats.additions || 0) - (stats.deletions || 0);
    changed += (stats.additions || 0) + (stats.deletions || 0);
  }
  const total = (pr.additions || 0) + (pr.deletions || 0);
  // Measure the diff before the first fix: subtracting every fix's changes counts lines a later round rewrote twice.
  // The compare API lists at most 300 files, so keep the subtraction as a lower bound.
  let before = Math.max(total - changed, 1);
  if (fixes.length) {
    const { files = [] } = (await github.rest.repos.compareCommitsWithBasehead({ ...repo, basehead: `${pr.base.sha}...${fixes[0].parents[0].sha}` })).data;
    before = Math.max(before, files.reduce((sum, f) => sum + f.additions + f.deletions, 0));
  }
  const stop = net >= MAX_NET ? `this loop's fixes already add ${net} net lines`
    : total >= GROWTH_FACTOR * before && net >= MIN_GROWTH ? `this loop's fixes grew the PR from ${before} to ${total} changed lines`
    : '';
  return { net, before, total, stop };
}

/** The loop requests the review again once; a second unassessed review on the same head stops it. */
const unassessedNote = (requester, review, head) => `## MAUI Autopilot — Stopped\n\n@${requester} ❌ The [MAUI expert review](${review.html_url}) ` +
  `assessed none of its dimensions twice on \`${head.slice(0, 7)}\`, so the PR is unreviewed. Comment \`/review autopilot\` to try again.`;

/**
 * The Stopped comment for a loop past the round cap or the growth limit: what is left, with the review and test links.
 * `ready` is the state step's result-comment builder; `grown` is growth()'s reason when the growth limit stopped it.
 */
async function stopNote({ ready, expert, blocking, source, requester, tests, grown }) {
  const n = expert ? blocking(expert.body) : 0;
  const left = [n && `${n} blocking review finding${n === 1 ? '' : 's'}`, source === 'tests' && 'failing tests',
    source === 'threads' && 'unanswered review threads'].filter(Boolean);
  const why = grown ? `Stopped because ${grown}` : 'Stopped after 6 fix rounds';
  const next = grown ? 'A maintainer should check the approach before more rounds: decide how to continue' : 'Decide how to continue';
  return (await ready(expert ? `[${n || 'No'} blocking finding${n === 1 ? '' : 's'}](${expert.html_url})` : 'Not reviewed',
    tests ? `[${/run-tests-result: FAILED/.test(tests.body) ? 'Failed' : 'Not failed'}](${tests.html_url})` : 'Not run',
    `@${requester} ❌ ${why}${left.length ? ` with ${left.join(' and ')} left` : ''}. ${next}, or push a fix and comment \`/review autopilot\`.`))
    .replace('— Ready for maintainer review', '— Stopped');
}

module.exports = { stopNote,  unassessed, unassessedTries, unassessedNote, countRounds, loopSince, growth, MAX_NET, GROWTH_FACTOR, MIN_GROWTH };
