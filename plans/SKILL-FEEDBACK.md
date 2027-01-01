# Skill feedback — feature-workflow

Defects found in **the workflow itself** while running it, written down so the next feature does
not hit them again. This is not a bug list for the product being built — those belong in the
plan's testcases or in `SYSTEM-CONTEXT.md § Lessons learned`.

**Where this file lives and why:** at the plans root, *outside* the installed skill directory.
Updating the plugin, or copying it again, overwrites that directory; this file is never touched, so
feedback accumulates across features and survives upgrades.

**How it gets applied:** the skill never edits its own installed files — see the source repo's
README. Open the source repo (`claude-feature-workflow`), point a session at this file, and let
it turn the `open` entries into real edits. Mark each entry `applied <date>` once it lands there,
so the same proposal is not re-applied on the next harvest.

---

## 2027-01-01 · A group whose tasks are all `needs-human` skips gate and review

- **Where**: `scripts/fw.py` `mark` (group completion logic); `references/execution.md` § 1 ("All of it written, and only a file the host denies is left")
- **Version**: 3.0.1
- **What happened**: plan `scholarship-review`, group 2. No PostgreSQL on the machine, so every task was marked `needs-human:<DB-backed DoD items>`. After `fw mark … task-008=needs-human:… task-009=needs-human:…`, fw printed COMMIT straight away: no gate, no group diff, no change-reviewer prompt. It also proposed committing only the 9 modified tracked files and listed the 25 new files of the group as "changed, but not part of this". The orchestrator had to build the group diff by hand (`git add -N` + `git diff HEAD`) and dispatch the reviewer itself.
- **Why it will recur**: `needs-human` is the documented status for "written, a person has to verify part of it", so any group blocked on an environment item (DB, device, secret) will take this path and ship unreviewed code.
- **Proposed change**: in `fw.py mark`, treat `needs-human` like `implemented` when deciding whether a group is written: write `.run/group-N.diff` (new files included), print the gate + change-reviewer step, and only allow COMMIT after `--group-done`. In the commit file set, include new untracked files of the group's tasks.
- **Severity**: blocker
- **Status**: open
