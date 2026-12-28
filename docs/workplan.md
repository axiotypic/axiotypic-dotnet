# Workplan

The [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) holds the order of work, its status and
the open decisions. Each stream is a sub-issue, and each task is a sub-issue of its stream. This page keeps what changes
rarely: why the order is what it is, the rules that several streams share and where the design of each part lives.

| Look for | In |
| --- | --- |
| What is ready, blocked or finished, who does it, and the check that it must pass | The issues |
| A decision that holds up work, and its answer | Its issue |
| What to build, and why | The [plans](#where-the-detail-lives) |

Do not record progress in a plan. Edit a plan when the design changes, in the same pull request as the change. If an
issue and a plan disagree on design, the plan wins. If they disagree on order, blockers or the check, the issue wins.

## Why this order

1. **Make results easy to read.** The [content stream](https://github.com/axiotypic/axiotypic-dotnet/issues/897) comes
   first among the open streams. Samples and tools format their output by hand today, and that code hides what a sample
   is there to show. It starts with text at a terminal, then the types that hold results, then the samples.
2. **Ship what is built.** Release Modeling and Regression first, then Learning, then Bayesian. They work and are
   tested, and what holds them back is packaging. Bayesian depends on Modeling and on the Gaussian process kernels in
   Numerics, so both ship before it.
3. **Build Plot beside it.** It is the longest piece of work and shares almost no files with the statistical libraries.
4. **Gather evidence throughout.** Bayesian should not ship before it passes the comparison with published posteriors.
   The other validation work and the site can fill any gap in the schedule.
5. **Forecast after the three releases.** It is new work, and they are not. Two of its tasks depend on nothing else and
   can start sooner.

Two tasks in the foundations hold up the most later work outside text and plots. Every stream that ships a package needs
to test it from a separate consumer, and four libraries plan a saved file format. Settle each once.

Releases do not wait for a stream. Every package shares [one version](versioning.md#one-version), and an unfinished
library stays out with `IsPackable` set to `false`.

## Workstreams

Each stream has one owner, who answers for its public API and reviews its changes. One person can own several streams.
There is no second reviewer for now. Frank Buckley reviews every change, so review sets the pace of the work.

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
| [E. Forecasting](https://github.com/axiotypic/axiotypic-dotnet/issues/232) | a new `numerics/src/Axiotypic.Forecasting`, and parts of `numerics/` and `globalization/` |
| [C. Causal modeling](https://github.com/axiotypic/axiotypic-dotnet/issues/577) | a new `causal/` |
| [K. Text, Markdown and HTML from code](https://github.com/axiotypic/axiotypic-dotnet/issues/897) | a new `content/`, `commandline/`, the `status` command in `sql/`, and the result types of the other libraries |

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
also describe the same design schema. [Rules for saved files](saved-files.md) settles the layout, versions, limits,
category keys and training data for all four. It also shows how each format follows the rules.

Modeling owns the schema format. Regression, Bayesian and the later Learning adapter embed it and do not define their
own.

### Files that several streams change

One integrator, normally the owner of F, reviews every change to these files:

- `Axiotypic.slnx`, the `*.slnf` filters, `Directory.Packages.props` and `Directory.Build.*`;
- the workflows and `eng/`;
- the family table in the [README](../README.md) and the word list in `cspell.config.yaml`;
- the operation numbers in [RandomStreamOperation](../numerics/src/Axiotypic.Numerics/RandomNumbers/RandomStreamOperation.cs),
  which N, L and E share and which can never be reused.

Keep changes to them small and merge them quickly.

## Where the detail lives

| Topic | Plan |
| --- | --- |
| Long computations | [Cancellation, progress and when to await a calculation](cancellation-and-progress.md) |
| Data frames and fitted transformations | [Design](data-frames.md), [implementation plan](data-frames-plan.md) and [missing decimal values](data-frames-decimal.md) |
| Modeling, Regression, Bayesian and NetMC | [Statistical models](statistical-modelling-plan.md) |
| Categorical models | [Design and sequence](categorical-models-plan.md), [worked checks](categorical-models-checks.md) and [S13](https://github.com/axiotypic/axiotypic-dotnet/issues/1023) |
| Checks, summaries and figures for Bayesian models | [Implementation plan](bayesian-exploration-plan.md), [proposal](bayesian-exploration.md) and [review of ArviZ](bayesian-exploration-review.md) |
| Bayesian workflow across models | [Implementation plan](bayesian-workflow-plan.md) and [worked comparison](bayesian-workflow.md) |
| Independent studies | [Replication plan](statistical-replication-plan.md) and [proposal](statistical-replication.md) |
| Learning | [Machine learning](machine-learning-plan.md), [execution](machine-learning-execution.md), [Gaussian processes](gaussian-processes.md) and [explaining predictions with SHAP](shap-plan.md) |
| Forecasting and financial planning | [Forecasting](forecasting-plan.md) |
| Gaussian conditioning and state-space models | [Bayesian Compendium plan and verification](bayesian-compendium-plan.md) |
| Causal graphs and checks of models | [Implementation plan](causal-modeling-plan.md) and [proposal](causal-modeling.md) |
| Typography, Drawing and Plot | [Implementation plan](plotting-implementation-plan.md), [plotting](plotting-plan.md) and [drawing and typography](drawing-typography-plan.md) |
| Reference data and calibration | [Validation](numerical-validation.md) |
| Text, Markdown and HTML from code | [Implementation plan](content-implementation-plan.md) and [design](content-plan.md) |
| Public documentation | [Documentation site](documentation-site.md) |
| Saved files | [Rules for saved files](saved-files.md) |
| Releases | [Versioning and releases](versioning.md) |
