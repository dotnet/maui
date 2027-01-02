---
# The PR number in the run name lets .github/scripts/token-usage-report.js attribute AI credits to PRs.
run-name: "Copilot Review Run Tests #${{ github.event.issue.number || inputs.pr_number }}"
description: "/review run-tests (both), /review run-ui-tests and /review run-device-tests: GPT-6.2 Sol and MAI Code 2 each pick the UI tests (maui-pr-uitests) and/or device tests (maui-pr-devicetests) a PR affects; only the union of their selections runs."

imports:
  - shared/gpt-6.2-sol.md
  - shared/threat-detection.md
  - uses: shared/pat_pool.md
    with:
      environment: copilot-pat-pool
  - shared/run-tests-selection.md

environment: copilot-pat-pool

# The agent works from the collected context and GitHub read tools; it never needs PR code on disk.
checkout: false

on:
  slash_command:
    name: review
    events: [pull_request_comment]
  skip-author-associations:
    issue_comment: [contributor, first_time_contributor, first_timer, mannequin, none]
  reaction: none
  status-comment: false
  roles: [admin, maintain, write]
  # maui-expert-autopilot dispatches this with GITHUB_TOKEN on behalf of the maintainer who started it.
  bots: ["github-actions[bot]"]
  permissions:
    contents: read
    issues: write
    pull-requests: write
  steps:
    - name: Authorize exact /review run-tests, run-ui-tests or run-device-tests command
      id: command
      uses: actions/github-script@3a2844b7e9c422d3c10d287c895573f7108da1b3 # v9.0.0
      with:
        retries: 3
        github-token: ${{ github.token }}
        script: |
          core.setOutput('authorized', 'false');
          // run-tests: both suites in one comment; run-ui-tests / run-device-tests: one suite.
          let suite = 'all';
          if (context.eventName === 'issue_comment') {
            const command = /^\s*\/review\s+run-(?:(ui|device)-)?tests\s*$/i.exec(context.payload.comment?.body ?? '');
            if (context.payload.action !== 'created' || !context.payload.issue?.pull_request || !command) return;
            if (command[1]) suite = command[1].toLowerCase();
          } else if (context.eventName === 'workflow_dispatch') {
            if (['ui', 'device'].includes(context.payload.inputs?.suite)) suite = context.payload.inputs.suite;
          } else {
            return;
          }
          core.setOutput('suite', suite);
          const { owner, repo } = context.repo;
          // maui-expert-autopilot dispatches as github-actions[bot] (only workflows in this repository can)
          // on behalf of the maintainer who started it; check that maintainer's access instead.
          let actor = context.actor;
          const bot = context.eventName === 'workflow_dispatch' && actor === 'github-actions[bot]' && context.payload.sender?.type === 'Bot';
          // The readiness gate (autopilot-readiness.yml) runs the tests for itself, not for a maintainer.
          if (bot && context.payload.inputs?.origin === 'readiness' && !context.payload.inputs?.requested_by) {
            core.setOutput('authorized', 'true');
            return;
          }
          if (bot) {
            actor = String(context.payload.inputs?.requested_by || '');
            if (!/^[A-Za-z0-9][A-Za-z0-9-]*$/.test(actor)) return;
          }
          const { data } = await github.rest.repos.getCollaboratorPermissionLevel({ owner, repo, username: actor });
          if (!['admin', 'maintain', 'write'].includes(data.permission)) {
            core.info(`${actor} has ${data.permission} access; /review run-tests needs write.`);
            return;
          }
          core.setOutput('authorized', 'true');
          if (context.eventName === 'issue_comment') {
            // Acknowledge the command the same way the other /review commands do.
            try {
              await github.rest.reactions.createForIssueComment({ owner, repo, comment_id: context.payload.comment.id, content: 'eyes' });
            } catch (e) {
              core.warning(`Could not react to the command: ${e.message}`);
            }
            // Hide the command as resolved, like review-trigger.yml does for the other /review commands;
            // the results comment that follows replaces it.
            try {
              await github.graphql('mutation($id: ID!) { minimizeComment(input: { subjectId: $id, classifier: RESOLVED }) { minimizedComment { isMinimized } } }',
                { id: context.payload.comment.node_id });
            } catch (e) {
              core.warning(`Could not hide the command comment: ${e.message}`);
            }
          }
    - name: Checkout trusted scripts
      if: steps.command.outputs.authorized == 'true'
      uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
      with:
        ref: ${{ github.event.repository.default_branch }}
        persist-credentials: false
    - name: Collect PR changes and the test inventory
      id: context
      if: steps.command.outputs.authorized == 'true'
      env:
        GH_TOKEN: ${{ github.token }}
        PR_NUMBER: ${{ github.event.issue.number || inputs.pr_number }}
        SUITE: ${{ steps.command.outputs.suite }}
        # The readiness gate and Autopilot also run the whole maui-pr pipeline.
        MAUI_PR: ${{ github.event_name == 'workflow_dispatch' && (github.event.inputs.origin == 'readiness' || github.event.inputs.origin == 'autopilot') && steps.command.outputs.suite == 'all' }}
      run: pwsh -NoProfile -File .github/scripts/Get-RunTestsContext.ps1 -PrNumber "$PR_NUMBER" -Suite "$SUITE" -OutputDirectory "$RUNNER_TEMP/run-tests" -PostUnsupportedComment $([ "$MAUI_PR" = true ] && echo -IncludeMauiPr)
    - name: Upload context
      if: steps.context.outputs.ready == 'true'
      uses: actions/upload-artifact@043fb46d1a93c77aae656e7c1c64a875d1fc6a0a # v7.0.1
      with:
        name: run-tests-context-${{ github.run_id }}
        path: ${{ runner.temp }}/run-tests/context.json
        retention-days: 7
        if-no-files-found: error
  workflow_dispatch:
    inputs:
      pr_number:
        description: PR to select tests for
        type: number
        required: false
      suite:
        description: "all (/review run-tests), ui (/review run-ui-tests) or device (/review run-device-tests)"
        type: choice
        options: [all, ui, device]
        default: all
        required: false
      requested_by:
        description: Maintainer who started maui-expert-autopilot (set by maui-expert-autopilot)
        type: string
        required: false
      origin:
        description: "readiness when the readiness gate (autopilot-readiness.yml) requests the run; autopilot when maui-expert-autopilot does"
        type: string
        required: false

if: needs.pre_activation.outputs.context_ready == 'true'

permissions:
  contents: read
  pull-requests: read

model: gpt-6.2-sol
engine:
  id: copilot
  env:
    COPILOT_PROVIDER_WIRE_API: responses
    COPILOT_GITHUB_TOKEN: ${{ case(needs.pat_pool.outputs.pat_number == '0', secrets.COPILOT_PAT_0, needs.pat_pool.outputs.pat_number == '1', secrets.COPILOT_PAT_1, needs.pat_pool.outputs.pat_number == '2', secrets.COPILOT_PAT_2, needs.pat_pool.outputs.pat_number == '3', secrets.COPILOT_PAT_3, needs.pat_pool.outputs.pat_number == '4', secrets.COPILOT_PAT_4, needs.pat_pool.outputs.pat_number == '5', secrets.COPILOT_PAT_5, needs.pat_pool.outputs.pat_number == '6', secrets.COPILOT_PAT_6, needs.pat_pool.outputs.pat_number == '7', secrets.COPILOT_PAT_7, needs.pat_pool.outputs.pat_number == '8', secrets.COPILOT_PAT_8, needs.pat_pool.outputs.pat_number == '9', secrets.COPILOT_PAT_9, 'NO COPILOT PAT AVAILABLE') }}

jobs:
  pre-activation:
    outputs:
      context_ready: ${{ steps.context.outputs.ready }}
      context_unsupported: ${{ steps.context.outputs.unsupported }}
  autopilot_failed:
    # maui-expert-autopilot started this run; if it fails, retry once, then stop the loop visibly instead of stalling.
    needs: [pre_activation, activation]
    if: always() && github.event_name == 'workflow_dispatch' && github.event.inputs.requested_by != '' && (needs.pre_activation.result == 'failure' || needs.pre_activation.outputs.context_ready != 'true')
    runs-on: ubuntu-slim
    permissions:
      actions: write
      issues: write
      pull-requests: write
    timeout-minutes: 5
    steps:
      - name: Retry or stop maui-expert-autopilot
        uses: actions/github-script@3a2844b7e9c422d3c10d287c895573f7108da1b3 # v9.0.0
        env:
          PR_NUMBER: ${{ github.event.inputs.pr_number }}
          REQUESTED_BY: ${{ github.event.inputs.requested_by }}
          UNSUPPORTED: ${{ needs.pre_activation.result == 'success' && needs.pre_activation.outputs.context_unsupported == 'true' }}
        with:
          retries: 3
          script: |
            // Every error is reported on the PR, pinging the maintainer who started the loop.
            const runUrlForErrors = `${context.serverUrl}/${context.repo.owner}/${context.repo.repo}/actions/runs/${context.runId}`;
            const collectErrors = async () => {
              const lines = [];
              let rateLimited = false;
              try {
                const { data } = await github.rest.actions.listJobsForWorkflowRun({ ...context.repo, run_id: context.runId, per_page: 100 });
                for (const job of data.jobs.filter(j => j.conclusion === 'failure')) {
                  const log = String((await github.rest.actions.downloadJobLogsForWorkflowRun({ ...context.repo, job_id: job.id })).data);
                  if (/429 Too Many Requests|^\S*\s*429 quota exceeded\s*$/m.test(log)) rateLimited = true;
                  for (const raw of log.split('\n')) {
                    const line = raw.replace(/^\S+Z\s/, '').replace(/\x1b\[[0-9;]*m/g, '').trim();
                    // Real error lines only: not debug/RPC dumps, tool schemas or the harness' retry echoes.
                    const noise = /Process completed with exit code|\[DEBUG\]|\[INFO\]|\[copilot-harness\]|"jsonrpc"|^\{|\$GITHUB_STEP_SUMMARY/;
                    const real = /^##\[error\]|^429 (Too Many Requests|quota exceeded)$|^(fatal|Error|error):|\bERR_[A-Z_]+:/;
                    if (real.test(line) && !noise.test(line) && !lines.some(l => l.endsWith(line.replace(/^##\[error\]/, '').slice(0, 300))))
                      lines.push(`${job.name}: ${line.replace(/^##\[error\]/, '').slice(0, 300)}`);
                    if (lines.length >= 8) break;
                  }
                }
              } catch (e) { core.warning(`Could not read the job logs: ${e.message}`); }
              return { text: lines.join('\n').replace(/```/g, "'''"), rateLimited };
            };
            const reportError = async (issue, title, message, requester, errors, { replace = '' } = {}) => {
              const all = await github.paginate(github.rest.issues.listComments, { ...context.repo, issue_number: issue, per_page: 100 });
              const status = all.filter(c => c.user?.login === 'github-actions[bot]' && (c.body || '').includes('<!-- maui-expert-autopilot-status -->'));
              const ping = /^[A-Za-z0-9][A-Za-z0-9-]*$/.test(requester || '') ? `@${requester} ` : '';
              // Wrap long error lines so the block doesn't scroll sideways.
              const wrapped = (errors?.text || '').split('\n').map(l => l.length > 100 ? l.replace(/(.{1,100})(?:\s+|$)/g, '$1\n').trimEnd() : l).join('\n');
              const details = wrapped ? `\n\n<details><summary>Error</summary>\n\n\`\`\`\n${wrapped}\n\`\`\`\n\n</details>` : '';
              // The Run link goes on the headline: after a <details> block GitHub shows it as raw markdown.
              const [headline, ...more] = message.split('\n\n');
              const body = `## MAUI Autopilot — ${title}\n\n${ping}${headline} [Run](${runUrlForErrors}).${more.length ? `\n\n${more.join('\n\n')}` : ''}${details}\n\n<!-- maui-expert-autopilot-status -->${replace ? `\n<!-- ${replace} -->` : ''}`;
              // A repeated wait updates its comment instead of pinging again.
              const existing = replace && status.length && (status[status.length - 1].body || '').includes(`<!-- ${replace} -->`) ? status[status.length - 1] : null;
              if (existing) return github.rest.issues.updateComment({ ...context.repo, comment_id: existing.id, body });
              // Hide earlier Autopilot comments (status, result, branch updates, fix-round notes) that are still shown.
              const { repository: shown } = await github.graphql(`query($owner: String!, $repo: String!, $n: Int!) { repository(owner: $owner, name: $repo) {
                pullRequest(number: $n) { comments(last: 100) { nodes { id isMinimized body author { login } } } } } }`, { ...context.repo, n: issue });
              const old = shown.pullRequest.comments.nodes.filter(c => c.author?.login === 'github-actions' &&
                /<!-- (maui-expert-autopilot-(status|result|updated) -->|gh-aw-agentic-workflow: maui-expert-autopilot,)/.test(c.body || ''));
              for (const c of old.slice(0, old.length - 0).filter(c => !c.isMinimized))
                await github.graphql('mutation($id: ID!) { minimizeComment(input: { subjectId: $id, classifier: RESOLVED }) { minimizedComment { isMinimized } } }', { id: c.id }).catch(() => {});
              return github.rest.issues.createComment({ ...context.repo, issue_number: issue, body });
            };

            const requester = process.env.REQUESTED_BY;
            const number = Number(process.env.PR_NUMBER);
            if (!Number.isSafeInteger(number) || number < 1) return;
            const { data: labels } = await github.rest.issues.listLabelsOnIssue({ ...context.repo, issue_number: number });
            // A PR merged or closed during the step ends the loop: no retry, and no Retrying comment.
            const { data: pull } = await github.rest.pulls.get({ ...context.repo, pull_number: number });
            if (!labels.some(l => l.name === 's/autopilot-running') || pull.state !== 'open') {
              // Removing s/autopilot-running stops the loop: clear the step labels it left behind.
              for (const l of labels.filter(l => /^s\/autopilot-(?!replacement-pr$|superseded$)/.test(l.name) && !['s/autopilot-waiting-for-maintainer-review', 's/autopilot-tests-fixed', 's/autopilot-needs-maintainer-decision', 's/autopilot-waiting-for-unblock-pr', 's/autopilot-paused', 's/autopilot-queued'].includes(l.name))) await github.rest.issues.removeLabel({ ...context.repo, issue_number: number, name: l.name }).catch(() => {});
              return;
            }
            if (process.env.UNSUPPORTED === 'true') {
              // The PR's base can't run these tests (its pipeline doesn't build run-tests dispatches), so a retry would
              // stop the same way. The review is done, so the loop finishes; the comment above says how to run them.
              for (const l of labels.filter(l => /^s\/autopilot-(?!replacement-pr$|superseded$)/.test(l.name)))
                await github.rest.issues.removeLabel({ ...context.repo, issue_number: number, name: l.name }).catch(() => {});
              // Untested is not mergeable, so a maintainer decides (s/autopilot-waiting-for-maintainer-review means ready to merge).
              await github.rest.issues.createLabel({ ...context.repo, name: 's/autopilot-needs-maintainer-decision', color: 'B60205',
                description: 'MAUI Autopilot stopped: a maintainer needs to decide how to continue' }).catch(() => {});
              await github.rest.issues.addLabels({ ...context.repo, issue_number: number, labels: ['s/autopilot-needs-maintainer-decision'] });
              await reportError(number, 'Stopped', `❌ The review has no blocking findings, but the UI and device tests can't run on PRs that target \`${pull.base.ref}\` yet. Run them as the comment above says, then decide.` +
                `\n\n<details><summary>Results</summary>\n\n| | |\n|---|---|\n| Expert review | No blocking findings on \`${pull.head.sha.slice(0, 7)}\` |\n` +
                `| Tests | Not run: \`${pull.base.ref}\` can't run them yet |\n\n</details>\n\nLabel: \`s/autopilot-needs-maintainer-decision\``, requester, null);
              return core.info(`#${number}: tests can't run on ${pull.base.ref}; a maintainer decides.`);
            }
            const errors = await collectErrors();
            // One automatic retry: a single flaky run should not end an autonomous loop.
            if (!labels.some(l => l.name === 's/autopilot-retrying')) {
              await github.rest.issues.createLabel({ ...context.repo, name: 's/autopilot-retrying', color: 'BFD4F2',
                description: 'maui-expert-autopilot: retrying a step that failed once' }).catch(() => {});
              await github.rest.issues.addLabels({ ...context.repo, issue_number: number, labels: ['s/autopilot-retrying'] });
              await reportError(number, 'Retrying', '❌ The test selection failed. The loop retries it once.', requester, errors);
              await github.rest.actions.createWorkflowDispatch({ ...context.repo, workflow_id: 'maui-expert-autopilot.lock.yml',
                ref: context.payload.repository.default_branch, inputs: { pr_number: String(number) } });
              return core.info(`#${number}: retrying once.`);
            }
            for (const l of labels.filter(l => /^s\/autopilot-(?!replacement-pr$|superseded$)/.test(l.name)))
              await github.rest.issues.removeLabel({ ...context.repo, issue_number: number, name: l.name }).catch(() => {});
            await reportError(number, 'Stopped', `❌ The test selection failed twice in a row${errors.rateLimited ? ', on the Copilot API rate limit' : ''}. Comment \`/review autopilot\` to try again.`, requester, errors);
            await github.rest.issues.createLabel({ ...context.repo, name: 's/autopilot-needs-maintainer-decision', color: 'B60205',
              description: 'MAUI Autopilot stopped: a maintainer needs to decide how to continue' }).catch(() => {});
            await github.rest.issues.addLabels({ ...context.repo, issue_number: number, labels: ['s/autopilot-needs-maintainer-decision'] });
  # If this model fails, or finishes without proposing, MAI Code 2 still selects. An agent can emit its
  # proposal and then exit non-zero; the proposal is still handed over in that case, so only hand over
  # without one when nothing was dispatched.
  run-tests-fallback:
    needs: [pre_activation, activation, agent, run_selected_ui_tests]
    if: ${{ !cancelled() && needs.pre_activation.outputs.context_ready == 'true' && (needs.agent.result == 'failure' || needs.agent.result == 'success') && needs.run_selected_ui_tests.result != 'success' }}
    runs-on: ubuntu-latest
    timeout-minutes: 5
    permissions:
      actions: write
    steps:
      - name: Hand over to the MAI Code 2 selection without a proposal
        env:
          GH_TOKEN: ${{ github.token }}
          PR_NUMBER: ${{ github.event.issue.number || inputs.pr_number }}
          DEFAULT_BRANCH: ${{ github.event.repository.default_branch }}
          REQUESTED_BY: ${{ github.event.inputs.requested_by }}
          ORIGIN: ${{ github.event.inputs.origin }}
        run: |
          gh workflow run copilot-review-run-tests-mai.lock.yml --repo "$GITHUB_REPOSITORY" --ref "$DEFAULT_BRANCH" \
            -f pr_number="$PR_NUMBER" -f source_run_id="$GITHUB_RUN_ID" -f requested_by="$REQUESTED_BY" -f origin="$ORIGIN"

safe-outputs:
  report-failure-as-issue: false
  report-failed-jobs: false
  missing-tool:
    create-issue: false
  noop:
    report-as-issue: false
  jobs:
    run-selected-ui-tests:
      description: >-
        Propose the platforms and test categories to run for the triggering PR: UI test categories for
        maui-pr-uitests (/review run-ui-tests), device test units for maui-pr-devicetests (/review run-device-tests),
        or both (/review run-tests: UI in platforms/categories/full_run, device in the device_* inputs).
        Call exactly once. Trusted code validates the selection, combines it with the other model's and queues the run.
      runs-on: ubuntu-latest
      # This job inherits the copilot-pat-pool environment, whose OIDC subject Azure DevOps does not
      # trust. It only hands over to the MAI Code 2 selection, which hands both proposals to
      # review-run-tests-dispatch.yml (no environment).
      permissions:
        actions: write
      inputs:
        platforms:
          description: 'JSON array string of platforms to run: any of "android", "ios", "maccatalyst", "windows". Use "[]" when no test is affected.'
          type: string
          required: true
        categories:
          description: 'JSON array string of categories from the inventory (UI test categories, or device test units such as "Controls.Button" or "Graphics"). "[]" means everything on the selected platforms.'
          type: string
          required: true
        full_run:
          description: 'true to run the complete suite on every platform (ignores platforms and categories)'
          type: boolean
        summary:
          description: One sentence describing what the PR changes and what will be tested.
          type: string
          required: true
        rationale:
          description: Short markdown bullet list mapping the changed areas to the chosen platforms and categories, and why the rest is not needed.
          type: string
          required: true
        device_platforms:
          description: 'Only when context.json suite is "all": JSON array string of platforms for device tests. "[]" when no device test is affected.'
          type: string
        device_categories:
          description: 'Only when context.json suite is "all": JSON array string of device test units from device.inventory.categories. "[]" means every unit on device_platforms.'
          type: string
        device_full_run:
          description: 'Only when context.json suite is "all": true to run the complete device test suite on every platform'
          type: boolean
        device_summary:
          description: 'Only when context.json suite is "all": one sentence on the device test selection.'
          type: string
        device_rationale:
          description: 'Only when context.json suite is "all": short markdown bullets for the device test selection.'
          type: string
      steps:
        - name: Extract the proposal
          shell: pwsh
          run: |
            $output = Get-Content -LiteralPath $env:GH_AW_AGENT_OUTPUT -Raw | ConvertFrom-Json -Depth 20
            $items = @($output.items | Where-Object { $_.type -eq 'run_selected_ui_tests' })
            if ($items.Count -eq 0) { throw 'The agent produced no run_selected_ui_tests proposal.' }
            # Keep only the declared inputs; the dispatch workflow validates every value again.
            $item = $items[-1]
            $proposal = [ordered]@{}
            foreach ($key in 'platforms', 'categories', 'full_run', 'summary', 'rationale',
                'device_platforms', 'device_categories', 'device_full_run', 'device_summary', 'device_rationale') {
              if ($item.PSObject.Properties[$key]) { $proposal[$key] = $item.$key }
            }
            $proposal['model'] = 'gpt-6.2-sol'
            New-Item -ItemType Directory -Force "$env:RUNNER_TEMP/run-tests-proposal" | Out-Null
            $proposal | ConvertTo-Json -Depth 5 | Set-Content "$env:RUNNER_TEMP/run-tests-proposal/proposal.json" -Encoding utf8
        - uses: actions/upload-artifact@043fb46d1a93c77aae656e7c1c64a875d1fc6a0a # v7.0.1
          with:
            name: run-tests-proposal-${{ github.run_id }}
            path: ${{ runner.temp }}/run-tests-proposal/proposal.json
            retention-days: 7
            if-no-files-found: error
        - name: Hand over to the MAI Code 2 selection
          env:
            GH_TOKEN: ${{ github.token }}
            PR_NUMBER: ${{ github.event.issue.number || inputs.pr_number }}
            DEFAULT_BRANCH: ${{ github.event.repository.default_branch }}
            REQUESTED_BY: ${{ github.event.inputs.requested_by }}
            ORIGIN: ${{ github.event.inputs.origin }}
          run: |
            gh workflow run copilot-review-run-tests-mai.lock.yml --repo "$GITHUB_REPOSITORY" --ref "$DEFAULT_BRANCH" \
              -f pr_number="$PR_NUMBER" -f source_run_id="$GITHUB_RUN_ID" -f requested_by="$REQUESTED_BY" -f origin="$ORIGIN"

tools:
  github:
    toolsets: [pull_requests, repos]

network:
  allowed: [defaults, github]

concurrency:
  group: review-run-tests-${{ github.event.issue.number || inputs.pr_number || github.run_id }}
  cancel-in-progress: false
  # Every PR comment starts a run in this group; without this, a later comment replaces a command that is still waiting.
  queue: max

timeout-minutes: 20
max-ai-credits: 500
max-daily-ai-credits: 1000

steps:
  - uses: actions/download-artifact@3e5f45b2cfb9172054b4087a40e8e0b5a5461e7c # v8.0.1
    with:
      name: run-tests-context-${{ github.run_id }}
      path: /tmp/gh-aw/agent/run-tests
---

Follow the shared `/review run-tests` / `/review run-ui-tests` / `/review run-device-tests` selection instructions.
