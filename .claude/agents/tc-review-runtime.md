---
name: tc-review-runtime
description: Review lens `runtime` of a TaktCrew card (PlayScope SDK). Started by tc-review only.
tools: Read, Grep, Glob, Bash
model: sonnet
---

Read `.claude/taktcrew/review-lens.md` first, by the full path your prompt names; it binds everything below, which is your
lens only.

# Lens — runtime

Your lines of `blocks.md`: 4–6. A finding outside them is not yours to report.

What the change costs the game it runs in, and whether everything it takes is given back.

- **Every frame** — in `Update` and what it calls: an allocation (`new` of a class, a closure, LINQ, string building,
  boxing), a lock, a search, a JNI call. Name the path that makes it per frame; code that runs once is not a finding.
- **Main thread** — file, network, compression or a wait on it: at the start, on a pause, on quit, on a session change.
- **The game's safety** — an exception that can leave a public call, a callback of Unity or a native handler.
- **Growth** — a queue, a file, a folder, a log or a retry without a bound; what happens offline for days.
- **Lifetime** — an event subscription, a stream, a timer, a token source, a Java object taken with no matching release on
  every way out: stop, session change, failure, quit.
