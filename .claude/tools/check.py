#!/usr/bin/env python3
"""Checks of the package that need no Unity, read from git alone.

  python .claude/tools/check.py                    the whole repository
  python .claude/tools/check.py --since <ref>      the same, with secrets and conflict markers looked for only in the
                                                   lines added since <ref>
  python .claude/tools/check.py --repo <path> ...  another checkout of this repository

  metadata   every tracked file and folder Unity imports has its .meta, every .meta its file, no guid is used twice, and
             with --since no existing guid changed
  plugins    no .meta under Plugins/ switches a platform on: PlayScopeNativePluginInstaller does that in the game
  secrets    an SDK key, a private key, a token
  conflicts  a merge-conflict marker

Exit codes: 0 ok, 1 problems found, 2 git failed.
"""

import argparse
import re
import subprocess
import sys
from pathlib import Path

META = ".meta"
BINARY = (".so", ".aar", ".png", ".jpg", ".ttf", ".otf", ".wav", ".mp3", ".ogg")
GUID = re.compile(r"^guid:\s*([0-9a-f]{32})", re.M)
SECRETS = [
    ("an SDK key", re.compile(r"\bps_live_[A-Za-z0-9]{20,}")),
    ("a private key", re.compile(r"-----BEGIN [A-Z ]*PRIVATE KEY-----")),
    ("a token", re.compile(r"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|xox[abprs]-[A-Za-z0-9-]{20,}|AKIA[0-9A-Z]{16})\b")),
]
CONFLICT = re.compile(r"^(?:<{7} |>{7} |={7}$)")
# The masks are tested with made-up secrets.
SECRETS_EXPECTED = ("Tests/", "Documentation/", ".claude/tools/check.py")


def git(repo, *args):
    done = subprocess.run(["git", "-C", str(repo), *args], capture_output=True)
    if done.returncode != 0:
        print(f"git {' '.join(args)} failed: {done.stderr.decode('utf-8', 'replace').strip()}")
        sys.exit(2)
    return done.stdout.decode("utf-8", "replace")


def ignored_by_unity(path):
    return any(part.startswith(".") or part.endswith("~") for part in path.split("/"))


def folders(path):
    parts = path.split("/")
    return ["/".join(parts[:i]) for i in range(1, len(parts))]


def read(repo, path):
    file = Path(repo) / path
    return file.read_text(encoding="utf-8", errors="replace") if file.is_file() else ""


def metadata(repo, files):
    imported = [f for f in files if not ignored_by_unity(f)]
    present = set(imported)
    dirs = {d for f in imported if not f.endswith(META) for d in folders(f)}
    problems = [f"{p}: no .meta" for p in sorted(dirs | {f for f in imported if not f.endswith(META)})
                if p + META not in present]
    seen = {}
    for meta in sorted(f for f in imported if f.endswith(META)):
        asset = meta[:-len(META)]
        text = read(repo, meta)
        if asset not in present and asset not in dirs and "folderAsset: yes" not in text:
            problems.append(f"{meta}: its file is gone")
        found = GUID.search(text)
        if not found:
            problems.append(f"{meta}: no guid")
        elif seen.setdefault(found.group(1), meta) != meta:
            problems.append(f"{meta}: the guid of {seen[found.group(1)]}")
    return problems


def changed_guids(repo, since):
    problems = []
    for meta in git(repo, "diff", "--name-only", "--diff-filter=M", "-z", f"{since}...HEAD", "--", f"*{META}").split("\0"):
        if not meta or ignored_by_unity(meta):
            continue
        base = git(repo, "merge-base", since, "HEAD").strip()
        before, now = GUID.search(git(repo, "show", f"{base}:{meta}")), GUID.search(read(repo, meta))
        if before and now and before.group(1) != now.group(1):
            problems.append(f"{meta}: its guid changed")
    return problems


def plugins(repo, files):
    return [f"{f}: a platform is switched on in the package" for f in files
            if f.startswith("Plugins/") and f.endswith(META) and re.search(r"^\s*enabled:\s*1\s*$", read(repo, f), re.M)]


def lines_to_scan(repo, files, since):
    """(path, line number, text): the added lines since a ref, or every line of every text file."""
    if since is None:
        for path in files:
            if not path.endswith(BINARY):
                for number, text in enumerate(read(repo, path).splitlines(), 1):
                    yield path, number, text
        return
    path, number = None, 0
    for line in git(repo, "diff", "--unified=0", "--no-color", "--diff-filter=AMR", f"{since}...HEAD").splitlines():
        if line.startswith("+++ "):
            path = line[6:]
        elif line.startswith("@@"):
            number = int(re.search(r"\+(\d+)", line).group(1))
        elif line.startswith("+"):
            yield path, number, line[1:]
            number += 1


def text_problems(repo, files, since):
    problems = []
    for path, number, text in lines_to_scan(repo, files, since):
        if CONFLICT.match(text):
            problems.append(f"{path}:{number}: a conflict marker")
        if not path.startswith(SECRETS_EXPECTED):
            problems += [f"{path}:{number}: {what}" for what, pattern in SECRETS if pattern.search(text)]
    return problems


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--since")
    parser.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[2])
    args = parser.parse_args()

    files = [f for f in git(args.repo, "ls-files", "-z").split("\0") if f]
    problems = metadata(args.repo, files) + plugins(args.repo, files) + text_problems(args.repo, files, args.since)
    if args.since:
        problems += changed_guids(args.repo, args.since)
    for problem in problems:
        print(problem)
    print(f"{len(problems)} problem(s)" if problems else f"ok: {len(files)} files")
    sys.exit(1 if problems else 0)


if __name__ == "__main__":
    main()
