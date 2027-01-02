# Contribute a change

This guide takes you from an idea or a ready task to a merged pull request. The steps come first. After them are the
commands to [build and test](#build-and-test) and to [lint](#check-spelling-and-lint), and the [rules](#rules). For the
layout of the repository and less common tasks, see [Develop the libraries](docs/development.md).

The [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) holds the rules for tasks and pull requests.

## Choose where to start

| You want to | Do this |
| --- | --- |
| Report a security problem | Follow the [security policy](SECURITY.md). Do not open an issue. |
| Report a bug or ask a question | [Open an issue](https://github.com/axiotypic/axiotypic-dotnet/issues/new/choose) and choose **Blank issue**. For a bug, give the package, its version, code that shows the problem, what you expected and what happened. |
| Fix a bug or correct the documentation | Start at [step 4](#4-create-a-branch). You need no task. If an issue describes the bug, say in a comment that you are working on it. |
| Add a feature or change a public API | Describe it in a blank issue first, and wait until a maintainer agrees. The work may already be planned, or may not fit. |
| Take planned work | Start at [step 1](#1-find-a-task). |

A bug fix needs a test that fails without it. The "Rules for every pull request" in the tracking issue apply to every change,
with or without a task.

## 1. Find a task

Open the list of ready tasks under "Find work" in the
[tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32). Choose one with no assignee. Read the issue
and the plan that it links.

To propose a new task for the plan, use the [task form](https://github.com/axiotypic/axiotypic-dotnet/issues/new?template=task.yml).
A maintainer then links it to its stream, records what blocks it and adds the `task` label. After that, it appears in
the list of ready tasks.

## 2. Assign it

Assign the issue to yourself. GitHub allows this only for people with access to the repository. If you have none, ask for
the task in a comment, and wait until a maintainer assigns it to you.

## 3. Agree on the check

Read "Done when" in the issue. Say in a comment that you accept it, or propose a change and give the reason. Agree on it
with the owner of the stream before you start. The issue links its stream, and the stream's issue names the owner. If it
names none, wait for a maintainer to answer your comment.

## 4. Create a branch

If you cannot push to this repository, fork it first and clone your fork. Start a new branch from the latest `main` of
this repository:

```shell
git fetch https://github.com/axiotypic/axiotypic-dotnet.git main
git switch --create <branch> FETCH_HEAD
```

## 5. Make the change

1. Install the .NET SDK, then [build and test](#build-and-test) the solution before you change anything. If it
   fails, you then know that your change is not the cause.
2. Make the change, and follow the [coding standards](docs/coding-standards.md). If you took a task, change only the
   directories that its issue names. While you work, run the [fast tests](#run-the-fast-tests-while-you-work) of the
   family.
3. If you change a public API, [record it](#public-api-baselines).
4. Build and test the whole solution again.

## 6. Format and lint

Format C# and F# with the commands in the [rules](#rules). Then
[check spelling and lint](#check-spelling-and-lint), which needs a few more tools.

Commit the result. The [versioning policy](docs/versioning.md#version-numbers) shows how a commit's type sets the next
version.

## 7. Open a draft

Push your branch and open a draft pull request against `main`. The "Rules for every pull request" in the
[tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) say how to write its title. The description
starts from a template. Fill in every section.

CI then runs [the checks for a draft](docs/development.md#what-ci-checks), which are lint and the Ubuntu x64 build.
For prose alone, CI runs only lint. Markdown files that the compiler or tests read count as code. If your pull request
comes from a fork, a maintainer may have to approve the run first. Fix each check that fails.

## 8. Ask for review

1. When the checks pass, mark the pull request as ready for review. That starts the rest of the checks. Fix each one that
   fails.
2. Request a review from the owner of the stream. If you cannot request one, or do not know the owner, ask for a review
   in a comment. A change to a [shared file](docs/workplan.md#files-that-several-streams-change) also needs a review from
   the integrator.
3. Answer each comment, and resolve its conversation when it is settled. GitHub blocks the merge while one is open.
4. When the review is complete, someone with write access adds the pull request to the merge queue. GitHub merges it
   when the checks pass on top of `main` and the pull requests ahead of it.

`Closes` in the description closes the issue at the merge. If the issue needs more pull requests, go back to step 4.

## Build and test

You need the .NET SDK version that `global.json` names.

```shell
dotnet build Axiotypic.slnx
dotnet test --solution Axiotypic.slnx
```

To check one family, substitute its solution filter in both commands, for example `numerics/numerics.slnf`. Some tests of
the SQL deployment code and of the import from databases are skipped unless you
[give them a server](docs/development.md#tests-that-need-a-database-server).

To run every test in less time, build and test in Release, as CI does:

```shell
dotnet test --solution Axiotypic.slnx --configuration Release
```

The commands above use Debug, which does not optimize the code. Three simulation tests of item response models took 3 to
7 times as long in Debug on a machine with four processors. Keep the Debug build too, because the
[formatting script](#rules) needs it. Only Debug tests the conditions in `Debug.Assert`.

### Run the fast tests while you work

This builds a family without the code analyzers and runs only its fast tests:

```shell
dotnet test --solution numerics/numerics.slnf -p:RunAnalyzers=false --filter-not-trait "Tier=*"
```

Before you commit, build and test the whole solution as above. That includes the analyzers, which report style errors and
changes to the public API, and the tests that this leaves out.

A test is fast unless it has one of these marks:

| Mark | Meaning |
| --- | --- |
| `[Trait("Tier", "Slow")]` | Runs inside the test process, but takes more than about two seconds when the whole solution is tested |
| `[Trait("Tier", "Functional")]` | Needs a server or starts another program |
| `[Trait("Tier", "Acceptance")]` | Runs only on request, to decide whether a release is fit to ship |

- **What to mark.** Mark a method, or a class when most of its tests qualify. Add up the cases of a theory. Do not mark
  a test that is slow only when it runs first, because the next test would then pay for the same startup.
- **Finding slow tests.** Add `--show-slowest-tests 20` to a test command.
- **One group.** Use `--filter-trait "Tier=Functional"`. Acceptance tests also need `--explicit on`.
- **CI.** Pull requests ignore the marks. They run every test that
  [the change can affect](docs/development.md#which-tests-a-pull-request-runs), except the acceptance tests and those that
  need a database server. Two jobs run the sample tests, and one of the five builds runs the published posteriors, because
  both take long. The full checks run those everywhere and add the ones that need a server. A pull request that changes
  the SQL deployment code runs the SQL Server tests too, and one that changes the import from databases runs the
  PostgreSQL tests.

### Public API baselines

Each published C# library lists its public API in two files beside its project. The build fails when the code and
the lists differ, so every API change shows in the pull request.

- `PublicAPI.Shipped.txt` lists the API of the last release.
- `PublicAPI.Unshipped.txt` lists the changes since then.

To add an API, write the code, then record it. The build may fail with RS0016 until you run the second command, which
needs the source generators that the first one builds in the default Debug configuration. Without them, it leaves out
generated members. If several libraries changed, repeat both commands until the build succeeds.

```shell
dotnet build Axiotypic.slnx
dotnet format analyzers Axiotypic.slnx --diagnostics RS0016 --include-generated
```

To remove a shipped API, copy its line to `PublicAPI.Unshipped.txt` and put `*REMOVED*` in front of it. A new name,
type or nullability is a removal and an addition, and so is a renamed parameter. These changes can break callers, so
explain them in the pull request. To remove an API that has not shipped, delete its line.

F# libraries declare their public API in signature files, and source generators have none.

A library in development, with `IsPackable` set to `false`, needs no lists. To review its API before the first release,
draft them:

1. Set `TrackPublicApi` and `RequireDocumentation` to `true` in the project. The build then checks the API and its
   documentation as it would for a package.
2. Add both files with the single line `#nullable enable`, then record the API as above.

Everything stays in `PublicAPI.Unshipped.txt`. A release leaves that list alone until `IsPackable` is `true`. Remove
both properties when you publish the library.

## Check spelling and lint

The .NET build checks C#, including its formatting, and compiles F#. Separate tools check the spelling of
documentation, scripts and workflows and the formatting of F#, and lint Markdown, Python, R, YAML and PowerShell.
Install [Node.js](https://nodejs.org/) 22.18 or later, [pnpm](https://pnpm.io/), [uv](https://docs.astral.sh/uv/) and
PowerShell 7.4 or later, then run:

```shell
pnpm install
pnpm lint
```

`pnpm lint` runs every check. To run one, name it:

| Command | Tool | Settings |
| --- | --- | --- |
| `pnpm lint:spelling` | [CSpell](https://cspell.org/) | `cspell.config.yaml` |
| `pnpm lint:markdown` | [markdownlint](https://github.com/DavidAnson/markdownlint-cli2) | `.markdownlint-cli2.yaml` |
| `pnpm lint:fsharp` | [Fantomas](https://fsprojects.github.io/fantomas/), pinned in `dotnet-tools.json` | `.editorconfig` and `.fantomasignore` |
| `pnpm lint:python` | [Ruff](https://docs.astral.sh/ruff/) | `pyproject.toml` |
| `pnpm lint:r` | [Jarl](https://jarl.etiennebacher.com/), which needs no R installation | The defaults |
| `pnpm lint:yaml` | [yamllint](https://yamllint.readthedocs.io/) | `.yamllint.yaml` |
| `pnpm lint:powershell` | [PSScriptAnalyzer](https://github.com/PowerShell/PSScriptAnalyzer) | `PSScriptAnalyzerSettings.psd1` |

Add `--fix` to the Markdown, Python and R commands to correct what the tool can. To format F#, run `dotnet fantomas .`
after `pnpm lint:fsharp` or `dotnet tool restore` has installed it. Use US English in documentation, comments and names.
Put a correct word that the dictionaries lack in the `words` list in `cspell.config.yaml`.

The Markdown rule [`no-redundant-wrap`](eng/lint/no-redundant-wrap.mjs) flags prose that fits on fewer lines at 120
columns. Rewrap the paragraph by hand, keeping links and inline code together. The rule respects explicit line breaks
and leaves the choice of where to wrap to you. It does not apply fixes.

## Rules

- **Public inputs only.** Packages come from nuget.org. Actions are public and pinned by commit. The SDK is a
  public release. Add no private feed, package, workflow, URL or internal identifier.
- **Warnings are errors.** NuGet vulnerability advisories remain warnings. See
  [analyzer settings](eng/analyzers.globalconfig) for rule severities. Public library APIs need XML documentation.
- **The build checks the code style.** [.editorconfig](.editorconfig) sets formatting, file headers and code-style
  preferences. To apply them to C#, run `dotnet run --file eng/Format.cs --`. Append `--verify-no-changes` to
  check without editing. The script builds the source generators and F# dependencies in Debug and formats only
  the C# projects. You can also run `dotnet format Axiotypic.slnx` after `dotnet build Axiotypic.slnx`. The direct
  command reports that it skips F# files. If it reports missing references, rebuild in Debug so the formatter can
  use the current F# assemblies. To format F#, run `dotnet tool restore`, then `dotnet fantomas .`. `pnpm lint` checks
  the formatting of F# and everything that is not C# or F#.
- **Package versions are central,** in `Directory.Packages.props`. The .NET tools' versions are in `dotnet-tools.json`.
- **Coding standards.** [This page](docs/coding-standards.md) covers what the build and the linters cannot check, such as
  limits on input, tests that can fail and evidence for speed.
- **`main` is protected.** Every pull request needs [lint](.github/workflows/lint.yml) and the
  [five builds](.github/workflows/ci.yml). [Prose alone](docs/development.md#what-ci-checks) skips the builds.
  The merge queue repeats the checks and merges with a squash.

## License of your contribution

Your contribution is licensed under the [MIT License](LICENSE) of this repository, as
[GitHub's terms](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service#6-contributions-under-repository-license)
say. You must have the right to license it that way. There is no other agreement to sign.

If you add code or data that someone else wrote, give its source and its license in the pull request.
