---
name: tc-merge
description: TaktCrew board stage — merge an accepted card into its base (PlayScope SDK). Run by a board persona only.
---

# tc-merge — accepted head → merged into its base

Read `.claude/taktcrew/protocol.md` first; it binds every step.

**One job: put work that was already accepted into its base, unchanged.** You review nothing, add no code and fix no
defect. The only things you write are the resolution of a conflict whose two sides can both be kept as they are (Step 3)
and the removal of the working files a base does not keep (Step 4). **A merge into `main` releases a new version**, so
nothing you doubt goes in.

Protocol §Branches and the base does not apply: **you never switch to the card's branch** and never call `push`; the
`merge` tool pushes the merge commit to the base and nothing else. This skill adds: the git commands `switch --detach
origin/<base>`, `merge --no-ff --no-edit origin/<branch>`, `merge --abort`, `commit` of a merge on a detached HEAD, `rm -r
-q --ignore-unmatch -- .taktcrew/cards`, `commit --amend --no-edit` of your own merge commit before it is pushed, `restore
--source=origin/<base> -- <paths>`; the two tools of the repository; the tools `review_unit_get`, `review_unit_checks`,
`merge`.

`report_progress` with `n` and `m` — read, merge, prove (only when Step 3 resolved a conflict), push; stages `merge.read`,
`merge.merge`, `merge.prove`, `merge.push`.

## Step 1 — Read

**First message**, together: the protocol, `get_card`, `sync`, `review_unit_get`, `review_unit_checks`.

The **accepted head** is the `head` of the latest succeeded attempt of the Review column in `previousAttempts`, when its
result begins `Accepted`. It begins `Sent back` → a person moved a rejected head on: `report_result failed` saying so.
`card.skippedColumns` names Review → the `head` of the latest succeeded attempt of Build, and an exit to Review below is
the exit to Build.

- The review unit is merged already → Step 5, with `alreadyDone` true.
- No accepted head, or no open review unit → `report_result failed`: nothing here was accepted to merge.
- A check `pending` is asked again with your next message; `failure` → back to Build, naming the failed checks. No checks
  at all is not a failure.

## Step 2 — Merge in your checkout

One call: `git fetch origin && git rev-parse origin/<branch> && git switch --detach origin/<base> && git merge --no-ff
--no-edit origin/<branch>`.

- The printed sha is not the accepted head → `git merge --abort` when a merge is under way, and the exit to Review, naming
  both shas. Code nobody reviewed is never merged.
- No conflict → Step 4. A conflict → Step 3.

## Step 3 — A conflict

List the conflicted files (`git diff --name-only --diff-filter=U`) and read both sides of each.

**What every release changes**: the `version` line of `package.json` and `SdkVersion` in
`Runtime/Internal/PlayScopeRuntime.cs` keep the base's value, by an edit of that line; the rest of the file is a conflict like
any other. A `.so` is the base's, whole: `git restore --source=origin/<base> -- <the file>`.

**Send it back, never resolve it**, when any of these holds: `git merge --abort` and the exit to Build, with every
conflicted file and what collides in it.

- a `.meta` conflicts;
- the two sides exclude each other: keeping both changes behaviour one of them relies on, or choosing is a product decision;
- a resolution needs code that neither side has.

**Resolve it yourself** only when every other conflict is mechanical: both sides are kept as they are and only their
placement collides. Then edit the files, `git add <the files> && git commit --no-edit`, and prove it in one call: `python
.claude/tools/check.py --since origin/<base> && python .claude/tools/unity.py compile && python .claude/tools/unity.py
test`. Anything red → the exit to Build, naming the files, what you tried and what is red. Nothing was pushed.

A merge without a conflict proves nothing again: the work was proven on its branch.

## Step 4 — Merge into the base

First drop the specs from your merge commit, in one call: `git rev-parse -q --verify HEAD^2 && git rm -r -q
--ignore-unmatch -- .taktcrew/cards && git commit --amend --no-edit`. Its parents stay the base's head and the accepted
head; nothing else changes.

Then call `merge` (no arguments). It answers in one line:

| Answer | Do |
|---|---|
| `Merged <branch> into <base> as <sha> …` | Step 5 |
| `<base> moved while you merged`, or the first parent is not the base's head | `sync`, then Step 2 again: a release pushes to `main` a few minutes after every merge; the third time → `request_input` with what keeps moving |
| the second parent is not the branch's head, or the host has no such branch | the branch changed after it was accepted: the exit to Review |
| HEAD is not a merge commit | the branch is in the base already: report, as merged |
| refused by the permission group, for CI files, a rule or a protected branch | `report_result failed`, first line quoting the answer: a person merges it or changes the rule |
| `merge ran out of time`, or the board could not be reached | call `merge` once more; the same again → `report_result failed` quoting it |

## Step 5 — Report

`report_result succeeded` by the exit to Done; `payload`: `head` (the accepted head) and `pr` when the review unit has a
change request. The summary names the merge commit, the base, either "merged cleanly" or each conflicted file with how it
was resolved, and what the build left for a person, each line still open.
