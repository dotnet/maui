#!/usr/bin/env bash
# Collects the evidence for the failing tests of a /review run-tests comment: failed Azure DevOps jobs and
# tasks with their error lines, every failed test with its message, comparison logs of other builds that
# failed with the same trim diagnostic, the recent history of each failed test on the PR's base branch, and UI test
# screenshots.
# The agentic workflows that triage failures can't reach Azure DevOps themselves, so this runs before them.
# Best effort: missing evidence never fails the caller.
#
# Environment: PR_NUMBER, HEAD_SHA, GH_TOKEN, GITHUB_REPOSITORY, OUT (markdown file to write),
# SHOTS (directory for downloaded screenshots), BASE_BRANCH (the PR's base branch whose builds the history compares
# with, default main), HISTORY_ONLY (true: write only the failed test history, without job logs or screenshots).
# Run it from a trusted checkout of the repository.
set +e -uo pipefail
OUT="${OUT:?OUT is required}"
BASE_BRANCH="${BASE_BRANCH:-main}"
HISTORY_ONLY="${HISTORY_ONLY:-false}"
mkdir -p "$(dirname "${OUT}")"
API=https://dev.azure.com/dnceng-public/public/_apis/build/builds
# <definition id>\t<failed test name>, one line per failed test of this PR's builds.
NAMES="$(mktemp)"
find_comparison_log() {
  local diagnostic="$1" task="$2" job="$3" candidate ref sha timeline log match
  [ -n "${diagnostic}" ] && [ -n "${job}" ] || return 0
  while IFS=$'\t' read -r candidate ref sha; do
    case "${ref}" in
      "refs/pull/${PR_NUMBER}/"*|"refs/heads/run-tests/pr${PR_NUMBER}-"*) continue ;;
      refs/pull/*/merge|refs/heads/run-tests/pr*-*|refs/heads/main|refs/heads/net11) ;;
      *) continue ;;
    esac
    timeline="$(curl -fsSL --max-time 10 "${API}/${candidate}/timeline?api-version=7.1")" || continue
    log="$(jq -r --arg task "${task}" --arg job "${job}" '
      [.records[] | select(.type == "Job" and .identifier == $job and .result == "failed").id] as $jobs |
      first(.records[] | select(.type == "Task" and .name == $task and .result == "failed" and .log.id != null)
        | select(.parentId as $parent | $jobs | index($parent)) | .log.id) // empty' <<< "${timeline}")"
    [ -n "${log}" ] || continue
    match="$(curl -fsSL --max-time 15 "${API}/${candidate}/logs/${log}?api-version=7.1" |
      awk -v diagnostic="${diagnostic}" 'index($0, diagnostic) && !seen++ { print }')" || continue
    [ -n "${match}" ] || continue
    printf '\nMatching diagnostic in [build %s, log %s](https://dev.azure.com/dnceng-public/public/_build/results?buildId=%s&view=logs&l=%s) (`%s`, `%s`):\n\n```\n%s\n```\n' \
      "${candidate}" "${log}" "${candidate}" "${log}" "${ref}" "${sha}" "${match}" >> "${OUT}"
    return 0
  done <<< "${COMPARISONS}"
}
BODY="$(gh api "repos/${GITHUB_REPOSITORY}/issues/${PR_NUMBER}/comments" --paginate \
  --jq ".[] | select(.user.login == \"github-actions[bot]\" and (.body | contains(\"<!-- review-run-tests-head: ${HEAD_SHA} -->\"))) | .body" | tail -c 200000)"
echo "# Failing test evidence for ${HEAD_SHA}" > "${OUT}"
for BUILD in $(grep -oE 'buildId=[0-9]+' <<< "${BODY}" | cut -d= -f2 | sort -u); do
  TIMELINE="$(curl -fsSL "${API}/${BUILD}/timeline?api-version=7.1")" || { echo "Build ${BUILD}: timeline unavailable" >> "${OUT}"; continue; }
  METADATA="$(curl -fsSL "${API}/${BUILD}?api-version=7.1")" || METADATA='{}'
  RESULT="$(jq -r '.result // "unknown"' <<< "${METADATA}")"
  DEFINITION="$(jq -r '.definition.id // empty' <<< "${METADATA}")"
  QUEUED="$(jq -r '.queueTime // empty' <<< "${METADATA}")"
  COMPARISONS=""
  printf '\n## Build %s: %s\n\nhttps://dev.azure.com/dnceng-public/public/_build/results?buildId=%s\n' "${BUILD}" "${RESULT}" "${BUILD}" >> "${OUT}"
  jq -r '.records[] | select(.result == "failed" and (.type == "Job" or .type == "Task")) |
    "- \(.type) **\(.name)**: \([.issues[]?.message] | join(" / ") | .[0:400])"' <<< "${TIMELINE}" >> "${OUT}"
  LOGS="$(jq -r '.records[] | select(.result == "failed" and .type == "Task" and .log.id != null) | .log.id' <<< "${TIMELINE}" | sed -n 1,8p)"
  [ "${HISTORY_ONLY}" = "true" ] && LOGS=""
  for LOG in ${LOGS}; do
    printf '\n### Log %s: error lines\n\n```\n' "${LOG}" >> "${OUT}"
    # The agent can't fetch logs itself, so keep the lines that explain the failure: compiler and test errors,
    # the task's own ##[error] lines, and test-run summaries (a filter that matched nothing reports "Zero tests
    # ran", not a test failure), and a test-host crash with the test that was running when it crashed. If none
    # match, keep the log's tail instead of an empty excerpt.
    LOG_TEXT="$(curl -fsSL "${API}/${BUILD}/logs/${LOG}?api-version=7.1" | sed -E 's/^[0-9T:.Z-]+ //')"
    LINES="$(grep -E 'error [A-Z]+[0-9]+|\[FAIL\]|Failed [A-Za-z]|Assert\.|##\[error\]|Zero tests ran|No tests ran|Test run summary|non-success exit code|contains no executed tests|crashed|were still running|exit code is|\[[0-9]{2}:[0-9]{2}:[0-9]{2}\] \[' <<< "${LOG_TEXT}" | awk '!seen[$0]++' | sed -n 1,40p)"
    if [ -n "${LINES}" ]; then echo "${LINES}" >> "${OUT}"; else tail -n 25 <<< "${LOG_TEXT}" >> "${OUT}"; fi
    printf '```\n' >> "${OUT}"
    DIAGNOSTIC="$(sed -nE 's/.*(Trim analysis error IL[0-9]+: [^[]+).*/\1/p' <<< "${LOG_TEXT}" | sed -n '1s/[[:space:]]*$//p')"
    if [ -n "${DIAGNOSTIC}" ] && [ -n "${DEFINITION}" ] && [ -n "${QUEUED}" ]; then
      if [ -z "${COMPARISONS}" ]; then
        COMPARISONS="$(curl -fsSL --max-time 15 --get "${API}" \
          --data-urlencode "definitions=${DEFINITION}" --data-urlencode "maxTime=${QUEUED}" \
          --data-urlencode 'queryOrder=finishTimeDescending' --data-urlencode 'statusFilter=completed' \
          --data-urlencode 'resultFilter=failed' \
          --data-urlencode '$top=12' --data-urlencode 'api-version=7.1' |
          jq -r '.value[]? | [.id, .sourceBranch, .sourceVersion] | @tsv')" || COMPARISONS=""
      fi
      IFS=$'\t' read -r TASK JOB < <(jq -r --argjson log "${LOG}" '
        .records as $records | $records[] | select(.log.id == $log) | . as $task |
        [$task.name, ($records[] | select(.id == $task.parentId) | .identifier)] | @tsv' <<< "${TIMELINE}")
      find_comparison_log "${DIAGNOSTIC}" "${TASK}" "${JOB}"
    fi
  done
  # Every failed test of the build, by name, with its message and the top of its stack. resultsbybuild lists
  # them but can mislabel names, so each result's own record supplies the name and message.
  FAILED="$(curl -fsSL "https://vstmr.dev.azure.com/dnceng-public/public/_apis/testresults/resultsbybuild?buildId=${BUILD}&outcomes=Failed&api-version=7.1-preview.1" \
    | jq -r '.value[]? | "\(.runId) \(.id)"' | sed -n 1,80p)"
  if [ -n "${FAILED}" ]; then
    printf '\n### Failed tests (%s)\n\n' "$(wc -l <<< "${FAILED}" | tr -d ' ')" >> "${OUT}"
    while read -r RUN RES; do
      RESULT_JSON="$(curl -fsSL "https://dev.azure.com/dnceng-public/public/_apis/test/Runs/${RUN}/results/${RES}?api-version=7.1")" || continue
      jq -r --arg def "${DEFINITION}" '[$def, (.automatedTestName // .testCaseTitle // empty)] | @tsv' <<< "${RESULT_JSON}" >> "${NAMES}" 2>/dev/null
      jq -r \
        '"- **\(.automatedTestName // .testCaseTitle)** (\(.testRun.name // "run")): \((.errorMessage // "") | gsub("\\s+"; " ") | .[0:400])" +
         ((.stackTrace // "") | split("\n") | map(select(test("\\S"))) | .[0:3] | map("\n    " + (.[0:200])) | join(""))' <<< "${RESULT_JSON}" >> "${OUT}" 2>/dev/null
    done <<< "${FAILED}"
  fi
done
# History of each failed test: did it also fail in the latest builds of the same pipeline on the PR's base branch, or
# in other PRs' builds? A test failing on the base branch or on unrelated PRs is evidence the failure is not this PR's. The
# resultsbybuild index is used as-is here; it is a signal for triage, not proof.
history_names() {
  curl -fsSL --max-time 30 "https://vstmr.dev.azure.com/dnceng-public/public/_apis/testresults/resultsbybuild?buildId=$1&outcomes=Failed&api-version=7.1-preview.1" |
    jq -r '.value[]? | .automatedTestName // empty' | sort -u
}
if [ -s "${NAMES}" ]; then
  HISTORY="$(mktemp -d)"
  ROWS=""
  for DEF in $(cut -f1 "${NAMES}" | grep -E '^[0-9]+$' | sort -u); do
    MAIN="$(curl -fsSL --max-time 15 "${API}?definitions=${DEF}&branchName=refs/heads/${BASE_BRANCH}&statusFilter=completed&queryOrder=finishTimeDescending&\$top=5&api-version=7.1" |
      jq -r '.value[]? | .id')"
    OTHERS="$(curl -fsSL --max-time 15 "${API}?definitions=${DEF}&statusFilter=completed&resultFilter=failed&queryOrder=finishTimeDescending&\$top=25&api-version=7.1" |
      jq -r --arg pr "${PR_NUMBER}" --arg base "refs/heads/${BASE_BRANCH}" '.value[]? | select((.sourceBranch | startswith("refs/heads/run-tests/pr" + $pr + "-") or startswith("refs/heads/run-devicetests/pr" + $pr + "-") or startswith("refs/pull/" + $pr + "/")) | not)
        | select(.sourceBranch != $base) | .id' | sed -n 1,10p)"
    for B in ${MAIN}; do history_names "${B}" > "${HISTORY}/main-${B}"; done
    for B in ${OTHERS}; do history_names "${B}" > "${HISTORY}/other-${B}"; done
    while IFS= read -r NAME; do
      [ -n "${NAME}" ] || continue
      MAIN_HITS=""; MAIN_TOTAL=0; OTHER_HITS=0; OTHER_TOTAL=0
      for B in ${MAIN}; do
        MAIN_TOTAL=$((MAIN_TOTAL + 1))
        grep -qxF -- "${NAME}" "${HISTORY}/main-${B}" && MAIN_HITS="${MAIN_HITS} [${B}](https://dev.azure.com/dnceng-public/public/_build/results?buildId=${B}&view=ms.vss-test-web.build-test-results-tab)"
      done
      for B in ${OTHERS}; do
        OTHER_TOTAL=$((OTHER_TOTAL + 1))
        grep -qxF -- "${NAME}" "${HISTORY}/other-${B}" && OTHER_HITS=$((OTHER_HITS + 1))
      done
      ROWS="${ROWS}| \`${NAME}\` | ${DEF} | $(wc -w <<< "${MAIN_HITS}" | tr -d ' ')/${MAIN_TOTAL}${MAIN_HITS} | ${OTHER_HITS}/${OTHER_TOTAL} |"$'\n'
    done < <(awk -F'\t' -v d="${DEF}" '$1 == d { print $2 }' "${NAMES}" | sort -u | sed -n 1,60p)
  done
  if [ -n "${ROWS}" ]; then
    printf '\n## Failed test history\n\nHow often each failed test also failed in the latest completed builds of the same pipeline on `%s`, and in the latest failed builds of other PRs.\n\n| Test | Pipeline | Failed on %s | Failed on other PRs |\n|---|---|---|---|\n%s' "${BASE_BRANCH}" "${BASE_BRANCH}" "${ROWS}" >> "${OUT}"
  fi
  rm -rf "${HISTORY}"
fi
rm -f "${NAMES}"
# UI test screenshots: each uitest-snapshot-results-* artifact holds snapshots-diff/<env>/<Test>.png (the new
# screenshot) and <Test>-diff.png. Map each to the baseline it belongs to in this repo.
SHOTS="${SHOTS:-$(dirname "${OUT}")/screenshots}"
mkdir -p "${SHOTS}"
ROWS=""
SHOT_BUILDS="$(grep -oE 'buildId=[0-9]+' <<< "${BODY}" | cut -d= -f2 | sort -u)"
[ "${HISTORY_ONLY}" = "true" ] && SHOT_BUILDS=""
for BUILD in ${SHOT_BUILDS}; do
  for ART in $(curl -fsSL "${API}/${BUILD}/artifacts?api-version=7.1" | jq -r '.value[]?.name | select(startswith("uitest-snapshot-results-"))' | sed -n 1,20p); do
    URL="$(curl -fsSL "${API}/${BUILD}/artifacts?artifactName=${ART}&api-version=7.1" | jq -r '.resource.downloadUrl // empty')"
    [ -n "${URL}" ] || continue
    curl -fsSL "${URL}" -o "/tmp/${ART}.zip" && unzip -oq "/tmp/${ART}.zip" -d "${SHOTS}" || continue
    while IFS= read -r PNG; do
      NAME="$(basename "${PNG}")"; ENV="$(basename "$(dirname "${PNG}")")"
      case "${NAME}" in *-diff.png) continue ;; esac
      TARGET="$(ls -d src/Controls/tests/*/snapshots/"${ENV}" 2>/dev/null | sed -n 1,1p)"
      if [ -n "${TARGET}" ]; then
        STATE="missing"; [ -f "${TARGET}/${NAME}" ] && STATE="changed"
        ROWS="${ROWS}| \`${NAME%.png}\` | \`${ENV}\` | ${STATE} | \`${PNG}\` | \`${TARGET}/${NAME}\` |"$'\n'
      fi
    done < <(find "${SHOTS}/${ART}" -path '*/snapshots-diff/*' -name '*.png' 2>/dev/null)
  done
done
if [ -n "${ROWS}" ]; then
  printf '\n## UI test screenshots\n\n| Test | Environment | Baseline | New screenshot | Baseline path in this repo |\n|---|---|---|---|---|\n%s' "${ROWS}" >> "${OUT}"
fi
cat "${OUT}"
