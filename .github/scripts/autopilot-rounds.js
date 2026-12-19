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
  const since = comments
    .filter(c => (c.user?.type === 'User' && /^\s*\/review\s+autopilot\s*$/i.test(c.body || '')) ||
      (c.user?.login === BOT && /<!-- maui-expert-autopilot-result -->|^## MAUI Autopilot — Stopped/.test(c.body || '')))
    .map(c => c.created_at).sort().pop() || '';
  let round = reviews.filter(r => r.user?.login === BOT && (r.submitted_at || '') > since && blocking(r.body) > 0).length;
  round += comments.filter(c => c.user?.login === BOT && (c.created_at || '') > since &&
    /<!-- review-run-tests-head: [0-9a-f]{40} -->/.test(c.body || '') &&
    /<!-- run-tests-result: FAILED|alt="Result FAILED"/.test(c.body || '')).length;
  if (source === 'threads') round++;
  const triageOnly = round === cap + 1 && source === 'tests';
  return { round, triageOnly, capped: round > cap && source !== 'conflicts' && !triageOnly };
}

/** The loop requests the review again once; a second unassessed review on the same head stops it. */
const unassessedNote = (requester, review, head) => `## MAUI Autopilot — Stopped\n\n@${requester} ❌ The [MAUI expert review](${review.html_url}) ` +
  `assessed none of its dimensions twice on \`${head.slice(0, 7)}\`, so the PR is unreviewed. Comment \`/review autopilot\` to try again.`;

module.exports = { unassessed, unassessedTries, unassessedNote, countRounds };
