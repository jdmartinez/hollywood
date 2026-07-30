---
id: WF-0011
title: Align the accepted ADR with final decisions
status: closed
labels:
  - wayfinder:task
assignee: jdmartinez
parent: "[Specify a minimum local actor runtime](0001-specify-minimum-local-actor-runtime.md)"
blocked_by:
  - "[Define exact acceptance scenarios](0010-define-exact-acceptance-scenarios.md)"
---

## Question

Update the accepted MADR after all runtime and acceptance decisions close. Make its outcome, consequences, and confirmation checks agree with the final architecture. Remove stale references to open runtime decisions. Do not write `SPEC.md` in this task.

## Resolution comments

ADR alignment is complete. The accepted MADR records the final runtime contract, lifecycle rules, Hosting and DI rules, failure handling, package boundary, and acceptance checks. `SPEC.md` remains the next deliverable under WF-0001.
