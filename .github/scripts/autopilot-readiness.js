// MAUI Autopilot readiness gate (.github/workflows/autopilot-readiness.yml).
//
// Runs `/review run-tests` on the latest commit of PRs that are ready for review and labels them
// `s/ready-for-autopilot-run` when the tests pass, or when AI triage (copilot-autopilot-readiness-triage)
// shows every failure is unrelated to the PR. A new commit stops the run for the previous one.
// Maintainers still start `/review autopilot` themselves. See .github/docs/maui-expert-autopilot.md.
//
// The state of each PR lives in one bot comment (the record) with hidden markers, keyed by head SHA.
'use strict';

const READY_LABEL = 's/ready-for-autopilot-run';
// Must stay outside s/autopilot-*: every Autopilot stop path removes all of those labels.
const TESTING_LABEL = 's/readiness-testing';
const MARK = '<!-- autopilot-readiness -->';
// Body marker of a follow-up PR the gate opened for a fork PR it couldn't rebase.
const FOLLOW_UP = /<!-- autopilot-readiness-follow-up: ([1-9][0-9]*) -->/;
// Files a follow-up branch in this repository may not change (as for MAUI Autopilot's follow-up PRs).
const PROTECTED = /^(package\.json|global\.json|NuGet\.Config|Directory\.Packages\.props|package-lock\.json|yarn\.lock|CODEOWNERS|README\.md|CONTRIBUTING\.md|CHANGELOG\.md|SECURITY\.md|CODE_OF_CONDUCT\.md|AGENTS\.md|DESIGN\.md)$/;
const DENIED_AUTHORS = ['simonrozsival'];
const RUN_TESTS_WORKFLOW = 'copilot-review-run-tests.lock.yml';
const TRIAGE_WORKFLOW = 'copilot-autopilot-readiness-triage.lock.yml';
const FINAL_STATES = ['ready', 'not-ready', 'blocked-base', 'incomplete'];
const ACTIVE_STATES = ['testing', 'triaging'];
// Each verdict's label, so maintainers can see the outcome (and filter on it) without opening the PR.
const LABELS = {
  [READY_LABEL]: ['0E8A16', 'Readiness tests passed on the latest commit: a maintainer can start /review autopilot'],
  [TESTING_LABEL]: ['C5DEF5', 'The readiness gate is running /review run-tests on the latest commit'],
  's/readiness-failed': ['B60205', 'Readiness gate: tests on the latest commit fail because of this PR'],
  's/readiness-blocked': ['FBCA04', 'Readiness gate: a break on the base branch kept the selected tests from running'],
  's/readiness-incomplete': ['D4C5F9', 'Readiness gate: could not decide; a maintainer can comment /review readiness'],
};
const VERDICTS = {
  'ready-unrelated': { state: 'ready', title: 'Ready for Autopilot', label: READY_LABEL },
  'not-ready': { state: 'not-ready', title: 'Not ready', label: 's/readiness-failed' },
  'blocked-base': { state: 'blocked-base', title: 'Blocked by the base branch', label: 's/readiness-blocked' },
  incomplete: { state: 'incomplete', title: 'Could not decide', label: 's/readiness-incomplete' },
};
const VERDICT_LABELS = Object.values(VERDICTS).map(v => v.label);

const field = (body, name) => (new RegExp(`<!-- autopilot-readiness-${name}: ([^>]*?) -->`).exec(body || '') || [])[1] || '';
const minutesSince = iso => (Date.now() - Date.parse(iso)) / 60000;
const neutralize = text => String(text || '').replace(/@(?=[A-Za-z0-9])/g, '@\u200b');

module.exports = async ({ github, context, core, getOctokit }) => {
  const repo = context.repo;
  const env = process.env;
  const dryRun = env.DRY_RUN === 'true';
  const maxDispatch = Number(env.MAX_DISPATCH) || 5;
  const maxInFlight = Number(env.MAX_IN_FLIGHT) || 10;
  // Tests start as soon as a PR is ready; raise this to wait for pushes to settle first.
  const quietMinutes = Number(env.QUIET_MINUTES || 0);
  const { data: repository } = await github.rest.repos.get(repo);
  const defaultBranch = repository.default_branch;
  const supportCache = new Map();
  let dispatched = 0;
  let inFlight = null;

  const act = async (what, fn) => {
    if (dryRun) return core.info(`[dry run] ${what}`);
    core.info(what);
    return fn();
  };

  const ensureLabel = (name, color, description) =>
    github.rest.issues.createLabel({ ...repo, name, color, description }).catch(() => {});

  const addLabel = async (number, name) => {
    if (LABELS[name]) await ensureLabel(name, ...LABELS[name]);
    await github.rest.issues.addLabels({ ...repo, issue_number: number, labels: [name] });
  };
  const removeLabel = (number, name) => github.rest.issues.removeLabel({ ...repo, issue_number: number, name }).catch(() => {});

  const listComments = number => github.paginate(github.rest.issues.listComments, { ...repo, issue_number: number, per_page: 100 });
  const isBot = c => c.user?.login === 'github-actions[bot]';

  const getRecord = comments => {
    const c = comments.filter(c => isBot(c) && (c.body || '').includes(MARK)).pop();
    if (!c) return null;
    return {
      comment: c, sha: field(c.body, 'sha'), state: field(c.body, 'state'),
      runs: field(c.body, 'runs').split(',').filter(r => /^[0-9]+$/.test(r)),
      attempts: Number(field(c.body, 'attempts')) || 0, at: field(c.body, 'at') || c.updated_at,
      // The gate dispatched this head's /review run-tests itself (not a reused maintainer or Autopilot run).
      own: field(c.body, 'own') === 'true',
    };
  };

  // The same layout as MAUI Autopilot's comments: a title, one headline, then collapsed sections.
  const render = ({ sha, state, title, text, rows = [], details = '', runs = [], attempts = 0, own = false }) => [
    `## MAUI Autopilot readiness — ${title}`, '', text, '',
    ...(rows.length ? ['<details><summary>Results</summary>', '', '| | |', '|---|---|', ...rows.map(([k, v]) => `| ${k} | ${v} |`), '', '</details>', ''] : []),
    ...(details ? ['<details><summary>Triage</summary>', '', details, '', '</details>', ''] : []),
    MARK,
    `<!-- autopilot-readiness-sha: ${sha} -->`,
    `<!-- autopilot-readiness-state: ${state} -->`,
    `<!-- autopilot-readiness-runs: ${runs.join(',')} -->`,
    `<!-- autopilot-readiness-attempts: ${attempts} -->`,
    `<!-- autopilot-readiness-own: ${own} -->`,
    `<!-- autopilot-readiness-at: ${new Date().toISOString()} -->`,
  ].join('\n');

  // Progress edits the record in place; a verdict is a new comment (so the author is notified) and hides the old one.
  const writeRecord = async (number, record, next, { notify = false } = {}) => {
    const body = render(next);
    return act(`#${number}: record ${next.state} for ${next.sha.slice(0, 7)}`, async () => {
      if (record && !notify) return (await github.rest.issues.updateComment({ ...repo, comment_id: record.comment.id, body })).data;
      const { data } = await github.rest.issues.createComment({ ...repo, issue_number: number, body });
      if (record)
        await github.graphql('mutation($id: ID!) { minimizeComment(input: { subjectId: $id, classifier: OUTDATED }) { minimizedComment { isMinimized } } }',
          { id: record.comment.node_id }).catch(() => {});
      return data;
    });
  };

  // True when the base branch's maui-pr-uitests pipeline builds run-tests dispatch branches (see RunTests.Common.ps1).
  const baseSupportsRunTests = async ref => {
    if (supportCache.has(ref)) return supportCache.get(ref);
    let supported = false;
    try {
      const { data } = await github.rest.repos.getContent({ ...repo, path: 'eng/pipelines/ci-uitests.yml', ref, mediaType: { format: 'raw' } });
      const text = String(data);
      supported = /^\s*-\s*run-tests\/\*\s*$/m.test(text) && text.includes('/eng/pipelines/common/run-tests-request.yml');
    } catch (e) {
      core.warning(`Could not read the ${ref} pipeline: ${e.message}`);
    }
    supportCache.set(ref, supported);
    return supported;
  };

  const ineligible = async (pr, files) => {
    const author = pr.user?.login || '';
    if (pr.state !== 'open') return 'the PR is not open';
    if (pr.user?.type === 'Bot' || /\[bot\]$/.test(author)) return 'the PR is from a bot';
    if (DENIED_AUTHORS.includes(author.toLowerCase())) return `PRs by @${author} are excluded`;
    if ((/^\s*\[autopilot\]/i.test(pr.title) || /^autopilot\//.test(pr.head.ref)) && !FOLLOW_UP.test(pr.body || '')) return 'the PR is an Autopilot follow-up';
    if (!files.some(f => /^src\//.test(f.filename))) return 'the PR changes no files under `src/`';
    // run-tests builds the PR's test-merge commit, which GitHub doesn't create while the PR conflicts.
    if (pr.mergeable === false && pr.mergeable_state === 'dirty') return `the PR has merge conflicts with \`${pr.base.ref}\`; resolve them and push`;
    if (!(await baseSupportsRunTests(pr.base.ref))) return `\`/review run-tests\` can't run on PRs that target \`${pr.base.ref}\` yet`;
    return '';
  };

  // Fork PR code is pushed to a run-tests/* branch of this repository and built on Azure DevOps. Without a
  // maintainer's command, only do that for authors with write access, or when maui-pr already ran on this head.
  const trustedForAutomaticRun = async pr => {
    if (pr.head.repo?.full_name === `${repo.owner}/${repo.repo}`) return true;
    const { data: permission } = await github.rest.repos.getCollaboratorPermissionLevel({ ...repo, username: pr.user.login }).catch(() => ({ data: {} }));
    if (['admin', 'maintain', 'write'].includes(permission.permission)) return true;
    return (await mauiPrCheck(pr)) !== null;
  };

  const mauiPrCheck = async pr => {
    const { data } = await github.rest.checks.listForRef({ ...repo, ref: pr.head.sha, check_name: 'maui-pr', per_page: 10 }).catch(() => ({ data: { check_runs: [] } }));
    return data.check_runs.find(c => c.app?.slug === 'azure-pipelines') || null;
  };

  const countInFlight = async () => {
    if (inFlight !== null) return inFlight;
    const { data } = await github.rest.search.issuesAndPullRequests({ q: `repo:${repo.owner}/${repo.repo} is:pr is:open label:${TESTING_LABEL}`, per_page: 1 });
    inFlight = data.total_count;
    return inFlight;
  };

  const dispatchWorkflow = async (workflow, inputs) => {
    let runId = '';
    await act(`dispatch ${workflow} ${JSON.stringify(inputs)}`, async () => {
      // return_run_details returns the new run's id; older API versions return 204 without it.
      const response = await github.request('POST /repos/{owner}/{repo}/actions/workflows/{workflow_id}/dispatches',
        { ...repo, workflow_id: workflow, ref: defaultBranch, inputs, return_run_details: true });
      runId = String(response.data?.workflow_run_id || '');
    });
    return runId;
  };

  // The newest /review run-tests comment for this head, and what its suites reported.
  const runTestsResult = comments => head => {
    const c = comments.filter(c => isBot(c) && (c.body || '').includes(`<!-- review-run-tests-head: ${head} -->`)).pop();
    if (!c) return null;
    const results = [...c.body.matchAll(/<!-- run-tests-result: ([A-Z ]+) -->/g)].map(m => m[1].trim());
    const running = /<!-- review-run-tests-state: running -->/.test(c.body) || results.includes('RUNNING') || !results.length;
    return { comment: c, results, running };
  };

  // Stops the work for an older commit: cancels its GitHub runs and, when the gate started the tests itself,
  // deletes their Azure DevOps dispatch branches. A reused maintainer or Autopilot run is never touched.
  const stopPrevious = async (number, record, comments) => {
    for (const id of record.runs) {
      const { data: run } = await github.rest.actions.getWorkflowRun({ ...repo, run_id: Number(id) }).catch(() => ({ data: null }));
      if (run && run.status !== 'completed')
        await act(`#${number}: cancel run ${id}`, () => github.rest.actions.cancelWorkflowRun({ ...repo, run_id: Number(id) }).catch(e => core.warning(e.message)));
    }
    if (!record.own) return;
    const old = runTestsResult(comments)(record.sha);
    const dispatches = old ? [...old.comment.body.matchAll(/<!-- review-run-tests-dispatch: ([0-9a-f]{40}) -->/g)].map(m => m[1]) : [];
    if (!dispatches.length) return;
    for (const prefix of [`heads/run-tests/pr${number}-`, `heads/run-devicetests/pr${number}-`]) {
      const { data: refs } = await github.rest.git.listMatchingRefs({ ...repo, ref: prefix }).catch(() => ({ data: [] }));
      for (const ref of refs.filter(r => dispatches.includes(r.object?.sha)))
        await act(`#${number}: delete superseded dispatch branch ${ref.ref}`,
          () => github.rest.git.deleteRef({ ...repo, ref: ref.ref.replace(/^refs\//, '') }).catch(e => core.warning(e.message)));
    }
  };

  // How many commits the PR head is behind its target branch.
  const behindBy = async pr => (await github.rest.repos.compareCommitsWithBasehead({ ...repo, basehead: `${pr.base.ref}...${pr.head.sha}` })
    .catch(() => null))?.data.behind_by ?? 0;

  // Tests must run on the latest target branch, which may already fix failures the PR would otherwise hit. Like MAUI
  // Autopilot: a branch maintainers can push to is updated in place (rebased and force-pushed, or merged when the
  // rebase conflicts) with AUTOPILOT_PUSH_TOKEN; a fork PR with "Allow edits by maintainers" off is replaced by an
  // [autopilot] follow-up PR on the latest target branch and closed. Returns { pr, note } with the PR to test, or
  // { pending, note } when its new head is tested by the next readiness check.
  const rebaseOntoBase = async (number, pr) => {
    const behind = await behindBy(pr);
    if (!behind) return { pr, note: '' };
    const target = `\`${pr.base.ref}\``;
    if (!env.PUSH_TOKEN || !getOctokit) return { pr, note: `The branch is ${behind} commit(s) behind ${target} and could not be updated (no push token); the tests run on GitHub's merge with the latest ${target}.` };
    if (pr.head.repo?.full_name !== `${repo.owner}/${repo.repo}` && !pr.maintainer_can_modify) return openFollowUp(number, pr, behind);
    if (dryRun) { core.info(`[dry run] #${number}: rebase onto ${pr.base.ref} (${behind} behind)`); return { pr, note: '' }; }
    const push = getOctokit(env.PUSH_TOKEN);
    let method = '';
    for (const m of ['REBASE', 'MERGE']) {
      try {
        await push.graphql('mutation($id: ID!, $oid: GitObjectID!, $m: PullRequestBranchUpdateMethod!) { updatePullRequestBranch(input: { pullRequestId: $id, expectedHeadOid: $oid, updateMethod: $m }) { clientMutationId } }',
          { id: pr.node_id, oid: pr.head.sha, m });
        method = m;
        break;
      } catch (e) { core.warning(`#${number}: ${m} onto ${pr.base.ref} failed: ${e.message}`); }
    }
    if (!method) return { pr, note: `The branch is ${behind} commit(s) behind ${target} and conflicts with it, so it could not be updated. Resolve the conflicts, or comment \`/review autopilot\` to let MAUI Autopilot resolve them.` };
    const done = `${method === 'REBASE' ? 'Rebased the branch onto the latest' : 'Merged the latest'} ${target} ${method === 'REBASE' ? '' : 'into the branch '}(${behind} commit(s) behind${method === 'REBASE' ? ') and force-pushed it' : '; it could not be rebased without conflicts)'}, so the tests run against it.`;
    // The update is asynchronous; wait for the new head before selecting tests for it.
    for (let i = 0; i < 20; i++) {
      await new Promise(resolve => setTimeout(resolve, 3000));
      const { data: next } = await github.rest.pulls.get({ ...repo, pull_number: number });
      if (next.head.sha !== pr.head.sha) {
        core.info(`#${number}: ${method} onto ${pr.base.ref} (${behind} behind): ${pr.head.sha.slice(0, 7)} -> ${next.head.sha.slice(0, 7)}`);
        return { pr: next, note: done };
      }
    }
    return { pending: true, note: `${done} GitHub had not updated the PR head yet; the new commit is tested next.` };
  };

  // A fork PR maintainers can't push to: like MAUI Autopilot, continue in an [autopilot] follow-up PR from
  // autopilot/pr-<number> that carries the PR's net change as one commit on the latest target branch (crediting its
  // authors), and close the original. Only PR code under src/ goes onto a branch of this repository.
  const openFollowUp = async (number, pr, behind) => {
    const target = `\`${pr.base.ref}\``;
    const cannot = why => ({ pr, note: `The branch is ${behind} commit(s) behind ${target}, and maintainers can't push to it ("Allow edits by maintainers" is off). ${why} The tests run on GitHub's merge with the latest ${target}.` });
    const files = await github.paginate(github.rest.pulls.listFiles, { ...repo, pull_number: number, per_page: 100 });
    const outside = files.filter(f => [f.filename, f.previous_filename].filter(Boolean).some(n => !/^src\//.test(n) || PROTECTED.test(n.split('/').pop())));
    if (outside.length) return cannot(`It changes files outside \`src/\` (${outside.slice(0, 3).map(f => `\`${f.filename}\``).join(', ')}), so no follow-up PR was opened.`);
    if (pr.mergeable === false || !pr.merge_commit_sha) return cannot('It conflicts with the target branch, so no follow-up PR was opened. Comment `/review autopilot` to let MAUI Autopilot resolve the conflicts.');
    const { data: merge } = await github.rest.git.getCommit({ ...repo, commit_sha: pr.merge_commit_sha });
    if (merge.parents.length !== 2 || merge.parents[1].sha !== pr.head.sha) return { pending: true, note: `GitHub is still computing the merge of \`${pr.head.sha.slice(0, 7)}\`; the next readiness check opens the follow-up PR.` };
    const branch = `autopilot/pr-${number}`;
    if (dryRun) { core.info(`[dry run] #${number}: open a follow-up PR from ${branch} and close #${number}`); return { pr, note: '' }; }
    const push = getOctokit(env.PUSH_TOKEN);
    // The PR's net change on the latest target branch: the tree of GitHub's merge, as one commit on that base.
    const commits = await github.paginate(github.rest.pulls.listCommits, { ...repo, pull_number: number, per_page: 100 });
    const first = commits[0]?.commit.author || { name: pr.user.login, email: `${pr.user.id}+${pr.user.login}@users.noreply.github.com` };
    const credits = [...new Set(commits.map(c => c.commit.author).filter(a => a?.email && !/\[bot\]/.test(a.name || '')).map(a => `Co-authored-by: ${a.name} <${a.email}>`))];
    const { data: commit } = await push.rest.git.createCommit({ ...repo, tree: merge.tree.sha, parents: [merge.parents[0].sha],
      author: { name: first.name, email: first.email, date: new Date().toISOString() },
      message: `Changes from #${number} by @${pr.user.login}\n\nSquashed onto the latest ${pr.base.ref} by the MAUI Autopilot readiness gate; the net change is the same.\n\n${credits.join('\n')}` });
    await push.rest.git.updateRef({ ...repo, ref: `heads/${branch}`, sha: commit.sha, force: true })
      .catch(() => push.rest.git.createRef({ ...repo, ref: `refs/heads/${branch}`, sha: commit.sha }));
    const { data: open } = await github.rest.pulls.list({ ...repo, state: 'open', head: `${repo.owner}:${branch}`, per_page: 1 });
    let followUp = open[0];
    if (!followUp) {
      ({ data: followUp } = await push.rest.pulls.create({ ...repo, head: branch, base: pr.base.ref, title: `[autopilot] ${pr.title.replace(/^\s*\[autopilot\]\s*/i, '')}`,
        body: `Finishes #${number} by @${pr.user.login}, rebased on the latest \`${pr.base.ref}\` so its tests run against it. @${pr.user.login} is credited as a co-author.\n\n` +
          `- [x] **Let the MAUI agent address review feedback and fix remaining issues on this PR.**\n\n<!-- autopilot-readiness-follow-up: ${number} -->` }));
      await github.rest.issues.addLabels({ ...repo, issue_number: followUp.number, labels: ['agentic-workflows'] }).catch(() => {});
    }
    await github.rest.issues.createComment({ ...repo, issue_number: number, body: `## MAUI Autopilot readiness \u2014 Superseded by #${followUp.number}\n\n` +
      `This branch is ${behind} commit(s) behind \`${pr.base.ref}\`, and maintainers can't push to it (**Allow edits by maintainers** is off), so its tests continue in #${followUp.number}. ` +
      `It carries these changes on the latest \`${pr.base.ref}\`, and @${pr.user.login} is credited as a co-author of its commit. Thank you for the contribution! Closing in favour of #${followUp.number}.` });
    for (const name of [TESTING_LABEL, ...VERDICT_LABELS].filter(n => pr.labels.some(l => l.name === n))) await removeLabel(number, name);
    await github.rest.pulls.update({ ...repo, pull_number: number, state: 'closed' });
    core.info(`#${number}: superseded by follow-up #${followUp.number}.`);
    const { data: next } = await github.rest.pulls.get({ ...repo, pull_number: followUp.number });
    return { pr: next, note: `Continues #${number}, rebased on the latest ${target} (${behind} commit(s) behind): maintainers can't push to that PR's branch.`, moved: true };
  };

  const startRunTests = async (number, pr, record, attempts) => {
    const rebase = await rebaseOntoBase(number, pr);
    // Its push starts a new readiness check for the new head (autopilot-readiness-trigger.yml).
    if (rebase.pending) return core.info(`#${number}: ${rebase.note}`);
    pr = rebase.pr;
    // The tests continue in the follow-up PR, with its own readiness record.
    if (rebase.moved) { number = pr.number; record = getRecord(await listComments(number)); }
    const runId = await dispatchWorkflow(RUN_TESTS_WORKFLOW, { pr_number: String(number), suite: 'all', origin: 'readiness' });
    dispatched++;
    if (inFlight !== null) inFlight++;
    await act(`#${number}: add ${TESTING_LABEL}`, () => addLabel(number, TESTING_LABEL));
    await writeRecord(number, record, {
      sha: pr.head.sha, state: 'testing', runs: runId ? [runId] : [], attempts, own: true,
      title: 'Testing',
      text: `Running \`/review run-tests\` on \`${pr.head.sha.slice(0, 7)}\` to check whether this PR is ready for \`/review autopilot\`.`,
      details: `${rebase.note ? `${rebase.note}\n\n` : ''}A new commit stops this run and tests the new commit instead. A maintainer can comment \`/review readiness\` to do that right away.`,
    });
  };

  const finish = async (number, pr, record, verdictName, { headline, details = '', testsUrl = '', triageUrl = '' }) => {
    const verdict = VERDICTS[verdictName];
    for (const name of [TESTING_LABEL, ...VERDICT_LABELS].filter(n => n !== verdict.label && pr.labels.some(l => l.name === n)))
      await act(`#${number}: remove ${name}`, () => removeLabel(number, name));
    await act(`#${number}: add ${verdict.label}`, () => addLabel(number, verdict.label));
    const ping = verdictName === 'not-ready' ? `@${pr.user.login} ` : '';
    const icon = verdictName === 'ready-unrelated' ? '✅ ' : '❌ ';
    const rows = [['Commit', `\`${pr.head.sha.slice(0, 7)}\``]];
    if (testsUrl) rows.push(['Tests', `[\`/review run-tests\` results](${testsUrl})`]);
    if (triageUrl) rows.push(['AI triage', `[two GPT-6.2 Sol passes](${triageUrl})`]);
    rows.push(['Label', `\`${verdict.label}\``]);
    await writeRecord(number, record, {
      sha: pr.head.sha, state: verdict.state, runs: record?.runs || [], attempts: record?.attempts || 0, own: !!record?.own,
      title: verdict.title, text: `${ping}${icon}${headline}`, rows, details,
    }, { notify: true });
  };

  // Results of /review run-tests for the current head: label green runs, send failures to AI triage.
  const checkTests = async (number, pr, record, comments) => {
    const tests = runTestsResult(comments)(pr.head.sha);
    if (!tests) {
      // The selection posts its comment within minutes; after two hours it failed.
      if (minutesSince(record.at) < 120) return;
      return retryOrGiveUp(number, pr, record, 'the test selection did not post results');
    }
    if (tests.running) return;
    const link = `[\`/review run-tests\` results](${tests.comment.html_url})`;
    if (tests.results.every(r => ['PASSED', 'NOTHING TO RUN'].includes(r))) {
      const none = tests.results.every(r => r === 'NOTHING TO RUN');
      return finish(number, pr, record, 'ready-unrelated', {
        headline: (none ? 'The AI found no UI or device tests this PR affects.' : 'Every selected test passed.') + ' A maintainer can start `/review autopilot`.',
        testsUrl: tests.comment.html_url,
      });
    }
    if (tests.results.includes('FAILED')) {
      const runId = await dispatchWorkflow(TRIAGE_WORKFLOW, { pr_number: String(number), head_sha: pr.head.sha });
      return writeRecord(number, record, {
        sha: pr.head.sha, state: 'triaging', runs: runId ? [runId] : [], attempts: record.attempts, own: record.own,
        title: 'Triaging failures',
        text: `Some tests failed on \`${pr.head.sha.slice(0, 7)}\` (${link}). Two AI models are checking whether each failure is caused by this PR.`,
        details: 'Each failure is compared with this PR\'s changes, the same test on `main` and on other PRs, and known build breaks. A failure counts as unrelated only when both models agree.',
      });
    }
    return retryOrGiveUp(number, pr, record, `the test run ended as ${tests.results.join(', ')}`);
  };

  const retryOrGiveUp = async (number, pr, record, why) => {
    if (record.attempts < 1) return startRunTests(number, pr, record, record.attempts + 1);
    return finish(number, pr, record, 'incomplete', { headline: `The readiness check stopped twice: ${why}. A maintainer can comment \`/review readiness\` to try again.` });
  };

  // A triage run ended without reporting a verdict (it failed or was cancelled).
  const checkTriage = async (number, pr, record) => {
    if (!record.runs.length) { if (minutesSince(record.at) < 240) return; }
    else {
      const { data: run } = await github.rest.actions.getWorkflowRun({ ...repo, run_id: Number(record.runs[0]) }).catch(() => ({ data: null }));
      if (run && run.status !== 'completed') return;
    }
    return finish(number, pr, record, 'incomplete', { headline: 'The AI triage of the failing tests ended without a verdict. A maintainer can comment `/review readiness` to try again.' });
  };

  // Autopilot has run on the PR: it runs its own tests, so the readiness gate steps aside. Stops the gate's runs,
  // removes its labels and hides its comment, so the PR doesn't show a readiness verdict next to Autopilot's.
  const withdraw = async (number, labels, record, comments, requester) => {
    if (record && ACTIVE_STATES.includes(record.state)) await stopPrevious(number, record, comments);
    for (const name of [TESTING_LABEL, ...VERDICT_LABELS].filter(n => labels.includes(n)))
      await act(`#${number}: remove ${name}`, () => removeLabel(number, name));
    for (const c of comments.filter(c => isBot(c) && (c.body || '').includes(MARK)))
      await act(`#${number}: hide readiness comment ${c.id}`, () => github.graphql(
        'mutation($id: ID!) { minimizeComment(input: { subjectId: $id, classifier: OUTDATED }) { minimizedComment { isMinimized } } }', { id: c.node_id }).catch(() => {}));
    if (requester) await act(`#${number}: reply to ${requester}`, () => github.rest.issues.createComment({ ...repo, issue_number: number,
      body: `@${requester} MAUI Autopilot has run on this PR and runs its own tests, so the readiness check doesn't run here.` }));
    return core.info(`#${number}: Autopilot has run on this PR; readiness withdrawn.`);
  };

  const evaluate = async (number, { force = false, requester = '' } = {}) => {
    const { data: pr } = await github.rest.pulls.get({ ...repo, pull_number: number });
    const head = pr.head.sha;
    const labels = pr.labels.map(l => l.name);
    // An in-flight run carries TESTING_LABEL and a passed one READY_LABEL; only those records can need stopping.
    const tracked = [TESTING_LABEL, ...VERDICT_LABELS].some(n => labels.includes(n));

    const files = await github.paginate(github.rest.pulls.listFiles, { ...repo, pull_number: number, per_page: 100 });
    const skip = await ineligible(pr, files);
    // Once Autopilot has run on a PR (any s/autopilot-* label, or its comments below), it owns the PR's test runs.
    let autopilot = labels.some(l => l.startsWith('s/autopilot-'));
    // Why an automatic run can't start on this head yet ('' when it can).
    const notYet = async () => {
      const { data: commit } = await github.rest.repos.getCommit({ ...repo, ref: head });
      const pushedAt = commit.commit?.committer?.date || commit.commit?.author?.date;
      if (pushedAt && minutesSince(pushedAt) < quietMinutes) return `waiting for the ${quietMinutes}-minute quiet period`;
      if (!(await trustedForAutomaticRun(pr))) return 'fork PR without a maui-pr run; waiting for /review readiness';
      return '';
    };
    if (!tracked && !force) {
      // Cheap checks first: most PRs stop here without reading their comments.
      if (skip) return core.info(`#${number}: skipped (${skip}).`);
      // Drafts run only when a maintainer asks: /review readiness or a forced dispatch.
      if (pr.draft) return core.info(`#${number}: draft; waiting for /review readiness.`);
      if (autopilot) return core.info(`#${number}: Autopilot has run on this PR.`);
      const wait = await notYet();
      if (wait) return core.info(`#${number}: ${wait}.`);
    }

    const comments = await listComments(number);
    const record = getRecord(comments);
    autopilot ||= comments.some(c => isBot(c) && /<!-- maui-expert-autopilot-(status|result)/.test(c.body || ''));
    if (autopilot) return withdraw(number, labels, record, comments, force && requester);

    // A new commit supersedes the previous one: its label no longer applies and its runs stop.
    if (record && record.sha && record.sha !== head && !['superseded', ...FINAL_STATES.filter(s => s !== 'ready')].includes(record.state)) {
      if (ACTIVE_STATES.includes(record.state)) await stopPrevious(number, record, comments);
      await writeRecord(number, record, {
        sha: record.sha, state: 'superseded', runs: [], attempts: 0,
        title: 'Superseded',
        text: `\`${record.sha.slice(0, 7)}\` is no longer the latest commit, so its readiness result no longer applies. \`${head.slice(0, 7)}\` is checked next.`,
      });
      record.state = 'superseded';
    }
    const current = record && record.sha === head ? record : null;
    if (!current || !ACTIVE_STATES.includes(current.state) || force) {
      if (labels.includes(TESTING_LABEL)) await act(`#${number}: remove ${TESTING_LABEL}`, () => removeLabel(number, TESTING_LABEL));
    }
    // A verdict label only applies to the head it was given for.
    const currentLabel = current && Object.values(VERDICTS).find(v => v.state === current.state)?.label;
    for (const name of VERDICT_LABELS.filter(n => labels.includes(n) && n !== currentLabel))
      await act(`#${number}: remove ${name}`, () => removeLabel(number, name));

    if (skip) {
      if (current && ACTIVE_STATES.includes(current.state)) {
        await stopPrevious(number, current, comments);
        await writeRecord(number, current, { sha: head, state: 'superseded', runs: [], attempts: 0, title: 'Stopped',
          text: `The readiness check stopped: ${skip}.` });
      }
      if (force) await act(`#${number}: reply ${skip}`, () => github.rest.issues.createComment({ ...repo, issue_number: number,
        body: `@${requester} The readiness check can't run: ${skip}.` }));
      return core.info(`#${number}: skipped (${skip}).`);
    }

    if (current && !force) {
      if (current.state === 'testing') return checkTests(number, pr, current, comments);
      if (current.state === 'triaging') return checkTriage(number, pr, current);
      if (FINAL_STATES.includes(current.state)) return core.info(`#${number}: ${current.state} on ${head.slice(0, 7)}.`);
    }
    if (current && force && ACTIVE_STATES.includes(current.state)) await stopPrevious(number, current, comments);

    // A maintainer already ran /review run-tests on this head: use its results, unless the head is behind its target
    // branch (then the tests run again after a rebase, on the latest target branch).
    const existing = runTestsResult(comments)(head);
    if (existing && !force && !(await behindBy(pr))) {
      await act(`#${number}: add ${TESTING_LABEL}`, () => addLabel(number, TESTING_LABEL));
      const next = { sha: head, state: 'testing', runs: [], attempts: 0, title: 'Testing',
        text: `Using the existing [\`/review run-tests\` results](${existing.comment.html_url}) for \`${head.slice(0, 7)}\`.` };
      const written = await writeRecord(number, record, next);
      if (!written) return;
      return checkTests(number, pr, { ...next, comment: written, at: new Date(0).toISOString() }, comments);
    }
    if (!force) {
      if (pr.draft) return core.info(`#${number}: draft; waiting for /review readiness.`);
      if (tracked) { const wait = await notYet(); if (wait) return core.info(`#${number}: ${wait}.`); }
      if (dispatched >= maxDispatch) return core.info(`#${number}: dispatch cap reached for this sweep.`);
      if ((await countInFlight()) >= maxInFlight) return core.info(`#${number}: ${maxInFlight} readiness runs already in flight.`);
    }
    return startRunTests(number, pr, record, 0);
  };

  // A verdict from copilot-autopilot-readiness-triage for one head.
  const applyVerdict = async (number, sha, verdictName, summary) => {
    if (!VERDICTS[verdictName]) return core.setFailed(`Unknown verdict ${verdictName}.`);
    const { data: pr } = await github.rest.pulls.get({ ...repo, pull_number: number });
    const comments = await listComments(number);
    const record = getRecord(comments);
    if (pr.head.sha !== sha || !record || record.sha !== sha || record.state !== 'triaging')
      return core.info(`#${number}: verdict for ${sha.slice(0, 7)} is stale; ignored.`);
    // The triage summary is a one-sentence outcome, a blank line, then the evidence table; the run link is last.
    let text = neutralize(summary).slice(0, 30000).trim();
    const triageUrl = (/\[Triage run\]\((https:\/\/github\.com\/[^)\s]+)\)\s*$/.exec(text) || [])[1] || '';
    if (triageUrl) text = text.slice(0, text.lastIndexOf('[Triage run]')).trim();
    const split = text.search(/\n\s*\n/);
    const headline = (split < 0 ? text : text.slice(0, split)).replace(/\s*\n\s*/g, ' ').trim() || '(no summary)';
    const details = split < 0 ? '' : text.slice(split).trim();
    const tests = runTestsResult(comments)(sha);
    return finish(number, pr, record, verdictName, { headline, details, testsUrl: tests?.comment.html_url || '', triageUrl });
  };

  const mode = env.MODE;
  const number = Number(env.PR_NUMBER);
  // A maintainer commented /review autopilot: Autopilot takes over the PR's tests from here.
  if (mode === 'withdraw') {
    if (!Number.isSafeInteger(number) || number < 1) return core.setFailed('pr_number is required.');
    const { data: pr } = await github.rest.pulls.get({ ...repo, pull_number: number });
    const comments = await listComments(number);
    return withdraw(number, pr.labels.map(l => l.name), getRecord(comments), comments, '');
  }
  if (mode === 'verdict') {
    if (context.actor !== 'github-actions[bot]') return core.setFailed('Only the triage workflow reports verdicts.');
    if (!/^[0-9a-f]{40}$/.test(env.HEAD_SHA || '')) return core.setFailed('head_sha must be a commit SHA.');
    return applyVerdict(number, env.HEAD_SHA, env.VERDICT, env.SUMMARY);
  }
  // A pull_request event (opened, reopened, ready for review, new commit) from autopilot-readiness-trigger.yml.
  if (mode === 'command' || mode === 'pr' || mode === 'event') {
    if (!Number.isSafeInteger(number) || number < 1) return core.setFailed('pr_number is required.');
    return evaluate(number, { force: env.FORCE === 'true', requester: env.REQUESTER || context.actor });
  }

  // Sweep: open PRs that are ready for review and changed recently, plus every PR with a run in flight.
  const since = new Date(Date.now() - 14 * 24 * 3600 * 1000).toISOString().slice(0, 10);
  const numbers = new Set();
  for (const q of [`repo:${repo.owner}/${repo.repo} is:pr is:open label:${TESTING_LABEL}`,
    ...VERDICT_LABELS.map(l => `repo:${repo.owner}/${repo.repo} is:pr is:open label:${l}`),
    `repo:${repo.owner}/${repo.repo} is:pr is:open draft:false updated:>=${since}`]) {
    const items = await github.paginate(github.rest.search.issuesAndPullRequests, { q, sort: 'updated', order: 'asc', per_page: 100 }).catch(e => { core.warning(e.message); return []; });
    for (const item of items.slice(0, 300)) {
      const tracked = (item.labels || []).some(l => [TESTING_LABEL, ...VERDICT_LABELS].includes(l.name));
      const login = item.user?.login || '';
      if (!tracked && (item.draft || item.user?.type === 'Bot' || DENIED_AUTHORS.includes(login.toLowerCase()) || /^\s*\[autopilot\]/i.test(item.title))) continue;
      numbers.add(item.number);
    }
  }
  core.info(`Sweeping ${numbers.size} PRs.`);
  for (const n of numbers) {
    try { await evaluate(n); } catch (e) { core.warning(`#${n}: ${e.message}`); }
  }
};
