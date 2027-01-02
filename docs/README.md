# Documentation

Most of these pages are for people who work on the libraries. To use a library, start with its own guide in the
[list of libraries](libraries.md). For an app that runs in the browser, read [Browser apps](browser-apps.md) too.

| To | Read |
| --- | --- |
| Make a change | [Contributor guide](../CONTRIBUTING.md) |
| Write code or tests, or review them | [Coding standards](coding-standards.md) |
| Find your way around the repository, or do a less common task | [Develop the libraries](development.md) |
| Choose a version number, or publish a release | [Versioning and releases](versioning.md) |
| Check a result against other software | [Validation](numerical-validation.md) |
| Save or read a file that has to last | [Rules for saved files](saved-files.md) |
| Read or write the JSON of a data frame in any language | [JSON format of data frames](data-frame-json.md) |

## Design proposals

The [tracking issue](https://github.com/axiotypic/axiotypic-dotnet/issues/32) divides the work into streams and tasks,
and shows what is ready, blocked or finished. The [workplan](workplan.md) gives the reasons for the order and the
rules that the streams share.

| Area | Start with | Then |
| --- | --- | --- |
| Long computations | [Cancellation and progress](cancellation-and-progress.md) | [Parallel execution](machine-learning-execution.md#parallel-execution) |
| Collections | [Names and conversions of the collection types](collection-types.md) | |
| Data frames | [Loading, cleaning and fitting in C# and F#](data-frames.md) | [Loading from databases, Parquet, JSON Lines and Excel](data-frames-sources.md), [implementation plan](data-frames-plan.md) and [missing decimal values](data-frames-decimal.md) |
| Statistical models | [Common API for regression and Bayesian models](statistical-modelling.md) and [F# guide](statistical-modelling-fsharp.md) | [Remaining work and the NetMC migration](statistical-modelling-plan.md), Bayesian models in [C#](bayesian-csharp-api.md) and [F#](bayesian-fsharp-api.md), [hierarchical formulas](hierarchical-formulas.md), [correlated effects](bayesian-correlated-effects.md) and [multiple slopes](multiple-varying-slopes.md) |
| Bayesian inference | [Why the library has no Laplace approximation](bayesian-laplace.md) | [Why it has no embedded Laplace approximation](bayesian-embedded-laplace.md) and [why it has a method for best-fit estimates](bayesian-best-fit.md) |
| Exploring Bayesian models | [Checks, summaries and figures with the range of ArviZ](bayesian-exploration.md) | [Review of ArviZ](bayesian-exploration-review.md) and [implementation plan](bayesian-exploration-plan.md) |
| Bayesian workflow | [Checking assumptions and comparing conclusions across fits](bayesian-workflow.md) | [Implementation plan across exploration and replication](bayesian-workflow-plan.md) |
| Diagnosing Bayesian models | [From a failed check to a better model](bayesian-diagnosis.md) | [Trial of rules that name a cause](bayesian-diagnosis/README.md) and [study of the log density](bayesian-log-density/README.md) |
| Statistical replication | [One scientific question across independent studies](statistical-replication.md) | [Implementation plan](statistical-replication-plan.md) |
| Categorical models | [Log-linear models and logistic regression](categorical-models-plan.md) | [Methods and worked checks](categorical-models-checks.md) |
| Item response models | [Plan](item-response-plan.md) | |
| Power and sample size | [Plan](power-analysis-plan.md) | |
| Causal modeling | [Graph and model checks](causal-modeling.md) | [Implementation plan](causal-modeling-plan.md) and [one comparison with both fitters and Plot](causal-modeling-reference.cs) |
| Machine learning | [Plan](machine-learning-plan.md) | [C# and F# API](machine-learning-api.md), [CPU execution, ML.NET and ONNX](machine-learning-execution.md), [Gaussian processes](gaussian-processes.md) and [explaining predictions with SHAP](shap-plan.md) |
| Forecasting and financial planning | [Plan](forecasting-plan.md) | |
| Curves through noisy data | [Smoothing splines](smoothing-splines.md) | |
| Predictions from saved models | [One small file for regressions, and what to share with machine learning](saved-predictors.md) | [Rules for saved files](saved-files.md) |
| Validation | [Datasets and reference software](numerical-validation.md) | |
| Drawing and typography | [Plan for both families](drawing-typography-plan.md) | [Drawing](drawing.md), [typography](typography.md), [typography production plan](typography-production-plan.md), [shaping work](typography-shaping-work.md), [owning the forked source](typography-upstream.md) and [reading a picture from outside the library](drawing-reader/README.md) |
| Typography experiments | [Managed readers, Unicode and shapers](typography-evaluation.md) | [Shaping and reader comparison](typography-shaping-comparison.md), [hybrid prototype](typography-hybrid/README.md) and [Skia and HarfBuzz review](typography-skia-review.md) |
| Plotting | [Plan](plotting-plan.md) | [C# and F# API](plotting-api.md), [rendering and WinUI](plotting-rendering.md), [contract signatures](plotting-contracts/README.md) and [the pull requests for all three families](plotting-implementation-plan.md) |
| Plot features | [Comparison with Matplotlib](plotting-matplotlib.md) | [Annotations, axis controls and later features](plotting-feature-plan.md) |
| Rich output | [Plan for text, Markdown and HTML from one description](content-plan.md) | [Implementation plan](content-implementation-plan.md) |
| Documentation site | [Plan](documentation-site.md) | |
