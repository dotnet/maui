// Shared by the MAUI Autopilot readiness gate (autopilot-readiness.js) and maui-expert-autopilot.
//
// A fork PR maintainers can't push to ("Allow edits by maintainers" is off) can't be rebased onto its target branch,
// so it continues in an [autopilot] follow-up PR from autopilot/pr-<number>: one commit with the PR's net change on
// the latest target branch (the tree of GitHub's test-merge), authored by the contributor with Co-authored-by
// credits. The original PR gets a "Superseded by" comment and is closed. Only PRs that change nothing outside src/
// (and no protected file) get a follow-up, so PR code never puts workflow or build changes onto a branch of this repo.
//
// Returns { followUp } (the new or existing follow-up PR, already open), { pending } (GitHub is still computing the
// test-merge; try again later), or { reason } (why no follow-up was opened). Never throws for an expected refusal.
'use strict';

const PROTECTED = /^(package\.json|global\.json|NuGet\.Config|Directory\.Packages\.props|package-lock\.json|yarn\.lock|CODEOWNERS|README\.md|CONTRIBUTING\.md|CHANGELOG\.md|SECURITY\.md|CODE_OF_CONDUCT\.md|AGENTS\.md|DESIGN\.md)$/;

/**
 * @param {object} o
 * @param {object} o.github  Octokit with the workflow token (reads, comments, closing the original).
 * @param {object} o.push    Octokit with AUTOPILOT_PUSH_TOKEN (writes the branch, opens the follow-up PR).
 * @param {object} o.repo    { owner, repo }
 * @param {object} o.pr      The original PR, as returned by pulls.get.
 * @param {number} o.behind  How many commits the PR head is behind its target branch.
 * @param {string} o.title   Heading of the "Superseded by" comment, e.g. "MAUI Autopilot".
 * @param {string} o.why     What continues in the follow-up, e.g. "its tests" or "Autopilot".
 * @param {string} o.marker  Hidden marker for the follow-up PR body.
 * @param {boolean} [o.dryRun]
 * @param {object} o.core
 */
module.exports = async ({ github, push, repo, pr, behind, title, why, marker, dryRun = false, core }) => {
  const number = pr.number;
  const files = await github.paginate(github.rest.pulls.listFiles, { ...repo, pull_number: number, per_page: 100 });
  const outside = files.filter(f => [f.filename, f.previous_filename].filter(Boolean).some(n => !/^src\//.test(n) || PROTECTED.test(n.split('/').pop())));
  if (outside.length) return { reason: `it changes files outside \`src/\` (${outside.slice(0, 3).map(f => `\`${f.filename}\``).join(', ')}), so no follow-up PR was opened` };
  if (pr.mergeable === false) return { reason: 'it conflicts with the target branch, so no follow-up PR was opened' };
  if (!pr.merge_commit_sha) return { pending: true };
  const { data: merge } = await github.rest.git.getCommit({ ...repo, commit_sha: pr.merge_commit_sha });
  if (merge.parents.length !== 2 || merge.parents[1].sha !== pr.head.sha) return { pending: true };
  const branch = `autopilot/pr-${number}`;
  if (dryRun) { core.info(`[dry run] #${number}: open a follow-up PR from ${branch} and close #${number}`); return { followUp: null }; }

  const commits = await github.paginate(github.rest.pulls.listCommits, { ...repo, pull_number: number, per_page: 100 });
  const first = commits[0]?.commit.author || { name: pr.user.login, email: `${pr.user.id}+${pr.user.login}@users.noreply.github.com` };
  const credits = [...new Set(commits.map(c => c.commit.author).filter(a => a?.email && !/\[bot\]/.test(a.name || '')).map(a => `Co-authored-by: ${a.name} <${a.email}>`))];
  const { data: commit } = await push.rest.git.createCommit({ ...repo, tree: merge.tree.sha, parents: [merge.parents[0].sha],
    author: { name: first.name, email: first.email, date: new Date().toISOString() },
    message: `Changes from #${number} by @${pr.user.login}\n\nSquashed onto the latest ${pr.base.ref} by ${title}; the net change is the same.\n\n${credits.join('\n')}` });
  await push.rest.git.updateRef({ ...repo, ref: `heads/${branch}`, sha: commit.sha, force: true })
    .catch(() => push.rest.git.createRef({ ...repo, ref: `refs/heads/${branch}`, sha: commit.sha }));

  const { data: open } = await github.rest.pulls.list({ ...repo, state: 'open', head: `${repo.owner}:${branch}`, per_page: 1 });
  let followUp = open[0];
  if (!followUp) {
    ({ data: followUp } = await push.rest.pulls.create({ ...repo, head: branch, base: pr.base.ref,
      title: `[autopilot] ${pr.title.replace(/^\s*\[autopilot\]\s*/i, '')}`,
      body: `Finishes #${number} by @${pr.user.login}, rebased on the latest \`${pr.base.ref}\`. @${pr.user.login} is credited as a co-author.\n\n` +
        `- [x] **Let the MAUI agent address review feedback and fix remaining issues on this PR.**\n\n${marker}` }));
    await github.rest.issues.addLabels({ ...repo, issue_number: followUp.number, labels: ['agentic-workflows'] }).catch(() => {});
  }
  await github.rest.issues.createComment({ ...repo, issue_number: number, body: `## ${title} \u2014 Superseded by #${followUp.number}\n\n` +
    `This branch is ${behind} commit(s) behind \`${pr.base.ref}\`, and maintainers can't push to it (**Allow edits by maintainers** is off), so ${why} continue in #${followUp.number}. ` +
    `It carries these changes on the latest \`${pr.base.ref}\`, and @${pr.user.login} is credited as a co-author of its commit. Thank you for the contribution! Closing in favour of #${followUp.number}.` });
  await github.rest.pulls.update({ ...repo, pull_number: number, state: 'closed' });
  core.info(`#${number}: superseded by follow-up #${followUp.number}.`);
  return { followUp };
};

module.exports.PROTECTED = PROTECTED;

/**
 * Brings a PR that is behind its target branch up to date, for maui-expert-autopilot: rebases it (or merges the
 * target branch in when the rebase conflicts) with the push token, or, for a fork maintainers can't push to, continues
 * in a follow-up PR. Returns { behind, method: 'REBASE' | 'MERGE' }, { behind, followUp }, or {} when nothing changed.
 */
module.exports.update = async ({ github, push, repo, pr, head, core }) => {
  const behind = (await github.rest.repos.compareCommitsWithBasehead({ ...repo, basehead: `${pr.base.ref}...${head}` }).catch(() => null))?.data.behind_by;
  if (!(behind > 0)) return {};
  if (pr.head.repo?.full_name !== pr.base.repo.full_name && !pr.maintainer_can_modify) {
    const result = await module.exports({ github, push, repo, pr, behind, title: 'MAUI Autopilot', why: 'Autopilot and its tests',
      marker: `<!-- maui-expert-autopilot-follow-up: ${pr.number} -->`, core });
    if (result.reason) core.info(`#${pr.number}: no follow-up PR: ${result.reason}.`);
    return result.followUp ? { behind, followUp: result.followUp } : {};
  }
  for (const method of ['REBASE', 'MERGE']) {
    try {
      await push.graphql('mutation($id: ID!, $oid: GitObjectID!, $m: PullRequestBranchUpdateMethod!) { updatePullRequestBranch(input: { pullRequestId: $id, expectedHeadOid: $oid, updateMethod: $m }) { clientMutationId } }',
        { id: pr.node_id, oid: head, m: method });
      return { behind, method };
    } catch (e) { core.warning(`#${pr.number}: ${method} onto ${pr.base.ref} failed: ${e.message}`); }
  }
  return {};
};
