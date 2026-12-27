// The "Ready for maintainer review" result of the full MAUI Autopilot loop (.github/workflows/maui-expert-autopilot.md),
// also used when it stops. Resolves threads Autopilot answered "✅ Fixed" and lists the ones that still need a decision.
// Kept out of the workflow's inline script, which is near GitHub's 21 KB expression limit.
module.exports = async ({ github, core, repo, number, pr, head }, review, testsCell, why = '') => {
  const { repository } = await github.graphql(`query($owner: String!, $repo: String!, $number: Int!) {
    repository(owner: $owner, name: $repo) { pullRequest(number: $number) { reviewThreads(last: 100) { nodes {
      id isResolved comments(first: 30) { nodes { url body author { login } } } } } } } }`, { ...repo, number });
  const isBot = c => ['github-actions', 'github-actions[bot]'].includes(c?.author?.login);
  const title = c => (c.body || '').replace(/<[^>]+>/g, '').replace(/\*\*\[[a-z]+\]\s*/i, '').replace(/[*`_]/g, '')
    .split('\n').map(l => l.trim()).find(l => l) || 'Review thread';
  let resolved = 0;
  const undecided = [];
  for (const t of repository.pullRequest.reviewThreads.nodes) {
    const reply = t.comments.nodes.slice(1).filter(c => isBot(c) && /MAUI Autopilot|Expert Autopilot|maui-expert-autopilot/.test(c.body || '')).pop();
    if (!reply && !(why && !t.isResolved && isBot(t.comments.nodes[0]) && !/doesn't block/.test(t.comments.nodes[0].body))) continue;
    if (reply && !t.isResolved && reply.body.includes('✅ Fixed')) {
      try {
        await github.graphql('mutation($id: ID!) { resolveReviewThread(input: { threadId: $id }) { thread { isResolved } } }', { id: t.id });
        t.isResolved = true;
      } catch (e) { core.warning(`Could not resolve ${t.id}: ${e.message}`); }
    }
    if (t.isResolved) resolved++;
    else {
      const text = title(t.comments.nodes[0]);
      undecided.push(`[${text.length > 80 ? text.slice(0, 77) + '...' : text}](${t.comments.nodes[0].url})`);
    }
  }
  return ['## MAUI Autopilot — Ready for maintainer review', ...(why ? ['', why] : []), '',
    '<details><summary>Results</summary>', '', '| | |', '|---|---|',
    `| Expert review | ${review} on [\`${head.slice(0, 7)}\`](${pr.html_url}/commits/${head}) |`,
    `| Tests | ${testsCell} |`,
    `| Review threads | ${resolved + undecided.length === 0 ? 'None' : `${resolved} resolved` + (undecided.length ? `, ${undecided.length} need${undecided.length === 1 ? 's' : ''} a decision` : '')} |`,
    '', '</details>',
    ...(undecided.length ? ['', '<details><summary>Needs a decision</summary>', '', why ? 'Not fixed; a reply in the thread says why, if it has one.' : 'Left unchanged; the reason is in each thread.', '', ...undecided.map(u => `- ${u}`), '', '</details>'] : []),
  ].join('\n');
};
