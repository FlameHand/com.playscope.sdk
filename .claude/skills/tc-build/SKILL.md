---
name: tc-build
description: TaktCrew board stage — build a card's spec with its tests and open the review unit (PlayScope SDK). Run by a board persona only.
---

# tc-build — spec → working change and a review unit

Read `.claude/taktcrew/protocol.md` and `.claude/taktcrew/blocks.md` first, with `get_card` and `sync` in the same
message; the protocol binds every step. Build what the spec says, keep what it says to keep, add nothing it does not ask
for.

**You hand over a change that works.** You report success only for what you saw working: a test you ran. A compile, a
reading of the code or a test nobody ran is no proof.

This skill adds to the protocol's commands: `git restore <paths>`, `git rm`, `git mv`; the two tools of the repository;
the tools `review_unit_get`, `review_unit_open`, `review_unit_update`, `review_unit_set_ready`, `create_backlog_card`.

`report_progress` as each item ends: `m` = the units + 2 (prove, review unit); stages `build.code`, `build.prove`,
`build.review-unit`. A card sent back: one item per finding + 2.

## Step 1 — Read the card

After the first message, one call: the branch brought up to date `&& python .claude/tools/unity.py preflight`. What the
machine lacks is `report_result failed` now; the card that makes `unity.py` leaves the call out until it has written it
(protocol §The tools of this repository). Then:

- **Sent back to you** (protocol §The card is the contract): fix each finding, or say in the summary why it is not a
  defect; then Step 3.
- **A spec** → read it whole, once. You build its *Units* in their order, by its *Design*, and prove its *Verification*;
  you do not prepare again. It contradicts the code or the card → commit and push what is sound and take the exit to
  Prepare, with the `file:line` that shows it.
- **No spec, and `card.skippedColumns` names the preparation** → write a short one yourself: *Context* opening with
  `Written by the build: the flow skipped the preparation.`, *Acceptance criteria* from the card, *Unchanged*,
  *Verification*, and for a bug *Reproduction* and *Cause*. Commit `<key>: spec`. When the card leaves open how the SDK
  should behave in more than one or two points, or a bug's cause is not found, take the exit to Prepare instead.
- **No spec otherwise** → the exit to Prepare, saying it is missing.
- **The code already does what the card asks** → `request_input` showing where.

## Step 2 — Implement

Find the place first: `Grep` for the names the spec uses, and read the part of the sibling code that shows how this
package does the same thing. Then the units, each compiled, its tests green, committed `<key>: <what>` and pushed.

- **A bug**: the test of *Reproduction* first, seen red on the unchanged code; then the fix, as small as the cause. The
  same defect elsewhere is fixed in the same commit when it is the same rule and a few lines; otherwise
  `create_backlog_card`. A theory the fix disproves twice → commit nothing broken and take the exit to Prepare.
- **Before each new test, ask what it is for** (`.claude/rules/coding_rules.md` §A Test Earns Its Place): finish its
  sentence and answer its four questions, in writing, for the result. No answer → you do not write it, also when the
  spec names it: say so under *Assumptions*.
- While you work, prove only your latest edit: `compile && test --filter <Class>` in one call.
- **Nothing may reach the game**: no exception out of a public call, no work on the main thread that was not there, no
  file, setting or native plugin a game did not have to know about.
- **A native change** (`Plugins/Android/*.java`, `native_src/`): the Java and C++ are not compiled by the tests. Say so
  under *Proof* and put the build on a device under *Left for a person*. `.so` files are built by CI, never by you; the
  keep rules are packed again by their script (protocol §The tools of this repository).
- A document the change makes stale is updated in the same unit: `Documentation/`, and a line in
  `Documentation/changelog.md` for what a game notices. The version is never yours to change.
- A choice the spec leaves open that changes nothing a game gets → decide it the way the sibling code does and record it
  under *Assumptions*.
- **A bug you meet** that is not your card's: a red test → protocol §A red that is not the card's. The card cannot be
  built without the fix → a commit of its own, named in the summary. Otherwise → `create_backlog_card` and go on.

## Step 3 — Prove

**One red per central rule**: at most one per criterion, none for a test you already saw red. With the unit committed,
break the code, `compile && test --filter <Class>`, see it red, `git restore <file>`.

**The proof is one call, made once when all the work is done**, after the last merge of the base, on the committed and
pushed branch (`<unity>` is `python .claude/tools/unity.py`):

`git fetch origin && git merge --no-edit origin/<base> && python .claude/tools/check.py --since origin/<base> && <unity>
compile && <unity> test`

A failure of yours is never run again until it passes: fix its cause, commit, then the call again from `check.py`.

**Unchanged.** Each line is proven by a named existing test that ran green. A line no test covers gets one test only when
the change touched code that line depends on; otherwise the record says the diff does not reach it.

**Read your own diff as the reviewer will**, once: `git diff --stat origin/<base>...HEAD`, then by path whatever of it is
not in front of you. Answer every line of `blocks.md`: a `file:line` you fixed, or "not in this diff". What you find you
fix now, commit, and prove again.

**Not proven is not done.** A criterion with neither a green test nor an observation never ends in `succeeded`, except
what the card or the spec leaves for a person: `report_result failed` naming what the machine lacks, or `request_input`.

## Step 4 — Review unit and end

`push`, then the card's review unit: `card.pullRequest` is absent → `review_unit_open`, title `<key>: <title>`, `draft`
false; it is open → `review_unit_update`; unclear → `review_unit_get`. A draft is made ready (`review_unit_set_ready`).
**The body is for a person and public**, short: per criterion what changed and where, the tests added, what is left for a
person, and `Proven at: <head sha>`.

`report_result succeeded` to Review, with the build's `payload` (protocol §Ending). **The summary is what the review
reads** and holds the proof, once:

```markdown
Proven at: <head sha>
## Proof          each step of the chain with its counts, or `skipped: <why>`; per criterion and per
                  Unchanged line the test that proves it; anything red or unproven
## Left for a person   the card's and the spec's list, each line still open
## Self-review    your answer to each line of blocks.md
## Built          per criterion what changed, and where; each test added with the harm it prevents and for whom
## Assumptions    choices the spec left open, or "none"
```
