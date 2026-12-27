// MAUI merge-conflict resolution (.github/workflows/autopilot-conflicts.yml). See .github/docs/maui-expert-autopilot.md.
//
// When main or net11 moves, open PRs targeting it that now conflict are rebased onto it:
// 1. Mechanically, without AI: each PR commit is replayed onto the latest target branch with `git merge-tree`, and
//    PublicAPI.Unshipped.txt conflicts are combined (base entries, plus the PR's added ones, minus its removed ones).
//    If the replay conflicts, the PR's net change is squashed onto the base as one commit instead.
// 2. Conflicts Git can't merge, all under src/: a one-shot `resolve-conflicts` MAUI Autopilot loop (GPT-6.2 Sol)
//    resolves them, rebases the PR's net change onto the base and force-pushes it (maui-expert-autopilot.md).
// A PR maintainers can push to (same repository, or a fork with "Allow edits by maintainers") is force-pushed with a
// lease on the head that was evaluated. Otherwise it continues in an [autopilot] follow-up PR, which supersedes and
// closes it (autopilot-follow-up.js), like MAUI Autopilot does. Pushes use AUTOPILOT_PUSH_TOKEN, so CI and the readiness
// gate run on the new head.
//
// No PR code runs here: the PRs' commits are only read by git, in a bare repository without hooks or a worktree.
// Also loaded by maui-expert-autopilot (decide/requester) for its resolve-conflicts mode.
'use strict';

const { execFileSync } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const followUp = require('./autopilot-follow-up.js');

const COMMAND = /^\s*\/review\s+resolve-conflicts\s*$/i;
// Every comment of this workflow and of the resolve-conflicts loop; the readiness gate ignores Autopilot comments with it.
const MARK = '<!-- autopilot-conflicts -->';
const MODE_MARK = '<!-- maui-expert-autopilot-mode: resolve-conflicts -->';
const HEAD_RE = /<!-- autopilot-conflicts-head: ([0-9a-f]{40}) -->/;
const REQUESTER_RE = /<!-- autopilot-conflicts-requester: ([A-Za-z0-9][A-Za-z0-9-]*) -->/;
// An automatic run tries a head it couldn't resolve again once the target branch has moved since that attempt; a new
// commit or /review resolve-conflicts always does.
const FAILED = head => `<!-- autopilot-conflicts-failed: ${head} -->`;
// Labels only mark a PR that has merge conflicts now; a resolved PR has none of them.
const LABELS = {
  resolving: ['s/conflicts-resolving', 'FBCA04', 'MAUI Autopilot is resolving this PR\'s merge conflicts'],
  unresolved: ['s/conflicts-unresolved', 'B60205', 'This PR has merge conflicts that could not be resolved automatically; see the PR comment'],
};
// Removed from PRs that no longer conflict, including the retired s/conflicts-resolved.
const ALL_LABELS = [...Object.values(LABELS).map(([n]) => n), 's/conflicts-resolved'];
const RUNNING = 's/autopilot-running';
const MAX_LOOPS = 20;
const API = /(^|\/)PublicAPI\.Unshipped\.txt$/;
const SHARED = /^(main|net\d+(\.\d+)?|release\/|inflight\/|candidate\/|feature\/|darc-|merge\/|backport\/)/;
const USER = /^[A-Za-z0-9][A-Za-z0-9-]*$/;
const isBot = c => c.user?.login === 'github-actions[bot]';
const ping = login => (USER.test(login || '') ? `@${login} ` : '');

const listComments = (github, repo, number) => github.paginate(github.rest.issues.listComments, { ...repo, issue_number: number, per_page: 100 });

// Only one label of this workflow at a time; `null` removes them all.
async function setLabel(github, repo, pr, key) {
  const names = (pr.labels || []).map(l => l.name || l);
  for (const name of ALL_LABELS.filter(n => n !== LABELS[key]?.[0] && names.includes(n)))
    await github.rest.issues.removeLabel({ ...repo, issue_number: pr.number, name }).catch(() => {});
  if (!key) return;
  const [name, color, description] = LABELS[key];
  await github.rest.issues.createLabel({ ...repo, name, color, description }).catch(() => {});
  await github.rest.issues.addLabels({ ...repo, issue_number: pr.number, labels: [name] });
}

// Only the newest conflict-resolution comment stays visible.
async function hideOld(github, repo, number) {
  const { repository } = await github.graphql(`query($owner: String!, $repo: String!, $n: Int!) { repository(owner: $owner, name: $repo) {
    pullRequest(number: $n) { comments(last: 100) { nodes { id isMinimized body author { login } } } } } }`, { ...repo, n: number });
  for (const c of repository.pullRequest.comments.nodes.filter(c => !c.isMinimized && c.author?.login === 'github-actions' && (c.body || '').includes(MARK)))
    await github.graphql('mutation($id: ID!) { minimizeComment(input: { subjectId: $id, classifier: RESOLVED }) { minimizedComment { isMinimized } } }', { id: c.id }).catch(() => {});
}

/**
 * For maui-expert-autopilot's resolve-conflicts mode: the next step of the one-shot loop.
 * Conflicting and not yet tried on this head: a conflicts round. Still conflicting after a round moved the head, or no
 * longer conflicting: stop with s/conflicts-unresolved, or without a conflicts label (the note is posted by the loop).
 * When the target branch moved during the round, the next push or hourly sweep tries again.
 */
async function decide({ github, repo, pr, conflicting, requester }) {
  const comments = await listComments(github, repo, pr.number);
  const start = comments.filter(c => isBot(c) && (c.body || '').includes(MODE_MARK)).pop();
  const startHead = HEAD_RE.exec(start?.body || '')?.[1];
  const base = `\`${pr.base.ref}\``;
  if (conflicting) {
    if (!startHead || startHead === pr.head.sha) return { stage: 'fix', source: 'conflicts', note: '' };
    await setLabel(github, repo, pr, 'unresolved');
    return { stage: 'stop', source: '', note: `## Merge conflicts \u2014 Not resolved\n\n${ping(requester)}\u274c The PR still conflicts with ${base} after MAUI Autopilot's conflicts round. ` +
      `If ${base} moved during the round, conflict resolution runs again automatically when ${base} moves next or in the hourly sweep. ` +
      `Otherwise resolve the remaining conflicts and push, or comment \`/review resolve-conflicts\` to try again.\n\nLabel: \`${LABELS.unresolved[0]}\`\n\n${FAILED(pr.head.sha)}` };
  }
  await setLabel(github, repo, pr, null);
  const moved = startHead && startHead !== pr.head.sha;
  return { stage: 'done', source: '', note: `## Merge conflicts \u2014 Resolved\n\n${ping(requester)}` +
    (moved ? `MAUI Autopilot resolved the merge conflicts and rebased the PR onto the latest ${base} (\`${pr.head.sha.slice(0, 7)}\`). Please check the resolution in the latest commit; CI and the readiness check run on it.`
      : `The PR no longer conflicts with ${base}.`) };
}

/** The maintainer who asked for the resolve-conflicts loop on any of `numbers` ('' for an automatic run). */
async function requester({ github, repo, numbers }) {
  for (const n of numbers.filter(Boolean)) {
    const start = (await listComments(github, repo, n)).filter(c => isBot(c) && (c.body || '').includes(MODE_MARK)).pop();
    if (start) return REQUESTER_RE.exec(start.body || '')?.[1] || '';
  }
  return '';
}

// Git in a bare, blob-less clone: objects are fetched on demand, and nothing is checked out.
function createGit(core) {
  const dir = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'autopilot-conflicts-')), 'repo.git');
  const env = { ...process.env, GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null', GIT_TERMINAL_PROMPT: '0',
    GIT_COMMITTER_NAME: 'github-actions[bot]', GIT_COMMITTER_EMAIL: '41898282+github-actions[bot]@users.noreply.github.com' };
  delete env.GIT_INDEX_FILE;
  // --git-dir: the repository is bare, and safe.bareRepository=explicit refuses to discover one.
  const run = (args, { input, extraEnv, clone = false } = {}) => execFileSync('git', [...(clone ? [] : [`--git-dir=${dir}`]), '-c', 'core.hooksPath=/dev/null', ...args],
    { cwd: os.tmpdir(), env: { ...env, ...extraEnv }, input, encoding: 'utf8', maxBuffer: 1 << 30, stdio: ['pipe', 'pipe', 'pipe'] });
  const attempt = (args, opts) => {
    try { return { status: 0, out: run(args, opts) }; } catch (e) {
      if (typeof e.status !== 'number') throw e;
      return { status: e.status, out: String(e.stdout || ''), err: String(e.stderr || '') };
    }
  };
  let ready = false;
  const fetched = new Set();
  const git = { dir, run, attempt };
  git.init = repoUrl => {
    if (ready) return;
    run(['clone', '-q', '--bare', '--filter=blob:none', '--no-tags', '--single-branch', '--branch', 'main', repoUrl, dir], { clone: true });
    ready = true;
    fetched.add('main');
  };
  git.base = ref => {
    if (!fetched.has(ref)) { run(['fetch', '-q', '--no-tags', 'origin', `+refs/heads/${ref}:refs/heads/${ref}`]); fetched.add(ref); }
    return run(['rev-parse', `refs/heads/${ref}`]).trim();
  };
  // A later push of main or net11 during this run must not be used for some PRs and not others.
  git.refresh = ref => { fetched.delete(ref); return git.base(ref); };
  git.pr = (number, sha) => {
    if (attempt(['fetch', '-q', '--no-tags', 'origin', `+${sha}:refs/pr/${number}`]).status !== 0)
      run(['fetch', '-q', '--no-tags', 'origin', `+refs/pull/${number}/head:refs/pr/${number}`]);
    const got = run(['rev-parse', `refs/pr/${number}`]).trim();
    if (got !== sha) throw new Error(`fetched ${got} for #${number}, expected ${sha}`);
  };
  git.cleanup = () => { try { fs.rmSync(path.dirname(dir), { recursive: true, force: true }); } catch (e) { core.warning(e.message); } };
  return git;
}

const lines = text => (text === '' ? [] : text.replace(/\r?\n$/, '').split(/\r?\n/));

// merge-tree of `theirs` (the PR side) onto `ours` (the base side). Returns { tree } or { conflicts: [paths] }, with every
// PublicAPI.Unshipped.txt conflict combined like maui-expert-autopilot's conflicts round does.
function mergeTree(git, ours, theirs, mergeBase) {
  const r = git.attempt(['merge-tree', '--write-tree', '-z', '--no-messages', ...(mergeBase ? [`--merge-base=${mergeBase}`] : []), ours, theirs]);
  if (r.status !== 0 && r.status !== 1) throw new Error(`git merge-tree failed: ${r.err}`);
  const parts = r.out.split('\0');
  const tree = parts[0];
  if (r.status === 0) return { tree };
  const entries = new Map();
  for (const p of parts.slice(1)) {
    if (!p) break;
    const m = /^(\d+) ([0-9a-f]{40}) ([123])\t([\s\S]+)$/.exec(p);
    if (!m) continue;
    if (!entries.has(m[4])) entries.set(m[4], {});
    entries.get(m[4])[m[3]] = { mode: m[1], oid: m[2] };
  }
  const conflicts = [...entries.keys()];
  if (!conflicts.length || conflicts.some(f => !API.test(f))) return { conflicts: conflicts.length ? conflicts : ['(unknown)'] };
  const index = path.join(git.dir, `index-${process.pid}-${Date.now()}`);
  const extraEnv = { GIT_INDEX_FILE: index };
  try {
    git.run(['read-tree', tree], { extraEnv });
    for (const [file, s] of entries) {
      if (!s[2]) { git.run(['update-index', '--force-remove', '--', file], { extraEnv }); continue; }
      let blob = s[2].oid;
      if (s[3]) {
        const show = st => (st ? git.run(['cat-file', 'blob', st.oid]) : '');
        const ancestor = lines(show(s[1])), base = lines(show(s[2])), pr = lines(show(s[3]));
        const removed = new Set(ancestor.filter(l => !pr.includes(l)));
        const added = pr.filter(l => !ancestor.includes(l) && !base.includes(l));
        const combined = [...base.filter(l => !removed.has(l)), ...added];
        blob = git.run(['hash-object', '-w', '--stdin'], { input: combined.length ? `${combined.join('\n')}\n` : '' }).trim();
      }
      git.run(['update-index', '--add', '--cacheinfo', `${s[2].mode},${blob},${file}`], { extraEnv });
    }
    return { tree: git.run(['write-tree'], { extraEnv }).trim(), api: conflicts };
  } finally { fs.rmSync(index, { force: true }); }
}

const treeOf = (git, c) => git.run(['rev-parse', `${c}^{tree}`]).trim();

/**
 * Rebases the PR onto `base` without AI. Returns { head, method: 'rebase' | 'squash', api } or { conflicts }.
 * `rebase` keeps each commit (author, date and message); a PR with merge commits, or whose commits conflict one by one,
 * is squashed into one commit by its first author, crediting the others.
 */
function rebase(git, pr, base) {
  const head = pr.head.sha;
  const mergeBase = git.run(['merge-base', base, head]).trim();
  const commits = git.run(['rev-list', '--reverse', '--topo-order', '--parents', `${mergeBase}..${head}`]).trim().split('\n').filter(Boolean).map(l => l.split(' '));
  const api = new Set();
  if (commits.length && commits.length <= 300 && commits.every(c => c.length === 2)) {
    let onto = base, ok = true;
    for (const [c, parent] of commits) {
      const m = mergeTree(git, onto, c, parent);
      if (m.conflicts) { ok = false; break; }
      (m.api || []).forEach(f => api.add(f));
      if (m.tree === treeOf(git, onto)) continue;
      const [name, email, date] = git.run(['log', '-1', '--format=%an%x00%ae%x00%ad', '--date=raw', c]).replace(/\n$/, '').split('\0');
      const message = git.run(['log', '-1', '--format=%B', c]);
      onto = git.run(['commit-tree', m.tree, '-p', onto, '-F', '-'], { input: message,
        extraEnv: { GIT_AUTHOR_NAME: name, GIT_AUTHOR_EMAIL: email, GIT_AUTHOR_DATE: date } }).trim();
    }
    if (ok && onto !== base) return { head: onto, method: 'rebase', api: [...api] };
  }
  return squash(git, pr, base);
}

// The PR's net change as one commit on `base`, by its first author, crediting the others.
function squash(git, pr, base) {
  const head = pr.head.sha;
  const mergeBase = git.run(['merge-base', base, head]).trim();
  const m = mergeTree(git, base, head);
  if (m.conflicts) return { conflicts: m.conflicts };
  if (m.tree === treeOf(git, base)) return { conflicts: ['(the PR changes nothing on the latest base)'] };
  const authors = git.run(['log', '--reverse', '--no-merges', '--format=%an%x00%ae', `${mergeBase}..${head}`]).trim().split('\n').filter(Boolean).map(l => l.split('\0'));
  const [name, email] = authors[0] || [pr.user.login, `${pr.user.id}+${pr.user.login}@users.noreply.github.com`];
  const credits = [...new Set(authors.filter(([n]) => !/\[bot\]/.test(n)).map(([n, e]) => `Co-authored-by: ${n} <${e}>`))];
  const message = `Changes from #${pr.number} by @${pr.user.login}\n\nRebased onto the latest ${pr.base.ref} by MAUI conflict resolution; the net change is the same.\n\n${credits.join('\n')}\n`;
  const squashed = git.run(['commit-tree', m.tree, '-p', base, '-F', '-'], { input: message, extraEnv: { GIT_AUTHOR_NAME: name, GIT_AUTHOR_EMAIL: email } }).trim();
  return { head: squashed, method: 'squash', api: m.api || [] };
}

// The rebased branch may only differ from the base in files the PR itself changes.
function checkScope(git, pr, base, head) {
  const mergeBase = git.run(['merge-base', base, pr.head.sha]).trim();
  const names = (a, b) => git.run(['diff', '--name-only', '--no-renames', a, b]).split('\n').filter(Boolean);
  const own = new Set(names(mergeBase, pr.head.sha));
  return names(base, head).filter(f => !own.has(f));
}

// Force-pushes `sha` to `ref`, only if `ref` is still at `known[0]` (or with `force`, wherever it is). `known` are
// commits the remote already has.
function pushTo(git, token, repoFullName, sha, ref, known, force = false) {
  // The clone has no file contents yet; get the ones the push may have to send (git push never fetches them).
  const missing = git.run(['rev-list', '--objects', '--missing=print', sha, ...known.map(k => `^${k}`)]).split('\n').filter(l => l.startsWith('?')).map(l => l.slice(1));
  if (missing.length) git.run(['-c', 'fetch.negotiationAlgorithm=noop', 'fetch', '-q', '--no-tags', '--no-write-fetch-head', '--no-filter', '--stdin', 'origin'], { input: `${missing.join('\n')}\n` });
  const auth = Buffer.from(`x-access-token:${token}`).toString('base64');
  return git.attempt(['-c', `http.extraheader=AUTHORIZATION: basic ${auth}`, 'push', '-q', force ? '--force' : `--force-with-lease=refs/heads/${ref}:${known[0]}`,
    `https://github.com/${repoFullName}.git`, `${sha}:refs/heads/${ref}`]);
}

module.exports = async ({ github, context, core, getOctokit }) => {
  const env = process.env;
  const repo = context.repo;
  const int = (v, d) => (/^\d+$/.test(v || '') ? Number(v) : d);
  const dryRun = env.DRY_RUN === 'true';
  const maxAi = int(env.MAX_AI, 3), maxMechanical = int(env.MAX_MECHANICAL, 10), staleDays = int(env.STALE_DAYS, 30);
  const push = env.PUSH_TOKEN ? getOctokit(env.PUSH_TOKEN) : null;
  const act = async (what, fn) => { if (dryRun) { core.info(`[dry run] ${what}`); return null; } return fn(); };
  const git = createGit(core);
  let ai = 0, mechanical = 0;

  const comment = async (number, title, text, key, extra = '') => {
    await act(`#${number}: comment "${title}": ${text.split('\n')[0].slice(0, 300)}`, async () => {
      await hideOld(github, repo, number);
      await github.rest.issues.createComment({ ...repo, issue_number: number,
        body: `## Merge conflicts \u2014 ${title}\n\n${text}${key ? `\n\nLabel: \`${LABELS[key][0]}\`` : ''}\n\n${MARK}${extra ? `\n${extra}` : ''}` });
    });
  };

  const loopSlots = async () => {
    const { data } = await github.rest.search.issuesAndPullRequests({ q: `repo:${repo.owner}/${repo.repo} is:pr is:open label:${RUNNING}`, per_page: 1 });
    return MAX_LOOPS - data.total_count;
  };

  const handle = async (number, { manual = false, requester: who = '' } = {}) => {
    let { data: pr } = await github.rest.pulls.get({ ...repo, pull_number: number });
    const reply = text => (manual ? comment(number, 'Not started', `${ping(who)}${text}`) : null);
    const login = pr.user?.login || '';
    const labels = pr.labels.map(l => l.name);
    const ownFollowUp = pr.head.repo?.full_name === pr.base.repo.full_name && /^autopilot\/pr-\d+$/.test(pr.head.ref);
    if (pr.state !== 'open') return reply('The PR is not open.');
    if ((pr.user?.type === 'Bot' || /\[bot\]$/.test(login)) && !ownFollowUp) return reply('PRs opened by bots are not handled.');
    if (labels.includes('s/autopilot-superseded')) return reply('MAUI Autopilot continues this PR in a replacement PR.');
    // Never rewrite a shared branch of this repository (a merge between release branches, for example). A fork PR from
    // its default branch continues in a follow-up PR instead (see pushable below).
    const sameRepo = pr.head.repo?.full_name === pr.base.repo.full_name;
    const shared = sameRepo && (SHARED.test(pr.head.ref) || await github.rest.repos.getBranch({ ...repo, branch: pr.head.ref }).then(r => r.data.protected, () => false));
    if (!ownFollowUp && (shared || pr.commits > 250)) return reply(`The PR's branch \`${pr.head.ref}\` is ${shared ? 'a shared or protected branch' : 'too large to rebase (more than 250 commits)'}, so it isn't rebased automatically.`);
    if (labels.includes(LABELS.resolving[0])) {
      if (labels.includes(RUNNING)) return reply('MAUI Autopilot is already resolving the conflicts.');
      // The loop was stopped by hand: the label is stale.
      await act(`#${number}: remove the stale ${LABELS.resolving[0]}`, () => github.rest.issues.removeLabel({ ...repo, issue_number: number, name: LABELS.resolving[0] }).catch(() => {}));
    } else if (labels.includes(RUNNING)) {
      return reply('A MAUI Autopilot loop is running on this PR; it resolves merge conflicts first.');
    }
    if (!manual && Date.now() - Date.parse(pr.updated_at) > staleDays * 864e5) return core.info(`#${number}: not updated for ${staleDays} days.`);
    for (let i = 0; pr.mergeable === null && i < 4; i++) {
      await new Promise(r => setTimeout(r, 5000));
      ({ data: pr } = await github.rest.pulls.get({ ...repo, pull_number: number }));
    }
    if (pr.mergeable === null) return reply('GitHub is still checking whether the PR conflicts. Try again in a minute.');
    if (pr.mergeable !== false) return reply(`The PR doesn't conflict with \`${pr.base.ref}\`.`);
    const head = pr.head.sha;
    const base = git.base(pr.base.ref);
    if (!manual) {
      const last = (await listComments(github, repo, number)).filter(c => isBot(c) && (c.body || '').includes(MARK)).pop();
      // The same head against the same target branch would fail the same way; a moved target branch is a new attempt.
      if ((last?.body || '').includes(FAILED(head)) && Date.parse(git.run(['log', '-1', '--format=%cI', base]).trim()) <= Date.parse(last.created_at))
        return core.info(`#${number}: already tried on ${head.slice(0, 7)}, and \`${pr.base.ref}\` hasn't moved since.`);
    }
    if (!push) return core.warning(`#${number}: AUTOPILOT_PUSH_TOKEN is not available.`);

    const fork = pr.head.repo?.full_name !== pr.base.repo.full_name;
    const pushable = !!pr.head.repo && (!fork || pr.maintainer_can_modify) && pr.head.ref !== pr.head.repo.default_branch && pr.head.ref !== pr.base.ref;
    git.pr(number, head);
    const result = rebase(git, pr, base);
    const fail = (title, text) => act(`#${number}: label ${LABELS.unresolved[0]}`, () => setLabel(github, repo, pr, 'unresolved'))
      .then(() => comment(number, title, `${ping(who)}\u274c ${text}`, 'unresolved', FAILED(head)));

    if (result.conflicts) {
      const list = result.conflicts.slice(0, 10).map(f => `\`${f}\``).join(', ');
      const outside = result.conflicts.filter(f => !/^src\//.test(f) || followUp.PROTECTED.test(f.split('/').pop()));
      if (outside.length)
        return fail('Not resolved', `This PR conflicts with \`${pr.base.ref}\` outside \`src/\` (${outside.slice(0, 5).map(f => `\`${f}\``).join(', ')}), ` +
          'which is not resolved automatically. Rebase the branch onto the latest base and resolve them, then push.');
      // A queued or waiting Autopilot loop resolves the conflicts itself when it starts; a resolve-conflicts loop would
      // remove its label and take over its mode.
      const pending = labels.find(l => ['s/autopilot-queued', 's/autopilot-waiting-for-unblock-pr'].includes(l));
      if (pending) return reply(`An Autopilot loop is waiting to continue on this PR (\`${pending}\`); it resolves the conflicts (${list}) when it starts.`) ?? core.info(`#${number}: ${pending}; the loop resolves the conflicts.`);
      if (!manual && ai >= maxAi) return core.info(`#${number}: AI cap of ${maxAi} reached for this run.`);
      if ((await loopSlots()) <= 0) {
        if (manual) return reply(`${MAX_LOOPS} MAUI Autopilot loops are already running. Comment \`/review resolve-conflicts\` again later.`);
        return core.info(`#${number}: no free Autopilot loop slot.`);
      }
      ai++;
      const how = pushable ? `rebases the PR onto the latest \`${pr.base.ref}\` and force-pushes it`
        : `continues the PR in an \`[autopilot]\` follow-up PR on the latest \`${pr.base.ref}\`, because maintainers can't push to this branch`;
      return act(`#${number}: start the resolve-conflicts loop (${list})`, async () => {
        await hideOld(github, repo, number);
        await github.rest.issues.createComment({ ...repo, issue_number: number, body: `## MAUI Autopilot \u2014 Started (resolve conflicts)\n\n` +
          `${ping(who)}This PR conflicts with \`${pr.base.ref}\` in files Git can't merge on its own: ${list}. MAUI Autopilot (GPT-6.2 Sol) resolves them in one round, ` +
          `keeping both sides' intent, builds what it can, and ${how}. It runs no expert review or tests: CI and the readiness check run on the new commit.\n\n` +
          `Label: \`${LABELS.resolving[0]}\`\n\n<!-- maui-expert-autopilot-status -->\n${MODE_MARK}\n${MARK}\n<!-- autopilot-conflicts-head: ${head} -->` +
          (USER.test(who) ? `\n<!-- autopilot-conflicts-requester: ${who} -->` : '') });
        await setLabel(github, repo, pr, 'resolving');
        await github.rest.issues.addLabels({ ...repo, issue_number: number, labels: [RUNNING] });
        await github.rest.actions.createWorkflowDispatch({ ...repo, workflow_id: 'maui-expert-autopilot.lock.yml',
          ref: context.payload.repository.default_branch, inputs: { pr_number: String(number) } });
        core.info(`#${number}: started the resolve-conflicts loop for ${list}.`);
      });
    }

    const outsideScope = checkScope(git, pr, base, result.head);
    if (outsideScope.length) return fail('Not resolved', `Rebasing changed files this PR doesn't change (${outsideScope.slice(0, 5).map(f => `\`${f}\``).join(', ')}), so nothing was pushed. Rebase the branch and push.`);
    if (!manual && mechanical >= maxMechanical) return core.info(`#${number}: cap of ${maxMechanical} rebases reached for this run.`);
    mechanical++;
    const how = result.method === 'rebase' ? 'Each commit was replayed onto it' : 'The PR\'s net change was squashed into one commit on it, crediting every author';
    const api = result.api.length ? ` \`PublicAPI.Unshipped.txt\` conflicts were combined (the base's entries plus the PR's): ${result.api.slice(0, 10).map(f => `\`${f}\``).join(', ')}.` : '';
    if (pushable) {
      if (dryRun) return core.info(`[dry run] #${number}: force-push ${result.head} (${result.method}) to ${pr.head.repo.full_name}:${pr.head.ref}`);
      // A fork may lack the base's commits; this repository has them.
      const r = pushTo(git, env.PUSH_TOKEN, pr.head.repo.full_name, result.head, pr.head.ref, fork ? [head] : [head, base]);
      if (r.status !== 0) {
        if (/stale info|fetch first|rejected/.test(r.err)) return core.info(`#${number}: the branch moved; the next event handles it.`);
        return fail('Not resolved', `The branch was rebased, but pushing it failed: \`${r.err.trim().split('\n').pop().slice(0, 200)}\`. Rebase the branch and push.`);
      }
      await setLabel(github, repo, pr, null);
      await comment(number, 'Resolved', `${ping(who)}The PR conflicted with \`${pr.base.ref}\`, so it was rebased onto the latest \`${pr.base.ref}\` and force-pushed (\`${head.slice(0, 7)}\` \u2192 \`${result.head.slice(0, 7)}\`). ` +
        `${how}.${api} No AI was involved. CI and the readiness check run on the new commit.`);
      return core.info(`#${number}: rebased (${result.method}) and pushed ${result.head}.`);
    }
    const behind = (await github.rest.repos.compareCommitsWithBasehead({ ...repo, basehead: `${pr.base.ref}...${head}` }).catch(() => null))?.data.behind_by || 0;
    let pushError = '';
    const r = await followUp({ github, push, repo, pr, behind, title: 'MAUI Autopilot', why: 'its merge-conflict resolution and review', dryRun, core,
      marker: `<!-- maui-expert-autopilot-follow-up: ${number} -->`,
      pushBranch: async branch => {
        // A follow-up PR is one commit with the PR's net change (autopilot-follow-up.js).
        const squashed = result.method === 'squash' ? result : squash(git, pr, base);
        if (squashed.conflicts) throw new Error('its net change conflicts with the target branch');
        const p = pushTo(git, env.PUSH_TOKEN, `${repo.owner}/${repo.repo}`, squashed.head, branch, [base], true);
        if (p.status !== 0) { pushError = p.err; throw new Error(`push to ${branch} failed`); }
      } }).catch(e => ({ reason: pushError ? `pushing the follow-up branch failed (\`${pushError.trim().split('\n').pop().slice(0, 200)}\`)` : e.message }));
    if (r.reason) return fail('Not resolved', `The conflicts were resolved, but maintainers can't push to this branch and ${r.reason}. Rebase the branch onto the latest \`${pr.base.ref}\` and push, or enable **Allow edits by maintainers** and comment \`/review resolve-conflicts\`.`);
    if (r.followUp) await comment(r.followUp.number, 'Resolved', `This PR carries #${number} rebased onto the latest \`${pr.base.ref}\`. ${how}.${api} No AI was involved.`);
  };

  try {
    git.init(`https://github.com/${repo.owner}/${repo.repo}.git`);
    if (env.MODE === 'command' || env.MODE === 'pr') {
      const number = Number(env.PR_NUMBER);
      if (!Number.isSafeInteger(number) || number < 1) return core.setFailed('No PR number.');
      return await handle(number, { manual: true, requester: env.REQUESTER || '' });
    }
    // Sweep: open PRs on the given targets (drafts included), newest activity first, that GitHub reports as conflicting.
    const bases = (env.BASES || 'main,net11').split(',').map(s => s.trim()).filter(Boolean);
    const cutoff = Date.now() - staleDays * 864e5;
    const query = `query($owner: String!, $repo: String!, $base: String!, $after: String) { repository(owner: $owner, name: $repo) {
      pullRequests(states: OPEN, baseRefName: $base, first: 50, after: $after, orderBy: { field: UPDATED_AT, direction: DESC }) {
        pageInfo { hasNextPage endCursor } nodes { number mergeable updatedAt labels(first: 50) { nodes { name } } } } } }`;
    const candidates = new Map();
    const labelled = new Map();
    const scan = async () => {
      for (const base of bases) {
        let after = null, more = true;
        while (more) {
          const { repository } = await github.graphql(query, { ...repo, base, after });
          const page = repository.pullRequests;
          more = page.pageInfo.hasNextPage;
          after = page.pageInfo.endCursor;
          for (const p of page.nodes) {
            const names = p.labels.nodes.map(l => l.name).filter(n => ALL_LABELS.includes(n) && n !== LABELS.resolving[0]);
            if (names.length) labelled.set(p.number, { mergeable: p.mergeable, names });
            if (Date.parse(p.updatedAt) < cutoff) continue;
            candidates.set(p.number, p.mergeable);
          }
          // Older PRs are only scanned for stale conflicts labels.
          if (page.nodes.length && Date.parse(page.nodes[page.nodes.length - 1].updatedAt) < cutoff && !page.nodes.some(p => p.labels.nodes.some(l => ALL_LABELS.includes(l.name)))) more = false;
        }
      }
    };
    // GitHub recomputes mergeability after the target branch moves; asking starts it.
    await new Promise(r => setTimeout(r, int(env.INITIAL_WAIT, 0) * 1000));
    for (let i = 0; i < 4; i++) {
      await scan();
      if (![...candidates.values()].includes('UNKNOWN')) break;
      await new Promise(r => setTimeout(r, 30000));
    }
    // A conflicts label only stays on a PR that still conflicts.
    for (const [number, { mergeable, names }] of labelled) {
      if (mergeable !== 'MERGEABLE' && !names.includes('s/conflicts-resolved')) continue;
      for (const name of names.filter(n => mergeable === 'MERGEABLE' || n === 's/conflicts-resolved'))
        await act(`#${number}: remove ${name}`, () => github.rest.issues.removeLabel({ ...repo, issue_number: number, name }).catch(() => {}));
    }
    const conflicting = [...candidates].filter(([, m]) => m === 'CONFLICTING').map(([n]) => n);
    core.info(`${candidates.size} PR(s) updated in the last ${staleDays} days on ${bases.join(', ')}; conflicting: ${conflicting.join(', ') || 'none'}.`);
    for (const number of conflicting) {
      try { await handle(number); } catch (e) { core.warning(`#${number}: ${e.message}`); }
    }
  } finally { git.cleanup(); }
};

module.exports.COMMAND = COMMAND;
module.exports.MARK = MARK;
module.exports.MODE_MARK = MODE_MARK;
module.exports.LABELS = LABELS;
module.exports.decide = decide;
module.exports.requester = requester;
