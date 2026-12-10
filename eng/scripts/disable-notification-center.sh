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
trap 'rm -f "$diagnosticLog"' EXIT HUP INT TERM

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
# the process running and retry until the overlay is gone.
attempt=0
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
