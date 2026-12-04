"""Asserts one platform run's results: bug rows must show the bug, control and fix rows must be clean. Writes results.json and summary.md."""
import argparse
import json
import re
import sys
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("--platform", required=True, choices=["android", "ios"])
parser.add_argument("--api", help="Android API level")
parser.add_argument("--dir", required=True)
args = parser.parse_args()
if args.platform == "android" and not args.api:
    parser.error("--api is required for android")

folder = Path(args.dir)


def read(name):
    path = folder / name
    return path.read_text(errors="replace") if path.exists() else ""


folder.mkdir(parents=True, exist_ok=True)
repro = read("repro.txt")
values = {key: value.strip() for key, value in re.findall(r"RESULT ([\w.\-]+)=(.*)", repro)}
checks = []


def check(kind, name, key, expected):
    observed = values.get(key)
    checks.append({"kind": kind, "check": name, "key": key, "expected": expected, "observed": observed if observed is not None else "(missing)", "passed": observed == expected})


checks.append({"kind": "run", "check": "app ran to the end", "key": "completed", "expected": "True and DONE marker",
               "observed": f"completed={values.get('completed')}, DONE={' DONE' in repro}", "passed": values.get("completed") == "True" and " DONE" in repro})
expected_platform = "Android" if args.platform == "android" else "iOS"
checks.append({"kind": "run", "check": "platform", "key": "platform", "expected": expected_platform,
               "observed": values.get("platform") or "(missing)", "passed": values.get("platform") == expected_platform})
if args.platform == "android":
    adb_sdk = read("sdk.txt").strip()
    checks.append({"kind": "run", "check": "emulator API level", "key": "sdk", "expected": args.api,
                   "observed": f"adb={adb_sdk}, app={values.get('sdk')}", "passed": adb_sdk == args.api and values.get("sdk") == args.api})

versions = read("versions.txt")
controls = re.search(r"^maui-controls: (\S+)", versions, re.M)
controls_version = controls.group(1) if controls else None
checks.append({"kind": "run", "check": "Microsoft.Maui.Controls version", "key": "maui-controls", "expected": "11.0.10",
               "observed": controls_version or "(missing)", "passed": controls_version is not None and re.match(r"11\.0\.10(\+|$)", controls_version) is not None})

CASES_WITH_FILL = ["bug.drawpath", "control.drawline", "fix.save-restore", "fix.reset-fill-paint"]
for case in CASES_WITH_FILL + ["control.drawpath-without-fill"]:
    check("run", f"{case}: the stroke row is transparent before the stroke", f"{case}.isBeforeTransparent", "True")
    check("run", f"{case}: the stroke row is opaque after the stroke", f"{case}.isAfterOpaque", "True")

# The bug case is the bug on Android; on iOS the same call is a control because iOS uses the gradient once.
bug_kind = "bug" if args.platform == "android" else "control (iOS)"
bug_is_red = "False" if args.platform == "android" else "True"
bug_matches_fill = "True" if args.platform == "android" else "False"
check(bug_kind, "DrawPath after a gradient FillRectangle: stroke is " + ("not StrokeColor" if bug_is_red == "False" else "StrokeColor"), "bug.drawpath.isStrokeColor", bug_is_red)
check(bug_kind, "DrawPath after a gradient FillRectangle: stroke " + ("matches the fill gradient" if bug_matches_fill == "True" else "does not pick up the fill gradient"), "bug.drawpath.matchesFillGradient", bug_matches_fill)

check("control", "DrawLine after the same gradient fill strokes with StrokeColor", "control.drawline.isStrokeColor", "True")
check("control", "DrawLine does not pick up the fill gradient", "control.drawline.matchesFillGradient", "False")
check("control", "DrawPath without an earlier fill strokes with StrokeColor", "control.drawpath-without-fill.isStrokeColor", "True")

check("fix", "SaveState/RestoreState around the fill: DrawPath strokes with StrokeColor", "fix.save-restore.isStrokeColor", "True")
check("fix", "SaveState/RestoreState around the fill: no gradient in the stroke", "fix.save-restore.matchesFillGradient", "False")
check("fix", "SetFillPaint(solid) after the fill: DrawPath strokes with StrokeColor", "fix.reset-fill-paint.isStrokeColor", "True")
check("fix", "SetFillPaint(solid) after the fill: no gradient in the stroke", "fix.reset-fill-paint.matchesFillGradient", "False")

(folder / "results.json").write_text(json.dumps({"platform": args.platform, "api": args.api, "values": values, "checks": checks}, indent=2))

rows = ["| Kind | Check | Expected | Observed | Result |", "| --- | --- | --- | --- | --- |"]
for item in checks:
    rows.append(f"| {item['kind']} | {item['check']} | {item['expected']} | {item['observed']} | {'PASS' if item['passed'] else 'FAIL'} |")
pixels = "\n".join(f"- `{k}` = {v}" for k, v in values.items() if k.endswith("Stroke") or k.endswith("fillPixel"))
summary = f"### {expected_platform}" + (f" API {args.api}" if args.api else "") + "\n\nBug rows pass when the bug is shown; control and fix rows pass when clean.\n\n" + "\n".join(rows) + "\n"
summary += "\n### Sampled pixels (ARGB at x=100; stroke row y=30, fill row y=95)\n\n" + pixels + "\n"
summary += "\n### Versions\n\n```\n" + versions.strip() + "\n```\n"
(folder / "summary.md").write_text(summary)
print(summary)
sys.exit(0 if all(item["passed"] for item in checks) else 1)
