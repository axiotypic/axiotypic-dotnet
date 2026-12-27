# Implementing causal modeling in Axiotypic

The [design proposal](causal-modeling.md) defines the graph, the two checks of a model and the tutoring example. This
plan puts that work in order. It names an independent reference for each answer and gives each stage an exit test. The
stages are those of the proposal's [implementation sequence](causal-modeling.md#implementation-sequence), with one stage
before them that fixes the reference answers.

Stages 0 through 3 form the first release. Stage 1 needs no model, and stage 2 needs no data. Stages 4, 5 and 6 are
lists of separate increments, and each increment ships when its own reference passes.

| Stage | Deliverable | Depends on | Size |
| --- | --- | --- | --- |
| [0](#stage-0-fix-the-reference-answers) | Reference graphs, expected answers and two test oracles | Existing source APIs | Medium |
| [1](#stage-1-build-query-and-draw-a-graph) | The graph, its queries and a labeled diagram | The graph fixtures of 0, and Drawing.Text for the diagram | Medium |
| [2](#stage-2-check-existing-models) | Adjustment sets, the two checks of a specification and their codes | 1 | Large |
| [3](#stage-3-estimate-one-comparison) | A checked plan, both fits and the plot of the two probabilities | 2, and the posterior reference of 0 | Large |
| [4](#stage-4-widen-the-estimates) | Other outcomes, inputs, targets and intervals | 3, and one addition to Regression | Large, in increments |
| [5](#stage-5-check-and-simulate-structural-models) | Whole systems, simulation, interventions and tests against data | 2, and 3 for the comparison with estimates | Large, in increments |
| [6](#stage-6-extend-beyond-adjustment) | Other identification rules, other estimators and a text format | 3 | Large, in increments |

The [causal stream](https://github.com/axiotypic/axiotypic-dotnet/issues/577) holds the tasks and shows what is built.
Use [the workplan](workplan.md) for ownership and the rules for shared files. Sizes express relative engineering effort.
The tasks divide the larger stages into focused pull requests, and the issues hold progress and the agreed acceptance
checks.

## Stage 0. Fix the reference answers

**Test project.** `causal/test/Axiotypic.Causal.Tests`, with the fixtures in its `ReferenceValues` directory.

- Collect the reference graphs: the tutoring graph, the same graph with latent resources, a chain of four variables, the
  fork and the collider, a descendant of a collider, the graphs in the proposal's
  [tests](causal-modeling.md#tests-that-can-expose-a-wrong-answer), the models of the
  [catalog of good and bad controls](https://doi.org/10.1177/00491241221099552), and graphs with several latent
  variables. Write each graph from its description. Copy no figure. Record the source of each graph and, for the
  catalog, the verdict that the paper gives for each control.

- Write `graphs.R`, which runs [DAGitty](https://github.com/jtextor/dagitty) and writes `graphs.json`. For each graph,
  record the variables, which of them are latent, and the arrows, as plain records. The oracles of this stage read those
  records directly, so nothing here waits for `DagBuilder`. From stage 1 the tests build each graph with `DagBuilder`
  from the same records, and no test reads DAGitty text. Record the ancestors and descendants, separation for every pair
  given every set of the other variables on graphs of up to seven variables, the minimal adjustment sets for each pair
  of observed variables, the validity of every set of observed variables as an adjustment set, and the implied
  independencies. DAGitty can list more than one statement for a pair, so record every minimal separating set that it
  gives. In the chain `A -> B -> C -> D`, both {B} and {C} separate A and D. Follow the
  [reference values of Regression](../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/README.md): pin
  R and the package with `renv.lock`, record the command and the versions in the file, and keep the .NET tests free of
  R. DAGitty uses the GPL. The script runs it, and the repository holds none of its code.

- Write a path oracle that shares no code with the library. It lists every simple path between two variables and applies
  the definition of an open path to each. From the same paths it applies the adjustment criterion by its definition: no
  forbidden member, and no open path that is not causal. It is exponential, which is acceptable for graphs of up to
  eight variables.

- Write a second oracle from linear models. Give each arrow a coefficient and each variable its own variance. The total
  effect is the sum, over the causal paths, of the products of their coefficients. The covariance that the model implies
  gives the population coefficient of the treatment in a regression on any set. Integer coefficients and variances
  let the oracle compare determinants exactly.

- Fix the numbers of the tutoring example as exact fractions: 9/20 and 3/5 for the two standardized probabilities, 3/20
  for their difference and 173/32,000 for its variance. The standard error is then 0.0735272. Repeat them in R with
  `glm` and a hand-written standardization.

- Fix the Bayesian values with a calculation that shares no code with the sampler. Integrate over the four coefficients
  numerically, under the [rules for every reference](numerical-validation.md#rules-for-every-reference). Record the
  priors with the values. A single run of the sampler is not a reference for itself, and the proposal quotes one run
  only. This reference is due before stage 3, so it does not hold up the graph work.

- Keep two kinds of error apart in that reference. Estimate the integration error by comparing grids with different
  steps, ranges and coordinates. Record each estimated bound and require it to be small beside the Monte Carlo
  standard error of the draws. The sampled summaries have Monte Carlo error. Before any run, set the multiple of the
  combined standard error by which each summary may differ. Calculate it from the number of comparisons, as the
  [existing posterior check](numerical-validation.md#what-the-posterior-check-does) does. Compare the mean and the mean
  square of the difference. Compare the endpoints of an interval only where each has a standard error of its own.

- Keep the [reference test](../eng/test/Axiotypic.Engineering.Tests/TutoringExampleTests.cs) as the check of the current
  API. It already runs in CI.

**Exit test.** The .NET tests read `graphs.json` with no external program. The path oracle agrees with DAGitty on every
separation statement in the file and on the validity of every adjustment set. The linear oracle gives the total effect
for every set that DAGitty calls valid. The current API reproduces 0.45, 0.60, 0.15 and 0.0735272 for the tutoring
example. The posterior reference has its own exit test, before stage 3: each value carries a bound on the error of the
integral, and the multiplier for the comparison is fixed.

## Stage 1. Build, query and draw a graph

**Depends on the graph fixtures of stage 0.** Add `causal/src/Axiotypic.Causal`, which references the base .NET
libraries only, with its tests, `causal/causal.slnf` and a sample in each language. Add
`causal/src/Axiotypic.Causal.Plot` for the diagram. The solution file, the family table and the spelling list are
[shared files](workplan.md#files-that-several-streams-change).

- Implement `DagBuilder`, its variable handles and the immutable `Dag`. Give each variable an owner and a stable,
  ordinal, case-sensitive ID. Keep labels, positions and column names out of the graph.

- Collect every independent fault in `TryBuild`, and throw them from `Build`. Give each fault its
  [code](causal-modeling.md#codes-for-the-first-release) and the declaration that it concerns. A failed edit leaves the
  builder usable.

- Freeze a snapshot with integer indices and adjacency lists in both directions. Sort it topologically. On failure, find
  one cycle with an iterative depth-first search. Check a declared time order separately. Recurse nowhere on the
  caller's graph.

- Implement parents, children, ancestors, descendants, the topological order, directed reachability and `IsDSeparated`,
  with the queue that the proposal describes. Keep predecessors, so that a failed separation returns one open trail and,
  for a collider that a descendant opens, the route to that descendant. List simple paths on request only, up to a
  limit. Refuse a foreign handle, and endpoints that overlap each other or the conditioning set.

- Implement `DagLayout.Layered` with pinned positions. Put causes before effects, measure each label with the caller's
  `TextStyle`, and break every tie by declaration order. Report an overlap or a page that is too small.

- Implement `CausalPlot.Diagram`, which returns a Drawing picture. Give observed and latent nodes different outlines,
  highlight one trail, and write a text summary of the nodes and arrows. No meaning may depend on color alone.

- Draft the public API in `PublicAPI.Unshipped.txt`, and keep `IsPackable` at `false`.

- Add a benchmark of separation on graphs of 10, 100 and 1,000 variables.

**Exit test.** Every answer of stage 0 that needs no question matches the fixtures. On all 1,024 graphs of five ordered
nodes, separation equals the path oracle for the 20 ordered pairs and the eight subsets of the other nodes, and each
returned trail is open by the definition. That is 163,840 checks. The same holds on 1,000 seeded random graphs of six to
eight variables, in a test that is marked slow. A reported cycle is a directed cycle of the declared arrows, whichever
one it is. An isolated variable survives the build. The same declarations give the same layout on every run, no two
nodes overlap, and the summary names every variable and arrow. C# and F# give the same answers.

## Stage 2. Check existing models

**Depends on stage 1.** Add `causal/src/Axiotypic.Causal.Modeling`, which references Causal and Modeling.

- Implement `dag.TotalEffect`. Throw `ArgumentException` for identical endpoints and for a handle from another graph.
  Where an endpoint is latent, return a question whose `IsSupported` is false and whose `Report` holds `LatentEndpoint`
  and names the endpoint. Reports on that question repeat the diagnostic, and `HasAdjustmentSet()` returns false.
  Where the treatment cannot reach the outcome, the question stays supported and reports `NoCausalPath`.

- Implement the [adjustment criterion](causal-modeling.md#paths-and-adjustment): the forbidden variables, the graph
  without the first arrow of each causal path, and one separation query on it. Derive the forbidden variables from the
  causal paths that exist, so that none is forbidden where the treatment cannot reach the outcome. `CheckAdjustment`
  takes any supplied set. It throws for a set that holds an endpoint and reports `LatentInput` for a latent member. It
  returns the rule, the set and one path for each code that needs one.

- Decide whether any set exists with one query on the largest candidate set. Implement `MinimalAdjustmentSets` with the
  search for separators, up to `maxResults`. Return two separate members with the list: whether any set exists, and
  whether the list is complete. Search for one set beyond the limit to tell a complete list from one that the limit cut
  short. Add the operation that finds one set. Keep the enumeration by size in the tests only.

- Implement the optimal set where the treatment reaches the outcome. Return none where it cannot, or where one of its
  members is latent, and say so in the documentation of the member. Pass every set that the library recommends through
  `CheckAdjustment` before returning it.

- Read a `RegressionSpec` as the proposal's
  [binding table](causal-modeling.md#bind-models-without-guessing-their-meaning) says: the response, the source
  variables of each term, the varying groups, the offset, the trials and the missing rows. Match unique ordinal names,
  apply a `VariableMap`, and return the mapping with the report. Never split a label at punctuation. Treat the default
  names `response` and `successes` as ambiguous until a map names the outcome, because a bound specification does not
  record who chose the name. Recording that in Modeling would remove the ambiguity, and it is a separate change to that
  library. Read the denominators themselves to tell one trial per row from a common denominator.

- Implement `CheckOutcome`, with and without `AdjustFor`, and `CheckMechanism` with exact coverage by default and a
  review mode. Produce every code of the [catalog](causal-modeling.md#codes-for-the-first-release) that these calls
  raise. Give each input one code for what it is, and add `OpenedCollider` where it also opens a path.

- Add the views of a report and of an intervention to the diagram.

- Write the README of each package with the tutoring example in both languages, and a sample that prints the tutoring
  table.

**Exit test.** C# and F# reproduce the [tutoring table](causal-modeling.md#check-an-existing-formula) with its codes.
The three cases of `T -> Y` give the [expected results](causal-modeling.md#tests-that-can-expose-a-wrong-answer) from
`CheckAdjustment`, `MinimalAdjustmentSets` and `CheckOutcome`. For every fixture graph and every pair of observed
variables, the minimal sets equal those of DAGitty, and `CheckAdjustment` agrees with DAGitty on every set of observed
variables. On the 1,024 graphs of five nodes it agrees with the path oracle for every pair and every subset. The test
for existence agrees with the enumeration by size on the same graphs, and every minimal set and every optimal set that
the library returns there passes `CheckAdjustment`. `Y -> D -> T` reports `NoCausalPath`, accepts {D} and not the empty
set, and offers no optimal set. With a limit of one, the list is incomplete for `T <- A -> B -> Y` with `T -> Y`, and
complete for the tutoring graph. Every set that the library accepts passes the linear oracle on 1,000 seeded random
graphs. For each control in the catalog, the verdict on bias is the one that the paper gives. An unknown input, an
unsupported term and an unverified input never give `Pass`. A response that its author named `successes` and one that
took the name by default both give `UnnamedResponse` until a map names the outcome. A common denominator of five gives
`UnsupportedTerm`, and one trial per row does not. Equivalent formulas and builders give the same report, with aliases,
centered terms, categorical levels, interactions and a literal column named `a:b` beside an interaction of a and b.

## Stage 3. Estimate one comparison

**Depends on stage 2 and on the posterior reference of stage 0.** Add `causal/src/Axiotypic.Causal.Regression` and
`causal/src/Axiotypic.Causal.Bayesian`. The scope is one binary treatment, measured discrete baseline variables,
independent complete rows, a fixed target mix and Bernoulli logistic regression.

- Implement `BindOutcome`. Bind the formula and snapshot the raw inputs in one step, so that a later change to the frame
  changes nothing. Keep the graph report of `CheckOutcome` as it is, and add a second report for the data and for the
  scope of this stage. `TryGetPlan` succeeds only when both pass, and `RequirePlan` throws with both otherwise. A
  binding that failed either check has no type that can fit.

- Check support and scope before any fit. Report `EmptyStratum` where a target stratum holds one treatment level only,
  `MissingValues` where a row lacks a value, and `NonBinaryTreatment` where the treatment column does not hold exactly
  two distinct values. Report `PostTreatmentInput` where an adjustment variable is a descendant of the treatment. Such a
  set can pass the graph check, as {D} does in `T -> Y` with `T -> D`, and it is still outside the baseline variables of
  this stage. Drop no row.

- Implement `Compare`. Keep the two observed treatment values in the plan, and require the two arguments to be those
  values, in either order. Throw for a value that the data lack and for two equal values, because the schema transforms
  a new number without complaint. Set the treatment to each level in a separate copy of the inputs, apply the training
  `DesignSchema.Transform` to both, and average the difference of `PredictMean` with the target weights. Print the
  target on the result.

- Implement `FitGlm` in the Regression adapter. Take the standard error from `Contrast.Linear` with the averaged
  gradient, and center the interval on the difference. Return the fit and its diagnostics with the comparison. A failed
  fit leaves the check intact.

- Implement `SampleLogistic` in the Bayesian adapter. Build the observation from the checked specification, and register
  the paired difference with `Model.Deterministic` before sampling.

- Define the common rows of an estimate in Causal: the value, the scale, the labels of the two interventions, the target
  and the kind of interval. Implement `CausalPlot.Effects` from those rows, with no reference to a fitter.

- Mark as slow the tests that sample, following the [test tiers](../CONTRIBUTING.md#run-the-fast-tests-while-you-work).

**Exit test.** From the 200 rows, the standardized probabilities are 0.45 and 0.60, their difference is 0.15 and its
standard error is 0.0735272. R with `glm` and the
[`marginaleffects`](https://github.com/vincentarelbundock/marginaleffects) package gives the same values within a
tolerance that is set first. With fixed coefficients, the two prediction calculations agree before any sampling, and
swapping the two levels changes the sign and nothing else. `Compare` throws for a treatment value that the data lack and
for two equal values. The posterior summaries match the reference of stage 0 within the multiple of the combined
standard error that was set first, with no seed replaced. An empty cell gives `EmptyStratum` and no estimate. In
`T -> Y` with `T -> D`, a formula that holds D keeps its passing graph report, gives `PostTreatmentInput` and has no
plan. A fit that separates reports the fitter's own diagnostic. An invalid mapping fails at binding. A change to the
frame after binding leaves the plan, the diagram and the target rows as they were. `CheckOutcome` and `BindOutcome`
report the same unsupported questions.

## Stage 4. Widen the estimates

**Depends on stage 3.** Each row is a separate increment with its own reference. For each one, verify the units, the
weights, the overlap, the paired uncertainty and the behavior on failure, as the proposal asks.

| Increment | Reference |
| --- | --- |
| Gaussian outcomes | The same comparison by least squares in a second program, and by hand on a table of cell means |
| Counts, with explicit denominators and rules for exposure | A second program with the same offset and a hand-written standardization |
| Continuous covariates, with diagnostics of overlap | A second program for the estimate, and a constructed frame with no overlap for the diagnostic |
| Other targets: the treated rows, a supplied frame and a weight for each unit | The four cells of the tutoring example by hand, under each set of weights |
| A bootstrap of the whole comparison | Coverage of a known effect over seeded simulations |
| Effects within subgroups | The two strata of the tutoring example, +0.20 and +0.10 |
| Diagnostics of the outcome model | The diagnostics that the fitter reports for the same fit |
| Advisories on precision, for an input that acts only through the treatment and for an omitted cause of the outcome | The variance of the treatment coefficient under the linear oracle, with and without the input, and the verdicts on precision in the catalog of good and bad controls |

The bootstrap needs an addition to Regression first. Its pairs bootstrap summarizes coefficients and linear contrasts
today, so extend it to a statistic that the caller computes from each refit and its resampled rows. Reserve the
operation numbers in `PhiloxStreams` for any new resampling before writing it. Disclose each refit that fails.

The advisories on precision need stage 2 only. Each must state the estimator that it assumes. Neither may fire for a
variable that the set needs to stay valid, as Z is in `U -> Z -> T -> Y` with `U -> Y` and latent U.

**Exit test for each increment.** It reproduces its reference, and it leaves the answers of every earlier stage
unchanged.

## Stage 5. Check and simulate structural models

**Depends on stage 2.** The comparison of a simulation with an estimate needs stage 3 as well.

- **Whole systems.** Implement `dag.Mechanisms()` with one source for each variable, and `CheckComplete`. Require
  aligned units, compatible value domains and stated assumptions about the disturbances. Require a distribution or a
  model for each latent cause.

- **Custom Bayesian models.** Let an author declare named mechanisms, their inputs, their disturbances and any extra
  predictor. Check the declarations against the graph, and mark what comes from code that the check cannot read as
  `Unverified`.

- **Simulation and interventions.** Draw the variables in topological order from explicit mechanisms, with reserved
  random streams. Under an intervention, replace the equation of the treatment by a constant and change nothing else.

- **Implied independencies.** List them with a limit, one smallest observed separating set for each pair of observed
  variables that has one. Where several sets are smallest, take the first in the declaration order of their variables,
  and document that rule. Test that each listed set is one of the smallest sets that the fixture holds for the pair, so
  that the test does not depend on the order in which DAGitty lists them. Put `TestImplications` in an adapter, because
  the core references no numerical library. Start with partial correlations and with tests on discrete tables that have
  adequate counts. Skip a statement that the test cannot handle or that has missing values, say so in its row, and drop
  no row. Report the effect size, its uncertainty, the sample size, the conditioning set, the method and the policy for
  multiple tests.

- **Sensitivity across graphs.** Recompute the analysis for each candidate graph. Where a graph has no adjustment set,
  show its diagnostic and no estimate.

**Exit test.** A small discrete model matches exact enumeration: the joint distribution and the distribution under each
intervention. The difference between two interventions equals the standardized difference from the same joint
distribution. For the same random stream, an intervention changes the draws of the treatment and of its descendants
only. The tutoring graph implies three statements, which equal those of DAGitty. In the chain `A -> B -> C -> D`, the
statement for A and D lists {B}, which is one of the two sets in the fixture. On data simulated from that graph, each
test rejects at about its nominal rate over 1,000 seeded data sets when no correction is applied. With a correction for
the number of tests, at most about that share of the data sets has any rejection. With an arrow from prior attainment to
practice added to the simulation, the test of that statement rejects in nearly all of them.

## Stage 6. Extend beyond adjustment

**Depends on stage 3.** Each row is a separate increment with its own identification result, model checks and reference.
None ships on agreement with a single run of our own code.

| Increment | Reference |
| --- | --- |
| Front-door identification | The formula by hand on a discrete distribution, and the R package [`causaleffect`](https://github.com/santikka/causaleffect) |
| The general identification algorithm | The verdict of `causaleffect` for each fixture graph. Compare estimands by their value on seeded random discrete distributions, since two correct expressions can differ in form. |
| Bidirected edges for unobserved common causes | The answers for the same graph with a named latent variable in place of each edge |
| Joint or repeated interventions | The formula by hand on a discrete distribution with two treatments |
| Weighting and doubly robust estimators | A second program, and recovery of a known effect in simulation |
| A strict subset of DAGitty text, read and written | DAGitty reads what the library writes, and the library gives the fixture answers for text that it reads |

The text format needs a hand-written reader that never recurses on its input, with limits on the length of the text and
on the numbers of variables and arrows. Treat white space as DAGitty does, read several properties in one bracket, and
report the line and column of each fault. Report a property or an edge type outside the subset, and never skip one
silently.

**Exit test for each increment.** The rule returns the reference answer on every fixture graph where it applies, and
reports that it does not apply on the others. An estimator recovers a known effect on simulated data within the coverage
that its interval claims. Malformed, truncated and oversized text gives the documented diagnostics only, within the
limits of time and memory.

Mediation, counterfactuals for one unit, interference between units, selection, mechanisms of missing data and the
discovery of graphs stay outside this plan, as the proposal
[says](causal-modeling.md#extensions-with-separate-assumptions).

## Verification on every release

| Test level | What to compare | Pass condition |
| --- | --- | --- |
| Graph facts | Relatives, separation, adjustment sets and implied independencies | Equal to the DAGitty fixtures and to the path oracle. Where separating sets tie, one of the smallest sets in the fixture. |
| Properties | All graphs of five nodes, and seeded random graphs | Separation and the criterion equal the path oracle. Every accepted set passes the linear oracle. |
| Model checks | The report for each fixture model | The same codes, variables and paths |
| Numerical | Standardized probabilities, differences and standard errors | Exact fractions where they exist, and a second program within a tolerance that is set first |
| Monte Carlo | Posterior summaries of a comparison | Within a multiple of the combined standard error that is set first, against an independent reference whose own error is bounded. Never replace a failing seed. |
| Diagrams | Node positions, arrow endpoints and the text summary | The same on every run, with no overlap |
| Interoperability | C# and F#, and trimmed builds | The same graphs and the same answers from both languages |

Follow the repository's [public API baselines](../CONTRIBUTING.md#public-api-baselines). Add new members to the
applicable `PublicAPI.Unshipped.txt`, and check source compatibility from both languages. Only a release changes the
shipped baseline. Keep every project of the family out of the packages until its stage passes. Use the pinned SDK with
`dotnet build Axiotypic.slnx` and `dotnet test --solution Axiotypic.slnx`. Generate reference files apart from the
build, so that neither the build nor the tests need R or Python.
