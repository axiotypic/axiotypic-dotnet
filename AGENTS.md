# Agent instructions

This repository is public. Never add a private feed, package, workflow, URL, issue link or internal
identifier, and never commit a secret.

- **Build and test:** `dotnet build Axiotypic.slnx` and `dotnet test --solution Axiotypic.slnx`, with the SDK that
  `global.json` names. The whole test run is [much faster in Release](CONTRIBUTING.md#build-and-test). While you work, run
  the [fast tests](CONTRIBUTING.md#run-the-fast-tests-while-you-work) of a family, and mark a test that is slow or needs
  a server or another program.
- **Sampling and fitting performance.** For repeated work, start with Release JIT
  (`dotnet run --file App.cs -c Release --`). Keep tiered compilation, dynamic PGO and ReadyToRun at their defaults for
  the baseline. File-based apps default to Native AOT on publish. Use `-p:PublishAot=false` for a published JIT build.
  Compare Native AOT for short standalone jobs and try `-p:OptimizationPreference=Speed -p:IlcInstructionSet=native`
  only for compatible deployment CPUs. Measure fresh launches separately from repeated work in one process. Check
  numerical results and sampler diagnostics across builds. See the
  [AOT and JIT comparison](notes/performance/aot-jit-comparison/README.md).
- **Allocation tests:** to assert that code allocates nothing, start the measurement with `AllocationCounter.Start()`
  from `eng/test`. A background garbage collection can change a count that starts any other way. If the code rents from
  `ArrayPool<T>.Shared`, use `AllocationCounter.Allocated` instead. It takes the median of several counts, because a
  parallel test can change any one of them. Use it too if another test in the project unloads an assembly and the code
  uses a runtime cache that the unload clears. The comments in `AllocationCounter` name these caches.
- **Spelling and lint:** use US English in documentation, comments and names. Run `pnpm install`, then `pnpm lint`,
  for F# formatting, Markdown, Python, R, YAML and PowerShell. Add a correct word to `cspell.config.yaml` rather than
  reword to avoid it.
- **Families:** follow the [layout](docs/development.md#layout-of-a-family). Name test projects `*.Tests`.
- **Packages:** put versions in `Directory.Packages.props`, never in a project.
- **Public API:** the build checks each published library, and any that drafts its API, against an
  [API baseline](CONTRIBUTING.md#public-api-baselines). Record every change there. Only a release edits
  `PublicAPI.Shipped.txt`.
- **Scripts:** write a new script in [C#](docs/development.md#write-a-script), not in PowerShell. Add a package or
  release task to `eng/src/Axiotypic.Engineering`. Test the logic in `eng/test/Axiotypic.Engineering.Tests`.
- **Python:** use uv, with a `pyproject.toml` and a committed `uv.lock`. Never use pip or a
  `requirements.txt`. The .NET build and tests must not need Python.
- **Warnings are errors.** Fix the code rather than suppress a rule. Where a suppression is right, keep it
  narrow and say why.
- **Coding standards:** follow [the standards](docs/coding-standards.md) for what the build cannot check.
- **Formatting:** before you commit, run `dotnet run --file eng/Format.cs --` for C#, then `dotnet tool restore` and
  `dotnet fantomas .` for F#. The script builds the source generators in Debug. With only a Release build or no build,
  `dotnet format` can add methods that throw.
- **Tasks:** the [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) holds tasks, order and
  status. To take one, follow [the contributor guide](CONTRIBUTING.md). Do not record progress in `docs/`.
- **Workflows:** pin each action to a full commit SHA, with its release in a comment:
  `owner/repo@<sha> # v1.2.3`. Give a workflow read-only permissions unless a job needs more. Run a job on
  `ubuntu-26.04-arm`, unless it needs x64 or another operating system.
- **Commits and pull requests:** use Conventional Commits, `type(scope): description`, with the family as
  the scope. Open pull requests as drafts, and fill in the [template](.github/pull_request_template.md).
- **AI authorship:** disclose it in pull requests and issues, never in files. Do not put a link to an AI session in a
  commit message, pull request or issue. This includes the `Claude-Session` line that Claude Code adds.
