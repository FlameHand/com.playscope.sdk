#!/usr/bin/env python3
"""Compiles the package and runs its EditMode tests in Unity 6000.3, without anybody opening the editor.

  python .claude/tools/unity.py preflight                 which Unity 6000.3 was found; starts nothing
  python .claude/tools/unity.py compile                   imports and compiles the package
  python .claude/tools/unity.py test [--filter <Class>]   runs the EditMode tests, all or those of one class
  python .claude/tools/unity.py <step> --repo <path>      another checkout of this repository
  python .claude/tools/unity.py <step> --unity <path>     this editor: the executable, or Unity.app on macOS

The editor is --unity, else PLAYSCOPE_UNITY, else the highest 6000.3 in Unity Hub's folders. The host project is written
to <repo>/.unity-host/, which hides itself from git and may be deleted. The first run in a checkout needs the network and
takes minutes: make it a `compile` in a call of its own.

Exit codes: 0 ok, 1 compile errors, a failed test or no test ran, 2 no usable editor or not a checkout of this package,
3 Unity stopped for another reason (a licence, the project is open, the packages, the time limit).
"""

import argparse
import json
import os
import re
import signal
import subprocess
import sys
import xml.etree.ElementTree
from pathlib import Path

PACKAGE = "com.playscope.sdk"
REQUIRED = "6000.3"
UNITASK = "https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask#2.5.12"
TEST_FRAMEWORK = "1.6.0"
# A module that is not listed is off in the project.
MODULES = (
    "accessibility ai androidjni animation assetbundle audio cloth director imageconversion imgui jsonserialize "
    "particlesystem physics physics2d screencapture terrain terrainphysics tilemap ui uielements umbra unityanalytics "
    "unitywebrequest unitywebrequestassetbundle unitywebrequestaudio unitywebrequesttexture unitywebrequestwww "
    "vehicles video vr wind xr"
).split()
# A caller's own limit is 600 s; a killed caller would leave an editor behind that locks the project.
TIME_LIMIT_SECONDS = 540
COMPILE_ERROR = re.compile(r"^.+?\(\d+,\d+\): error CS\d+: .*$", re.M)
KNOWN_STOPS = [
    ("the project is already open in another Unity", re.compile(
        r"another Unity instance is running|Multiple Unity instances cannot open the same project", re.I)),
    ("Unity has no licence", re.compile(
        r"No valid Unity Editor license|No ULF license found|Unity has not been activated", re.I)),
    ("the packages were not resolved", re.compile(
        r"An error occurred while resolving packages|Project has invalid dependencies", re.I)),
]


def stop(code, message):
    print(message)
    sys.exit(code)


def version_of(text):
    found = re.search(r"(?<![\d.])(\d+)\.(\d+)\.(\d+)([abfp])(\d+)", text)
    return found.group(0) if found else None


def order(version):
    return [int(number) for number in re.findall(r"\d+", version)]


def executable_in(folder):
    if sys.platform == "darwin":
        return folder / "Unity.app" / "Contents" / "MacOS" / "Unity"
    return folder / "Editor" / "Unity.exe"


def hub_folders():
    if sys.platform == "darwin":
        folders = [Path("/Applications/Unity/Hub/Editor")]
        settings = Path.home() / "Library" / "Application Support" / "UnityHub"
    else:
        folders = [Path(os.environ.get("ProgramFiles", r"C:\Program Files")) / "Unity" / "Hub" / "Editor"]
        settings = Path(os.environ.get("APPDATA", str(Path.home()))) / "UnityHub"
    try:
        second = json.loads((settings / "secondaryInstallPath.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        second = ""
    if isinstance(second, str) and second:
        folders.append(Path(second))
    return folders


def given_editor(given):
    """The editor a person named: it is used or nothing is."""
    path = Path(given).expanduser().resolve()
    if path.suffix == ".app":
        path = path / "Contents" / "MacOS" / "Unity"
    if not path.is_file():
        stop(2, f"No Unity editor at {path}")
    version = version_of(str(path))
    if version is None:
        try:
            done = subprocess.run([str(path), "-version"], capture_output=True, timeout=60)
            version = version_of(done.stdout.decode("utf-8", "replace"))
        except (OSError, subprocess.TimeoutExpired) as error:
            stop(2, f"{path} did not tell its version: {error}")
    if version is None or not version.startswith(REQUIRED + "."):
        stop(2, f"{path} is Unity {version or 'of an unknown version'}; the package needs a {REQUIRED}")
    return version, path


def find_editor(given):
    given = given or os.environ.get("PLAYSCOPE_UNITY")
    if given:
        return given_editor(given)
    folders = hub_folders()
    installed = {}
    for folder in folders:
        if folder.is_dir():
            for child in folder.iterdir():
                if version_of(child.name) == child.name and executable_in(child).is_file():
                    installed[child.name] = executable_in(child)
    usable = sorted((v for v in installed if v.startswith(REQUIRED + ".")), key=order)
    if not usable:
        stop(2, f"No Unity {REQUIRED} was found.\n"
                f"  looked in: {', '.join(str(f) for f in folders)}\n"
                f"  versions there: {', '.join(sorted(installed, key=order)) or 'none'}\n"
                f"  install a {REQUIRED} in Unity Hub or give one with --unity <path>")
    return usable[-1], installed[usable[-1]]


def write_if_different(path, text):
    if not path.is_file() or path.read_text(encoding="utf-8") != text:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")


def write_host(repo, version):
    host = repo / ".unity-host"
    dependencies = {PACKAGE: "file:../..", "com.cysharp.unitask": UNITASK, "com.unity.test-framework": TEST_FRAMEWORK}
    dependencies.update({f"com.unity.modules.{module}": "1.0.0" for module in MODULES})
    manifest = {"dependencies": dependencies, "testables": [PACKAGE]}
    write_if_different(host / ".gitignore", "*\n")
    write_if_different(host / "Packages" / "manifest.json", json.dumps(manifest, indent=2) + "\n")
    write_if_different(host / "ProjectSettings" / "ProjectVersion.txt", f"m_EditorVersion: {version}\n")
    (host / "Assets").mkdir(exist_ok=True)
    (host / "Logs").mkdir(exist_ok=True)
    return host


def run_unity(editor, arguments, log):
    """Unity's exit code, or None at the time limit. Only the process started here is ever ended."""
    if log.exists():
        log.unlink()
    process = subprocess.Popen([str(editor), *arguments, "-logFile", str(log)],
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        return process.wait(timeout=TIME_LIMIT_SECONDS)
    except subprocess.TimeoutExpired:
        return None
    finally:
        if process.poll() is None:
            process.kill()
            process.wait()


def compile_errors(log_text):
    return list(dict.fromkeys(COMPILE_ERROR.findall(log_text)))


def unity_stopped(log_text, log, code):
    """Unity did not do what it was started for, and the package's code is not the reason."""
    if code is None:
        print(f"Unity took more than {TIME_LIMIT_SECONDS} s and was ended. Run again: the import continues.")
    else:
        known = next((words for words, pattern in KNOWN_STOPS if pattern.search(log_text)), None)
        if known:
            print(f"Unity stopped: {known}")
        else:
            print(f"Unity stopped with code {code}. The last lines of its log:")
            print("\n".join(log_text.splitlines()[-30:]))
    stop(3, f"log: {log}")


def failure(element):
    message = element.findtext("failure/message") or "(no message)"
    return f"FAILED {element.get('fullname')}\n    " + "\n    ".join(message.strip().splitlines())


def report_tests(results, only):
    """Prints the failed tests and the counts; returns the exit code."""
    root = xml.etree.ElementTree.parse(str(results)).getroot()
    cases = list(root.iter("test-case"))
    counts = {"Passed": 0, "Failed": 0, "Skipped": 0}
    for case in cases:
        result = case.get("result")
        # Inconclusive and the like did not pass and did not fail.
        counts[result if result in counts else "Skipped"] += 1
        if result == "Failed":
            print(failure(case))
    # A fixture whose own set-up or tear-down fails can leave every case of it without that failure.
    broken = [suite for suite in root.iter("test-suite")
              if suite.get("result") == "Failed" and suite.get("site") in ("SetUp", "TearDown")]
    for suite in broken:
        print(failure(suite))
    print(f"{counts['Passed']} passed / {counts['Failed']} failed / {counts['Skipped']} skipped / {len(cases)} total")
    if counts["Passed"] + counts["Failed"] == 0:
        print("no test ran" + (f" with the filter {only}" if only else ""))
        return 1
    return 1 if counts["Failed"] or broken else 0


def run(step, repo, version, editor, only):
    host = write_host(repo, version)
    log = host / "Logs" / f"{step}.log"
    results = host / "Logs" / "results.xml"
    arguments = ["-batchmode", "-nographics", "-projectPath", str(host)]
    if step == "compile":
        arguments.append("-quit")
    else:
        # No -quit: Unity would stop before the tests. -runTests ends by itself.
        if results.exists():
            results.unlink()
        arguments += ["-runTests", "-testPlatform", "EditMode", "-testResults", str(results)]
        if only:
            arguments += ["-testFilter", only]

    code = run_unity(editor, arguments, log)
    log_text = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
    has_results = step == "test" and results.is_file()

    # The log may hold an error of a pass that Unity then got over; a result of its own says it did.
    errors = compile_errors(log_text)
    if errors and (code != 0 or (step == "test" and not has_results)):
        for error in errors:
            print(error)
        stop(1, f"{len(errors)} compile error(s). log: {log}")
    if step == "compile":
        if code != 0:
            unity_stopped(log_text, log, code)
        print(f"compiled. log: {log}")
        return 0
    if code is None or not has_results:
        unity_stopped(log_text, log, code)
    status = report_tests(results, only)
    if status:
        print(f"log: {log}")
    return status


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("step", choices=("preflight", "compile", "test"))
    parser.add_argument("--filter", metavar="Class")
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--unity", metavar="path")
    args = parser.parse_args()
    if args.filter and args.step != "test":
        parser.error("--filter belongs to test")

    repo = args.repo.expanduser().resolve()
    try:
        name = json.loads((repo / "package.json").read_text(encoding="utf-8")).get("name")
    except (OSError, ValueError, AttributeError):
        name = None
    if name != PACKAGE:
        stop(2, f"{repo} is not a checkout of {PACKAGE}")

    version, editor = find_editor(args.unity)
    print(f"Unity {version}: {editor}")
    if args.step == "preflight":
        return 0
    # Ends the editor started here too, as Ctrl-C does.
    signal.signal(signal.SIGTERM, lambda *_: sys.exit(3))
    return run(args.step, repo, version, editor, args.filter)


if __name__ == "__main__":
    sys.exit(main())
