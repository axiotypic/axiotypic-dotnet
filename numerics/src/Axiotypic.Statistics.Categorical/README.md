# Categorical models

`Axiotypic.Statistics.Categorical` is an unpublished project. Use a [table specification][table] to fix the
sampling plan, hierarchy, support and any log offset. The examples below use the synthetic injury profiles from the
[reference tests](../../test/Axiotypic.Statistics.Categorical.Tests/LogLinearTests.cs). Severity varies fastest.

## C#

```csharp
using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

var a = TableAxis.Create<int>("rollover", [0, 1]);
var b = TableAxis.Create<int>("ejection", [0, 1]);
var c = TableAxis.Create<string>("severity", ["other", "severe"]);
var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
var terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c));
var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b));
var options = new LogLinearOptions
{
    Coding = CodingOptions.Sum,
    Counts = new CountFitOptions { RankTolerance = 1e-13 }
};

var result = LogLinear.Fit(spec, options, CancellationToken.None);
var injuryFit = result switch
{
    TableFitResult.Regular ok => ok.Fit,
    TableFitResult.Failure failure => throw new InvalidOperationException(failure.Error.ToString()),
    _ => throw new InvalidOperationException("Expected a regular fit.")
};
Console.WriteLine(string.Join(", ", injuryFit.ConditionalProbabilities(c, "severe")));
```

## F#

```fsharp
open System
open System.Threading
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Regression

let a = TableAxis.Create("rollover", [| 0; 1 |])
let b = TableAxis.Create("ejection", [| 0; 1 |])
let c = TableAxis.Create("severity", [| "other"; "severe" |])
let counts = [| 46L; 9L; 34L; 29L; 32L; 19L; 28L; 37L |]
let table = CountTable.Create([| a; b; c |], counts)
let terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c))
let spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b))
let options = LogLinearOptions(Counts = CountFitOptions(RankTolerance = Nullable 1e-13), Coding = CodingOptions.Sum)

let injuryFit =
    match LogLinear.Fit(spec, options, CancellationToken.None) with
    | :? TableFitResult.Regular as ok -> ok.Fit
    | :? TableFitResult.Failure as failure -> failwithf "%A" failure.Error
    | _ -> failwith "Expected a regular fit"

let severe = injuryFit.ConditionalProbabilities(c, "severe")
Console.WriteLine(String.Join(", ", severe))
```

The four probabilities in profile order are 1/5, 3/7, 1/3 and 3/5. Supply the original table axis to select the
outcome. Omitting the key returns probabilities for all levels in full cell order. This normalization leaves the
sampling experiment unchanged. A profile with no active cell gives undefined probabilities (`NaN`).

## Fit an association with known scores

Suppose that the rows and columns are ordered. Does a step down the rows have the same effect on the odds at every
pair of adjacent columns? Give the rows and columns equally spaced scores. Keep a separate main effect for every row
and column, then add the product of the two scores. Its coefficient is the log of the common odds ratio.

The counts are synthetic. The design has rank eight, including the intercept. Fixing the grand total leaves seven free
parameters. The fitted odds ratio is 2.

```csharp
var row = TableAxis.Create<int>("row", [1, 2, 3, 4]);
var column = TableAxis.Create<int>("column", [1, 2, 3, 4]);
var counts = CountTable.Create([row, column], [35, 10, 11, 4, 13, 22, 15, 14, 8, 16, 28, 68, 4, 16, 66, 254]);
var main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column));
var model = LogLinearSpec.Create(counts, main, SamplingPlan.FixedTotal);
double[] scores = [1, 2, 3, 4];
var product = ScoreTerms.LinearByLinear(row, scores, column, scores);
var slopes = ScoreTerms.SlopesByLevel(column, scores, row);
if (LogLinear.FitScored(model, [product]) is TableFitResult.Regular common &&
    LogLinear.FitScored(model, [slopes]) is TableFitResult.Regular separate)
{
    var odds = common.Fit.Basis.Contrast([0, 1, 4, 5], [1, -1, -1, 1]);
    var estimate = SamplingInference.From(common.Fit).Estimate(odds)[0];
    var test = TableComparison.Nested(common.Fit, separate.Fit, NestedStatistic.LikelihoodRatio);
    Console.WriteLine($"{Math.Exp(estimate.Estimate):F2} {test.Statistic:F3} {test.DegreesOfFreedom}"); // 2.00 0.238 2
}
```

```fsharp
let row = TableAxis.Create("row", [| 1; 2; 3; 4 |])
let column = TableAxis.Create("column", [| 1; 2; 3; 4 |])
let values = [| 35L; 10L; 11L; 4L; 13L; 22L; 15L; 14L; 8L; 16L; 28L; 68L; 4L; 16L; 66L; 254L |]
let counts = CountTable.Create([| row; column |], values)
let main = GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column))
let model = LogLinearSpec.Create(counts, main, SamplingPlan.FixedTotal)
let scores = [| 1.; 2.; 3.; 4. |]
let product = ScoreTerms.LinearByLinear(row, scores, column, scores)
let slopes = ScoreTerms.SlopesByLevel(column, scores, row)

let fit effect = LogLinear.FitScored(model, ReadOnlySpan [| effect |])

match fit product, fit slopes with
| (:? TableFitResult.Regular as common), (:? TableFitResult.Regular as separate) ->
    let cells = ReadOnlySpan [| 0; 1; 4; 5 |]
    let odds = common.Fit.Basis.Contrast(cells, ReadOnlySpan [| 1.; -1.; -1.; 1. |])
    let estimate = SamplingInference.From(common.Fit).Estimate(odds)[0]
    let test = TableComparison.Nested(common.Fit, separate.Fit, NestedStatistic.LikelihoodRatio)
    printfn $"%.2f{exp estimate.Estimate} %.3f{test.Statistic} %d{test.DegreesOfFreedom}" // 2.00 0.238 2
| _ -> failwith "Expected two regular fits"
```

The second model allows a different slope on the column scores in each row. It gains only 0.238 in deviance for two
more parameters. Exchange the axes to fit a different slope on the row scores in each column.

- **Scores.** Give one score per level in key order. By default, the fit subtracts the first score on each axis.
  Reversing one scale negates the product coefficient. Doubling one scale halves it. In both cases the fitted
  counts stay the same. Tied scores are allowed. The method rejects distinct scores that round to the same value after
  subtraction. Choose scores before looking at the counts if you plan to use the usual tests.
- **Constraints.** Treatment coding sets the reference slope to zero. Sum coding makes the slopes add up to zero.
  The categorical main effects absorb the common slope. If the model has no such main effect, add
  `ScoreTerms.Polynomial` for the common trend. Its columns are successive powers starting at one. For a trend in the
  odds of each outcome, use `SlopesByLevel` with the outcome as the last axis argument and specify the degree.
- **Layers.** For separate associations by site, include each axis paired with site in the hierarchy. Use
  `ScoreTerms.Layered(product, site)` for one product coefficient per site. Compare with the common product on the
  same table. To tie only some effects use `LogLinear.FitRestricted`. This retains each fixed total and its residuals.
- **Columns.** The specification describes the categorical part alone. `Basis.Scores` lists the additional terms.
  `Basis.GetColumn` includes both parts in candidate order, even if the column repeats another one on the active cells.
  The limits on terms, columns and workspace include the scores.
- **Origins.** To keep the supplied origins for coefficients and restrictions, call
  `ScoreTerms.LinearByLinear(row, rowScores, column, columnScores, center: false)`. With both main effects free,
  shifting either origin keeps the same fitted counts. Without those effects, the choice can change the model.
  `Basis.GetColumn` and `Basis.Matrix` retain the requested scale. The solver can move the origins internally
  before forming a product, so use `SamplingInference.Estimate` for the original coefficients. For cell contrasts,
  `Basis.Contrast` and `SamplingInference.Contrast` preserve small differences between large products.
- **Pooling.** For three sites, `ScoreTerms.Layered(product, site, [0, 1, 0])` fits one product coefficient for
  the first and third sites and another for the second. Each site retains its profiles and totals. Group numbers
  start at zero with no gaps. Include the main effects by site to let each site's margins vary separately.

## Read the model graph

`ModelGraph.Analyze` uses the terms of the specification. It needs no fit. Each axis is a vertex. An edge joins
two axes if a term contains both. A clique is a set of vertices with every pair joined. A maximal clique cannot
grow by one more vertex. The maximal cliques generate the smallest graphical model that contains the terms.

In the examples above, the requested interactions are AC and BC. Fixing the AB totals adds AB. All three pairs
are present, so the graph has one maximal clique, ABC. The model has no ABC interaction. The graph therefore
allows more than the model does. Compare that experiment with fixing just the grand total.

```csharp
var profiles = ModelGraph.Analyze(spec);
var joint = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal));
Console.WriteLine(profiles.IsGraphical);              // False
Console.WriteLine(joint.IsDecomposable);              // True
Console.WriteLine(joint.Separates([a], [b], c));     // True
var ac = joint.PlanCollapse([a, c], Generator.Of(a, c));
Console.WriteLine(ac.Status);                         // Preserved
```

```fsharp
let profiles = ModelGraph.Analyze(spec)
let joint = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal))
printfn "%b" profiles.IsGraphical                   // false
printfn "%b" joint.IsDecomposable                   // true
printfn "%b" (joint.Separates([| a |], [| b |], c)) // true
let ac = joint.PlanCollapse([| a; c |], Generator.Of(a, c))
printfn "%A" ac.Status                              // Preserved
```

Use the original axis objects. `Separates` asks whether removing the given axes cuts every path between the
two sets. The graph describes the terms. A varying offset or impossible cells can change the associations.

- `IsGraphical` means that the maximal generators and maximal cliques agree. An axis without a main effect
  still appears in the graph as an isolated vertex.
- `IsChordal` means that every cycle of four or more vertices has a shortcut between two nonconsecutive vertices.
  `PerfectOrder` lists the vertices to remove in turn. At each step the remaining neighbors of the vertex form
  a clique. If no such order exists, `ChordlessCycle` shows why.
- `IsDecomposable` requires both properties. In a chordal graph, `MaximalCliques` orders the cliques so that one
  earlier clique contains all the axes a new clique shares with its predecessors. `Separators` counts each shared
  set, including the empty set at the start of each new connected component.

The number of maximal cliques can grow exponentially. The search counts the empty set and each partial clique
it visits. The default limit is 10,000 visits. Set `maxSearchNodes` to change it. The analysis accepts up to
4,096 axes and throws `ArgumentOutOfRangeException` if either limit is exceeded.

### Check before pooling

`PlanCollapse` checks a proposed margin. It leaves the counts alone. Give the axes to keep and, optionally,
one or more effects. Each connected group of dropped axes can change the log means through its boundary, the
retained axes adjacent to the group.

- With only the axes to keep, the check asks whether the marginal means still follow the model restricted to
  those axes. Each boundary must fit inside a single generator.
- With effects, the check asks whether each specified contrast of log means stays the same after pooling.
  For a pair this means the odds ratio, with the other retained axes held fixed. Each boundary must miss at
  least one axis of each effect. A change depending on only one side of an odds ratio cancels out.

For example, in the AC and BC model above, dropping B leaves only C on the boundary. The AC odds ratio stays
the same. The ratio of two C levels alone can change. Under a model with all three pairs, the AB margin can
follow the restricted model even when pooling over C reverses the AB association.

`Preserved` is a guarantee for positive means in the model. `NotGuaranteed` means the model allows a change.
Inspect `Boundary` and, for an effect check, `Effect`. `Unknown` flags a varying offset, a single-level axis,
incomplete support, an empty fixed profile or a request to pool across separately fixed totals. `Reason`
explains the decision. These checks say nothing about whether the observed table fits the model.

## Reading a fit

- `Basis.Design.RowToCell` and `CellToRow` translate between active observations and the declared table. A row of
  −1 identifies an excluded cell. Consult `Spec.Table.Support` and `Spec.Sample.FixedTotals` to distinguish
  impossible cells and empty profiles. Both have zero fitted counts and undefined residuals.
- `Basis.BasisToCandidate` identifies each fitted column's recipe. The inverse map uses −1 for aliases.
  Use `Basis.ColumnRank.IsEstimable` with contrasts on `Basis.ColumnRank.Schema`. Even a retained column's
  coefficient can be unidentifiable on the full design. The rank tolerance defaults to 10⁻¹³.
- For m active cells, rank r and q positive fixed totals, residual degrees of freedom are m − r and the parameter
  count is r − q. Here those numbers are 1 and 3. `LogLikelihood` includes the constants for the sampling plan.
  `Poisson` exposes the underlying regression in active order. Its likelihood and covariance are unconditional.
  For a covariance that respects the fixed totals, use [SamplingInference](#covariance-under-the-sampling-plan).
- `Record` holds the solver status, iteration count and controls. The largest scaled margin error divides each
  absolute discrepancy by the larger of one and the corresponding observed total. The check uses all levels and
  includes the grand total. Its limit is the larger of 10⁻⁹ and exp(tolerance) − 1.
- A failure retains the table and requested controls. `Record` is available once the solver runs. `Rejection` retains
  its original failure case. `Separated` means that no finite coefficients have the largest likelihood. You can
  [find the cells that cause it](#find-forced-zeros), or ask for a [fit on the boundary](#fit-on-the-boundary).
  Cancellation throws `OperationCanceledException` with the caller's token. Invalid arguments throw before fitting.

## Fit a factorization and search a hierarchy

Start from the same table, this time fixing only the grand total. The lower model requires all three main effects.
The upper model allows any interaction. For the chain AC, BC, the fitted mean in each cell is its AC total times
its BC total divided by its C total.

```csharp
var main = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b), Generator.Of(c));
var lower = LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal);
var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b, c)), SamplingPlan.FixedTotal);
var family = CandidateSet.Create(lower, upper);
var chain = Decomposable.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal));
var controls = new LogLinearOptions
{
    BoundaryHandling = BoundaryHandling.Extend,
    Support = new SupportOptions { MaxCells = 512 }
};
var pairs = Selection.TestOrder(family, 2, options: controls);
var path = Selection.Stepwise(family, SearchDirection.Forward);
if (path.Complete)
{
    var cells = TableDiagnostics.From(path.Models.Single());
    Console.WriteLine(cells.Series[0].AdjustedResidual);
}
```

```fsharp
let main = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b), Generator.Of(c))
let lower = LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal)
let upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b, c)), SamplingPlan.FixedTotal)
let family = CandidateSet.Create(lower, upper)
let chain = Decomposable.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal))
let controls = LogLinearOptions(BoundaryHandling = BoundaryHandling.Extend, Support = SupportOptions(MaxCells = 512))
let pairs = Selection.TestOrder(family, 2, options = controls)
let path = Selection.Stepwise(family, SearchDirection.Forward)

if path.Complete then
    let cells = TableDiagnostics.From(path.Models[0])
    printfn "%g" cells.Series[0].AdjustedResidual
```

Check `chain.Ineligibility` before reading the counts. Each separator divides the product once per occurrence.
An empty separator divides by the grand total. For the chain, every possible AC pair must combine with every
possible BC pair at the same C. Each such pair needs a positive total. At a given C, changing B must change the
log offset by the same amount for every A, to within 10⁻¹⁰. A large effect of A does not relax that limit.

### Repeat a stepwise search

Forward and alternating searches start at the required terms. A backward search starts at the largest model.
Pass `start` to choose another hierarchy between those bounds. The trace retains the family, direction, controls
and starting specification, even if the first fit fails. These calls repeat the search above.

```csharp
if (path.StepwiseDirection is { } direction)
{
    var repeat = Selection.Stepwise(path.Candidates, direction, path.Options, path.StartSpec);
    Console.WriteLine(repeat.StoppingReason);
}
```

```fsharp
if path.StepwiseDirection.HasValue then
    let repeat = Selection.Stepwise(path.Candidates, path.StepwiseDirection.Value, path.Options, path.StartSpec)
    printfn "%s" repeat.StoppingReason
```

With significance tests, a term can enter at or below `Entry` and leave only above `Removal`. The smallest
entry probability or the largest removal probability wins. The search compares distinct probabilities directly.
If both round to one, it compares the probabilities below the test statistics. If either tail is too small to
distinguish two values, the search compares their logarithms. A zero statistic still ranks above a positive
statistic for removal. With AIC or Cₚ, the largest decrease wins. Exact ties favor the first term by interaction
order and then by axis position in the table.

Each move's `Parent` indexes the last accepted move, or is −1 for a proposal at the start. A pass that runs out of
visits or cache space accepts no move. The trace keeps the last model reached by a full pass. Check `Complete` before
using it. `Method` names the search that ran. An edge or branching search leaves `StepwiseDirection` empty.

### Find every minimal adequate model

A stepwise search ends at one model, although others may fit as well. `Selection.Aitkin` finds the smallest
adequate models. It removes the optional terms of the highest order first, then those of the next order. At each
order, a model is adequate if its deviance is at most the ceiling for that order. The search branches over every
adequate removal and keeps a model when no further removal is adequate.

```csharp
var thresholds = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount);
foreach (var row in thresholds)
    Console.WriteLine($"Order {row.Order}: {row.TermCount} terms, {row.Probability:F4}, ceiling {row.Cutoff:F2}");
var adequate = Selection.Aitkin(family, thresholds.ToDictionary(row => row.Order, row => row.Cutoff));
Console.WriteLine(adequate.Complete ? $"{adequate.Models.Count} minimal models" : adequate.StoppingReason);
```

```fsharp
let thresholds = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount)

for row in thresholds do
    printfn $"Order {row.Order}: {row.TermCount} terms, %.4f{row.Probability}, ceiling %.2f{row.Cutoff}"

let adequate = Selection.Aitkin(family, readOnlyDict [ for row in thresholds -> row.Order, row.Cutoff ])

if adequate.Complete then
    printfn $"{adequate.Models.Count} minimal models"
else
    printfn $"{adequate.StoppingReason}"
```

The ceiling for an order is the deviance of the model with every term up to that order, plus a chi-squared
quantile. The degrees of freedom are those of all the optional terms of the order together.

- With `AitkinCorrection.None`, the quantile leaves the given probability above it at every order.
- With `AitkinCorrection.TermCount`, it leaves 1 − (1 − p)ᵏ above it for k optional terms. This is the chance that at
  least one of k independent tests rejects when each has probability p. The ceiling is lower, so the search removes
  fewer terms.
- To use another correction, pass a probability for each order to `AitkinThresholdsByOrder`. You can also give
  `Aitkin` any ceilings of your own.

If an order's terms cannot all go, every adequate model keeps at least one of them. The ceilings for lower orders then
start from the same model as before and cover the terms of both orders
([Aitkin 1979](https://doi.org/10.2307/2347193), §4.1). For example, if some of the three-way terms must stay, the next
ceiling is the deviance with every three-way term, plus the quantile for all the three-way and two-way terms together.
For order probabilities γ₁ and γ₂ that quantile leaves 1 − (1 − γ₁)(1 − γ₂) above it. Starting from the model with every
pair instead would ignore how much of the fit comes from the three-way terms that stayed. `BaselineOrder` gives the
highest order in the starting model. `Probability` is the combined value.

A combined ceiling can be lower than the one before it. A model kept at the higher order is still adequate, so the
search reports it even if its deviance is above the next ceiling. It removes no more terms from that model.

To repeat a search, keep each `Cutoff`. `Probability` can round to one when there are many terms, and a probability of
one has no ceiling. `LogLowerProbability` holds the same information without that loss. The trace also records the
ceilings, so `Selection.Aitkin(trace.Candidates, trace.Cutoffs!, trace.Options)` repeats the search. If it runs out of
visits or cache space, `Complete` is false. `Models` then has only minimal models that it had already checked at the
last order, and others may exist.

### Delete edges from a graph

`GraphBackward` starts from a graphical model and deletes one edge at a time. Deleting an edge removes every term
that contains the pair. By default a pass deletes the edge with the largest probability above `Removal`.

| Search | Starting model | Edges it can delete |
| --- | --- | --- |
| `Wermuth` | Decomposable | Those whose deletion leaves a decomposable model |
| `EdwardsKreiner` | Graphical | Every optional edge |

Each pass tests the remaining edges again, including any that an earlier pass kept. The same deletion can have a
larger probability once another edge is gone. The trace lists an edge that `Wermuth` cannot delete, with the reason
and no test. The two searches can end at different models.

### Tests and search limits

- `Selection.Marginal` tests an interaction in its margin. `Partial` adjusts for the other terms in a specified model.
  `TestOrder` tests the optional terms of an order together. All three accept `LogLinearOptions` for both fits.
  By default they check for forced zeros with `BoundaryHandling.Extend`. If the support search hits a limit,
  the exception names the limit and the amount requested. `TestLast` takes an explicit linear hypothesis.
- `Selection.Stepwise` can add terms, remove terms or alternate. Choose cutoffs or compare AIC or Cₚ. For Cₚ
  the upper model must have positive residual degrees of freedom and a positive dispersion estimate. The trace
  records that estimate in `Dispersion`.
- `Selection.AitkinThresholds` fits the model with every term up to each order. An order whose optional terms add no
  degrees of freedom has no quantile, so the method throws. Give `Aitkin` a ceiling for that order instead.
  `AitkinCutoff` computes one ceiling from two fits that you already have. Use it only for an order whose higher-order
  optional terms have all gone.
- `Moves` records the parent move and each decision. The default limit of 10,000 visits includes rejections and
  cache hits. The cache also charges the workspace estimate for each fit. Check `Complete` and `StoppingReason`.
  Tests after selection are exploratory.

## Measure cell influence

In the injury example, 46 of the 55 people in the first profile had the first severity level. The model predicts
44. Give that cell its own coefficient to see how the other fitted counts change.

```csharp
var diagnostics = TableDiagnostics.From(injuryFit);
var indicator = diagnostics.CellOutlier(0);
if (indicator.OutlierTest is { } test)
    Console.WriteLine((diagnostics.Series[0].AdjustedResidual, indicator.FittedChanges[1], test.PValue));
else
    Console.WriteLine(indicator.Ineligibility);
```

```fsharp
let diagnostics = TableDiagnostics.From(injuryFit)
let indicator = diagnostics.CellOutlier(0)
if indicator.OutlierTest.HasValue then
    printfn "%g %g %g" diagnostics.Series[0].AdjustedResidual indicator.FittedChanges[1] indicator.OutlierTest.Value.PValue
else
    printfn "%s" indicator.Ineligibility
```

The indicator raises the first fitted count by 2. The profile total stays at 55, so the next count falls by 2.
The likelihood ratio test has one degree of freedom. Its probability applies to a cell chosen in advance.

`Series` keeps every original position, including structural zeros and empty profiles. Leverage measures how much
the fitted count responds to its own observation. The adjusted residual divides the Pearson residual by the square
root of one minus leverage. The fitted count standard error accounts for the totals that the sampling plan fixes.

Cook distance summarizes how far one step of a Poisson deletion moves the fitted counts. `OneStep` gives those
changes even for a conditional fit. For an exact Poisson refit, `DeleteCell` omits the observation and predicts at
its original position with the same exposure. It declines a fixed total. Neither call makes the cell impossible.
Unit leverage or a saturated fit prevents a deletion comparison.

Check `Ineligibility` before reading changes. Each change is the new value minus the old one. `ParameterChanges`
excludes the added indicator. Use `ContrastChanges` for a combination of coefficients on the original basis.
It throws `ArgumentException` if the data cannot determine that combination.

If some zeros are forced, you can ask for a [fit on the boundary](#fit-on-the-boundary). Use
`TableDiagnostics.FromExtended` for its residuals. Ordinary tests are unavailable.

With only a design and its observed column totals, [fit from column totals](#fit-from-column-totals).
`MatrixIpf.Fit` selects the update for each column and checks dependencies before iterating.

## Fit a table in stages

The same chain fits in two stages. First fit A and C together, with a separate probability for each pair.
Then fit B given C. The second stage fixes the observed AC totals, so it uses the same denominators as the first
table. The BC term makes the probabilities of B depend on C alone. Multiply the stages to get P(A,C) P(B given C).

```csharp
var first = LogLinearSpec.Create(table.Project(a, c), GeneratorSet.Maximal(Generator.Of(a, c)), SamplingPlan.FixedTotal);
var last = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(b, c)), SamplingPlan.FixedBy(a, c));
if (!RecursiveSpec.TryCreate([first, last], out var stages, out var reason))
    throw new ArgumentException(reason);
var joint = StageFit.Combine(stages);
if (joint.Rejection is null)
    Console.WriteLine(joint.JointProbabilities[0] * table.Total);
```

```fsharp
let first =
    LogLinearSpec.Create(table.Project(a, c), GeneratorSet.Maximal(Generator.Of(a, c)), SamplingPlan.FixedTotal)
let last = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(b, c)), SamplingPlan.FixedBy(a, c))
match RecursiveSpec.TryCreate([| first; last |]) with
| true, NonNull stages, _ ->
    let joint = StageFit.Combine(stages)
    if isNull joint.Rejection then
        printfn "%g" (joint.JointProbabilities[0] * float table.Total)
| _, _, reason -> printfn "%s" (nonNull reason)
```

The first fitted count is 80 × 78 / 140. The first stage fits all four AC counts exactly. The second stage leaves
two residual degrees of freedom, one for each level of C.

Reuse the same axis objects in every stage. Each new table fixes all earlier axes and adds one or more responses
together. Every possible earlier cell needs a positive count. An impossible cell must stay impossible. Use
`RecursiveSpec.Create` if you want an exception for incompatible stages. `TryCreate` returns the first reason instead.

Choose the initial sampling plan explicitly. When it fixes several totals, each group gets its observed share of
the grand total. Choose reference levels on the final table. Each choice takes effect when its axis first appears.

`Stages` gives each working Poisson fit. For each fixed group, the joint deviance compares the observed counts
with the group's observed total times the fitted conditional probabilities. If the solver stops early, the fitted
group totals can differ from the observed totals. In that case the sum of the working Poisson deviances includes
an error in those totals that the joint deviance excludes.

The joint fit sums the residual degrees of freedom and reports probabilities in the last table's order.
If a stage fails or needs a boundary fit, inspect `Rejection`. The earlier fits remain available.
The fit omits the joint probabilities, deviance and degrees of freedom.

## Covariance under the sampling plan

A Poisson fit lets every total vary. `SamplingInference` removes the variance due to totals that the sampling plan
fixes. Continue from `injuryFit` in the first example. Cells 0 and 1 are the two outcomes of the first profile. Its
total was fixed at 55.

```csharp
var inference = SamplingInference.From(injuryFit);
var covariance = inference.ExpectedCovariance([0, 1]);
Console.WriteLine($"{covariance[0, 0]:F3} {covariance[0, 1]:F3}"); // 5.777 -5.777
```

```fsharp
let inference = SamplingInference.From(injuryFit)
let covariance = inference.ExpectedCovariance(ReadOnlySpan [| 0; 1 |])
printfn $"%.3f{covariance[0, 0]} %.3f{covariance[0, 1]}" // 5.777 -5.777
```

The two fitted counts are 44 and 11. If one is too high by some amount, the other is too low by the same amount, because
their sum cannot change. So their covariance is minus their variance, and the variance of the sum is zero. The Poisson
variance of the first count is 40.977. Fixing the profile total subtracts 44²/55, which is 35.2.

- Cells are positions in the full table, so ask only for those that you need. The result has one row and one column for
  each. Pass `MeanScale.Log` for the logs of the fitted counts.
- This is the covariance of the estimates. The observed counts vary at least as much. They agree when the model fits every
  active cell exactly and has no residual degrees of freedom.
- The covariance is a large-sample approximation, and it needs a regular fit. `From` takes the `TableFit` that only a
  regular result has.
- The difference between two log means in one profile has the same variance with and without the fixed totals. So the
  log odds of an outcome, and their difference between profiles, do not depend on this choice. A single fitted count or
  log mean does.
- A cell that is impossible, or whose profile is empty, has a fitted count of exactly zero. Its variance is zero, and
  asking for its log mean throws `ArgumentException`.
- `SamplingPlan.FixedBy(a, b)` fixes the joint totals of `a` and `b`. No plan fixes only the row totals and the column
  totals, because those margins overlap. The counts then have another distribution, which this type does not supply.

### Estimates with standard errors

`Contrast` multiplies the log of each fitted count by a weight and adds the results. `Delta` takes any smooth function
of the fitted counts, given its value and its derivatives. Continue from the inference above. The first estimate is the
log odds ratio of a severe outcome for rollover. The second is the probability of a severe outcome in the first profile.

```csharp
var ratio = inference.Contrast([0, 1, 4, 5], [1, -1, -1, 1])[0];
var (lower, upper) = ratio.GetConfidenceInterval();
Console.WriteLine($"{ratio.Estimate:F3} {ratio.StandardError:F3} {lower:F3} {upper:F3}"); // 0.693 0.280 0.143 1.243

double mild = injuryFit.FittedCounts[0], serious = injuryFit.FittedCounts[1], total = mild + serious;
double[] derivatives = [-serious / (total * total), mild / (total * total)];
var probability = inference.Delta([0, 1], [serious / total], derivatives)[0];
Console.WriteLine($"{probability.Estimate:F3} {probability.StandardError:F3}"); // 0.200 0.044
```

```fsharp
let ratio = inference.Contrast(ReadOnlySpan [| 0; 1; 4; 5 |], ReadOnlySpan [| 1.0; -1.0; -1.0; 1.0 |])[0]
let struct (lower, upper) = ratio.GetConfidenceInterval()
printfn $"%.3f{ratio.Estimate} %.3f{ratio.StandardError} %.3f{lower} %.3f{upper}" // 0.693 0.280 0.143 1.243

let mild, serious = injuryFit.FittedCounts[0], injuryFit.FittedCounts[1]
let total = mild + serious
let derivatives = ReadOnlySpan [| -serious / (total * total); mild / (total * total) |]
let probability = inference.Delta(ReadOnlySpan [| 0; 1 |], ReadOnlySpan [| serious / total |], derivatives)[0]
printfn $"%.3f{probability.Estimate} %.3f{probability.StandardError}" // 0.200 0.044
```

- Give the weights or derivatives of several functions one after another. The result then has their joint covariance.
- `Estimate` takes a [contrast][contrast] of coefficients on `Basis.ColumnRank.Schema`. A coefficient depends on the
  coding. If the table cannot determine one, `Estimate` refuses it. `Contrast` asks about cells instead, so its answer
  does not depend on the coding.
- The logs in `Contrast` include any offset. The values from `Estimate` do not.
- `Delta` treats a function as a straight line near the fitted means. The interval of a probability can extend below
  zero or above one. For an interval that cannot, take the log odds with `Contrast` and convert its ends.
- A zero standard error makes the test undefined (`NaN`). The plan or model may fix the value, the derivatives may
  vanish, or the computed error may be too small to distinguish from rounding.
- Each test compares one estimate with zero. For several values together, see
  [Test a restriction](#test-a-restriction). There is no adjustment for several tests.

## Compare two models

`TableComparison.Nested` tests a model against a larger one that contains it. Fit both models first. Continue from the fit
above, and ask whether severity needs its interaction with ejection. The smaller model is the null hypothesis.

```csharp
if (LogLinear.Fit(spec.Reduce(Generator.Of(b, c)), options, CancellationToken.None) is TableFitResult.Regular smaller)
{
    var test = TableComparison.Nested(smaller.Fit, injuryFit, NestedStatistic.LikelihoodRatio);
    Console.WriteLine($"{test.Statistic:F3} {test.DegreesOfFreedom} {test.PValue:F6}"); // 15.466 1 0.000084
}
```

```fsharp
match LogLinear.Fit(spec.Reduce(Generator.Of(b, c)), options, CancellationToken.None) with
| :? TableFitResult.Regular as smaller ->
    let test = TableComparison.Nested(smaller.Fit, injuryFit, NestedStatistic.LikelihoodRatio)
    printfn $"%.3f{test.Statistic} %d{test.DegreesOfFreedom} %.6f{test.PValue}" // 15.466 1 0.000084
| _ -> failwith "Expected a regular fit"
```

- `LikelihoodRatio` is the difference between the two deviances. `Pearson` compares the two sets of fitted counts. It is
  not the difference between the two residual Pearson statistics. `Score` uses only the smaller model's fitted counts.
- In large samples all three have the same chi-squared distribution if the smaller model is true. They can differ in small
  tables. In a test with 60 observations in 18 cells, the likelihood ratio rejected a true model too often, 6.4% of the
  time at the 5% level. `SmallestExpectedCount` shows how small the expected counts of the smaller model are.
- Both fits need the same axis objects in the same order, and the same counts, support, sampling plan and offsets. Their
  codings can differ. If the larger model does not contain the smaller one, the method throws `ArgumentException`.
- The degrees of freedom are the difference between the ranks, so a repeated column does not count.
- Choose the two models before you see the data. If the data suggested them, the p-value tends to be too small.

### Test a restriction

A model can also be a set of equations for the coefficients of a larger one. `Basis.Contrast` states such equations in
terms of cells. Two methods test them.

- `SamplingInference.WaldTest` needs only the fit of the larger model. Its chi-squared approximation can be poor
  when counts are small.
- `LogLinear.FitRestricted` fits the model again so that the equations hold. `TableComparison.Nested` then compares the
  two fits.

This example has the ratings that two people gave to the same 235 items. If the table is symmetric, a rating of low and
then middle is as likely as middle and then low, and so on for each pair of levels. Quasi-symmetry asks for less. One
person can give more high ratings than the other, but the association between the ratings is still symmetric. For three
levels, that is one equation: the means of cells 1, 5 and 6 have the same product as those of their mirror images,
cells 3, 7 and 2.

```csharp
string[] levels = ["low", "middle", "high"];
var first = TableAxis.Create<string>("first", levels);
var second = TableAxis.Create<string>("second", levels);
var ratings = CountTable.Create([first, second], [62, 14, 7, 23, 41, 18, 5, 29, 36]);
var every = GeneratorSet.Maximal(Generator.Of(first, second));
if (LogLinear.Fit(LogLinearSpec.Create(ratings, every, SamplingPlan.FixedTotal)) is TableFitResult.Regular full)
{
    var equation = full.Fit.Basis.Contrast([1, 5, 6, 3, 7, 2], [1, 1, 1, -1, -1, -1]).EqualTo();
    var wald = SamplingInference.From(full.Fit).WaldTest(equation);
    Console.WriteLine($"{wald.Statistic:F3} {wald.NumeratorDegreesOfFreedom} {wald.PValue:F3}"); // 3.132 1 0.077
    if (LogLinear.FitRestricted(full.Fit, equation) is TableFitResult.Regular quasi)
    {
        var ratio = TableComparison.Nested(quasi.Fit, full.Fit, NestedStatistic.LikelihoodRatio);
        Console.WriteLine($"{ratio.Statistic:F3} {ratio.DegreesOfFreedom} {ratio.PValue:F3}"); // 3.188 1 0.074
    }
}
```

```fsharp
let levels = [| "low"; "middle"; "high" |]
let first = TableAxis.Create("first", levels)
let second = TableAxis.Create("second", levels)
let ratings = CountTable.Create([| first; second |], [| 62L; 14L; 7L; 23L; 41L; 18L; 5L; 29L; 36L |])
let every = GeneratorSet.Maximal(Generator.Of(first, second))

match LogLinear.Fit(LogLinearSpec.Create(ratings, every, SamplingPlan.FixedTotal)) with
| :? TableFitResult.Regular as full ->
    let cells = ReadOnlySpan [| 1; 5; 6; 3; 7; 2 |]
    let equation = full.Fit.Basis.Contrast(cells, ReadOnlySpan [| 1.0; 1.0; 1.0; -1.0; -1.0; -1.0 |]).EqualTo()
    let wald = SamplingInference.From(full.Fit).WaldTest(equation)
    printfn $"%.3f{wald.Statistic} %d{wald.NumeratorDegreesOfFreedom} %.3f{wald.PValue}" // 3.132 1 0.077

    match LogLinear.FitRestricted(full.Fit, equation) with
    | :? TableFitResult.Regular as quasi ->
        let ratio = TableComparison.Nested(quasi.Fit, full.Fit, NestedStatistic.LikelihoodRatio)
        printfn $"%.3f{ratio.Statistic} %d{ratio.DegreesOfFreedom} %.3f{ratio.PValue}" // 3.188 1 0.074
    | _ -> failwith "Expected a regular fit"
| _ -> failwith "Expected a regular fit"
```

- Pass one target for each equation to `EqualTo` if the values are not zero. For an odds ratio of 2, the target is
  log 2.
- The degrees of freedom are the number of independent equations. With four levels or more, write one equation for each
  set of three levels. Some then follow from the others and add nothing. Equations that contradict each other throw
  `ArgumentException`.
- You can compare two restricted fits of one table. If you fit symmetry with the pairs of cells 1 and 3, 2 and 6, and 5
  and 7, a test of symmetry against quasi-symmetry asks whether both people use each level equally often.
- If the design fixed totals, `FitRestricted` accepts only equations that do not depend on them, such as odds ratios. An
  equation for the mean of one cell depends on the total.
- A restricted fit keeps `Basis` from the first fit, and `Restriction` returns the hypothesis. The coefficients in
  `Poisson` then belong to combinations of the columns. Ask `SamplingInference` for estimates instead.

## Rank candidate models

`ModelCriteria.From` gives numbers that rank models of one table. Most of them weigh how well a
model fits against its number of parameters. Give it a fit, and the fit of the smallest model of interest as a reference.
This example ranks four models for severity in the injury table.

```csharp
TableFit Fit(params Generator[] generators)
{
    var model = LogLinearSpec.Create(table, GeneratorSet.Maximal(generators), SamplingPlan.FixedBy(a, b));
    return LogLinear.Fit(model, options, CancellationToken.None) is TableFitResult.Regular regular
        ? regular.Fit : throw new InvalidOperationException("Expected a regular fit.");
}

var smallest = Fit(Generator.Of(c));
TableFit[] candidates =
    [smallest, Fit(Generator.Of(a, c)), Fit(Generator.Of(b, c)), Fit(Generator.Of(a, c), Generator.Of(b, c))];
foreach (var candidate in candidates)
{
    var criteria = ModelCriteria.From(candidate, smallest);
    Console.WriteLine($"{criteria.Aic:F2} {criteria.RSquared:F3} {criteria.AdjustedRSquared:F3}");
}

// 42.53 0.000 0.000
// 38.22 0.273 -0.090
// 28.96 0.673 0.510
// 24.75 0.942 0.827
```

```fsharp
let fit generators =
    let model =
        LogLinearSpec.Create(table, GeneratorSet.Maximal(List.toArray generators), SamplingPlan.FixedBy(a, b))

    match LogLinear.Fit(model, options, CancellationToken.None) with
    | :? TableFitResult.Regular as regular -> regular.Fit
    | _ -> failwith "Expected a regular fit"

let smallest = fit [ Generator.Of c ]

let candidates =
    [ smallest
      fit [ Generator.Of(a, c) ]
      fit [ Generator.Of(b, c) ]
      fit [ Generator.Of(a, c); Generator.Of(b, c) ] ]

for candidate in candidates do
    let criteria = ModelCriteria.From(candidate, smallest)
    printfn $"%.2f{criteria.Aic} %.3f{criteria.RSquared} %.3f{criteria.AdjustedRSquared}"

// 42.53 0.000 0.000
// 38.22 0.273 -0.090
// 28.96 0.673 0.510
// 24.75 0.942 0.827
```

- A smaller `Aic` is better. Only the differences between models of one table have a meaning. `AicFromSaturated` is
  the difference from the saturated model, which fits every active count exactly. A negative value favors the candidate.
- `RSquared` is the share of the smallest model's deviance that a model removes. It never falls when you add a term,
  so do not use it to choose. `AdjustedRSquared` allows for the degrees of freedom, and a larger number is better.
- For Mallows's Cₚ, also give the largest model of interest:
  `ModelCriteria.From(fit, smallest, largest, DispersionEstimator.Pearson)`. The largest model gives `Dispersion`, the
  variance of the counts as a multiple of what the sampling plan gives them. Use a model with many residual degrees of
  freedom, because an estimate from a few is poor.
- The criteria can disagree. In the
  [table that the tests use](../../test/Axiotypic.Statistics.Categorical.Tests/ModelCriteriaTests.cs), AIC and Cₚ
  choose a smaller model than adjusted R² does.
- All fits need the same axes, counts, support, sampling plan and offsets. Each candidate must contain the smallest
  model, and the largest model must contain each candidate.
- A number is NaN if its denominator is zero. That happens if the smallest model fits exactly, or if the largest model
  has no residual degrees of freedom.
- The method does not search for a model. If these numbers choose one, its p-values and intervals do not allow for the
  choice.

## Fit without iteration

Weighted least squares fits a linear model to functions of the counts, such as their logs. It solves one set of
equations instead of repeating a step until the estimates settle. The weight of each function is the reciprocal of its
estimated variance. The result approximates a fit by maximum likelihood. `Reference` records which approximation it is.

| Method | Response | Weight | `Reference` |
| --- | --- | --- | --- |
| `CategoricalWls.Fit(spec)` | The log of each observed count | The count | `ObservedCounts` |
| `CategoricalWls.FitWithin(larger, spec)` | The log of each fitted count of a larger model | That fitted count | `LargerModel` |
| `CategoricalWls.Fit(functions, design)` | Functions from `GskTransform`, such as proportions | One over the variance of each | `Functions` |
| `EmpiricalLogits.Fit(spec)` | The log odds of success in each row | N p (1 − p), for the observed proportion p of N trials | `ObservedCounts` |
| `EmpiricalLogits.Fit(spec, 0.5)` | The same after adding 0.5 to the successes and to the failures | The same, from the new counts | `AdjustedCounts` |
| `CategoricalWls.OneStep(fit, spec)` | The working response at another fit | The variance of each count at that fit | `OneStep` |

The first and third methods are those of [Grizzle, Starmer and Koch (1969)](https://doi.org/10.2307/2528901), often called
GSK. Continue from the fit at the start. The sum of squares tests the model, and `Compare` tests it against a smaller one.

```csharp
var weighted = CategoricalWls.Fit(spec, options).GetFitOrThrow();
Console.WriteLine($"{weighted.SumOfSquares:F3} {weighted.DegreesOfFreedom} {weighted.PValue:F3}"); // 1.316 1 0.251

var without = CategoricalWls.Fit(spec.Reduce(Generator.Of(b, c)), options).GetFitOrThrow();
var difference = CategoricalWls.Compare(without, weighted);
Console.WriteLine($"{difference.Statistic:F3} {difference.NumeratorDegreesOfFreedom}"); // 14.067 1

var odds = weighted.Estimate(weighted.Basis.Contrast([0, 1, 4, 5], [1, -1, -1, 1]))[0];
Console.WriteLine($"{odds.Estimate:F3} {odds.StandardError:F3}"); // 0.686 0.283
```

```fsharp
let weighted = CategoricalWls.Fit(spec, options).GetFitOrThrow()
printfn $"%.3f{weighted.SumOfSquares} %d{weighted.DegreesOfFreedom} %.3f{weighted.PValue}" // 1.316 1 0.251

let without = CategoricalWls.Fit(spec.Reduce(Generator.Of(b, c)), options).GetFitOrThrow()
let difference = CategoricalWls.Compare(without, weighted)
printfn $"%.3f{difference.Statistic} %d{difference.NumeratorDegreesOfFreedom}" // 14.067 1

let cells = ReadOnlySpan [| 0; 1; 4; 5 |]
let odds = weighted.Estimate(weighted.Basis.Contrast(cells, ReadOnlySpan [| 1.0; -1.0; -1.0; 1.0 |]))[0]
printfn $"%.3f{odds.Estimate} %.3f{odds.StandardError}" // 0.686 0.283
```

- The scale is one. The weights come from the counts, so the fit does not estimate a residual variance, and a poor fit
  does not make the standard errors larger.
- A residual is the response less its fitted value, in units of the standard error of the response. `FittedValues` are on
  the scale of the response. For a table, `FittedCounts` has their exponentials.
- The model keeps the columns that the sampling plan forces into it. `Rank` counts them and `ParameterCount` does not. The
  covariance leaves out the variance of each fixed total. But the fitted counts need not add up to those totals.
- `Compare` needs two fits with one source. For the observed counts of a table, that is an equal table and sampling plan.
  For the other methods it is the same object: the functions, the response, the larger fit or the reference. Equal numbers
  in another object can come from other people. The offsets and any added count must be equal too.
- `Compare` can refuse two models if one has a rounded copy of a large column, such as a time stamp in days and not in
  seconds. Use the same column in both.
- An offset counts once. The response includes it and the coefficients do not.
- The chi-squared distribution needs large counts. In a simulation with 76 observations in 8 cells, a test at the 5% level
  rejected a true model in 2.6% of the tables with observed counts, and in 4.5% with the fitted counts of a larger model.
  With 2,000 observations the rates were 4.9% and 5.0%. If you can iterate, use `LogLinear` or a logistic regression.

### Fits that fail

A wrong argument throws an exception. A valid experiment that has no fit gives a result with the reason, and
`GetFitOrThrow` then throws `InvalidOperationException`.

| Method | Result | Reasons |
| --- | --- | --- |
| `Fit(spec)`, `FitWithin` | `TableWlsResult` | The workspace limit, a table without an active cell, too few independent columns, or a fitted count outside the range of a double |
| The other methods | `FitResult<CategoricalWlsFit>` | `RankDeficient`, if the weights differ so much that rounding hides a column |

- A column that repeats others is not a failure. The fit leaves it out, and `ColumnRank.AliasedColumns` lists it. That can
  happen to a time stamp whose values differ only from the 13th digit on. Subtract the first value from such a column.
- Apart from that rule, a fit takes every number as exact and calculates with about 32 digits. So a large constant in a
  predictor, a score or an offset does not change the sum of squares. Neither do the unit of a predictor and the codes of
  a group.

### Cells with a count of zero

A count of zero has no log, so `CategoricalWls.Fit` throws `ArgumentException` and names the cell. Koch's variant takes
the counts of a larger model instead. Fit that model by maximum likelihood and check that it describes the table. Then
`FitWithin` fits a smaller model to the logs of its fitted counts.

```csharp
var sparse = CountTable.Create([a, b, c], [9, 21, 4, 7, 5, 8, 12, 0]);
var wider = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(b, c));
if (LogLinear.Fit(LogLinearSpec.Create(sparse, wider, SamplingPlan.FixedTotal)) is TableFitResult.Regular larger)
{
    var one = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(c));
    var small = LogLinearSpec.Create(sparse, one, SamplingPlan.FixedTotal);
    var within = CategoricalWls.FitWithin(larger.Fit, small).GetFitOrThrow();
    Console.WriteLine($"{within.SumOfSquares:F3} {within.DegreesOfFreedom} {within.PValue:F3}"); // 7.767 1 0.005
}
```

```fsharp
let sparse = CountTable.Create([| a; b; c |], [| 9L; 21L; 4L; 7L; 5L; 8L; 12L; 0L |])
let wider = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(b, c))

match LogLinear.Fit(LogLinearSpec.Create(sparse, wider, SamplingPlan.FixedTotal)) with
| :? TableFitResult.Regular as larger ->
    let one = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(c))
    let small = LogLinearSpec.Create(sparse, one, SamplingPlan.FixedTotal)
    let within = CategoricalWls.FitWithin(larger.Fit, small).GetFitOrThrow()
    printfn $"%.3f{within.SumOfSquares} %d{within.DegreesOfFreedom} %.3f{within.PValue}" // 7.767 1 0.005
| _ -> failwith "Expected a regular fit"
```

This statistic tests the smaller model within the larger one. It equals the Wald test on the larger fit, and its degrees
of freedom are the difference between the two ranks. It does not test the larger model.

### Proportions and other functions

`GskTransform` forms functions of the observed counts and their covariance under the sampling plan. No model is involved.
`LogCounts` and `Proportions` take weighted sums. `Delta` takes any smooth function, given its value and its derivatives.
This example fits the share of severe outcomes in the four profiles as a sum of two effects, on the scale of the shares.
The design comes from the namespace `Axiotypic.Statistics.Modeling`.

```csharp
var shares = GskTransform.Proportions(spec.Sample, [1, 3, 5, 7],
    [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
var design = new DesignMatrixBuilder(4).Intercept()
    .Continuous<double>("rollover", [0, 0, 1, 1]).Continuous<double>("ejection", [0, 1, 0, 1]).Build();
var linear = CategoricalWls.Fit(shares, design).GetFitOrThrow();
var rise = linear.Estimate(Contrast.ForColumn(design.Schema.Columns[2]))[0];
Console.WriteLine($"{linear.SumOfSquares:F3} {rise.Estimate:F3} {rise.StandardError:F3}"); // 0.676 0.253 0.060
```

```fsharp
let positions = ReadOnlySpan [| 1; 3; 5; 7 |]
let each = Array.init 16 (fun i -> if i % 5 = 0 then 1.0 else 0.0)
let shares = GskTransform.Proportions(spec.Sample, positions, ReadOnlySpan each)

let design =
    DesignMatrixBuilder(4)
        .Intercept()
        .Continuous<float>("rollover", ReadOnlySpan [| 0.0; 0.0; 1.0; 1.0 |])
        .Continuous<float>("ejection", ReadOnlySpan [| 0.0; 1.0; 0.0; 1.0 |])
        .Build()

let linear = CategoricalWls.Fit(shares, design).GetFitOrThrow()
let rise = linear.Estimate(Contrast.ForColumn(design.Schema.Columns[2]))[0]
printfn $"%.3f{linear.SumOfSquares} %.3f{rise.Estimate} %.3f{rise.StandardError}" // 0.676 0.253 0.060
```

- The diagonal fit refuses correlated functions, such as two shares of one profile. Functions of different profiles are
  independent if the plan fixed the total of each profile.
- A share of exactly zero or one has an estimated variance of zero, so it has no weight. `Fit` refuses it.
- `Proportions` divides each count by the fixed total to which it belongs. A Poisson plan has none, so it is refused.
- Within a fixed total, the same number added to every score does not change the variance.

### Fit correlated shares

Suppose 50, 30 and 20 people choose three alternatives. Can the first two alternatives have equal probabilities?
Give them a common coefficient and the third its own. The three shares sum to one, so two directions vary. The
equation twice the first coefficient plus the second equals one leaves one free parameter and one degree of freedom.

```csharp
var choice = TableAxis.Create<int>("choice", [1, 2, 3]);
var counts = CountTable.Create([choice], [50, 30, 20]);
var sample = SamplingPlan.FixedTotal.Apply(counts);
var proportions = GskTransform.Proportions(sample, [0, 1, 2], [1, 0, 0, 0, 1, 0, 0, 0, 1]);
var model = new DesignMatrixBuilder().Continuous("first", [1d, 1, 0]).Continuous("last", [0d, 0, 1]).Build();
var fit = CategoricalWls.FitCorrelated(proportions, model).GetFitOrThrow();
var total = fit.Estimate(Contrast.Linear(model.Schema, [2, 1]))[0];
Console.WriteLine($"{fit.CovarianceRank} {fit.SumOfSquares:F3} {total.StandardError}"); // 2 5.263 0
```

```fsharp
let choice = TableAxis.Create("choice", [| 1; 2; 3 |])
let counts = CountTable.Create([| choice |], [| 50L; 30L; 20L |])
let sample = SamplingPlan.FixedTotal.Apply(counts)
let weights = Array.init 9 (fun i -> if i % 4 = 0 then 1.0 else 0.0)
let proportions = GskTransform.Proportions(sample, ReadOnlySpan [| 0; 1; 2 |], ReadOnlySpan weights)

let model =
    DesignMatrixBuilder()
        .Continuous("first", ReadOnlySpan [| 1.; 1.; 0. |])
        .Continuous("last", ReadOnlySpan [| 0.; 0.; 1. |])
        .Build()

let fit = CategoricalWls.FitCorrelated(proportions, model).GetFitOrThrow()
let total = fit.Estimate(Contrast.Linear(model.Schema, ReadOnlySpan [| 2.; 1. |]))[0]
printfn $"{fit.CovarianceRank} %.3f{fit.SumOfSquares} {total.StandardError}" // 2 5.263 0
```

`FitCorrelated` treats the delta covariance as known. It uses the correlation matrix to find fixed combinations, with
a cutoff of 10⁻¹² times the largest eigenvalue. Use this approximation when those combinations are exact. A zero
variance for an individual share, a negative eigenvalue beyond rounding or an incompatible model gives an error.
The fitted values and residuals have the units of the original functions. The sum of squares uses the whitened
residuals. A contrast must be estimable in the original design.

### Log odds and one step

`EmpiricalLogits` fits a logistic model to the observed log odds of grouped data. `OneStep` starts from a fit by maximum
likelihood, usually of a larger model, and takes one step toward another model. That is a quick guide to what a refit
without a term would give. Continue with the design above.

```csharp
var severity = Response.Binomial([9, 29, 19, 37], [55, 63, 51, 65]);
var logistic = new RegressionSpec(design, severity, Link.Logit);
var logits = EmpiricalLogits.Fit(logistic).GetFitOrThrow();
Console.WriteLine($"{logits.SumOfSquares:F3} {logits.DegreesOfFreedom}"); // 1.316 1

var both = GeneralizedLinearModel.FitBinomial(logistic).GetFitOrThrow();
var single = logistic.Without(design.Schema.Terms[1]);
var ejection = Contrast.ForColumn(single.Design.Schema.Columns[1]);
var step = CategoricalWls.OneStep(both, single).GetFitOrThrow().Estimate(ejection)[0];
var refit = GeneralizedLinearModel.FitBinomial(single).GetFitOrThrow();
Console.WriteLine($"{step.Estimate:F4} {refit.Coefficients.AsReadOnlySpan()[1]:F4}"); // 1.0569 1.0870
```

```fsharp
let severity = Response.Binomial(ReadOnlySpan [| 9; 29; 19; 37 |], ReadOnlySpan [| 55; 63; 51; 65 |])
let logistic = RegressionSpec(design, severity, Link.Logit)
let logits = EmpiricalLogits.Fit(logistic).GetFitOrThrow()
printfn $"%.3f{logits.SumOfSquares} %d{logits.DegreesOfFreedom}" // 1.316 1

let both = GeneralizedLinearModel.FitBinomial(logistic).GetFitOrThrow()
let single = logistic.Without(design.Schema.Terms[1])
let ejection = Contrast.ForColumn(single.Design.Schema.Columns[1])
let step = CategoricalWls.OneStep(both, single).GetFitOrThrow().Estimate(ejection)[0]
let refit = GeneralizedLinearModel.FitBinomial(single).GetFitOrThrow()
printfn $"%.4f{step.Estimate} %.4f{refit.Coefficients.AsReadOnlySpan()[1]}" // 1.0569 1.0870
```

- The sum of squares of these log odds equals that of the table above, because the two are the same model.
- A row in which every trial has the same outcome has no log odds, so `Fit` throws `ArgumentException`. You can fit the
  model by maximum likelihood or add a number to every count. Adding 0.5 moves the log odds toward zero. In a simulation
  with 20 trials in each row and a true slope of 0.7, the mean estimate was 0.64.
- The two models in `OneStep` must share one response object and one offset object. `RegressionSpec.Without` keeps both.
- The estimates of one step are not those of a refit. Refit the model before you report it.

## Fit from margins

A log-linear model uses the table only through some of its totals, its margins. So you can fit the model if you have
those totals and not the cells, for example from a published report. `Ipf.Fit` does this. Each margin that you give is
one of the largest interactions of the model. The three margins below ask for every pair of factors to be associated.
They are the totals of the injury table, and the call uses the axes `a`, `b` and `c` from the first example.

```csharp
var pairs = CountTable.Create([a, b], [55, 63, 51, 65]);
var byRollover = CountTable.Create([a, c], [80, 38, 60, 56]);
var byEjection = CountTable.Create([b, c], [78, 28, 62, 66]);

void Report(CountTable rolloverTotals)
{
    var answer = Ipf.Fit(MarginProblem.Create([a, b, c], [pairs, rolloverTotals, byEjection]));
    if (answer is MarginFitResult.Regular fitted)
    {
        var severe = fitted.Fit.ConditionalProbabilities(c, "severe").Select(p => $"{p:F4}");
        Console.WriteLine(string.Join(", ", severe));
    }
    else if (answer is MarginFitResult.Failure refused)
    {
        Console.WriteLine($"{refused.Error}: {refused.Conflict?.FirstTotal} and {refused.Conflict?.SecondTotal}");
    }
}

Report(byRollover); // 0.2000, 0.4286, 0.3333, 0.6000
Report(CountTable.Create([a, c], [80, 39, 60, 55])); // IncompatibleMargins: 118 and 119
```

```fsharp
let pairs = CountTable.Create([| a; b |], [| 55L; 63L; 51L; 65L |])
let byRollover = CountTable.Create([| a; c |], [| 80L; 38L; 60L; 56L |])
let byEjection = CountTable.Create([| b; c |], [| 78L; 28L; 62L; 66L |])

let report rolloverTotals =
    let problem = MarginProblem.Create([| a; b; c |], [| pairs; rolloverTotals; byEjection |])

    match Ipf.Fit problem with
    | :? MarginFitResult.Regular as fitted ->
        let severe = fitted.Fit.ConditionalProbabilities(c, "severe") |> Array.map (sprintf "%.4f")
        printfn "%s" (String.Join(", ", severe))
    | :? MarginFitResult.Failure as refused ->
        match refused.Conflict with
        | null -> printfn $"{refused.Error}"
        | conflict -> printfn $"{refused.Error}: {conflict.FirstTotal} and {conflict.SecondTotal}"
    | _ -> failwith "Unexpected margin fit result"

report byRollover // 0.2000, 0.4286, 0.3333, 0.6000
report (CountTable.Create([| a; c |], [| 80L; 39L; 60L; 55L |])) // IncompatibleMargins: 118 and 119
```

The probabilities are those of the first example, 1/5, 3/7, 1/3 and 3/5. In the second call, one severe case has moved.
One margin then has 118 cases without a rollover and the other has 119, so no table has both margins.

The method is iterative proportional fitting. It takes one margin at a time and multiplies the fitted counts of each
total by one factor, so that they add up to it. That disturbs the margins before it a little. One pass over all the
margins is a sweep. The fit repeats sweeps until every margin is right at the same time.

- If you have the cells, use `LogLinear`. A `MarginFit` has no residuals, deviance, Pearson statistic or likelihood,
  because tables with the same margins have the same fitted counts but not the same values of those.
- You can still compare two models if the margins of the larger one contain those of the smaller one. The difference
  between their deviances is 2 Σ μ₁ log(μ₁/μ₀), where μ₁ and μ₀ are the fitted counts of the larger and the smaller
  model. Use the same support and offset for both. The degrees of freedom are the difference between the ranks.
- `CountTable.Project` makes a margin from a full table. A margin can have its axes in any order. Its levels must have
  the same keys in the same order as the axis of the full table.
- `support` excludes impossible cells. A cell is also impossible if a margin excludes its total. An offset has one value
  for each cell, on the log scale. A common shift within a margin total leaves the model unchanged. The fit removes
  such shifts when the offsets are large enough to hide small adjustments.

### When there is no fit

A failure has no fitted counts. `Error` gives the reason.

| Error | Meaning |
| --- | --- |
| `IncompatibleMargins` | Two margins give different values to a total that they share. `Conflict` has both values. |
| `ImpossibleTotal` | A total is positive, but none of its cells can be. `Margin` and `Cell` locate it. |
| `EmptySlice` | A total is zero, but it has possible cells. No finite fit exists. `Margin` and `Cell` locate it. |
| `EmptySupport` | The table has no possible cell, or all of them are forced to zero. |
| `NotConverged` | The last sweep left the question open. `Diagnostics` has the errors of every sweep. |
| `ContradictoryMargins` | Every pair of margins agrees, but no table has all of them. `Support` has the proof. |
| `SupportIndeterminate` | The search for forced zeros did not finish. `Support` has the limit that stopped it. |
| `WorkspaceLimit` | The estimated buffers exceed the limit. |

- If the design fixed a total at zero, exclude its cells with `support`. The other cells can then have a fit. If the
  zero came from the sample, the data cannot determine every parameter of the model. A smaller model can help, or a
  [fit on the boundary](#fit-on-the-boundary). `ContradictoryMargins` and `SupportIndeterminate` occur only if you ask
  for that fit.
- `NotConverged` can mean that the fit needs more sweeps or more precision. It can also mean that the margins
  contradict one another or force a cell to zero. For a small table, `SupportAnalysis.Find` can
  [distinguish these cases](#find-forced-zeros).
- The fit requires the smallest count to exceed the largest correction that the remaining errors could require.
  `Diagnostics` reports both numbers. If rounding could hide a forced zero, the fit adds the totals again and includes
  the lost digits in the bound. Rounding can prevent a fit when a count is below about 10⁻¹³ of the largest total.
  If impossible cells make some totals depend on others, the fit checks those equalities with whole numbers. For
  example, if only the diagonal is possible, each row total must equal its column total, even with a loose tolerance.
  A failed check gives an infinite `LargestCorrection`. The bound can be larger when the possible cells are not
  every combination of some levels.
- `MaxSweeps` defaults to 10,000. `Tolerance` defaults to 10⁻¹² and limits the largest scaled margin error, which
  divides each difference by the larger of one and the given total. The counts can be less accurate than the margins if
  the errors fall slowly from sweep to sweep.

## Fit from column totals

Use `MatrixIpf.Fit` when you have a design X and the totals Xᵀn. Give one row for each possible cell and include any
intercept in X. You can leave out the observed counts n. As with a fit from margins, the totals determine the fitted
counts but cannot give the deviance or the residuals.

For example, three groups have scores −1, 0 and 1 and exposures 1, 2 and 1. There are nine events, with three more in
the last group than in the first. Fit a rate whose log is linear in the score. The rates double at each step, giving
fitted counts of 1, 4 and 4. The design and offset use `Axiotypic.Statistics.Modeling`.

```csharp
var design = new DesignMatrixBuilder(3).Intercept().Continuous<double>("score", [-1, 0, 1]).Build();
var problem = SufficientStatistics.Create(design, [9, 3], Offset.LogExposure([1, 2, 1]));
if (MatrixIpf.Fit(problem) is MatrixFitResult.Regular fit)
    Console.WriteLine($"{fit.Method} {fit.FittedCounts[1]:F1}"); // CoordinateSolve 4.0
```

```fsharp
let design =
    DesignMatrixBuilder(3)
        .Intercept()
        .Continuous<float>("score", ReadOnlySpan [| -1.0; 0.0; 1.0 |])
        .Build()

let offset = Offset.LogExposure(ReadOnlySpan [| 1.0; 2.0; 1.0 |])
let problem = SufficientStatistics.Create(design, ReadOnlySpan [| 9.0; 3.0 |], offset)

match MatrixIpf.Fit problem with
| :? MatrixFitResult.Regular as fit -> printfn $"{fit.Method} %.1f{fit.FittedCounts[1]}"
| :? MatrixFitResult.Failure as failure -> printfn $"{failure.Error}"
| _ -> failwith "Unexpected matrix fit result"
```

- `IndicatorUpdates` means every entry is zero or one. Each column multiplies its selected counts by the ratio of the
  target to their current sum. Successive indicators for all the cells of a margin give one grouped margin update.
- `CoordinateSolve` means some columns need a different step. For each such column x the fit finds a number d so that
  multiplying each mean by exp(dx) gives the required weighted total. It brackets d and solves on the log scale.
  Signed totals can be negative or zero. Indicator columns still use the ratio.
- The default start uses the offset as the log means, zero if omitted. When the offset is large enough to lose small
  updates, the fit first subtracts a linear combination of the columns. This leaves the model unchanged. If the
  remaining offset is still too large, the result is `NumericalFailure`. You can supply positive `initialCounts`.
  Their logs less the offset must be a linear combination of the columns. Otherwise the result is `InvalidStart`.
- A nonzero column with entries of one sign needs a total of that sign. A zero total gives `BoundaryTarget`. A wrong
  sign or a conflict between dependent columns gives `IncompatibleTargets`. A column of zeros needs a zero total.
- Each nonzero column and its total are divided by the largest absolute entry of the column. Singular values above
  10⁻¹³ of the largest count toward the rank. A dependent total must agree within 10⁻¹³ times the largest absolute term
  in its own equation. The check of starting counts uses 10⁻¹³ times the larger of one and the largest absolute log
  count. A large offset cannot relax this check.
- `IpfOptions` controls the sweeps. The fit checks the original equations and reports errors in the scaled units.
  Each column is one margin in `SweepDiagnostics`, and `WorstMargin` is the column index. If a fitted count overflows,
  that sweep has infinite error. The next sweep can still use the finite log counts.
- `NotConverged` keeps the errors but gives no counts. Slow convergence alone cannot tell you whether the targets are
  possible or a zero is forced. `NumericalFailure` means a calculation exceeded the available range or precision.
  For example, a score times a fitted count can be so small that rounding hides a discrepancy in the total.

## Find forced zeros

A fitted table has the same margin totals as the data, for every term of the model. Sometimes every table with those
totals, and no negative numbers, has a zero in the same cell. This guide calls that cell a forced zero. Its fitted
count is zero, the log of zero is minus infinity, and so the parameters have no finite estimate. `LogLinear.Fit`
returns `Separated` for such a table. `SupportAnalysis.Find` shows which cells are the cause, and proves it.

The next table has a count of zero in two opposite corners, cells 0 and 7. Continue with the axes from the first
example.

```csharp
var sparse = CountTable.Create([a, b, c], [0, 9, 14, 6, 11, 8, 5, 0]);
var pairs = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
var support = SupportAnalysis.Find(LogLinearSpec.Create(sparse, pairs, SamplingPlan.FixedTotal));
if (support is SupportResult.Found found)
{
    Console.WriteLine(string.Join(", ", found.ForcedZeros.ToArray())); // 0, 7
    foreach (var item in found.Exclusion)
        Console.WriteLine($"{item.Weight} × {item.Total}"); // 1 × 5, then -1 × 16, then 1 × 11
}
else if (support is SupportResult.Indeterminate stopped)
{
    Console.WriteLine(stopped.Error);
}
```

```fsharp
let sparse = CountTable.Create([| a; b; c |], [| 0L; 9L; 14L; 6L; 11L; 8L; 5L; 0L |])
let pairs = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c))

match SupportAnalysis.Find(LogLinearSpec.Create(sparse, pairs, SamplingPlan.FixedTotal)) with
| :? SupportResult.Found as found ->
    printfn "%A" (found.ForcedZeros.ToArray()) // [|0; 7|]

    for item in found.Exclusion do
        printfn $"{item.Weight} × {item.Total}" // 1 × 5, then -1 × 16, then 1 × 11
| :? SupportResult.Indeterminate as stopped -> printfn $"{stopped.Error}"
| _ -> failwith "Unexpected support result"
```

Every total of two factors is positive here, so a search for empty margins finds nothing. The proof is a weighted sum
of three totals:

| Weight | Total | Cells that it counts |
| --- | --- | --- |
| 1 | 5 with rollover and ejection | 6 and 7 |
| −1 | 16 with rollover and another outcome | 4 and 6 |
| 1 | 11 without ejection and with another outcome | 0 and 4 |

Cells 4 and 6 cancel, so the sum is the fitted count of cell 0 plus that of cell 7. The totals give 5 − 16 + 11 = 0.
Two numbers that are not negative and add up to zero are both zero.

- An observed zero is not always a forced zero. With one observation in cell 7, no zero is forced, and the fitted count
  of cell 0 is positive.
- `Cells` has one finding for each cell of the full table. An impossible cell, or one whose profile is empty, is
  `Inactive` and never a forced zero.
- `Witness` is a table that proves which cells can be positive. Divided by `WitnessScale`, it has the same margin totals
  as the data. It is not an estimate.
- The search uses whole numbers and no tolerance. Separate code checks each proof before you see it. `MarginWeight`
  also gives the axes and position of each total, so you can check a proof yourself. Skip the cells that are `Inactive`
  or that a support mask excludes. They are always zero, so the weights can give them any sum.
- An offset multiplies each fitted count by a positive number, so it does not change the result.
- Do not remove the forced zeros yourself, fit the smaller table and report its p-values as usual. The degrees of
  freedom change, and the usual large-sample results need not hold. A [fit on the boundary](#fit-on-the-boundary) does
  the same calculation and keeps that visible.

If you have only the margins, such as those in a published report, pass a `MarginProblem` with one table for each term
of the model. Margins from different sources can contradict each other. The result is then `Infeasible`, and
`Contradiction` has the weights that prove it. The search allows fractions, so it can find a table for margins that no
table of counts has. Finding one does not show that the margins came from real counts. A margin that you pass twice adds
nothing, unless its totals differ. A cell is `Inactive` if `MarginProblem.Support` excludes it.

`Ipf.Fit` takes the same `MarginProblem`. If it returned `NotConverged`, the search can explain why:

- `Infeasible` means that no table has these margins.
- `Found` with a forced zero means that no finite fit exists.
- `Found` without one means that a finite fit exists. More sweeps can find it, unless its smallest count is too small for
  the arithmetic.

`Indeterminate` means that the search did not finish or that a proof failed its check. It is not evidence for or against
a forced zero. `Cells` keeps what was proved. Set the limits with `SupportOptions`. They cover the whole request, and
the defaults are 256 possible cells, 128 independent equations, 100,000 pivots and 256 MiB of storage. A pivot is one
step of the search.

## Fit on the boundary

If some zeros are forced, no finite coefficients have the largest likelihood. The fitted counts still have a limit. As
the likelihood rises, the fitted counts of the forced zeros go to zero, and the others go to one set of positive counts.
Set `BoundaryHandling` to `BoundaryHandling.Extend` to ask for that limit. The fit first proves which cells are forced
to zero. Then it leaves them out and fits the same model to the others.
[Fienberg and Rinaldo (2012)](https://doi.org/10.1214/12-AOS986) call the result the extended maximum likelihood
estimate.

This example continues the last one.

```csharp
var extend = new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend };
switch (LogLinear.Fit(LogLinearSpec.Create(sparse, pairs, SamplingPlan.FixedTotal), extend))
{
    case TableFitResult.Regular { Fit: var regular }:
        Console.WriteLine($"{regular.DegreesOfFreedom}");
        break;
    case TableFitResult.Extended { Fit: var limit }:
        Console.WriteLine($"{limit.NominalDegreesOfFreedom} and {limit.FaceDegreesOfFreedom}"); // 1 and 0
        // The log means of cells 1 and 0, and the log of the ratio of cell 0 to cell 7.
        var contrast = limit.NominalBasis.Contrast([1, 0, 7], [1, 0, 0, 0, 1, 0, 0, 1, -1]);
        foreach (var estimate in limit.Estimate(contrast))
            Console.WriteLine($"{estimate.Status} {estimate.Value:F3}"); // Finite 2.197, Divergent, Finite 1.754
        break;
    case TableFitResult.Failure failed:
        Console.WriteLine($"{failed.Error}");
        break;
}
```

```fsharp
let extend = LogLinearOptions(BoundaryHandling = BoundaryHandling.Extend)

match LogLinear.Fit(LogLinearSpec.Create(sparse, pairs, SamplingPlan.FixedTotal), extend) with
| :? TableFitResult.Regular as regular -> printfn $"{regular.Fit.DegreesOfFreedom}"
| :? TableFitResult.Extended as extended ->
    let limit = extended.Fit
    printfn $"{limit.NominalDegreesOfFreedom} and {limit.FaceDegreesOfFreedom}" // 1 and 0
    // The log means of cells 1 and 0, and the log of the ratio of cell 0 to cell 7.
    let weights = [| 1.0; 0.0; 0.0; 0.0; 1.0; 0.0; 0.0; 1.0; -1.0 |]
    let contrast = limit.NominalBasis.Contrast(ReadOnlySpan [| 1; 0; 7 |], ReadOnlySpan weights)

    for estimate in limit.Estimate contrast do
        match Option.ofNullable estimate.Value with
        | Some value -> printfn $"{estimate.Status} {value:F3}" // Finite 2.197, then Finite 1.754
        | None -> printfn $"{estimate.Status}" // Divergent
| :? TableFitResult.Failure as failed -> printfn $"{failed.Error}"
| _ -> failwith "Unexpected table fit result"
```

A linear function of the coefficients can have one of three statuses:

- `Finite` means that the cells with positive fitted counts determine it. The log mean of cell 1 is log(9).
- `Divergent` means that it needs the log of a forced zero. The log mean of cell 0 goes to minus infinity.
- `NotEstimable` means that the columns of the model repeat each other. More data in the same cells would not help.

Using a forced zero is not always divergent. This model has no interaction of all three factors. The product of the
means of cells 0, 3, 5 and 6 therefore equals that of cells 1, 2, 4 and 7. That gives the ratio of cell 0 to cell 7 as
(9 × 14 × 11) / (6 × 8 × 5), although both go to zero.

- There are two counts of degrees of freedom. The nominal one is the number of active cells less the rank of their
  design, here 8 − 7. The other uses only the cells with positive fitted counts, here 6 − 6. The rank is a new one,
  because some columns repeat others once the forced zeros are gone.
- An `ExtendedTableFit` has no p-value and no standard error, and `SamplingInference`, `TableComparison` and
  `ModelCriteria` do not accept it. The usual chi-squared reference assumes a large expected count in every cell, and
  cells that were chosen before the data. Here the data chose them.
- A fitted count of zero can mean three things. `Spec.Table.Support` has the impossible cells, `Support.ForcedZeros` the
  forced zeros and `Spec.Sample` the empty profiles. The design in `FaceBasis` leaves out all three.
- A forced zero adds nothing to `Deviance`, `Pearson` or `LogLikelihood`. Its residuals are undefined (`NaN`).
- An observed zero with a positive fitted count is an ordinary cell. If no zero is forced, the result is `Regular`.
- Nothing is added to the counts to avoid a zero, and there is no penalty.
- A table with an observed zero needs a complete search. If a limit stops it, the result is `SupportIndeterminate`, even
  if a finite fit exists. `Failure.Support` has the limit, and `LogLinearOptions.Support` can raise it. A later failure
  keeps the proof there.
- If every count is zero, no cell is left to fit. The result is then `EmptySupport`.
- The log means and the ranks must agree with the proof of the forced zeros. A `RankTolerance` that is much too large can
  break this, and the result is then `RankDeficient`.

`IpfOptions.BoundaryHandling` does the same for a fit from margins. The result is `MarginFitResult.Extended`. Its counts
equal those of `LogLinear` for any table with these margins. Margins alone do not show which counts were zero, so this
always starts a search. The search can also prove that three or more margins contradict each other. That gives
`ContradictoryMargins` instead of `NotConverged`. `MatrixIpf.Fit` refuses the policy, because it has no margins to
search.

`LogLinear.FitScored` accepts the policy. The search uses only the margins, and its forced zeros stay zero for any scores.
Scores can also force zeros that the margins do not. Then no finite fit to the other cells exists, and the result is a
failure. `Estimate` gives the coefficients of the scores as you supplied them.

## Split categories

Sometimes one of several answers is of a different kind from the others. "No injury" differs from "minor" and "severe",
which say how bad an injury was. `SplitCategories.Recode` replaces such an axis by two. The first one says whether there
was an injury, and the second one how bad it was. A person without an injury has no severity. You choose one level to
hold those people, and the other combinations become impossible.

```csharp
var road = TableAxis.Create<string>("road", ["wet", "dry"]);
var injury = TableAxis.Create<string>("injury", ["none", "minor", "severe"]);
var injured = TableAxis.Create<string>("injured", ["no", "yes"]);
var degree = TableAxis.Create<string>("degree", ["minor", "severe"]);
var crashes = CountTable.Create([road, injury], [30, 14, 6, 50, 6, 4]);
var split = SplitCategories.Recode(crashes, injury, injured, degree, [(0, 0), (1, 0), (1, 1)]);
Console.WriteLine(string.Join(", ", split.Counts.ToArray())); // 30, 0, 14, 6, 50, 0, 6, 4

var unrelated = GeneratorSet.Maximal(Generator.Of(road), Generator.Of(injured, degree));
if (LogLinear.Fit(LogLinearSpec.Create(split, unrelated, SamplingPlan.FixedBy(road))) is TableFitResult.Regular whole)
{
    var (pooled, within) = SplitCategories.Partition(whole.Fit, degree);
    Console.WriteLine($"{whole.Fit.Deviance:F3} = {pooled:F3} + {within:F3}"); // 7.837 = 7.541 + 0.296
}
```

```fsharp
let road = TableAxis.Create("road", [| "wet"; "dry" |])
let injury = TableAxis.Create("injury", [| "none"; "minor"; "severe" |])
let injured = TableAxis.Create("injured", [| "no"; "yes" |])
let degree = TableAxis.Create("degree", [| "minor"; "severe" |])
let crashes = CountTable.Create([| road; injury |], [| 30L; 14L; 6L; 50L; 6L; 4L |])
let levels = [| struct (0, 0); struct (1, 0); struct (1, 1) |]
let split = SplitCategories.Recode(crashes, injury, injured, degree, ReadOnlySpan levels)
printfn "%A" (split.Counts.ToArray()) // [|30L; 0L; 14L; 6L; 50L; 0L; 6L; 4L|]

let unrelated = GeneratorSet.Maximal(Generator.Of road, Generator.Of(injured, degree))

match LogLinear.Fit(LogLinearSpec.Create(split, unrelated, SamplingPlan.FixedBy road)) with
| :? TableFitResult.Regular as whole ->
    let struct (pooled, within) = SplitCategories.Partition(whole.Fit, degree)
    printfn $"{whole.Fit.Deviance:F3} = {pooled:F3} + {within:F3}" // 7.837 = 7.541 + 0.296
| _ -> failwith "Expected a regular fit"
```

The model says that the road has no relation to the injury. It has two degrees of freedom, and the same fitted counts and
deviance as in the original table. `Partition` splits the deviance. The first part compares the numbers of people with
and without an injury. The second compares minor and severe injuries among the injured.

- The two parts add up for every fit, but a part is a test statistic only if a model has the same fitted counts. That is
  true here. Fit [road] and [injured] to `split.Project(road, injured)` for the first part, which has one degree of
  freedom. The second part is the deviance of the model with [road, injured] and [injured, degree], which also has one.
- The other axes stay the same objects. A sampling plan that fixes their totals works for both tables.
- `Partition` also accepts a boundary fit. A forced zero adds nothing to either part, and the result has no p-value.

## Fit paired comparisons

In the Bradley-Terry model, the odds that the first item wins equal its strength divided by its opponent's strength.
Each item's score is the natural log of its strength, so the score difference gives the log odds. In this example,
C beat A four times and lost once. All three pairs agree with strengths of 1, 2 and 4 for A, B and C. The fitted
odds for C against A are 4 to 1, so its win probability is 4/5.

Give each pair once, with zero-based item positions followed by their respective win counts. The first row below
puts C first, so its four wins come first too.

```csharp
var items = TableAxis.Create<string>("winner", ["A", "B", "C"]);
PairedComparison[] pairs = [new(2, 0, 4, 1), new(1, 2, 2, 4), new(0, 1, 1, 2)];
var binary = PairedComparison.BradleyTerry(items, pairs, Coding.Sum()).GetFitOrThrow();
Console.WriteLine($"{binary.FittedValues[0]:F1}"); // 0.8

var contests = SplitCategories.PairWinner(items, pairs);
if (LogLinear.Fit(contests) is TableFitResult.Regular result)
    Console.WriteLine($"{result.Fit.ConditionalProbabilities(items, "C")[0]:F1}"); // 0.8
```

```fsharp
let items = TableAxis.Create("winner", [| "A"; "B"; "C" |])
let pairs = [| PairedComparison(2, 0, 4, 1); PairedComparison(1, 2, 2, 4); PairedComparison(0, 1, 1, 2) |]
let binary = PairedComparison.BradleyTerry(items, ReadOnlySpan pairs, Coding.Sum()).GetFitOrThrow()
printfn "%.1f" binary.FittedValues[0] // 0.8

let contests = SplitCategories.PairWinner(items, ReadOnlySpan pairs)

match LogLinear.Fit(contests) with
| :? TableFitResult.Regular as result -> printfn "%.1f" (result.Fit.ConditionalProbabilities(items, "C")[0])
| _ -> failwith "Expected a regular fit"
```

Adding the same number to all scores leaves the odds unchanged. By default A has score zero. Use
`Coding.Treatment("B")` to fix B at zero. With `Coding.Sum()` the scores sum to zero. The coefficients here are
−ln 2 and 0 for A and B. C has score ln 2, the negative of their sum.

`PairWinner` fixes the number of contests for each pair. Only the two opponents can win. A possible winner stays
in the table even with no wins. A pair with no contests stays in the table but contributes to neither fit. Both
methods reject a positive `Ties` count with `NotSupportedException`.

If the items fall into groups with no contests between them, the binary fit returns `RankDeficient`. No comparison
tells us the relative scores of the groups. Otherwise, draw an arrow from each winner to each opponent it beat.
If one item cannot reach another along the arrows, some group never lost to anyone outside it. Raising all its
scores together always improves the likelihood. There is no finite best score, so the fit returns `Separated`.
See [Hunter (2004), assumption 1](https://doi.org/10.1214/aos/1079120141). To examine the forced zeros, fit the table
with [`BoundaryHandling.Extend`](#fit-on-the-boundary).

## Test with every possible table

Most tests of a model compare a statistic with a chi-squared distribution. That is an approximation, and it can be poor
if the counts are small. An exact test needs no approximation. It lists every table that has the same totals as the
data, works out how likely each one is if the model is true, and adds up the probabilities of those at least as extreme.

Here ten patients had one of three treatments. The counts are invented.

```csharp
var treatment = TableAxis.Create<string>("treatment", ["A", "B", "C"]);
var outcome = TableAxis.Create<string>("outcome", ["worse", "same", "better"]);
var patients = CountTable.Create([treatment, outcome], [2, 0, 2, 2, 0, 2, 0, 2, 0]);
var unrelated = LogLinearSpec.Create(patients, GeneratorSet.Maximal(Generator.Of(treatment), Generator.Of(outcome)),
    SamplingPlan.FixedBy(treatment));

var problem = ConditionalProblem.Create(unrelated);
switch (ExactConditional.Test(problem, TableOrdering.Deviance))
{
    case ExactResult.Complete { Test: var test } result:
        Console.WriteLine($"{result.TableCount} {test.Statistic:F2} {test.PValue:F3}"); // 49 10.01 0.086
        break;
    case ExactResult.Failure { Error: var error }:
        Console.WriteLine($"No answer: {error}");
        break;
}
```

```fsharp
let treatment = TableAxis.Create("treatment", [| "A"; "B"; "C" |])
let outcome = TableAxis.Create("outcome", [| "worse"; "same"; "better" |])
let patients = CountTable.Create([| treatment; outcome |], [| 2L; 0L; 2L; 2L; 0L; 2L; 0L; 2L; 0L |])
let terms = GeneratorSet.Maximal(Generator.Of(treatment), Generator.Of(outcome))
let unrelated = LogLinearSpec.Create(patients, terms, SamplingPlan.FixedBy(treatment))

let problem = ConditionalProblem.Create(unrelated)

match ExactConditional.Test(problem, TableOrdering.Deviance) with
| :? ExactResult.Complete as result ->
    printfn $"{result.TableCount} %.2f{result.Test.Statistic.Value} %.3f{result.Test.PValue}" // 49 10.01 0.086
| :? ExactResult.Failure as failure -> printfn $"No answer: {failure.Error}"
| _ -> ()
```

The deviance is 10.01 with 4 degrees of freedom. The chi-squared approximation gives a p-value of 0.040. The exact
p-value is more than twice as large.

- **What is fixed.** `ConditionalProblem.Create` takes a model and fixes the totals that determine its fit. It can also
  take only the margins, as a `MarginProblem`, or any whole-number sums of the counts, as `IntegerStatistics`. Include
  every total that the design fixed.
- **What counts as extreme.** `TableOrdering` offers the probability of a table, its Pearson statistic and its deviance.
  For this table they give 0.147, 0.040 and 0.086. Choose one before you see the data. The last two need a decomposable
  model with no offset and no impossible cells. The probability works for every problem.
- **What to report.** The result keeps the order as `Ordering`, or the tail as `Tail` if you compare two models. Report
  it with the p-value.
- **The smallest p-value.** No p-value can be smaller than the probability of the least likely table. If only one table
  is possible, it is 1.
- **Every table.** `ExactConditional.Enumerate` returns the tables themselves with their probabilities.
- **Offsets.** An offset for a cell multiplies the weight of a table by e to the power of the offset, once for each
  count in the cell. Give an offset only for effects that you know.

### Compare two models exactly

`ExactConditional.Compare` asks whether a model needs something more. The totals of the smaller model stay fixed. Each
table with those totals has a value of the statistics that the larger model adds. The test adds up the probabilities of
the tables with the same value, and only then puts the values in order.

Here three groups of five people had different doses. The added statistic is the total dose of those who improved.

```csharp
var dose = TableAxis.Create<int>("dose", [0, 5, 20]);
var improved = TableAxis.Create<string>("improved", ["no", "yes"]);
var trial = CountTable.Create([dose, improved], [5, 0, 4, 1, 1, 4]);
var noEffect = LogLinearSpec.Create(trial, GeneratorSet.Maximal(Generator.Of(dose), Generator.Of(improved)),
    SamplingPlan.FixedBy(dose));

var totalDose = IntegerStatistics.Create(6, [0, 0, 0, 5, 0, 20]);
if (ExactConditional.Compare(ConditionalProblem.Create(noEffect), totalDose, ExactTail.Upper)
    is ExactResult.Complete { Test: var trend } search)
{
    // 21 18 85 0.0087
    Console.WriteLine($"{search.TableCount} {trend.OutcomeCount} {trend.IntegerStatistic} {trend.PValue:F4}");
}
```

```fsharp
let dose = TableAxis.Create("dose", [| 0; 5; 20 |])
let improved = TableAxis.Create("improved", [| "no"; "yes" |])
let trial = CountTable.Create([| dose; improved |], [| 5L; 0L; 4L; 1L; 1L; 4L |])

let noEffect =
    LogLinearSpec.Create(trial, GeneratorSet.Maximal(Generator.Of(dose), Generator.Of(improved)), SamplingPlan.FixedBy(dose))

let totalDose = IntegerStatistics.Create(6, ReadOnlySpan [| 0L; 0L; 0L; 5L; 0L; 20L |])

match ExactConditional.Compare(ConditionalProblem.Create(noEffect), totalDose, ExactTail.Upper) with
| :? ExactResult.Complete as search ->
    let trend = search.Test
    // 21 18 85 0.0087
    printfn $"{search.TableCount} {trend.OutcomeCount} {trend.IntegerStatistic.Value} %.4f{trend.PValue}"
| _ -> ()
```

- **Direction.** With one added statistic, `ExactTail.Upper` looks for more improvement at higher doses. `Lower`,
  `Doubled` and `ProbabilityOrder` are the other choices.
- **Two models.** `Compare(reduced, full)` takes two `LogLinearSpec` values and compares the totals of the larger one.
  It orders them by probability, because several totals have no single direction. The larger model must contain the
  smaller one.
- **Fractions.** Scores such as 1/3 go in `IntegerStatistics.FromRatios`, which makes them whole without rounding. There
  is no version for floating-point scores, because rounding would decide which tables tie.
- **The whole distribution.** `Enumerate` and then `GroupBy` give the probability of each value. `Test` on the result
  gives the same p-value as `Compare`.
- **Tables and groups differ.** The order of the groups can give another p-value than the order of the tables. The first
  asks about the added statistics, and the second about any difference from the smaller model.

### Limits on the search

The number of tables grows fast. Two factors with four levels each and 24 observations can share their totals with
34,000 tables. The `EnumerationBudget` stops a search after 1,000,000 states or 256 MiB. A state is the start, or a
value tried in a cell that has more than one possible value. If a search stops, the result is a `Failure` with no
p-value. The tables that it found so far say nothing about the rest. If the token is canceled, the call throws
`OperationCanceledException` instead.

`EnumerationError` also covers problems that no budget can solve. `NoTable` means that the margins contradict each
other, or that only fractions satisfy them. `InfiniteSupport` means that the fixed sums allow counts of any size.
`UnprovenSupport` means that the check for this gave up. That can happen if no single sum limits more than 256 of the
cells, or if there are more than 128 independent sums.

Without an offset, the weights are whole numbers, so every tie is found and each probability is rounded only once. With
an offset, the weights are rounded. If the order is that of the probabilities, the test then counts a table as a tie if
rounding could hide one, and `UnresolvedProbability` gives the total probability of those tables. This also applies to
counts so large that a weight would need more than about 80,000 digits. The other orders and tails never leave a tie in
doubt.

## Fit a response with several classes

Use one row per profile, with the class counts in the order of the class axis. For example, the first group below
has two Yes, three No and five Undecided responses. The design can include continuous predictors. For a count table
use `CategoricalResponseSpec.FromTable` to match the profiles to the design.

```csharp
using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

var choice = TableAxis.Create<string>("choice", ["Yes", "No", "Undecided"]);
var counts = Response.Multinomial([[2, 3, 5], [5, 4, 6]]);
var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1]).Build();
var spec = CategoricalResponseSpec.Create(choice, counts, design);
var fit = MultinomialLogit.Fit(spec, referenceClass: 2).GetFitOrThrow();
var odds = fit.LogOdds(design, 0, 1); // log(2/3) and log(5/4)
var decided = BinaryComparison.Pool(spec, [0, 1], [2]).GetFitOrThrow();
var stages = ContinuationRatio.Fit(spec, [2, 0, 1]).GetFitOrThrow();
```

```fsharp
open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables

let choice = TableAxis.Create("choice", [| "Yes"; "No"; "Undecided" |])
let counts = Response.Multinomial(ReadOnlySpan [| [| 2; 3; 5 |]; [| 5; 4; 6 |] |])
let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.; 1. |]).Build()
let spec = CategoricalResponseSpec.Create(choice, counts, design)
let fit = MultinomialLogit.Fit(spec, referenceClass = 2).GetFitOrThrow()
let odds = fit.LogOdds(design, 0, 1)
let decided = BinaryComparison.Pool(spec, ReadOnlySpan [| 0; 1 |], ReadOnlySpan [| 2 |]).GetFitOrThrow()
let stages = ContinuationRatio.Fit(spec, ReadOnlySpan [| 2; 0; 1 |]).GetFitOrThrow()
```

`Predict` returns probabilities in axis order, one row at a time. Use `design.Schema` to transform new data. A row with
no trials adds no information or degrees of freedom. You can predict there if its logits are finite. Before using
estimates, check for missing data, rank deficiency, separation and failure to converge. The dense joint solver allows
256 MiB of numerical workspace and 100 steps.

`Separated` usually means that some change of the coefficients, made larger and larger, always increases the likelihood.
There are then no finite estimates. This often happens when a class never occurs in one group. With counts (5, 2, 0) at
x = 0 and (3, 4, 6) at x = 1, `MultinomialLogit.Fit` gives `Separated` for every reference class. A zero count alone does
not settle it, because a predictor with more values can still have finite estimates.

`CumulativeLogit.Fit` also gives `Separated` if a category between two others never occurs at all. The likelihood then
grows as the cuts on each side of it move together. They can meet at a finite value, but the category then has a
probability of zero. Other data whose cuts meet at the maximum give `NotConverged`.

If the steps of a joint fit stop early, an exact search looks for such a change. It uses the stored value of each
predictor, so two values that differ only by rounding, such as 0.1 + 0.2 and 0.3, do not tie. The steps themselves ignore
differences that small. `NotConverged` then usually means one of three things:

- The estimates are finite, but too extreme to calculate.
- The maximum is on a boundary where two cumulative curves meet.
- The search reached its limit on work or memory. A large problem can do that, for example 44 coefficients on 10
  continuous predictors with 300 rows.

- **Joint nominal fit.** By default each class except the reference gets its own coefficients on every design
  column. To restrict the model, give `classColumns` one list per class, empty for the reference. `LogOdds`
  uses the full covariance across classes and rows. Changing the reference preserves predictions for the
  unrestricted design. With restrictions, changing the reference can change the model.
- **Comparisons.** `AdjacentLogit.Contrast` uses an existing fit. `AdjacentLogit.Fit` estimates common slopes for
  successive pairs. `Pool` drops classes outside the two lists. In the example the first stage compares
  Undecided with decided, then the second compares Yes with No among those who decided. The product of the
  conditional likelihoods includes all multinomial constants. `OneVsRest.Fit` gives separate binary results
  whose probabilities need not sum to one.
- **Ordered classes.** Put classes in increasing order on the axis. `CumulativeLogit.Fit` models the log odds of a
  response at or below each cut as a threshold minus a common linear predictor. A positive shared slope therefore favors
  higher classes, as in the Bayesian `OrderedLogistic`. The thresholds replace any design intercept.
  `OrdinalConstraints.Nonparallel` allows selected slopes to vary and restricts prediction to the training rows and a
  finite set of additional rows. The cuts must stay ordered on all those rows, including empty profiles. An optimum on a
  crossing boundary gives no regular fit. `CumulativeLogit.Separate` fits each partition on its own. The fitted curves
  may cross. In these fits a positive slope raises the odds of a class at or below the cut.
- **Retrospective samples.** When class totals are fixed, include an intercept and use `RetrospectiveLogit.Fit`.
  `Partial` models sample class given profile. The extended likelihood gives each observed profile a free intercept.
  Eliminating it gives the same slopes. `ProfileProbabilities()` gives profile probabilities within each class. Empty
  profiles have zero probability. `PopulationContrast` removes the log sample size ratio and adjusts covariance for
  fixed class totals. At new rows `Allocate` weights each class probability by its prior divided by the class total,
  then normalizes. Only known sampling fractions identify population intercepts through this API.

## Map a two-way table

A test of independence says whether the rows and columns of a table are related. A map helps you see how. Two types give
each row and each column a point.

- `CorrespondenceAnalysis` compares percentages. Two rows are close if their counts have the same proportions, however many
  observations each row has.
- `ResidualMap` shows how far each count is from the one that independence expects. Its unit is the Pearson residual, the
  difference divided by the square root of the expected count. Larger tables have larger residuals.

This example has the main news source of 750 people. The counts are invented.

```csharp
var age = TableAxis.Create<string>("age", ["18 to 34", "35 to 59", "60 and over"]);
var source = TableAxis.Create<string>("source", ["online", "television", "radio", "print"]);
var people = CountTable.Create([age, source], [110, 30, 50, 10, 60, 90, 110, 40, 30, 130, 30, 60]);

var analysis = CorrespondenceAnalysis.Fit(people);
var first = analysis.SingularValues[0] * analysis.SingularValues[0];
Console.WriteLine($"{analysis.TotalInertia:F3} {first / analysis.TotalInertia:F2}"); // 0.258 0.81
var points = analysis.Rows.Principal;
for (var i = 0; i < age.LevelCount; i++)
    Console.WriteLine($"{age.Levels<string>().Keys[i]}: {points[i, 0]:F2} {points[i, 1]:F2}");
// 18 to 34: -0.66 -0.18
// 35 to 59: -0.01 0.27
// 60 and over: 0.53 -0.18

var map = ResidualMap.Fit(people);
var residual = map.Rows[0, 0] * map.Columns[0, 0] + map.Rows[0, 1] * map.Columns[0, 1];
Console.WriteLine($"{residual:F2}"); // 7.76
```

```fsharp
let age = TableAxis.Create("age", [| "18 to 34"; "35 to 59"; "60 and over" |])
let source = TableAxis.Create("source", [| "online"; "television"; "radio"; "print" |])
let counts = [| 110L; 30L; 50L; 10L; 60L; 90L; 110L; 40L; 30L; 130L; 30L; 60L |]
let people = CountTable.Create([| age; source |], counts)

let analysis = CorrespondenceAnalysis.Fit(people)
let first = analysis.SingularValues[0] ** 2.0
printfn $"%.3f{analysis.TotalInertia} %.2f{first / analysis.TotalInertia}" // 0.258 0.81
let points = analysis.Rows.Principal

for i in 0 .. age.LevelCount - 1 do
    printfn $"{age.Levels<string>().Keys[i]}: %.2f{points[i, 0]} %.2f{points[i, 1]}"
// 18 to 34: -0.66 -0.18
// 35 to 59: -0.01 0.27
// 60 and over: 0.53 -0.18

let map = ResidualMap.Fit(people)
let residual = map.Rows[0, 0] * map.Columns[0, 0] + map.Rows[0, 1] * map.Columns[0, 1]
printfn $"%.2f{residual}" // 7.76
```

The inertia measures how much the percentages differ between rows. It is Pearson's statistic for independence divided by
the number of observations. The first dimension has 81% of it and separates the youngest group from the oldest. The second
separates the middle group from the other two. For the first cell, independence expects 53.3 people and the table has 110,
which gives the residual of 7.76.

- **Test first.** Chance alone also gives a map. `ChiSquaredTest.Independence` in `Axiotypic.Statistics` asks whether there
  is anything to show.
- **Distances.** With `Principal` coordinates, compare rows with rows, or columns with columns. The distance between a
  row and a column has no meaning.
- **Which levels matter.** `Contributions` gives the share of a dimension's inertia that comes from each level.
  `SquaredCosines` gives the share of a level's distance from the average that a dimension shows. Here the middle group
  has 0.0004 on the first dimension, so a map of that dimension alone would place it near the average, where it is not.
- **Fewer dimensions.** `MaxDimensions` keeps the first ones. `RetainedInertia` and `RetainedPearson` say how much they
  show. The singular values and the distances from the average still cover all dimensions. `RankTolerance` also leaves out
  a dimension if its singular value is at most that share of the largest. The default leaves out only rounding and
  dimensions almost as small.
- **What is arbitrary.** The signs of a dimension can be reversed for rows and columns together. If two singular values
  are equal, their two dimensions can also be turned together. Do not keep one and drop the other.
- **Order.** Row *i* of each result is level *i* of its axis. A row or column with no counts has no percentages, so a table
  that has one is refused. With `OmitEmptyLevels`, it keeps its position and its coordinates are undefined (`NaN`).
- **Impossible cells.** Independence expects some counts in every cell. A table with an impossible cell is refused.
- **More than two axes.** `MultipleCorrespondenceAnalysis` maps the levels of all axes. Or use `Project` to add up the
  table over the others. The map then describes that sum, which can hide or reverse a pattern within them.

### Map several factors

`MultipleCorrespondenceAnalysis` maps two or more factors. It gives a point to each category and each row.
`CompleteIndicator.FromTable` makes one row per cell with a positive count and uses the count as its frequency.
These invented counts describe how 240 people travel to work, where they live and the hours they work.

```csharp
var transport = TableAxis.Create<string>("transport", ["car", "bicycle", "train"]);
var home = TableAxis.Create<string>("home", ["city", "suburb", "country"]);
var hours = TableAxis.Create<string>("hours", ["full time", "part time"]);
var workers = CountTable.Create([transport, home, hours],
    [4, 2, 30, 12, 38, 14, 26, 18, 8, 10, 3, 5, 22, 4, 28, 6, 8, 2]);

var indicator = CompleteIndicator.FromTable(workers);
var plane = MultipleCorrespondenceAnalysis.Fit(indicator, new MapOptions { MaxDimensions = 2 });
foreach (var value in plane.SingularValues)
    Console.Write($"{value * value:F2} "); // 0.52 0.42 0.33 0.24 0.15
Console.WriteLine();
var places = plane.Categories.Principal;
for (var column = 0; column < indicator.ColumnCount; column++)
{
    var axis = indicator.Axes[indicator.AxisByColumn[column]];
    var level = axis.Levels<string>().Keys[indicator.LevelByColumn[column]];
    Console.WriteLine($"{level}: {places[column, 0]:F2} {places[column, 1]:F2}");
}
// car: -0.95 -0.40
// bicycle: 1.16 -0.66
// train: 0.20 1.23
// city: 1.18 -0.02
// suburb: -0.24 0.55
// country: -0.96 -0.71
// full time: -0.16 0.40
// part time: 0.37 -0.92
```

```fsharp
let transport = TableAxis.Create("transport", [| "car"; "bicycle"; "train" |])
let home = TableAxis.Create("home", [| "city"; "suburb"; "country" |])
let hours = TableAxis.Create("hours", [| "full time"; "part time" |])
let journeys = [| 4L; 2L; 30L; 12L; 38L; 14L; 26L; 18L; 8L; 10L; 3L; 5L; 22L; 4L; 28L; 6L; 8L; 2L |]
let indicator = CompleteIndicator.FromTable(CountTable.Create([| transport; home; hours |], journeys))

let plane = MultipleCorrespondenceAnalysis.Fit(indicator, MapOptions(MaxDimensions = Nullable 2))

for value in plane.SingularValues do
    printf $"%.2f{value * value} " // 0.52 0.42 0.33 0.24 0.15

printfn ""
let places = plane.Categories.Principal

for column in 0 .. indicator.ColumnCount - 1 do
    let axis = indicator.Axes[indicator.AxisByColumn[column]]
    let level = axis.Levels<string>().Keys[indicator.LevelByColumn[column]]
    printfn $"{level}: %.2f{places[column, 0]} %.2f{places[column, 1]}" // The same points as in C#
```

The first dimension has cars and the country at one end, and bicycles and the city at the other. The second has trains,
suburbs and full-time hours at one end.

- **How much is a lot.** With three factors that are not related at all, every dimension would have an inertia of 1/3.
  Look at the dimensions above that, which are the first two here. The total is always (J − Q)/Q for J categories of Q
  factors, so it says nothing about the data.
- **Rare categories.** A category that n of N people have is at a squared distance of N/n − 1 from the center. So a rare
  one is always far out. Check its `Contributions` before you read much into a dimension.
- **Only pairs count.** The category points depend on the two-way tables alone, which `CrossProducts` returns. Suppose
  that people answer three yes-or-no questions, and each person says yes to none or two of them. Two answers then decide
  the third. Yet if the four possible sets of answers are equally common, every two-way table has equal counts, as for
  answers at random. The category points are the same too. To look for a relation between three factors, fit a
  log-linear model.
- **Rows of data.** `CompleteIndicator.FromRows` takes the position of each level, with −1 for a missing one.
  `MissingLevelHandling` says whether to refuse it, leave out the row, or give the factor a category for missing levels.
  Leaving out rows can change the picture if the missing answers have a pattern.
- **Repeated rows.** Rows with the same categories have the same point. `Merge` puts them together, which takes less
  time and memory. `RowByInput` finds the row of each person.
- **Unused levels.** A level that nobody has is refused, unless `OmitEmptyLevels` leaves it out.

## Workspace

`MaxWorkspaceBytes` defaults to 256 MiB. [TableWorkspace](TableWorkspace.cs) estimates numeric buffer payloads
before building either matrix. With c candidates and p = min(m, c), it allows 4mc + 8mp doubles for the builder,
candidate and retained designs, rank work, count solver and thin factorizations. It adds 4cp + 12p² doubles for
alias projections, factors, rotations and covariance, plus row, cell, column and axis buffers. This conservative
estimate includes buffers from different phases. It excludes .NET object overhead and caller-owned inputs.

At 65,536 rows and 128 retained columns the design, three solver matrices and rotation alone require 268,566,528
bytes. That request exceeds the default before the other buffers are counted. Raising the limit does not remove
array bounds or the solver's per-cell Int32 constraint. Fixed totals and observed table counts use Int64.

For m active cells, rank r and q positive fixed totals, `SamplingInference.From` needs about 4mr + 2r² + rq doubles at
once. That is below the estimate for the fit, so it has no limit of its own. It keeps (m + r)(r − q) + m of them.
`TableComparison.Nested` needs about 3mr, with the rank of the larger model, and keeps none.

`CategoricalWls.Fit` and `FitWithin` use the estimate for `LogLinear.Fit`, which is more than they need. Above the limit
they return `TableWlsResult.Failure` with `WorkspaceLimit` and the number of bytes, before they allocate an array for the
cells.

For N cells, of which m are possible, and g margins with t totals in all and at most L in any margin, `Ipf.Fit` counts
2m + N + t + 3L doubles, m(1 + g) + g four-byte indices and m + 2t one-byte flags. That is about 37 MB for a complete
1,000 × 1,000 table with row and column totals.

The fit needs no design matrix if the possible cells are every combination of some levels, as when only whole rows
or columns are missing. Otherwise, add the larger of the estimates for the design matrix and the exact check of
dependent totals. The latter uses [SupportWorkspace](SupportWorkspace.cs) with the number of candidate columns as
the limit on independent equations.

When no design matrix is needed, the fit can subtract large offsets exactly with integers. If the spacing between
adjacent doubles at any possible cell's offset exceeds 10⁻¹², add L four-byte indices and one integer per possible
cell. Allow 16 bytes per integer plus space for 2,098 + g bits, rounded up to whole 64-bit words.

For a [fit on the boundary](#fit-on-the-boundary), `MaxWorkspaceBytes` limits the sum of the estimates for the full
and reduced tables. The search for forced zeros comes first and frees its storage. It must stay within the same
limit and within `SupportOptions.MaxWorkspaceBytes`.

`MatrixIpf.Fit` with m rows and c columns budgets 6mc + 16(m + c) doubles for the scaled design, singular value
decomposition, constraint checks and sweep buffers. As for `Ipf.Fit`, the error history takes one more double per sweep.

A map has the same default limit, in `MapOptions.MaxWorkspaceBytes`. All maps check the estimated space for residuals,
the decomposition and the result before allocating residuals. A two-way map that omits empty levels first checks a lower
bound before allocating the margins, then uses them to count the active levels.

A table of 1,024 rows and columns, the largest square one that the default limit on cells allows, needs about 160 MB.
A smaller `MaxDimensions` can lower the estimate. The cancellation token has no effect during the decomposition.

`SupportAnalysis` allows one row for each independent equation and one for the objective. The columns represent the
possible cells, the independent equations and the total. At the default limits that is at most 129 × 385 whole numbers,
or about 397 kB as Int64. If a number does not fit in Int64, the search starts again with `BigInteger`, which needs
more memory and time.

`SupportOptions.MaxWorkspaceBytes` limits an estimate of what the search holds at once, not the total that it allocates.
[SupportWorkspace](SupportWorkspace.cs) makes the estimate before the search stores an equation. It adds these parts:

- 64 bytes per possible cell for the grand total and another 64 per possible cell for each distinct set of margin axes
- 384 bytes for each equation, 256 for each possible cell and 40 for each cell of the full table
- the rows and columns above, once as Int64 and once as `BigInteger`

A mask can leave few possible cells in a very large table. `MaxCells` allows that, but the 40 bytes for each cell of the
full table still limit its size. The estimate leaves out the separate array in which a `BigInteger` keeps a large number.

`EnumerationBudget.MaxWorkspaceBytes` limits the same kind of estimate for `ExactConditional`. The search starts with 64
bytes for each weight that is not zero in a fixed sum, 256 for each possible cell and each sum, and 16 for each cell of
the full table. It adds 16 for each cell and each sum whenever it goes one choice deeper. With an offset, the logs take
16 for each count that a cell can have. The Pearson statistic and the deviance take 96 bytes for each cell and 8 more
for each margin in its fitted count. If two Pearson statistics are too close for doubles, whole numbers settle the
order, and each cell can need one with the digits of every fitted count. `Enumerate` also keeps each table and its
weight. `Compare` keeps each group, the added statistics, and up to 48 bytes for each cell in each sum to check that
they are new. On one machine a search of a million states took between one and three seconds.

[contrast]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/compare-profiles.html
[table]: https://axiotypic.github.io/axiotypic-dotnet/guides/modeling/tabulate-counts.html#compile-a-hierarchical-count-model
