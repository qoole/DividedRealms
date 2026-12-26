# Tracking OpenDAoC-Core

`source/server` descends from [OpenDAoC-Core](https://github.com/OpenDAoC/OpenDAoC-Core). Its history was not carried
over, so the shared base was recorded once with an `ours` merge. From then on, upstream comes in as ordinary merges.
Git remembers what is already in, and our changes stay as ordinary commits: there are no patch files to maintain.

| | Core commit | Date |
|---|---|---|
| Recorded base | `6970e04e44` | 2026-03-11 |
| Last merged | `5969de844` | 2026-03-22 |

## Setup, once per clone

```bash
git remote add opendaoc https://github.com/OpenDAoC/OpenDAoC-Core.git
git remote set-url --push opendaoc DISABLED
git config remote.opendaoc.tagOpt --no-tags
git fetch opendaoc
```

## Taking upstream changes

1. Pick a stopping point: `git log --oneline <last merged>..opendaoc/master`. Take a few weeks at a time, and stop after a
   revert, not between a change and its revert.
2. Merge without committing:

   ```bash
   git -c merge.conflictStyle=diff3 merge --no-commit --no-ff -Xsubtree=source/server -Xignore-space-at-eol <commit>
   ```

   Without `-Xignore-space-at-eol`, files with mixed line endings conflict from top to bottom.
3. Resolve the conflicts. Then read what merged cleanly too: `git diff --cached HEAD --ignore-space-at-eol`. A skipped
   change can come in through a second file that did not conflict.
4. Keep each file's line endings. `git diff --cached HEAD --shortstat` should be about the same with and without
   `--ignore-space-at-eol`.
5. Build, run the tests, commit, and update the tables here.

Never squash or rebase these merges: that loses the record of what is already merged.

Core aims for 1.65 and this server runs 1.130 classes, so balance changes are decided one by one. Undo an unwanted
change inside the merge and list it below. Git will not offer it again.

## Changes we did not take

| Core commit | What it does | Why not |
|---|---|---|
| `4d486cd32` | Realm buffs no longer reach the caster's whole group and pets | Group buffs and the bots depend on it |
| `a36db6f43` | More attackers lower the chance to evade | Balance change with values its author calls unknown. The attacker count is passed in, but not used |

`73a3cbc18` (range check on pet spells) is in, except for spells with range 0: one item buff has no range.

## Sending a fix to OpenDAoC-Core

Never send the merge branch or a branch made from `main`: both carry this repository's whole history. Start from Core:

```bash
git worktree add --no-track -b upstream/<fix> ../core-<fix> opendaoc/master
```

The paths there have no `source/server` prefix. Make the fix against Core's own code, without bots, `GameBot` or
1.130 classes, then build and test it there. To carry a commit over from here, use
`git cherry-pick -x -Xsubtree=source/server <commit>` and trim it to what Core needs.

Push the branch to a fork of OpenDAoC-Core. This repository is in another GitHub fork network, so a pull request to
Core cannot be opened from it. Once Core accepts the fix, the next merge brings it back; keep whichever version is better.
