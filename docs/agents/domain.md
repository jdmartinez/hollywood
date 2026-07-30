# Domain docs

This file defines how engineering skills consume the domain documentation.

## Before exploration

- Read `CONTEXT.md` at the repository root.
- Read applicable architecture decision records (ADRs) under `docs/adr/`.
- Proceed silently if either location does not exist.

The `/domain-modeling` skill creates missing documentation when work resolves domain terms or decisions.

## File structure

This repository uses a single-context layout:

    /
    ├── CONTEXT.md
    ├── docs/adr/
    └── src/

## Use glossary vocabulary

Use terms from `CONTEXT.md` when output names a domain concept.

Do not replace glossary terms with avoided synonyms.

If the glossary does not define a required concept, reconsider the term or note the gap for `/domain-modeling`.

## Flag ADR conflicts

State when proposed work conflicts with an existing ADR. Do not silently override the decision.
