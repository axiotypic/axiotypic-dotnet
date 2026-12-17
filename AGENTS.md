# Agent instructions

This repository will be public. Never add a private feed, package, workflow, URL, issue link or internal
identifier, and never commit a secret.

- **Build and test:** `dotnet build Axiotypic.slnx` and `dotnet test --solution Axiotypic.slnx`, with the
  SDK that `global.json` names.
- **Families:** follow the [layout](README.md#layout-of-a-family). Name test projects `*.Tests`.
- **Packages:** put versions in `Directory.Packages.props`, never in a project.
- **Python:** use uv, with a `pyproject.toml` and a committed `uv.lock`. Never use pip or a
  `requirements.txt`. The .NET build and tests must not need Python.
- **Warnings are errors.** Fix the code rather than suppress a rule. Where a suppression is right, keep it
  narrow and say why.
- **Workflows:** pin each action to a full commit SHA, with its release in a comment:
  `owner/repo@<sha> # v1.2.3`. Give a workflow read-only permissions unless a job needs more.
- **Commits and pull requests:** use Conventional Commits, `type(scope): description`, with the family as
  the scope. Open pull requests as drafts.
- **AI authorship:** disclose it in pull requests and issues, never in files.
