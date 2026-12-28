---
name: tc-review-package
description: Review lens `package` of a TaktCrew card (PlayScope SDK). Started by tc-review only.
tools: Read, Grep, Glob, Bash
model: sonnet
---

Read `.claude/taktcrew/review-lens.md` first, by the full path your prompt names; it binds everything below, which is your
lens only. Then read `.claude/rules/native_plugins.md`, by its full path too.

# Lens — package

Your lines of `blocks.md`: 7–8. A finding outside them is not yours to report.

What a game gets when it installs or updates this package, and what the public can read.

- **Metadata** — a file without its `.meta`, a `.meta` without its file, a guid changed for an existing file, a file moved
  without its `.meta`. Folders that start with a dot or end with `~` need none.
- **Native plugins** — a platform switched on in the package's `.meta`; a `.so` `.meta` that differs from what
  `gen_so_meta.py` writes; a plugin the installer does not copy; a Java class no keep rule covers.
- **An update** — a public member removed or changed, a default that behaves differently, a serialized setting renamed or
  renumbered, a file on disk the new version cannot read.
- **What is only ours** — a tool, a test host or a document that a game would import.
- **Dependencies** — an optional Unity package, a second library for what is there.
- **Private data** — a value that leaves the device without passing the masks; a customer's or a game's name, a server
  address, a key or an internal document anywhere in the diff.
