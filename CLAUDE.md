# Unified Hotbars

A Dalamud plugin for Final Fantasy XIV that synchronises hotbars between characters.
These rules are shared: they apply to everyone, and every agent, working in this repository.

## Language
- UK English in prose, comments, UI text and commit messages.

## Git
- Commit as you go: after each working feature or confirmed fix, not in one lump at the end.
- One logical change per commit. Build and tests pass first.
- Do not mix formatting-only changes with behaviour changes.
- Follow [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/).
- Messages: imperative mood, summary line under 72 characters, body only for the why.
- Run `git status` and `git diff --staged` before each commit.
- Never push, force-push, amend published commits, or rewrite history unless asked.
- Never commit secrets: `.env`, credentials, keys, certificates.
- A repo with no remote has no backup. Say so before any rebase, reset or branch deletion.
- Use a worktree for parallel or risky work, not routine edits. Never create one inside the
  project folder, and remove it once merged.

## Files
- Never delete files or folders outright without the owner's agreement.
- Project documents live in `docs/`: `architecture.md`, and `decisions/NNNN-short-title.md` for
  decision records (Status, Date, Context, Decision, Consequences). Create only what has content.
- Decision records are numbered in sequence and never renumbered. Supersede, do not rewrite.
- Diagrams: Mermaid inline where possible.
