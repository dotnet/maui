// Unanswered unresolved review threads from trusted reviewers, on any head, for maui-expert-autopilot's state step.
// Kept out of the workflow's inline script, which is near GitHub's 21 KB expression limit.
'use strict';

const TRUSTED_BOTS = ['github-actions', 'github-actions[bot]', 'copilot-pull-request-reviewer', 'MauiBot', 'maui-bot'];

/** @returns {Promise<{ open: number, lastReply: string }>} replies from before `loopStart` don't count as answers. */
module.exports = async ({ github, repo, number, loopStart }) => {
  const { repository } = await github.graphql(`query($owner: String!, $repo: String!, $number: Int!) {
    repository(owner: $owner, name: $repo) { pullRequest(number: $number) { reviewThreads(last: 100) { nodes {
      isResolved comments(first: 30) { nodes { body createdAt authorAssociation author { login } } } } } } } }`, { ...repo, number });
  const threads = repository.pullRequest.reviewThreads.nodes;
  const isAutopilot = c => ['github-actions', 'github-actions[bot]'].includes(c.author?.login) && /MAUI Autopilot/.test(c.body || '');
  // Replies from before this loop don't count.
  const answered = c => isAutopilot(c) && (c.createdAt || '') >= loopStart;
  const open = threads.filter(t => {
    const first = t.comments.nodes[0];
    if (t.isResolved || !first || isAutopilot(first) || /doesn't block MAUI Autopilot/.test(first.body || '')) return false;
    const trusted = TRUSTED_BOTS.includes(first.author?.login) || ['OWNER', 'MEMBER', 'COLLABORATOR'].includes(first.authorAssociation);
    return trusted && !t.comments.nodes.slice(1).some(answered);
  }).length;
  const lastReply = threads.flatMap(t => t.comments.nodes.slice(1).filter(answered).map(c => c.createdAt)).sort().pop() || '';
  return { open, lastReply };
};
