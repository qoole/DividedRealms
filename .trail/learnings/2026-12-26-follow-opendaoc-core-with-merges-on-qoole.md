---
title: "Follow OpenDAoC-Core with merges on a recorded base, not patch files"
author: Qoole
date: 2026-12-26
branch: sync/opendaoc-2026-03
cost: { minutes: 1, tokens: 7715 }
id: l-d25fa0ae
scope: repo
status: active
src: agent
touches:
  - docs/UPSTREAM-SYNC.md
---

## Decided
Take OpenDAoC-Core changes as ordinary git merges on top of a recorded base, not as a stack of patch files. Git then
remembers what is already in, and our own changes stay normal commits. Fixes for Core go out from separate branches that
start at Core's own master, because the owner wants to send pull requests there. Balance changes are decided one by one,
since Core aims for 1.65 and this server runs 1.130 classes.

## Tried and ruled out
- Stopping on 20 March: upstream reverted that work a day later, so it cost conflicts for nothing.
- Splitting the test suite by class name to save time: some tests only pass when an earlier test in the same process has
  set up the server, so the split gives false failures. Compare results only from one process, as CI runs it.

## Watch out
- Read what merged cleanly as well. Half of a skipped group-heal change came in through a file with no conflict.
- Never squash or rebase the merges: the record of what is merged is lost.
- Merging without ignoring line endings makes whole files conflict.

In the code: docs/UPSTREAM-SYNC.md has the commands and the list of skipped commits.
