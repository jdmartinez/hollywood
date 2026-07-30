---
id: WF-0021
title: Publish the actor observability specification
status: closed
labels:
  - wayfinder:task
assignee: jdmartinez
parent: "[Specify OpenTelemetry-compatible actor observability](0013-specify-opentelemetry-compatible-actor-observability.md)"
blocked_by:
  - "[Define observability acceptance scenarios](0020-define-observability-acceptance-scenarios.md)"
---

## Question

Apply all closed observability decisions to `SPEC.md`, `ACTOR_ARCHITECTURE.md`, `ACTOR_STRUCTURE.md`, `CONTEXT.md`, and the accepted ADR. Remove superseded exclusions. Confirm that package boundaries, interfaces, behaviour, and acceptance scenarios agree across all documents.

## Resolution comments

Published the actor observability specification across all five required documents.

The documents now agree on the three-package boundary, shared configuration interface, monitoring cell substitution, fixed signals, privacy rules, and exact dependencies. They use [Define observability acceptance scenarios](0020-define-observability-acceptance-scenarios.md) as the monitoring acceptance source.

Removed the superseded exclusions for OpenTelemetry integration, activities, metrics, and trace-context propagation. Kept exporters, remote propagation, lifecycle activities, filters, and mailbox-depth measurement out of scope.

Validated all local document links, Markdown fences, trailing whitespace, critical contract terms, and stale exclusions. An independent closure review returned `PASS`.
