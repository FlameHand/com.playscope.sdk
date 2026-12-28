---
name: tc-review
description: TaktCrew board stage — review a card's code (PlayScope SDK). Run by a board persona only.
---

# tc-review — review unit → accepted, or sent back with everything that blocks

Read `.claude/taktcrew/protocol.md` and `.claude/taktcrew/blocks.md` first, both whole; the protocol binds every step.

**One question: is this change fit to merge?** You are not here to find as many problems as you can: a search
for defects always finds some. Accepting good code is the expected result. You block only on `blocks.md`. You
review the code, not the card and not the spec: read them to know what the code is for.

**You change no code and run none.** The build proved what it made; you check that its proof is of the head you
read. `unity.py` is not yours, and protocol §Branches and the base does not apply: you merge nothing and
push nothing. This skill adds the script `python .claude/tools/check.py`, the tools `review_unit_get`, `review_unit_checks`, `create_backlog_card` and the
git commands `switch --detach` and `git -C <path>` for every allowed command.

`report_progress` with `n` and `m`: read, your own reading, each picked lens (added to `m` when picked), decide;
stages `review.read`, `review.code`, `review.decide`.

## Step 1 — Read

**First message**, together: the two files, `get_card`, `sync`, `review_unit_get`, `review_unit_checks`.
**Second**, one call — with `G` = `git`, or `git -C "$BOARD_REVIEW_WORKTREE"` when that variable is set (the
card's code is then in that folder, and your own holds only the base's instructions):

`G fetch origin && G rev-parse origin/<branch> && G switch --detach origin/<branch> && G diff --stat
origin/<base>...origin/<branch> && G log --oneline origin/<branch>..origin/<base>`

The **reviewed head** is that `rev-parse`. Then read: the diff — whole in one call when it is under about 400
changed lines, else by path with all paths in one message — and the code around each change; the card
and its spec; and **the result of the building stage's latest attempt** (protocol §The card is the
contract): it opens with `Proven at`, the proof and the self-review.

- The review unit is merged already → accept as Step 3 says, with `alreadyDone` true.
- No open review unit, a draft, a base that is not `card.baseBranch`, or a unit whose `head` is not the reviewed
  head → back to Build, naming what is wrong and both shas.
- **A card here again.** Your earlier result names the head you reviewed: read only `G diff <that head>..<new
  head>` within the files of the card's diff, check that each finding is fixed and the fix broke nothing, and
  open no new topic in code you already accepted. The same head again → what the person who sent it back wrote
  is the finding to check. No earlier result of yours → the whole diff.

## Step 2 — Review the code

**First read the whole diff yourself** and note what its behaviour affects. Then pick lenses. A lens is started
only when you can name the place, `file:line`, and the question it must answer there. No place, no lens.

| Agent | `blocks.md` | Started when the change itself |
|---|---|---|
| `tc-review-defects` | 1–3 | adds or changes behaviour with branches, state, async work, failure handling, or a contract between assemblies or with saved data |
| `tc-review-runtime` | 4–6 | adds or changes code that runs every frame or tick, work over many objects, a subscription, a pool, or anything with a lifetime to end |
| `tc-review-package` | 7–8 | changes what a game installs or relies on: a `.meta`, a native plugin, the installer, an assembly definition, `package.json`, a public member, a serialized setting, a wire field or a file on disk |

- The effect decides, not the folder or the size: a file that merely calls a service starts no lens for it.
- Texts, documents, looks only → no lens. A change you can hold whole and answer by reading that one place → no
  lens.
- Typical: a text or a default none · one rule of logic in one place none · a rule with state, async or several
  callers `defects` · a loop, a timer or a lock `runtime` and `defects` · a new file, a native change or a public
  member `package`.

**How they run.** One `Agent` call per picked lens, its `subagent_type` the lens's name, all in one message and in the
foreground. The prompt gives only data: the full paths, in **your own working folder**, of
`.claude/taktcrew/review-lens.md`, `.claude/taktcrew/blocks.md` and the lens's file `.claude/agents/<lens>.md`, and of
`.claude/rules/coding_rules.md` and `native_plugins.md`; the card's key, the spec's
path, the base, the branch, the reviewed head, the checkout's path when `BOARD_REVIEW_WORKTREE` is set, the files its
question concerns and the question with its `file:line`.
Nothing of your conclusions or of another lens. More than about 1,000 changed lines for one lens are split in
two.

**After the reports.** Open each finding's code and try to refute it: only a finding you confirmed on the code
blocks; the same defect from two lenses is one finding. A file a lens was given and did not read is read by
you. A lens that failed is started once more; failing again, you review that lens yourself from its file under
`.claude/agents/` and say so. Nothing is accepted while a picked lens has no result. Whether the code does what
the card is for is yours to judge, whatever the lenses say.

**The self-review is a claim, not a proof.** Where the build answered a line of the list with "not in this
diff" and the diff shows otherwise, that is where a defect hides: read that place first.

**The tests are yours, not a lens's.** For every test the diff adds or extends, ask what it is for:
read the build's line about it, then the test, and answer `coding_rules.md` §A Test Earns Its Place yourself. A test
that measures time, repeats the code or the data, or guards what something else already catches is a finding on line
10. Ask for a missing test only when a criterion has no proof at all.

**A finding** names `file:line`, the concrete input or state, and the harm. One on line 9 also quotes the rule it breaks: file,
heading, sentence. A defect the diff did not make and
does not worsen never blocks: when it meets the bar on its own, `create_backlog_card` (protocol §Filing what you
find). A test the build recorded as `red on base` with its card is no finding, and neither
is a line the card or the spec leaves for a person.

## Step 3 — Decide

**Never send a card back on the first thing found.** Finish — every picked lens has its result, the diff and the
card are read — check every row, then decide once. A finding left for the next round costs a build and a review.

| Result | Do |
|---|---|
| something blocks | back, with every blocking finding |
| `review_unit_checks` shows a failed check — no checks at all is not a failure | back, naming what fails |
| `Proven at` is not the reviewed head, or a criterion or an *Unchanged* line has no proof | back, naming what is unproven |
| `python .claude/tools/check.py --since origin/<base>` on the reviewed head (with `--repo "$BOARD_REVIEW_WORKTREE"` when that is set) names a problem | back, quoting its lines |
| the base changed a contract the diff depends on (the `log` of Step 1, then that code) | back: the proof is of an outdated base. Edits of the same files that touch no such contract are the merge's to settle |
| nothing blocks | accept |

**Back**: `report_result succeeded` by the exit to Build, `payload` `head` only. The summary's first
line is `Sent back <reviewed head>`; then every finding at once — `file:line`, the harm, what a fix must achieve.
The summary is the only thing the builder reads: no `post_comment`.

**Accept**: a check still `pending` is asked once more with your last read, never skipped. `report_result
succeeded` to Ready to merge, `payload` `head` (the reviewed head) and `pr` when there is one. The summary's
first line is `Accepted <reviewed head>`; then what was reviewed, which lenses ran on which question and with
what result, what you refuted, and the remarks that did not block.
