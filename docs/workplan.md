# Workplan

The [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) holds the order of work, its status and
the open decisions. Each stream is a sub-issue, and each task is a sub-issue of its stream. This page keeps what
changes rarely: why the order is what it is, the rules that several streams share and where the design of each part
lives.

| Look for | In |
| --- | --- |
| What is ready, blocked or finished, who does it, and the check that it must pass | The issues |
| A decision that holds up work, and its answer | Its issue |
| What to build, and why | The [plans](#where-the-detail-lives) |

Do not record progress in a plan. Edit a plan when the design changes, in the same pull request as the change. If an
issue and a plan disagree on design, the plan wins. If they disagree on order, blockers or the check, the issue wins.

## Why this order

1. **Ship what is built.** Release Modeling and Regression first, then Learning, then Bayesian. They work and are
   tested, and what holds them back is packaging. Bayesian depends on Modeling and on the Gaussian process kernels in
   Numerics, so both ship before it.
2. **Build Plot beside it.** It is the longest piece of work and shares almost no files with the statistical libraries.
3. **Gather evidence throughout.** Bayesian should not ship before it passes the comparison with published posteriors.
   The other validation work and the site can fill any gap in the schedule.

Two tasks in the foundations hold up the most later work outside text and plots. Every stream that ships a package needs
to test it from a separate consumer, and four libraries plan a saved file format. Settle each once.

Releases do not wait for a stream. Every package shares [one version](versioning.md#one-version), and an unfinished
library stays out with `IsPackable` set to `false`.

## Workstreams

Each stream has one owner, who answers for its public API and reviews its changes, and a second reviewer. One person
can own several streams.

| Stream | Works in |
| --- | --- |
| [F. Foundations](https://github.com/axiotypic/axiotypic-dotnet/issues/33) | `eng/`, `.github/`, root build files |
| [S. Statistical models](https://github.com/axiotypic/axiotypic-dotnet/issues/34) | `numerics/src/Axiotypic.Modeling`, `numerics/src/Axiotypic.Numerics.Regression` |
| [N. Bayesian and NetMC](https://github.com/axiotypic/axiotypic-dotnet/issues/35) | `bayesian/`, kernels in `numerics/` |
| [L. Learning](https://github.com/axiotypic/axiotypic-dotnet/issues/36) | `learning/`, `numerics/src/Axiotypic.Numerics.GaussianProcesses` for its package |
| [V. Validation](https://github.com/axiotypic/axiotypic-dotnet/issues/37) | `numerics/test`, `bayesian/test` |
| [T. Text](https://github.com/axiotypic/axiotypic-dotnet/issues/38) | `typography/`, the text bridge in `drawing/` |
| [D. Drawing](https://github.com/axiotypic/axiotypic-dotnet/issues/39) | `drawing/` |
| [P. Plot](https://github.com/axiotypic/axiotypic-dotnet/issues/40) | `plot/` |
| [R. First release of Typography, Drawing and Plot](https://github.com/axiotypic/axiotypic-dotnet/issues/41) | `eng/`, `.github/`, consumers and benchmarks of the three families |
| [W. Website](https://github.com/axiotypic/axiotypic-dotnet/issues/42) | `site/` |

T, D, P and R keep the task numbers in the [plotting implementation
plan](plotting-implementation-plan.md#the-pull-requests).

### Dividing the streams

| People | Suggested split |
| --- | --- |
| Two | One takes F, S, N and V. One takes D and P, then T. L and W wait. |
| Three | One takes F, S and L. One takes N and V. One takes T, D and P. The site prototype fills gaps. |
| Five | F with S and L. N with V. T. D, then P with its owner. W with the citation audit. |

F and P share R. The plotting plan estimates [22 to 41 weeks](plotting-implementation-plan.md#order-and-staffing) for one
person and 11 to 22 for three. Our own font reader adds 2 to 3 weeks. Only the text estimate rests on a prototype. The
other plans have no estimates. Measure the first few tasks in each stream before promising dates.

An AI agent can carry out a task, but a person owns it, reviews it and answers for it. The tasks that suit an agent best
have an exact check, and their issues say so. Keep people closest to the work that sets a contract.

## Shared rules

### Rules for saved files

Design schemas, regression fits, posterior draws and Learning pipelines each need a saved format. All but the last
also describe the same design schema. [One task](https://github.com/axiotypic/axiotypic-dotnet/issues/57) settles
these points for all four. It starts from the [Measurements catalog
format](../measurements/src/Axiotypic.Measurements/README.md):

- a format name and version in every file, and an error for an unknown version;
- a readable manifest, with large arrays stored beside it by name;
- limits on size and nesting, and rejection of unknown fields, truncated files and mismatched dimensions;
- how category keys and their comparers are saved, and an error for a comparer that cannot be saved;
- no training data unless the model needs it, and a clear statement where it does.

Modeling owns the schema format. Regression, Bayesian and the later Learning adapter embed it and do not define their
own.

### Files that several streams change

One integrator, normally the owner of F, reviews every change to these files:

- `Axiotypic.slnx`, the `*.slnf` filters, `Directory.Packages.props` and `Directory.Build.*`;
- the workflows and `eng/`;
- the family table in the [README](../README.md) and the word list in `cspell.config.yaml`;
- the operation numbers in [PhiloxStreams](../numerics/src/Axiotypic.Numerics/PhiloxStreams.cs), which N and L share
  and which can never be reused.

Keep changes to them small and merge them quickly.

## Where the detail lives

| Topic | Plan |
| --- | --- |
| Modeling, Regression, Bayesian and NetMC | [Statistical models](statistical-modelling-plan.md) |
| Learning and Gaussian processes | [Machine learning](machine-learning-plan.md), [execution](machine-learning-execution.md) and [Gaussian processes](gaussian-processes.md) |
| Typography, Drawing and Plot | [Implementation plan](plotting-implementation-plan.md), [plotting](plotting-plan.md) and [drawing and typography](drawing-typography-plan.md) |
| Reference data and calibration | [Validation](numerical-validation.md) |
| Public documentation | [Documentation site](documentation-site.md) |
| Releases | [Versioning and releases](versioning.md) |
