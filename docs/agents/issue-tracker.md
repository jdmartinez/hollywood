# Issue tracker: GitHub

Issues and product requirement documents (PRDs) for this repository live as GitHub issues. Use the `gh` command-line interface (CLI) for all operations.

## Conventions

- **Create an issue**: `gh issue create --title "..." --body "..."`. Use a heredoc for multi-line bodies.
- **Read an issue**: `gh issue view <number> --comments`, filtering comments with `jq` and fetching labels.
- **List issues**: `gh issue list --state open --json number,title,body,labels,comments --jq '[.[] | {number, title, body, labels: [.labels[].name], comments: [.comments[].body]}]'` with suitable `--label` and `--state` filters.
- **Comment on an issue**: `gh issue comment <number> --body "..."`
- **Apply or remove labels**: `gh issue edit <number> --add-label "..."` or `--remove-label "..."`
- **Close an issue**: `gh issue close <number> --comment "..."`

Infer the repository from `git remote -v`. The `gh` CLI does this automatically inside a clone.

## Pull requests as a triage surface

**Pull requests as a request surface: no.** Set this value to `yes` if external pull requests are feature requests.

When set to `yes`, pull requests use the same labels and states as issues:

- **Read a pull request**: Use `gh pr view <number> --comments` and `gh pr diff <number>`.
- **List external pull requests**: Run `gh pr list --state open --json number,title,body,labels,author,authorAssociation,comments`. Keep only `CONTRIBUTOR`, `FIRST_TIME_CONTRIBUTOR`, or `NONE`.
- **Comment, label, or close**: Use `gh pr comment`, `gh pr edit`, or `gh pr close`.

GitHub shares one number sequence across issues and pull requests. Resolve `#42` with `gh pr view 42`, then use `gh issue view 42`.

## When a skill says "publish to the issue tracker"

Create a GitHub issue.

## When a skill says "fetch the relevant ticket"

Run `gh issue view <number> --comments`.

## Wayfinding operations

The `/wayfinder` skill uses one map issue with child issues as tickets.

- **Map**: Create one issue with the `wayfinder:map` label.
- **Child ticket**: Link an issue as a GitHub sub-issue. If sub-issues are unavailable, use a task list.
- **Blocking**: Use GitHub issue dependencies. If dependencies are unavailable, add a `Blocked by: #<n>` line.
- **Frontier query**: Select the first open, unassigned child without an open blocker.
- **Claim**: Run `gh issue edit <n> --add-assignee @me`.
- **Resolve**: Comment on the issue, close it, and add a context pointer to the map.
