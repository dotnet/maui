#!/usr/bin/env python3
"""Rebuild branch, prove cache provenance, publish AOT, and run a strict device matrix."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time
import xml.etree.ElementTree as ET
import zipfile

APP = Path(__file__).resolve().parent
# MATRIX_VARIANT=branch (this worktree) or base (a checkout of the branch's merge base).
VARIANT = os.environ.get("MATRIX_VARIANT", "branch")
SESSION_FILES = Path(os.environ.get("MATRIX_FILES", "/Users/simon/.copilot/session-state/38dd0e09-1803-4afa-8342-1e0c1e7cf290/files"))
WORKTREE = APP.parents[3] if VARIANT == "branch" else Path(os.environ.get("MATRIX_BASE_SOURCE", SESSION_FILES / "base-src"))
# Isolated NUGET_PACKAGES cache per variant; its 12.0.0-dev MAUI assemblies are replaced by `build`.
CACHE = SESSION_FILES / ("nuget" if VARIANT == "branch" else "nuget-base")
SDK = Path(os.environ.get("MATRIX_SDK", "/Users/simon/.copilot/repos/copilot-worktrees/maui/simonrozsival-sturdy-meme/.dotnet"))
EVIDENCE = APP / "evidence" / VARIANT
EVIDENCE.mkdir(parents=True, exist_ok=True)
# `main` crashes on some patterns this branch fixes. The baseline publishes a staged copy in which
# only those patterns are rewritten to an equivalent typed form, so the rest of the matrix still
# runs. Each rewrite: (file, original, replacement, reason). The branch publishes APP unchanged.
BASE_WORKAROUNDS = [
    ("RulesPanel.xaml",
     '<Trigger TargetType="Label" Property="FontSize" Value="40">',
     '<Trigger TargetType="Label" Property="FontSize"><Trigger.Value><x:Double>40</x:Double></Trigger.Value>',
     "main: XSG leaves Trigger.Value as the string \"40\"; FontSizeConverter then throws ArgumentNull(serviceProvider) at startup"),
]
BUILD_DIR = APP if VARIANT == "branch" else EVIDENCE / "app"

def stage():
    if BUILD_DIR == APP:
        return
    shutil.rmtree(BUILD_DIR, ignore_errors=True)
    shutil.copytree(APP, BUILD_DIR, ignore=shutil.ignore_patterns("bin", "obj", "evidence"))
    for name, old, new, _ in BASE_WORKAROUNDS:
        path = BUILD_DIR / name
        text = path.read_text()
        assert text.count(old) == 1, (name, old)
        path.write_text(text.replace(old, new))
    (EVIDENCE / "base-workarounds.json").write_text(json.dumps(
        [{"file": f, "original": o, "replacement": n, "reason": r} for f, o, n, r in BASE_WORKAROUNDS], indent=2))
ENV = {**os.environ, "DOTNET_ROOT": str(SDK), "PATH": f"{SDK}:{os.environ['PATH']}"}
ADB = Path.home() / "Library/Android/sdk/platform-tools/adb"
SERIAL = os.environ.get("MATRIX_DEVICE", "emulator-5560")
PACKAGE = "com.companyname.convertermatrix"
UI_CHECKS = []

def command(args, cwd=None, log=None, env=ENV):
    cwd = cwd or BUILD_DIR
    print("+", " ".join(map(str, args)), flush=True)
    result = subprocess.run(list(map(str, args)), cwd=cwd, env=env, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT)
    output = result.stdout.decode(errors="replace")
    if log:
        (EVIDENCE / log).write_text(output)
    if "matrix-ui.xml" in str(args[-1]):
        print(f"Captured UI XML ({len(output)} characters)", flush=True)
    else:
        print(output[-16000:], flush=True)
    result.check_returncode()
    return output

def adb(*args, **kwargs):
    return command([ADB, "-s", SERIAL, *args], **kwargs)

def build():
    command([SDK / "dotnet", "build", "src/Controls/src/Xaml/Controls.Xaml.csproj",
             "-c", "Release", "-f", "net12.0-android37.0", "-v", "minimal", "-nologo"],
            cwd=WORKTREE, log="branch-build.log")
    command([SDK / "dotnet", "build", "src/Controls/src/SourceGen/Controls.SourceGen.csproj",
             "-c", "Release", "-v", "minimal", "-nologo"],
            cwd=WORKTREE, log="sourcegen-build.log")
    tfm = "net12.0-android37.0"
    mappings = [
        ("Core", "Microsoft.Maui.dll", f"microsoft.maui.core/12.0.0-dev/lib/{tfm}"),
        ("Controls.Core", "Microsoft.Maui.Controls.dll", f"microsoft.maui.controls.core/12.0.0-dev/lib/{tfm}"),
        ("Controls.Xaml", "Microsoft.Maui.Controls.Xaml.dll", f"microsoft.maui.controls.xaml/12.0.0-dev/lib/{tfm}"),
        ("Controls.SourceGen", "Microsoft.Maui.Controls.SourceGen.dll",
         "microsoft.maui.controls.build.tasks/12.0.0-dev/buildTransitive/netstandard2.0"),
    ]
    provenance = []
    for project, dll, dest in mappings:
        source = WORKTREE / "artifacts/bin" / project / "Release" / ("netstandard2.0" if "SourceGen" in project else tfm) / dll
        destination = CACHE / dest / dll
        shutil.copy2(source, destination)
        digest = hashlib.sha256(source.read_bytes()).hexdigest()
        assert digest == hashlib.sha256(destination.read_bytes()).hexdigest()
        provenance.append({"source": str(source), "cache": str(destination), "sha256": digest})
    (EVIDENCE / "provenance.json").write_text(json.dumps({
        "commit": command(["git", "rev-parse", "HEAD"], cwd=WORKTREE).strip(),
        "status": command(["git", "status", "--short"], cwd=WORKTREE),
        "sdk": command([SDK / "dotnet", "--version"]).strip(),
        "assemblies": provenance,
    }, indent=2))
    (EVIDENCE / "branch.patch").write_text(command(["git", "diff", "--binary"], cwd=WORKTREE))
    publish()

def publish():
    for directory in ("bin", "obj"):
        shutil.rmtree(BUILD_DIR / directory, ignore_errors=True)
    stage()
    command([SDK / "dotnet", "publish", "FeatureMatrix.csproj", "-c", "Release",
             "-r", "android-arm64", "-p:PublishAot=true", "-p:TrimmerSingleWarn=false", f"-bl:{EVIDENCE / 'publish.binlog'}"],
            log="publish.log", env={**ENV, "NUGET_PACKAGES": str(CACHE)})
    output = (EVIDENCE / "publish.log").read_text()
    warnings = sorted(set(line for line in output.splitlines() if re.search(r"warning (IL|XA|CS|XC|MAUI)", line)))
    (EVIDENCE / "warnings.txt").write_text("\n".join(warnings) + "\n")
    # Check that compile assets actually equal the swapped binaries (not merely cache copies).
    root = BUILD_DIR / "obj/Release/net12.0-android/android-arm64"
    originals = json.loads((EVIDENCE / "provenance.json").read_text())["assemblies"]
    actual = []
    for item in originals[:3]:
        name = Path(item["cache"]).name
        matches = list(root.rglob(name))
        hashes = [{"path": str(p), "sha256": hashlib.sha256(p.read_bytes()).hexdigest()} for p in matches]
        assert any(p["sha256"] == item["sha256"] for p in hashes), (name, hashes)
        actual.append({"name": name, "copies": hashes})
    (EVIDENCE / "resolved-assemblies.json").write_text(json.dumps(actual, indent=2))

def capture(label):
    displays = subprocess.check_output([str(ADB), "-s", SERIAL, "shell", "dumpsys", "SurfaceFlinger", "--display-id"]).decode()
    display = re.search(r"Display (\d+) \(HWC display 0\)", displays).group(1)
    screenshot = subprocess.run([str(ADB), "-s", SERIAL, "exec-out", "screencap", "-p", "-d", display], capture_output=True, check=True)
    assert screenshot.stdout.startswith(b"\x89PNG")
    (EVIDENCE / f"{label}.png").write_bytes(screenshot.stdout)
    adb("shell", "uiautomator", "dump", "/sdcard/matrix-ui.xml")
    xml = adb("shell", "cat", "/sdcard/matrix-ui.xml")
    (EVIDENCE / f"{label}.xml").write_text(xml)
    return ET.fromstring(xml[xml.index("<?xml"):])

def tap(text, label, expected=(), event=None):
    before_log = subprocess.check_output([str(ADB), "-s", SERIAL, "logcat", "-d", "-s", "FEATUREMATRIX"]).decode()
    _, before_events = read_checks(before_log)
    tree = capture(f"before-{label}")
    candidates = [n for n in tree.iter("node") if n.get("text") == text]
    assert len(candidates) == 1, (text, len(candidates))
    coords = list(map(int, re.findall(r"\d+", candidates[0].get("bounds"))))
    x1, y1, x2, y2 = coords
    adb("shell", "input", "tap", str((x1+x2)//2), str((y1+y2)//2))
    time.sleep(.8)
    after = capture(label)
    visible = [n.get("text", "") for n in after.iter("node")]
    for wanted in expected:
        ok = wanted in visible
        UI_CHECKS.append({"name": f"{label}.visible:{wanted}", "ok": ok})
        assert ok, (label, wanted, visible)
    if event:
        after_log = subprocess.check_output([str(ADB), "-s", SERIAL, "logcat", "-d", "-s", "FEATUREMATRIX"]).decode()
        _, after_events = read_checks(after_log)
        name, value = event
        ok = any(e["name"] == name and e["value"] == value for e in after_events[len(before_events):])
        UI_CHECKS.append({"name": f"{label}.fresh-event:{name}={value}", "ok": ok})
        assert ok, (label, event)
    (EVIDENCE / "ui-checks.json").write_text(json.dumps(UI_CHECKS, indent=2))

def read_checks(log):
    checks = []
    events = []
    for line in log.splitlines():
        if "FEATUREMATRIX" not in line or "{" not in line:
            continue
        data = json.loads(line[line.index("{"):])
        (checks if data["kind"] == "check" else events).append(data)
    return checks, events

def wait_complete(count=1):
    deadline = time.monotonic() + 90
    while time.monotonic() < deadline:
        result = subprocess.run([str(ADB), "-s", SERIAL, "logcat", "-d", "-v", "threadtime"],
                                capture_output=True, check=True)
        log = result.stdout.decode(errors="replace")
        (EVIDENCE / "device.log").write_text(log)
        checks, events = read_checks(log)
        completed = [e for e in events if e["name"] == "complete"]
        if len(completed) >= count:
            (EVIDENCE / "checks.json").write_text(json.dumps(checks, indent=2))
            (EVIDENCE / "events.json").write_text(json.dumps(events, indent=2))
            failures = [c for c in checks if c["ok"] != "True"]
            print(json.dumps({"checks": len(checks), "failures": failures, "completed": completed}, indent=2))
            return checks, events
        if "FATAL EXCEPTION" in log or "Fatal signal" in log:
            raise RuntimeError("Device crash; inspect evidence/device.log")
        time.sleep(1)
    raise TimeoutError("No matrix completion marker; inspect evidence/device.log")

def run():
    adb("shell", "getprop", "ro.build.fingerprint", log="device-properties.txt")
    apk, = (BUILD_DIR / "bin/Release/net12.0-android/android-arm64/publish").glob("*-Signed.apk")
    adb("install", "-r", apk, log="install.log")
    adb("shell", "am", "force-stop", PACKAGE)
    adb("logcat", "-c")
    activity = adb("shell", "cmd", "package", "resolve-activity", "--brief", PACKAGE).strip().splitlines()[-1]
    assert activity.startswith(PACKAGE + "/"), activity
    adb("shell", "am", "start", "-W", "-n", activity, log="launch.log")
    checks, events = wait_complete()
    capture("matrix-complete")
    assert checks and all(c["ok"] == "True" for c in checks), "Matrix failures"

def interact():
    tap("Toggle layout", "layout-compact", ("Compact • Auto / 35 / * / 48",), ("layout","compact"))
    tap("Toggle layout", "layout-expanded", ("Expanded • Auto / * / 2* / 48",), ("layout","expanded"))
    tap("Rules", "rules-idle", ("02 / Launch interlocks", "numeric idle"), ("navigate","1"))
    tap("Toggle alerts", "rules-active", ("numeric armed", "multi armed", "Visual state: ALERT"), ("alerts","armed"))
    tap("Toggle alerts", "rules-restored", ("numeric idle", "multi idle", "Visual state: nominal"), ("alerts","idle"))
    tap("Themes", "themes-light", ("03 / Flight deck appearance", "Theme: LIGHT"), ("navigate","2"))
    tap("Toggle theme", "themes-dark", ("Theme: DARK",), ("theme","dark"))
    tap("Toggle theme", "themes-restored", ("Theme: LIGHT",), ("theme","light"))
    tap("Run matrix", "rerun-start", event=("start","2"))
    checks, events = wait_complete(2)
    capture("rerun-complete")
    for name, value in [("layout","compact"), ("layout","expanded"), ("alerts","armed"),
                        ("alerts","idle"), ("theme","dark"), ("theme","light")]:
        assert any(e["name"] == name and e["value"] == value for e in events), (name, value)
    assert checks and all(c["ok"] == "True" for c in checks), "Rerun matrix failures"

def phone():
    global EVIDENCE
    original_evidence = EVIDENCE
    original_size = adb("shell", "wm", "size")
    override = re.search(r"Override size: (\d+x\d+)", original_size)
    EVIDENCE = original_evidence / "phone"
    EVIDENCE.mkdir(exist_ok=True)
    try:
        adb("shell", "wm", "size", "1080x2424")
        time.sleep(2)
        run()
        checks = json.loads((EVIDENCE / "checks.json").read_text())
        assert any(c["name"] == "idiom.selected" and c["actual"] == "Phone" for c in checks)
    finally:
        adb("shell", "wm", "size", override.group(1) if override else "reset")
        EVIDENCE = original_evidence

def snapshot():
    provenance = json.loads((EVIDENCE / "provenance.json").read_text())
    for item in provenance["assemblies"]:
        for location in ("source", "cache"):
            assert hashlib.sha256(Path(item[location]).read_bytes()).hexdigest() == item["sha256"]
    generated = BUILD_DIR / "obj/generated/Microsoft.Maui.Controls.SourceGen/Microsoft.Maui.Controls.SourceGen.XamlGenerator"
    shutil.copytree(generated, EVIDENCE / "generated", dirs_exist_ok=True)
    (EVIDENCE / "branch.patch").write_text(command(["git", "diff", "--binary"], cwd=WORKTREE))
    apk, = (BUILD_DIR / "bin/Release/net12.0-android/android-arm64/publish").glob("*-Signed.apk")
    with zipfile.ZipFile(apk) as archive:
        names = archive.namelist()
        native_app, = [name for name in names if name.endswith("/libFeatureMatrix.so")]
        assert archive.read(native_app).startswith(b"\x7fELF")
        assert not any(name.endswith("/libcoreclr.so") for name in names)
    manifest = {
        "apk": str(apk), "apkSha256": hashlib.sha256(apk.read_bytes()).hexdigest(),
        "nativeLibrary": native_app, "coreClrRuntimePackaged": False,
        "sourceFiles": {str(p.relative_to(APP)): hashlib.sha256(p.read_bytes()).hexdigest()
                        for p in APP.iterdir() if p.suffix in (".cs", ".xaml", ".csproj", ".py")},
    }
    (EVIDENCE / "artifact-manifest.json").write_text(json.dumps(manifest, indent=2))
    print(json.dumps(manifest, indent=2))

if __name__ == "__main__":
    {"build": build, "publish": publish, "run": run, "interact": interact, "phone": phone, "snapshot": snapshot}[sys.argv[1]]()
