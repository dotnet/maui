#!/bin/sh

export PATH=/usr/bin:/bin:/usr/sbin:/sbin

scriptDir=$(CDPATH= cd "$(dirname "$0")" && pwd)
. "$scriptDir/run-as-console-user.sh"

currentUser=$(echo "show State:/Users/ConsoleUser" | scutil | awk '/Name :/ { print $3 }')

if [ -z "$currentUser" ] || [ "$currentUser" = "loginwindow" ]; then
  echo "No console user logged in — Notification Center disable is not needed."
  exit 0
fi

uid=$(id -u "$currentUser")

# The Tips daemon posts persistent alerts during the run (for example "Learn how
# to take a screenshot" once tests start capturing the screen). They are drawn
# over full-screen Catalyst windows and break snapshots, and closing them through
# System Events hangs on agents without UI scripting consent. Keep the on-demand
# daemon from running instead. Terminate rather than suspend it, because
# screenshot clients may message it.
tipsTarget="gui/$uid/com.apple.tipsd"
tipsWatchdogDir="/tmp/maui-tipsd-watchdog-$uid"

# Prints how many times launchd has launched the Tips daemon, or nothing.
tips_launch_count() {
  run_as_console_user "$currentUser" "$uid" launchctl print "$tipsTarget" 2>/dev/null |
    awk '$1 == "runs" && $2 == "=" { print $3; exit }'
}

if [ -f "$tipsWatchdogDir/pid" ]; then
  kill "$(cat "$tipsWatchdogDir/pid")" >/dev/null 2>&1 || true
fi
rm -rf "$tipsWatchdogDir"

run_as_console_user "$currentUser" "$uid" launchctl disable "$tipsTarget" >/dev/null 2>&1 || true
tipsBootout=$(run_as_console_user "$currentUser" "$uid" launchctl bootout "$tipsTarget" 2>&1)
tipsBootoutStatus=$?
for pid in $(/usr/bin/pgrep -u "$uid" -x tipsd 2>/dev/null); do
  run_as_console_user "$currentUser" "$uid" kill "$pid" >/dev/null 2>&1 || true
done
sleep 2
tipsPids=$(/usr/bin/pgrep -u "$uid" -x tipsd 2>/dev/null)
if [ -z "$tipsPids" ]; then
  echo "Tips daemon stopped for '$currentUser' (verified)."
else
  echo "##vso[task.logissue type=warning]Could not verify that the Tips daemon stopped for '$currentUser' (PIDs: $(echo $tipsPids)); Tips alerts may obstruct Catalyst UI tests."
fi

# SIP prevents booting out Apple's protected launch agents, and launchctl
# disable only affects the next bootstrap. The loaded job then stays registered
# for its CoreDuet, notifyd and XPC activity launch events, so launchd launches
# the daemon again mid-run, when it can still post a tip. Keep terminating
# relaunched instances until enable-notification-center.sh stops the watchdog.
tipsLaunchCount=$(tips_launch_count)
if [ -n "$tipsLaunchCount" ]; then
  echo "Tips daemon remains loaded in launchd (bootout status $tipsBootoutStatus: $(printf '%s' "$tipsBootout" | tr '\n' ' '); launches so far: $tipsLaunchCount); watching for relaunches."
  if mkdir "$tipsWatchdogDir" 2>/dev/null; then
    echo "$tipsLaunchCount" >"$tipsWatchdogDir/launches"
    echo 0 >"$tipsWatchdogDir/kills"
    (
      trap 'exit 0' TERM
      kills=0
      deadline=$(($(date +%s) + 6 * 60 * 60))
      while [ "$(date +%s)" -lt "$deadline" ]; do
        for pid in $(/usr/bin/pgrep -u "$uid" -x tipsd 2>/dev/null); do
          if run_as_console_user "$currentUser" "$uid" kill -KILL "$pid" 2>/dev/null; then
            kills=$((kills + 1))
            echo "$kills" >"$tipsWatchdogDir/kills"
          fi
        done
        sleep 0.2
      done
    ) </dev/null >/dev/null 2>&1 &
    echo $! >"$tipsWatchdogDir/pid"
  else
    echo "##vso[task.logissue type=warning]Could not create the Tips daemon watchdog directory '$tipsWatchdogDir'; Tips alerts may obstruct Catalyst UI tests."
  fi
fi

servicePlist="/System/Library/LaunchAgents/com.apple.notificationcenterui.plist"
serviceDomain="gui/$uid"

if [ ! -r "$servicePlist" ]; then
  echo "##vso[task.logissue type=warning]Could not read the Notification Center launch agent plist; continuing without changing host state."
  exit 0
fi

serviceLabel=$(/usr/libexec/PlistBuddy -c 'Print :Label' "$servicePlist" 2>/dev/null)
serviceLabelStatus=$?
serviceProgram=$(/usr/libexec/PlistBuddy -c 'Print :Program' "$servicePlist" 2>/dev/null)
serviceProgramStatus=$?
if [ "$serviceProgramStatus" -ne 0 ] || [ -z "$serviceProgram" ]; then
  serviceProgram=$(/usr/libexec/PlistBuddy -c 'Print :ProgramArguments:0' "$servicePlist" 2>/dev/null)
  serviceProgramStatus=$?
fi
serviceProcess=$(basename "$serviceProgram")

if [ "$serviceLabelStatus" -ne 0 ] ||
    [ "$serviceProgramStatus" -ne 0 ] ||
    [ -z "$serviceLabel" ] ||
    [ -z "$serviceProcess" ]; then
  echo "##vso[task.logissue type=warning]Could not resolve the Notification Center launch agent identity; continuing without changing host state."
  exit 0
fi

serviceTarget="$serviceDomain/$serviceLabel"
diagnosticLog=$(mktemp "${TMPDIR:-/tmp}/maui-notification-center-disable.XXXXXX" 2>/dev/null)
diagnosticLogStatus=$?
if [ "$diagnosticLogStatus" -ne 0 ] ||
    [ -z "$diagnosticLog" ] ||
    [ ! -f "$diagnosticLog" ]; then
  echo "##vso[task.logissue type=warning]Could not create a Notification Center diagnostics file; continuing without changing host state."
  exit 0
fi
dismissOutput="$diagnosticLog.dismiss"
trap 'rm -f "$diagnosticLog" "$dismissOutput"' EXIT HUP INT TERM

is_service_disabled() {
  printf '%s\n' "$1" | awk -v label="$serviceLabel" '
    index($0, "\"" label "\"") && ($NF == "disabled" || $NF == "true") { found = 1 }
    END { exit found ? 0 : 1 }
  '
}

processes_are_suspended() {
  [ -n "$1" ] || return 1

  for pid in $1; do
    state=$(/bin/ps -o state= -p "$pid" 2>>"$diagnosticLog" | tr -d '[:space:]')
    case "$state" in
      T*) ;;
      *) return 1 ;;
    esac
  done

  return 0
}

# Prints the number of on-screen windows owned by the given PIDs. Notification
# Center presents banners in a full-screen overlay window; freezing the process
# while that overlay is visible makes every XCUITest "check for interrupting
# elements" wait on the suspended process for about a minute.
windowProbe='ObjC.import("CoreGraphics");
function run(argv) {
  var pids = argv.map(function (p) { return parseInt(p, 10); });
  var list = ObjC.deepUnwrap(ObjC.castRefToObject($.CGWindowListCopyWindowInfo($.kCGWindowListOptionOnScreenOnly, 0))) || [];
  return String(list.filter(function (w) {
    var b = w.kCGWindowBounds || {};
    return pids.indexOf(w.kCGWindowOwnerPID) >= 0 && (b.Width || 0) > 1 && (b.Height || 0) > 1;
  }).length);
}'

# Returns 0 when the processes own visible windows, 1 when they do not, and 2
# when the window list could not be read.
processes_have_visible_windows() {
  # shellcheck disable=SC2086
  windowCount=$(run_as_console_user "$currentUser" "$uid" /usr/bin/osascript -l JavaScript -e "$windowProbe" $1 2>>"$diagnosticLog")
  windowCountStatus=$?
  case "$windowCount" in
    ''|*[!0-9]*) return 2 ;;
  esac
  [ "$windowCountStatus" -eq 0 ] || return 2
  [ "$windowCount" -gt 0 ] && return 0
  return 1
}

# Persistent alerts, such as the macOS Tahoe "See what's new" Tips alert, never
# dismiss themselves. Waiting for them leaves Notification Center running with
# the alert drawn over full-screen Catalyst windows, which breaks snapshots.
# Perform the alert's own Close (or Clear All) accessibility action instead.
dismissProbe='function run() {
  var dismissed = 0;
  function visit(element, depth) {
    if (depth > 10) return;
    var actions = [];
    try { actions = element.actions(); } catch (e) {}
    for (var i = 0; i < actions.length; i++) {
      var name = "";
      try { name = actions[i].name(); } catch (e) {}
      if (/^Name:(Close|Clear All)\b/.test(name)) {
        try { actions[i].perform(); dismissed++; return; } catch (e) {}
      }
    }
    var children = [];
    try { children = element.uiElements(); } catch (e) {}
    for (var j = 0; j < children.length; j++) visit(children[j], depth + 1);
  }
  var windows = [];
  try { windows = Application("System Events").processes.byName("NotificationCenter").windows(); } catch (e) {}
  for (var k = 0; k < windows.length; k++) visit(windows[k], 0);
  return String(dismissed);
}'

# Prints the number of dismissed notifications, or "unknown" when UI scripting
# failed or did not finish in time (for example, a pending privacy prompt).
dismiss_persistent_notifications() {
  : >"$dismissOutput"
  run_as_console_user "$currentUser" "$uid" /usr/bin/osascript -l JavaScript -e "$dismissProbe" >"$dismissOutput" 2>>"$diagnosticLog" &
  dismissPid=$!
  waited=0
  while kill -0 "$dismissPid" 2>/dev/null; do
    if [ "$waited" -ge 20 ]; then
      /usr/bin/pkill -P "$dismissPid" 2>/dev/null || true
      kill "$dismissPid" 2>/dev/null || true
      break
    fi
    sleep 1
    waited=$((waited + 1))
  done
  wait "$dismissPid" 2>/dev/null
  dismissStatus=$?
  dismissedCount=$(tr -d '[:space:]' <"$dismissOutput")
  case "$dismissedCount" in
    ''|*[!0-9]*) dismissStatus=1 ;;
  esac
  if [ "$dismissStatus" -ne 0 ]; then
    echo "unknown"
  else
    echo "$dismissedCount"
  fi
}

resume_processes() {
  for pid in $1; do
    case "$pid" in
      *[!0-9]*|'') continue ;;
    esac
    run_as_console_user "$currentUser" "$uid" kill -CONT "$pid" >>"$diagnosticLog" 2>&1 || true
  done
}

append_verification_details() {
  disabledLine=$(printf '%s\n' "$disabledState" | awk -v label="$serviceLabel" 'index($0, "\"" label "\"") { print; exit }')
  {
    printf 'launchctl print-disabled status: %s\n' "$disabledStateStatus"
    printf 'launchctl state for %s: %s\n' "$serviceLabel" "${disabledLine:-not reported}"
    printf 'pgrep status: %s\n' "$processCheckStatus"
    printf 'matching process IDs: %s\n' "${runningPids:-none}"
  } >>"$diagnosticLog"
}

# Repair a process left suspended by an interrupted earlier run before applying
# this run's disable sequence. SIGCONT is harmless for an active process.
runningPids=$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")
processCheckStatus=$?
if [ "$processCheckStatus" -le 1 ]; then
  for pid in $runningPids; do
    case "$pid" in
      *[!0-9]*|'') continue ;;
    esac
    run_as_console_user "$currentUser" "$uid" kill -CONT "$pid" >>"$diagnosticLog" 2>&1 || true
  done
fi

if ! run_as_console_user "$currentUser" "$uid" launchctl disable "$serviceTarget" >"$diagnosticLog" 2>&1; then
  echo "##vso[task.logissue type=warning]Could not disable the Notification Center launch agent for '$currentUser'."
  sed 's/^/  /' "$diagnosticLog"
  exit 0
fi

# Legacy plist unloading is deprecated and can print an I/O error while
# returning success. Disable the service in the user's GUI domain, then try to
# remove or terminate the exact running instance before using the SIP fallback.
run_as_console_user "$currentUser" "$uid" launchctl bootout "$serviceTarget" >>"$diagnosticLog" 2>&1 || true

attempt=0
while [ "$attempt" -lt 5 ]; do
  runningPids=$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")
  processCheckStatus=$?
  if [ "$processCheckStatus" -gt 1 ] || [ -z "$runningPids" ]; then
    break
  fi

  for pid in $runningPids; do
    case "$pid" in
      *[!0-9]*|'') continue ;;
    esac
    run_as_console_user "$currentUser" "$uid" kill "$pid" >>"$diagnosticLog" 2>&1 || true
  done

  attempt=$((attempt + 1))
  sleep 1
done

disabledState=$(run_as_console_user "$currentUser" "$uid" launchctl print-disabled "$serviceDomain" 2>>"$diagnosticLog")
disabledStateStatus=$?
runningPids=$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")
processCheckStatus=$?

if [ "$disabledStateStatus" -eq 0 ] &&
    [ "$processCheckStatus" -le 1 ] &&
    is_service_disabled "$disabledState" &&
    [ -z "$runningPids" ]; then
  echo "Notification Center disabled for '$currentUser' (verified)."
  exit 0
fi

# SIP can prevent bootout of Apple's protected launch agent even after
# launchctl disable succeeds. Suspend only the exact remaining process instead;
# launchd still sees it as alive, so it cannot immediately respawn. Only
# suspend it while no banner is on screen; otherwise the banner overlay stays
# frozen and stalls XCUITest interactions. Banners dismiss themselves, so keep
# the process running and retry until the overlay is gone. Alerts persist, so
# close them when the overlay outlives a banner's display time.
attempt=0
dismissAttempts=0
suspendedPids=
windowState=
while [ "$attempt" -lt 30 ]; do
  runningPids=$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")
  processCheckStatus=$?
  if [ "$processCheckStatus" -gt 1 ]; then
    break
  fi
  if [ -z "$runningPids" ]; then
    disabledState=$(run_as_console_user "$currentUser" "$uid" launchctl print-disabled "$serviceDomain" 2>>"$diagnosticLog")
    disabledStateStatus=$?
    if [ "$disabledStateStatus" -eq 0 ] && is_service_disabled "$disabledState"; then
      echo "Notification Center disabled for '$currentUser' (verified)."
      exit 0
    fi
    break
  fi

  processes_have_visible_windows "$runningPids"
  windowStatus=$?
  if [ "$windowStatus" -eq 2 ]; then
    windowState="unknown"
    break
  fi
  if [ "$windowStatus" -eq 0 ]; then
    windowState="visible"
    if [ "$attempt" -ge 3 ] && [ "$dismissAttempts" -lt 3 ] && [ $(((attempt - 3) % 5)) -eq 0 ]; then
      dismissAttempts=$((dismissAttempts + 1))
      dismissed=$(dismiss_persistent_notifications)
      echo "Notification Center overlay still visible; dismissed persistent notifications: $dismissed."
      printf 'dismiss attempt %s: %s\n' "$dismissAttempts" "$dismissed" >>"$diagnosticLog"
    fi
    attempt=$((attempt + 1))
    sleep 2
    continue
  fi

  for pid in $runningPids; do
    case "$pid" in
      *[!0-9]*|'') continue ;;
    esac
    run_as_console_user "$currentUser" "$uid" kill -STOP "$pid" >>"$diagnosticLog" 2>&1 || true
  done

  sleep 1
  runningPids=$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")
  processCheckStatus=$?
  if [ "$processCheckStatus" -le 1 ] && processes_are_suspended "$runningPids"; then
    verifiedPids=$runningPids
    sleep 1
    runningPids=$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")
    processCheckStatus=$?
    if [ "$processCheckStatus" -le 1 ] &&
        [ "$runningPids" = "$verifiedPids" ] &&
        processes_are_suspended "$runningPids"; then
      # A banner may have appeared between the window check and SIGSTOP.
      processes_have_visible_windows "$runningPids"
      windowStatus=$?
      if [ "$windowStatus" -eq 1 ]; then
        suspendedPids=$runningPids
        break
      fi
      resume_processes "$runningPids"
      if [ "$windowStatus" -eq 2 ]; then
        windowState="unknown"
        break
      fi
      windowState="visible"
      sleep 2
    fi
  fi

  attempt=$((attempt + 1))
done

if [ -n "$suspendedPids" ]; then
  echo "Notification Center suspended for '$currentUser' (verified SIP fallback; no visible windows; PIDs: $suspendedPids)."
else
  # Never leave Notification Center frozen when suspension was not verified.
  resume_processes "$(/usr/bin/pgrep -u "$uid" -x "$serviceProcess" 2>>"$diagnosticLog")"
  printf 'window state: %s\n' "${windowState:-not checked}" >>"$diagnosticLog"
  append_verification_details
  echo "##vso[task.logissue type=warning]Could not verify that Notification Center stopped for '$currentUser'; Catalyst UI tests may be obstructed."
  sed 's/^/  /' "$diagnosticLog"
fi

exit 0
