# Local Markdown issue tracker

Each issue is a Markdown file in `issues/`. YAML front matter contains the tracker data.

All documentation must use UK English. It must follow ASD-STE100 Simplified Technical English.

## Wayfinding operations

- **Map:** Find the issue that has the `wayfinder:map` label.
- **Children:** Find issues whose `parent` field links to the map.
- **Claim:** Set `assignee` before you start work. An empty field means that nobody has claimed the issue.
- **Blocking:** The `blocked_by` field links to each blocking issue. This tracker does not have a native dependency relation.
- **Frontier:** Find open and unassigned child issues. All issues in their `blocked_by` fields must be closed. Sort the result by file name.
- **Resolve:** Add the answer under `## Resolution comments`. Set `status` to `closed`. Add one linked summary to `## Decisions so far` in the map.
- **Rule out:** Close the issue. Add the reason under `## Resolution comments`. Link the issue from `## Out of scope` in the map.

In text for users, refer to an issue by its linked title. Use the ID only as tracker data.
