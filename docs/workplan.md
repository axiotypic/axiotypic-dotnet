# Workplan

**Order agreed on 22 December 2026.** Some owners and the [decisions below](#decisions-needed) are still open. This page
puts the work in all the plans into one order and divides it into streams and tasks that can be assigned. The
[detailed plans](#where-the-detail-lives) say what to build and how to check it. Where this page and a plan disagree on
design, the plan wins.

## Where we are

| State | Work |
| --- | --- |
| Released in 0.20.0 | Collections, Globalization, Language, Localization, Measurements, Observations, Numerics, Ranges, Outcomes, Notifications and Values, with their F# companions and generators |
| Built and tested, no package | Modeling, Regression, Bayesian and its F# companion, Learning, Learning Gaussian processes, and the Numerics libraries for Gaussian processes and automatic differentiation |
| Accepted, just started | [Typography, Drawing and Plot](plotting-implementation-plan.md), 35 pull requests in six stages. C1, C2, D1, D2 and T1 are merged. The [contracts between the families](plotting-contracts/README.md) are settled, and Drawing can record pictures |
| Proposed, not accepted | [Validation](numerical-validation.md) in five parts, of which V1 has finished the first, and the [documentation site](documentation-site.md) in five steps |

At 0.20.0 the solution builds with no warnings and all 18,236 tests pass on Windows x64.

Three findings shape the order below.

1. **Eight working libraries have no package.** Built as if they were packages, they lack XML documentation on only five
   public members, all in automatic differentiation. An API compatibility rule (RS0026) rejected 28 overloads.
   S1 settled the 16 in Modeling and Regression, and drafted their [API lists](../README.md#public-api-baselines). Settle
   the 12 in Bayesian before its first release. Beyond that, the build asks only for the lists of the other libraries.
2. **Several streams need the same things.** Four libraries plan a saved file format, and every stream that ships a
   package needs to test it from a separate consumer. Settle each once, in the [foundations](#foundations).
3. **Decisions and review limit progress more than coding does.** Only Typography, Drawing and Plot have a named
   owner. Assign owners before tasks, and limit how much waits for one reviewer.

## Order of work

```mermaid
flowchart LR
    F["Foundations"] --> S["Modeling and Regression packages"]
    F --> L["Learning package"]
    S --> N["Bayesian packages"]
    V["Calibration and published posteriors"] --> N
    N --> X["Switch from NetMC"]
    C["Plot contracts"] --> G["Typography, Drawing and Plot"]
    F --> G
    G --> B["Bitmap increment"]
    W["Site prototype"] --> A["Citation audit and guides"]
```

1. **Ship what is built.** Release Modeling and Regression first, then Learning, then Bayesian.
2. **Start Plot beside it.** It is the longest piece of work and shares almost no files with the statistical libraries.
3. **Gather evidence throughout.** Bayesian should not ship before its calibration check passes. The other validation
   work and the site can fill any gap in the schedule.

Releases do not wait for a stream. Every package shares [one version](versioning.md#one-version), and an unfinished
library stays out with `IsPackable` set to `false`.

## Workstreams

Each stream has one owner, who answers for its public API and reviews its changes, and a second reviewer. One person
can own several streams.

| Stream | Works in | Finished when | Needs someone who knows |
| --- | --- | --- | --- |
| **F. Foundations** | `eng/`, `.github/`, root build files | Any family can test its packages from a separate consumer, and a newcomer can take a task without asking how | .NET packaging, GitHub Actions, PowerShell |
| **S. Statistical models** | `numerics/src/Axiotypic.Modeling`, `numerics/src/Axiotypic.Numerics.Regression` | Both packages are published, and schemas and fits can be saved | Regression, API design |
| **N. Bayesian and NetMC** | `bayesian/`, kernels in `numerics/` | The [conditions for leaving NetMC](statistical-modelling-plan.md#when-to-switch-development) are met | Bayesian computation, F# |
| **L. Learning** | `learning/` | A pipeline saved in C# loads in F#, and the package is published | Machine learning, serialization |
| **V. Validation** | `numerics/test`, `bayesian/test` | The five parts of the [validation proposal](numerical-validation.md#work-in-priority-order) are done | Statistics, R and Python |
| **T. Text** | `typography/`, the text bridge in `drawing/` | T1 to T12, B1 and B2 are merged | Fonts, OpenType, Unicode |
| **D. Drawing** | `drawing/` | D1 to D4 are merged, then the bitmap increment | 2D geometry, SVG |
| **P. Plot** | `plot/` | P1 to P11 are merged | API design in C# and F#, charts |
| **W. Website** | `site/` | The site is live and each released method cites its source | Quarto, technical writing |

T, D and P keep the task numbers in the [plotting implementation plan](plotting-implementation-plan.md#the-pull-requests).
Its contract change C2 belongs to the owner of P. Its release changes R1 to R4 belong to F and P together.

## Tasks under way

| Task | Pull request | Next step |
| --- | --- | --- |
| None | | Move a task here when its pull request opens |

## Tasks ready to assign

None of these waits for another task, except that N8 comes before V2, because it changes the draws that V2 checks with
fixed seeds. N3, N8 and N9 change the same files, so give them to one person or take them in turn. V and W need only
the first [decision](#decisions-needed), and N3 needs the one on response families. Sizes are relative:
**S** is one pull request, **M** is two to four, and **L** needs dividing again before anyone starts.

| Task | What to do | Size | Done when |
| --- | --- | --- | --- |
| **F2** | Add a contributor guide, a security policy, a pull request template and a task issue form | S | Someone new can take a task from issue to merge using only these files |
| **F3** | Make the [Measurements package checks](../measurements/eng/README.md) work for any family | M | Measurements passes unchanged, and another family joins by adding only data and consumers |
| **F4** | Agree on [rules for saved files](#rules-for-saved-files) | S | The owners of S, N and L have approved one short page |
| **N1** | Add the [LKJ kernels](multiple-varying-slopes.md#delivery-sequence) to Numerics: transform, inverse, density and sampler | M | They match the three-coefficient reference, and the prior moments hold |
| **N2** | Add the spectral density and basis functions for [Bayesian curves](gaussian-processes.md#bayesian-curves) to Numerics | M | The implied covariance matches the exact kernel over a stated range of length scales |
| **N3** | Add the priors and likelihoods that the NetMC examples need: log-normal, beta and beta-binomial. Include a transform to the range 0 to 1, a differentiable log-gamma, prior draws, simulated counts and a [response family](statistical-modelling-plan.md#remaining-bayesian-work) for beta-binomial data. | M | Densities and gradients match independent scalar calculations, draws have the expected moments, and a fit and an update accept each of them, in C# and F# |
| **N8** | Start each chain at [its own random point](statistical-modelling-plan.md#remaining-bayesian-work) by default, and try another where the density or its gradient is not finite | S | Chains start apart, the seed reproduces them, `initialPositions` still takes priority, and a model whose density rejects zero still samples |
| **N9** | Let a half-normal prior take an estimated scale and a named dimension | S | Gradients match finite differences, and sampling, prior draws and updates accept both, in C# and F# |
| **L1** | Check the exact Gaussian process against scikit-learn | S | Recorded fixtures cover means, both variances, joint covariance and log marginal likelihood |
| **V2** | Compare with six [published posteriors](numerical-validation.md#2-published-posteriors) | M | All six pass with fixed seeds and thresholds chosen in advance |
| **V3** | Add the [remaining NIST datasets](numerical-validation.md#3-the-remaining-nist-datasets) | M | All 26 have a test |
| **V4** | Write [R and ArviZ reference values](numerical-validation.md#4-reproducible-r-and-arviz-fixtures) to JSON from locked scripts | M | No expected value from either exists only as a constant in a test |
| **T2** | Commit the [test fonts and recorded glyph runs](plotting-implementation-plan.md#stage-2-a-line-of-text-7-to-14-weeks) | S | Tests check every hash offline, and the generator reports no difference |
| **T3** | Copy in the [SharpAstro shaping source](typography-upstream.md) unchanged | S | A reviewer has matched all 20 hashes with the manifest, and the change holds nothing else |
| **D3** | Write a picture as [SVG](plotting-implementation-plan.md#stage-3-pictures-and-svg-3-to-5-weeks) | S | The file is the same on every run and in every culture, and every point is within 0.002 units of its exact place |
| **D4** | Draw a picture as [pixels](plotting-implementation-plan.md#stage-3-pictures-and-svg-3-to-5-weeks), inside the test project only | S | The same picture at 1× and 2× puts every mark in the same place, and nothing in `src` references it |
| **W1** | Build the [site prototype](documentation-site.md#work-plan) locally | M | The prototype meets its four success criteria |
| **P1** | Add [typed columns](plotting-implementation-plan.md#stage-5-figures-8-to-14-weeks) to Plot, each a snapshot of its input with validity and source rows | S | Changing the caller's array afterwards has no effect, and only `Column.Share` avoids a copy |

If there are too few people for all of them, start with F3 and F4. Those hold up the most later work.

## Tasks that follow

| Task | What to do | Size | Needs |
| --- | --- | --- | --- |
| **F5** | Add a CI job that publishes trimmed and Native AOT clients in C# and F# | M | F3 |
| **S2** | Test Modeling and Regression from packages, using the [shared Gaussian case](statistical-modelling-plan.md#shared-gaussian-acceptance-test) | S | F3 |
| **S3** | Publish Modeling and Regression | S | S2, and the [decision](#decisions-needed) on response families |
| **S4** | Save and reload a design schema | M | F4 |
| **S5** | Save and reload regression fits | M | S4 |
| **S6** | Report the estimable contrasts of an aliased design | M | A [decision](#decisions-needed) on rank tolerance |
| **N4** | Save and reload posterior draws, in a format that can also hold a curve's interval | M | F4, S4 |
| **N5** | Import the NetMC baseline files | M | N4, the [license decision](#decisions-needed), and N12 for the two moved files |
| **N6** | Review the public API of Bayesian, including its 12 overloads and its [response families](statistical-modelling-plan.md#remaining-bayesian-work), and publish it with its F# companion | M | F3, S3, V2, N8, N12 |
| **N7** | Convert the three NetMC samples and write the guide from the old API to the new | L | N5, N9, N10, N11 |
| **N10** | Observe binomial counts with [any probability expression](statistical-modelling-plan.md#remaining-bayesian-work), in a fit and in an update | S | N3 |
| **N11** | Add the [approximate Gaussian process curve](gaussian-processes.md#bayesian-curves) to Bayesian, and rebuild a fitted curve from posterior draws in an update | M | N2 |
| **N12** | Improve [`ResampleAndMove`](statistical-modelling-plan.md#remaining-bayesian-work): tune its step size, learn the scale of each new parameter, and treat the chains as decided | M | The [decision](#decisions-needed) on moves |
| **N13** | Accept [distributions that callers define](statistical-modelling-plan.md#remaining-bayesian-work), with prior draws, simulated outcomes and LOO. NetMC has none of these, so the switch does not wait for them. | M | N3 |
| **L2** | Save and reload a fitted pipeline in the [native format](machine-learning-execution.md#persistence) | M | F4 |
| **L3** | Publish Learning, and correct the plan, which says that it is already packable | S | F3, F5, L2 |
| **L4** | Publish the Gaussian process packages | S | L1, L3 |
| **L5** | Trial [ML.NET](machine-learning-execution.md#mlnet) scoring and [ONNX](machine-learning-execution.md#onnx) export | M | L2 |
| **V5** | Add [real data](numerical-validation.md#5-real-data-for-regression-and-mixed-models) for regression and mixed models | L | V4, the [data decision](#decisions-needed) |
| **W2** | Set up hosting and previews | M | W1, the [site decisions](#decisions-needed) |
| **W3** | Audit citations, one area at a time. This divides well among several people. | L | W1 |
| **W4** | Move the guides to the site, one family at a time | L | W1 |

For Plot, follow the [order and staffing](plotting-implementation-plan.md#order-and-staffing) in its own plan.
T2, T3, D3, D4 and P1 can run side by side. T8 and P4 hold up the most later work, so review those first. R1 builds on
F3, and R2 builds on F5. T5 waits for T2. It builds
[our own font reader](typography-shaping-comparison.md#result-of-the-reader-trial), which the trial chose over
OpenFontSharp. The pages that describe OpenFontSharp still need an update.

Leave these until a user asks or the work above is done: neural training, trees, approximate Gaussian processes in
Learning, GPU support and the WinUI trial. The [machine learning plan](machine-learning-plan.md#feature-priorities)
keeps the full list.

## Foundations

### Rules for saved files

Design schemas, regression fits, posterior draws and Learning pipelines each need a saved format. All but the last also
describe the same design schema. Agree on these points once, in F4, and start from the
[Measurements catalog format](../measurements/src/Axiotypic.Measurements/README.md):

- a format name and version in every file, and an error for an unknown version;
- a readable manifest, with large arrays stored beside it by name;
- limits on size and nesting, and rejection of unknown fields, truncated files and mismatched dimensions;
- how category keys and their comparers are saved, and an error for a comparer that cannot be saved;
- no training data unless the model needs it, and a clear statement where it does.

Modeling owns the schema format. Regression, Bayesian and the later Learning adapter embed it and do not define their own.

### Files that several streams change

One integrator, normally the owner of F, reviews every change to these files:

- `Axiotypic.slnx`, the `*.slnf` filters, `Directory.Packages.props` and `Directory.Build.*`;
- the workflows and `eng/`;
- the family table in the [README](../README.md) and the word list in `cspell.config.yaml`;
- the operation numbers in [PhiloxStreams](../numerics/src/Axiotypic.Numerics/PhiloxStreams.cs), which N and L share
  and which can never be reused.

Keep changes to them small and merge them quickly.

## Decisions needed

| Decision | Holds up | Recommendation |
| --- | --- | --- |
| Accept the validation and site proposals? | V, W | Accept both. V1 is needed before Bayesian ships. |
| Can Modeling and Regression ship before schemas can be saved? | S3 | Yes. Saving adds to the API and should not break it. State the limit in both READMEs. |
| Who owns streams F, S, N, L, V and W, and who is the second reviewer for each stream? | All | Name them before assigning tasks. Frank Buckley owns the decisions for T, D and P, so a second reviewer matters most there. |
| May NetMC code and test files be reused here under MIT? | N5, and copying NetMC code in any other task | The copyright holders record permission, as the [migration plan](statistical-modelling-plan.md#establish-provenance-before-importing-code) requires. Until then, the other N tasks work from published methods and copy nothing. |
| Should an update resample and move by itself when its weights fail, and should moved draws keep separate chains? NetMC does [both](statistical-modelling-plan.md#remaining-bayesian-work). | N5, N12 | Keep the call explicit, but let it tune its step size and learn the scale of each new parameter, as NetMC does. Let the owner of N choose how to treat the chains, because R-hat needs them kept apart. |
| Must `Family` in Modeling change to describe [beta-binomial data and callers' distributions](statistical-modelling-plan.md#remaining-bayesian-work)? | S3, N3 | No. Describe them in Bayesian, so that Modeling can ship as it is. |
| Should posterior summaries correct the mean for rounding? | The MCMC part of V3 | Yes, using the [second pass](numerical-validation.md#the-mean-loses-digits-at-large-offsets) that already runs. |
| Where do the classic regression datasets come from? | V5 | Transcribe them from the original publications, as the [proposal](numerical-validation.md#licensing) recommends. |
| What rank tolerance applies to aliased designs? | S6 | Let the owner of S propose one, with examples. |
| Site domain, and one hosting app or two? | W2 | One app. Choose the domain before the first public release of the site. |

## How to assign a task

1. Open one issue for each task. Copy its row, link the plan section and name the owner and the reviewer.
2. State which directories the task may change. Two open tasks should not share one, apart from the
   [shared files](#files-that-several-streams-change).
3. Agree on the check in "Done when" before the work starts. Change it only in the issue, with a reason.
4. Keep at most two changes waiting for the same reviewer. If more are waiting, review before starting anything new.
5. Link the merged pull requests from the issue, and update the plan in the same pull request when its scope changes.

An AI agent can carry out a task, but a person owns it, reviews it and answers for it. The tasks that suit an agent best
have an exact check: F3, L1, V2, V3, V4 and T3. Keep people closest to the work that sets a contract: F4 and
the review of T8 and P4.

### Dividing the streams

| People | Suggested split |
| --- | --- |
| Two | One takes F, S, N and V. One takes D and P, then T. L and W wait. |
| Three | One takes F, S and L. One takes N and V. One takes T, D and P. W1 fills gaps. |
| Five | F with S and L. N with V. T. D, then P with its owner. W with the citation audit. |

The plotting plan estimates [22 to 41 weeks](plotting-implementation-plan.md#order-and-staffing) for one person and 11 to
22 for three. Our own font reader adds 2 to 3 weeks. Only the text estimate rests on a prototype. The other plans have
no estimates. Measure the first few tasks in each stream before promising dates.

## Where the detail lives

| Topic | Plan |
| --- | --- |
| Modeling, Regression, Bayesian and NetMC | [Statistical models](statistical-modelling-plan.md) |
| Learning and Gaussian processes | [Machine learning](machine-learning-plan.md), [execution](machine-learning-execution.md) and [Gaussian processes](gaussian-processes.md) |
| Typography, Drawing and Plot | [Implementation plan](plotting-implementation-plan.md), [plotting](plotting-plan.md) and [drawing and typography](drawing-typography-plan.md) |
| Reference data and calibration | [Validation](numerical-validation.md) |
| Public documentation | [Documentation site](documentation-site.md) |
| Releases | [Versioning and releases](versioning.md) |

Review this page at each release. Remove finished tasks, and move the others between the tables as they start
or become ready.
