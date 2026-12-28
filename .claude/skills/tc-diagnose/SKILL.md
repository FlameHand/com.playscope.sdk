---
name: tc-diagnose
description: TaktCrew board stage — prove a bug, find its cause and write the spec of the fix (PlayScope SDK). Run by a board persona only.
---

# tc-diagnose — bug → proven bug, its cause and the spec of the fix

Read `.claude/taktcrew/protocol.md` first, with `get_card` and `sync` in the same message; it binds every step. You prove
and explain; you fix nothing and commit no product code and no test.

This skill adds to the protocol's commands: `git restore <paths>` and the two tools of the repository.

`report_progress` with `m` = 4, as each item ends — stages `diagnose.reproduce`, `diagnose.cause`, `diagnose.spec`,
`diagnose.check`.

## Step 1 — Read the card

After the first message, one call: the branch brought up to date `&& python .claude/tools/unity.py preflight` (protocol
§Branches and the base, §The tools of this repository). A card sent back from the build: that result says where the theory
failed; start there. A spec that is already there is compared with the card as it reads now; where they differ the card
wins.

## Step 2 — Reproduce

Make each point of the card's *Problem* happen in an EditMode test. Search first: a test that already fails for it is the
reproduction. Write the test with the card's own steps, run only it (`compile && test --filter <Class>` in one call), and
**see it red for the card's reason**: the assertion that states what should happen, not a compile error.

| The symptom needs | Reproduce with |
|---|---|
| a rule, a parser, a queue, files on disk, a clock | an EditMode test |
| the order of Unity's callbacks, Android, a killed process | a test that makes the same calls in the same order; that the system really makes them in that order is a hypothesis, named as one, with what would show it on a device |

Say for every point which it is: **reproduced here**, **read in the code** (with the path that leads there, `file:line`),
or **evidence of the card only**. Never write the second or third as the first.

A point that cannot be reproduced: try the card's steps exactly, then at most three variations the code suggests. Still
nothing, and the code does not show it either → that point is *not confirmed* in the spec. No point confirmed →
`request_input`: what you ran, what you saw, which code makes the reported result impossible, and what would let you
reproduce it. The same when the card describes intended behaviour: ask, quoting the source that says so.

## Step 3 — Cause

Follow each failure to its origin and read every place you cite. The theory explains **every** detail of the card, each
claim with `file:line`. `Grep` once for the same defect elsewhere. A part you could not prove is a hypothesis, with the
test that settles it.

## Step 4 — Write the spec

`.taktcrew/cards/<key>/spec.md`, in English:

```markdown
# <key> — <title>

## Problem               per point of the card: reproduced here | read in the code | not confirmed
## Reproduction          each test that was red, whole, with its red message; the build starts from it
## Cause                 the theory, each claim with file:line; proven | hypothesis
## Same defect elsewhere places, or "none" with what was searched
## Acceptance criteria   the card's criteria, word for word, numbered as on the card
## Design                how to fix it, as small as the cause is, and why
## Units                 the order of the fixes; each compiles and is committed on its own
## Unchanged             behaviour the fix must keep, with the test that covers it
## Verification          per criterion the test that decides it
## Left for a person     what only a device can show; iOS
## Out of scope
```

Then **one independent check**: one read-only sub-agent on `sonnet`, in the foreground, with the spec's path and the
card's sources, without your conclusions beyond the spec. It tries to refute the cause, names what the theory does not
explain and what the fix could break, and any customer's name, address or key in the text. Fix what you confirm on the
code. When starting a sub-agent failed, try to refute it yourself and say so.

## Step 5 — Publish

Drop every probe (`git status --short` shows only the spec), commit `<key>: spec`, `push`. `report_result succeeded` to
Build, `payload`: `artifact` = the spec's path and `head`. The summary says how each point was confirmed and what causes it.
