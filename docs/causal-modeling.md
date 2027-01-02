# Causal modeling with directed graphs

**Design proposal.** Let a researcher draw a directed acyclic graph (DAG), ask a question and check an existing model
before fitting it. Keep the graph independent of data and inference. Use the same check for frequentist and Bayesian
regression. Show the path behind a diagnostic on the graph.

The central choice is **what the model claims to describe**. A model for how a student passes an exam may need
practice as an input. A regression for the total effect of tutoring should leave practice out if tutoring changes how
much the student practices. A single `IsConsistent(model)` cannot give a useful answer to both questions.

The guides to [graphs and adjustment](../causal/src/Axiotypic.Causal/README.md),
[model checks](../causal/src/Axiotypic.Causal.Modeling/README.md),
[regression](../causal/src/Axiotypic.Causal.Regression/README.md),
[Bayesian regression](../causal/src/Axiotypic.Causal.Bayesian/README.md) and
[diagrams](../causal/src/Axiotypic.Causal.Plot/README.md) have runnable examples, and so does the
[worked calculation](#check-the-calculation-with-existing-libraries). The graph library also checks front-door sets,
lists implied independencies and exchanges graphs with DAGitty. Both fitters support logistic regression.
The Regression adapter also fits Gaussian outcomes, and the model check can advise on precision for least squares.
The [implementation plan](causal-modeling-plan.md) includes proposals for further work.

## One graph, two checks

Suppose a school wants to know how much its pass rate would change if every student received the same tutoring
program, compared with no student receiving it. Take the same students, exam and time frame in both cases. Assume
one student's tutoring does not affect another student's outcome.

```mermaid
flowchart LR
    S[Prior attainment] --> T[Tutoring]
    S --> Y[Passed]
    T --> Y
    T --> M[Practice]
    M --> Y
    T --> R[Survey reply]
    Y --> R
```

An arrow means that the first variable can directly affect the second, given the other variables in this graph.
The school assumes that prior attainment is the only shared cause of tutoring and passing. Practice takes place
after tutoring starts. Students hear their result before they decide whether to answer a survey. These assumptions
are open to challenge. For example, family resources might affect both tutoring and passing even among students
with the same prior attainment. Prior attainment may also affect practice directly. That would require a further
arrow and would change which inputs belong in the practice equation.

The term **parent** means a variable with an arrow into another variable. A descendant is a variable we can reach
by following one or more arrows forward. When we **adjust** for a variable, we compare students with the same value
of that variable and average the comparisons over a chosen population.

### Build and inspect the graph

```csharp
using Axiotypic.Causal;

var graph = new DagBuilder();
var prior = graph.AddObservedVariable("prior");
var tutoring = graph.AddObservedVariable("tutoring");
var practice = graph.AddObservedVariable("practice");
var passed = graph.AddObservedVariable("passed");
var reply = graph.AddObservedVariable("reply");

graph.AddArrow(prior, tutoring);
graph.AddArrow(prior, passed);
graph.AddArrow(tutoring, practice);
graph.AddArrow(practice, passed);
graph.AddArrow(tutoring, passed);
graph.AddArrow(tutoring, reply);
graph.AddArrow(passed, reply);
var dag = graph.Build();

var parents = dag.Parents(passed);                           // prior, tutoring, practice
var question = dag.TotalEffect(tutoring, passed);
var choices = question.MinimalAdjustmentSets(maxResults: 8); // One minimal set, {prior}
var check = question.CheckAdjustment(prior);                 // Pass
```

An observed variable is one the researcher can measure. Only a check that uses it needs a column. To explore the
alternative explanation, call `graph.AddLatentVariable("resources")` and add arrows from it to tutoring and passing
before building the graph. A latent variable stays in every path search. For adjustment, the researcher must observe the
treatment, the outcome and every variable in the adjustment set. In this alternative graph no observed set blocks the
path through resources.

### Check an existing formula

Import `Axiotypic.Statistics.Modeling` for the [formula API](../site/guides/modeling/write-a-formula.qmd)
and `Axiotypic.Causal.Modeling` for the two checks.
The frame `students` has one row per student. Both predictors are integers coded 0 or 1. The product includes their
main effects and their interaction, so the difference can vary with prior attainment.

```csharp
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + t * s);
var spec = recipe.Bind(students);

var outcome = question.CheckOutcome(spec);        // Pass for adjustment
var local = dag.CheckMechanism(passed, spec);     // Parent "practice" omitted
```

`CheckOutcome` asks whether the **actual inputs** support adjustment for this particular total effect. Here the
model averages over practice as it occurs under each tutoring choice. `CheckMechanism` compares the inputs with
the direct causes of passing. It reports the missing parent even if the researcher only wants to check a single
equation. Neither call runs a fit.

| Predictors for passing, besides an intercept | Total effect of tutoring by adjustment | Direct inputs to the passing mechanism |
| --- | --- | --- |
| Tutoring | Fails with `OpenBackDoor`. The path `tutoring <- prior -> passed` remains open. | `OmittedParent` for prior attainment and for practice. |
| Tutoring, prior | Passes. Prior attainment blocks that path. | `OmittedParent` for practice. |
| Tutoring, prior, practice | Fails with `BlockedCausalPath`. Holding practice fixed blocks part of the effect. | Matches all parents. |
| Tutoring, prior, reply | Fails with `OutcomeDescendant` and `OpenedCollider`. Conditioning on a survey reply can create an association between its causes. | `UnexpectedInput` for the reply, a child of the outcome, and `OmittedParent` for practice. |
| Prior, practice | Fails with `TreatmentAbsent`. There is no tutoring input to vary. | `OmittedParent` for tutoring. |

The [catalog](#codes-for-the-first-release) defines each code in the table. The checks concern variables. A correct set
of inputs can still give poor predictions. The graph alone cannot choose a link function, decide which interactions to
fit or establish that a coefficient differs from zero. Adding practice to the regression does not by itself identify a
direct effect.

### Fit the comparison

For a new analysis, bind the formula and retain the raw predictor values in one step. This lets the library form two
sets of prediction rows from the same students. A check of a previously bound specification can still explain the
inputs, but the specification alone cannot supply the original frame.

```csharp
// Also import Axiotypic.Statistics.Bayesian, Axiotypic.Causal.Regression, Axiotypic.Causal.Bayesian and Axiotypic.Causal.Plot.
var binding = question.BindOutcome(recipe, students);
var comparison = binding.RequirePlan().Compare(treated: 1, control: 0);

var estimate = comparison.FitLogistic();
var draws = comparison.SampleLogistic(prior: new Normal(0, 2), options: new NutsOptions(8128));

var diagram = CausalPlot.Diagram(dag).Highlight(binding.Report);
if (estimate.Summary.Count > 0 && draws.Posterior.CheckSampling().Passed)
{
    var effects = CausalPlot.Effects(estimate.Summary, draws.Summary);
    Console.Write(effects);
}
```

The target is the fixed set of training students, with equal weight per student. The binding supplies a plan only
when both the graph check (`Report`) and the data and scope check (`DataReport`) pass. Use `TryGetPlan` to branch on
that decision or `RequirePlan()` to throw an exception that retains both reports. `DataReport.Status` keeps a check that
never ran (`NotEvaluated`) apart from a pass, a failure and an unsupported specification (`Unverified`). Without a
predictor for the treatment, for example, nothing can test its support. `Compare` accepts the two observed
treatment levels in either order, including observed spellings of a category. The results retain the original fit
or posterior, diagnostics and the named comparison. A failed fit leaves the graph check intact. Inspect the
diagnostics before interpreting a result. An empty summary cannot be plotted.

Use the same objects from F#. A function that inspects a model only needs a graph, two variables and a specification.

```fsharp
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let inspect (dag: Dag) tutoring passed (spec: RegressionSpec) =
    let question = dag.TotalEffect(tutoring, passed)
    question.CheckOutcome(spec), dag.CheckMechanism(passed, spec)

let compare (dag: Dag) tutoring passed students =
    let t = Formula.Continuous<int>("tutoring")
    let s = Formula.Continuous<int>("prior")
    let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + Formula.Cross(t, s))
    let binding = dag.TotalEffect(tutoring, passed).BindOutcome(recipe, students)
    binding.RequirePlan().Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)
```

Keep the ordinary methods callable without operators. Add F# pipeline functions only where they save repeated code.

## What each check can establish

| Check | Evidence | Limit |
| --- | --- | --- |
| Graph | Unique variable identities, well formed arrows, no directed cycle, optional time order | The graph can omit a cause or reverse an arrow. |
| Identification | A rule derives an expression for the intervention from observable quantities under the graph's assumptions. | The available data may be too sparse to estimate it. |
| Model | The declared dependencies match a mechanism or the chosen estimation method. | A model can miss curvature, interactions or measurement error. |
| Data | Names, types, missing values, row counts, treatment support and specific independence tests | The data alone cannot establish the causal direction or rule out hidden causes. |
| Fit | Rank, convergence, uncertainty and prediction checks | Good predictions and precise estimates can coexist with causal bias. |

In Pearl's notation, `P(Y | do(T = 1))` describes exam results in a population where we give everyone tutoring.
`P(Y | T = 1)` describes students who actually received tutoring. Their prior attainment can differ from the
population's. [Pearl, sections 3.2 and 3.3](https://doi.org/10.1214/09-SS057) explains the intervention and adjustment
rules. [Hernán and Robins, chapter 3](https://miguelhernan.org/s/hernanrobins_WhatIf_19aug26.pdf#page=36)
describes the assumptions the investigator must defend. In particular, a student's observed result under tutoring
must represent the program we propose to assign. The graph cannot check that two schools use the same program.

### Graph construction and queries

Use a builder to collect declarations. Give each variable an owner and a stable, ordinal, case-sensitive ID. Display
labels, layout positions and data column aliases are separate. Reject empty and duplicate IDs, foreign handles,
self-loops and duplicate arrows. Preserve isolated variables. A failed edit must leave the prior graph usable.

`TryBuild` returns all independent faults it can diagnose. `Build` is the throwing convenience method. Freeze a
snapshot with integer indices and incoming and outgoing adjacency lists. Use a topological sort to put each parent
before its children. On failure, find a specific cycle in the remaining graph with an iterative depth-first search.
Report, for example, `tutoring -> practice -> passed -> tutoring`. Check declared time ordering independently. For
feedback over time, let the researcher name distinct measurements, such as practice before and after tutoring.

Expose parents, children, ancestors, descendants, topological order, directed reachability and d-separation. Keep
treatment, outcome and adjustment choices on the query. A variable can play different roles in other questions.
Store no model coefficients, priors or plot coordinates in the graph.

### Paths and adjustment

A path can follow arrows in either direction. A **collider** is an internal node where two arrowheads meet on that
path. For example, tutoring and passing both point to survey reply. Conditioning on reply means restricting a
comparison to students with the same reply status. This can make the two causes appear related even if we remove
their other connections.

A path is open given a set Z if every internal node that is not a collider lies outside Z and each collider either
belongs to Z or has a descendant in Z. Two endpoints are d-separated if no path is open. Under the graph's assumptions,
this implies conditional independence. An open path allows dependence without requiring it.

Implement `dag.IsDSeparated(a, b, given)` with a queue. Mark the ancestors of the conditioned variables, including
the variables themselves. Start at the first endpoint as if arriving from a child. Track each pair of node and
arrival direction once. Require disjoint endpoints and conditioning variables.

| Arrival | Continue to parents | Continue to children |
| --- | --- | --- |
| From a child | If outside Z | If outside Z |
| From a parent | If marked | If outside Z |

Time is linear in the graph size and the length of the conditioning sequence. Space is linear in the graph size.
Keep predecessors for one open trail and the directed routes from colliders to the descendants that open them.
Limit separate requests for simple paths. Their number can grow exponentially, and the search can work for a long
time between two of them. Let a caller cancel at any step of it.

Keep an open trail apart from a **directed path**, which follows every arrow forward. A common cause gives an open trail
without a directed path. Conditioning on a mediator can close every trail and leave the directed path in place.

For one treatment T and one outcome Y, use the [adjustment criterion](https://arxiv.org/abs/1203.3515). A **causal
path** follows arrows forward from T to Y. A passing set gives a valid adjustment formula under the graph's assumptions
when the required conditional distributions exist. In particular, each treatment value needs support at the adjustment
values in the target population. For a failing set, adjustment can give a wrong answer even if the graph is correct.

1. Require distinct, observed endpoints T and Y before checking a supplied set or searching for sets. Identical
   endpoints and a handle from another graph are mistakes in the call, so throw `ArgumentException`. If either endpoint
   is latent, report an unsupported query and name that endpoint. The adjustment formula needs `P(Y | T, Z)`, which the
   observed data cannot supply in that case. Return no formula or estimation plan.
2. Find the **forbidden** variables. These are the variables on a causal path, other than T, and all their descendants.
   Where T reaches Y, Y is one of them. Where no causal path exists, no variable is forbidden. Check that every member
   of Z is observed, distinct from T and from Y, and outside this set. In the example, practice lies on a causal path
   and reply is a descendant of passing, so both fail this check.
3. Temporarily hide the **first arrow of each causal path**. Each is an arrow out of T that leads on to Y. Keep the
   other arrows out of T. Test whether Z d-separates T and Y in this **proper back-door graph**, where only
   non-causal paths remain. Keep latent variables in the traversal.
4. On success, return Z, the rule, the graph and the formula for averaging the outcome predictions. On failure, show a
   forbidden variable or an open path with its arrow directions. Explain the original graph separately when a forbidden
   variable also opens a path, as reply does here.

An intervention view hides **incoming** arrows to T. Reversing these two graph operations would invalidate the check.

[Pearl's back-door criterion, definition 3](https://www.cs.columbia.edu/~blei/fogm/2020F/readings/Pearl2009a.pdf#page=19)
is the rule that most texts teach. It forbids every descendant of T and hides every arrow out of T. Each set that passes
it also passes the adjustment criterion, so a report can still name an open back-door path. The back-door criterion is
sufficient only. In `T -> Y` with `T -> D`, the set {D} is valid, and that criterion rejects it. Accept such a set and
attach an advisory, because D usually costs precision.

T may have no causal path to Y. The graph then implies that the total effect is zero. Report that on the question with
`NoCausalPath`, and keep the adjustment queries available, because a valid set lets the data test the implication. No
variable is forbidden in that case, so a descendant of the outcome can be a necessary member of the set. In
`Y -> D -> T` the only valid set is {D}, which blocks `T <- D <- Y`.

A latent endpoint still returns a question, so that a caller can ask why it is unsupported. Checks and searches
return the endpoint report with no formula. `HasAdjustmentSet()` returns false.

```csharp
var hidden = alternative.TotalEffect(resources, passed); // resources is latent in this graph
if (!hidden.IsSupported)
{
    var why = hidden.Report;                             // LatentEndpoint, naming resources
}
```

To check whether any adjustment set exists, take the observed ancestors of T and Y in the proper back-door graph and
remove T, Y and the forbidden variables. If any observed set is valid,
[this one is](https://doi.org/10.1016/j.artint.2018.12.006). One linear-time reachability test gives an exact answer
without enumerating the minimal sets.

`FindAdjustmentSet()` returns one [minimal separator](https://proceedings.mlr.press/v115/van-der-zander20a.html)
of T and Y in the proper back-door graph if one exists among the eligible variables.
`MinimalAdjustmentSets` uses the same search, branching on which members to exclude from the next separator.
Declaration order breaks ties. A minimal set has no valid proper subset. Different minimal sets can have different
sizes, costs and precision. Adding a variable to a valid set can open a path.

Bound both work and output. Distinguish a valid empty set, no valid set, a list that a limit cut short and an
unsupported query. `MinimalAdjustmentSets` reports separately whether any valid set exists and whether the list is
complete. In `T <- A -> B -> Y` with `T -> Y`, both {A} and {B} are minimal. A limit of one returns one of them and
reports that adjustment is possible and the list is incomplete. Where exactly one minimal set exists, the same limit
returns a complete list. A graph with no adjustment set can still identify the effect by another rule. Never choose
the first set silently.

Offer the [optimal set](https://doi.org/10.1111/rssb.12451) as a named choice where T reaches Y. It holds the parents of
the variables on a causal path, other than T, less T itself and the forbidden variables. In the example it is {prior}.
Where every variable is observed, T reaches Y and some set is valid, this set is valid too, and no valid set gives a
smaller asymptotic variance in a linear model fitted by least squares. The result needs the causal path. In
`Y -> D -> T` the same formula gives the empty set, which leaves `T <- D <- Y` open. Return no optimal set where T
cannot reach Y, or where one of those parents is latent, because the graph may not have one. Pass every set that the
library recommends through `CheckAdjustment` before returning it. The
[same criterion](https://jmlr.org/papers/v18/16-319.html) extends to graph types that stand for several DAGs. Add those
with their own tests.

### Check mechanisms and whole models

A **structural causal model** adds a rule for each variable to the graph. For example, `Y = f(S, T, M, U)` says
how prior attainment S, tutoring T, practice M and other background influences U determine passing Y. The researcher
specifies which rules remain unchanged when another variable is set by intervention. A graph alone gives no pass
probabilities.

When the graph includes all shared causes and the remaining background influences, or disturbances, are independent,
the joint distribution is a product. Each term gives a variable's distribution conditional on its parents. A root
has no parents. For the example, R denotes a survey reply.

```text
P(S,T,M,Y,R) = P(S) P(T | S) P(M | T) P(Y | S,T,M) P(R | T,Y)
```

A local check compares the response and declared direct inputs with one factor. Return unexpected inputs as errors.
For omitted parents, report the extra restriction. A distribution that ignores one allowed input can still factor
according to the graph. Require exact coverage by default for an equation intended to implement every arrow. Allow
an explicit review mode that reports omissions without rejecting the factorization. Neither mode proves that an
input has a nonzero causal effect.

```csharp
var m = Formula.Continuous<int>("practice");
var mechanism = Formula.Bernoulli("passed")
    .On(Formula.Intercept + t * s + m).Bind(detailedRecords);
var report = dag.CheckMechanism(passed, mechanism);
```

The proposed whole-system API would combine several such checks.

```csharp
var system = dag.Mechanisms()
    .EmpiricalRoot(prior, detailedRecords)
    .Equation(tutoring, assignmentSpec)
    .Equation(practice, practiceSpec)
    .Equation(passed, mechanism)
    .Equation(reply, surveySpec);
var joint = system.CheckComplete();
```

A complete check needs exactly one source for each variable, aligned units, compatible value domains and explicit
assumptions about disturbances. Each latent cause also needs a distribution or a model. Flag dependence between
disturbances that the graph does not represent. Shared parameters alone do not establish a shared disturbance.
A partial system can pass local checks and still lack the mechanisms needed for simulation.

Under an intervention, replace the treatment equation by a constant. Draw the other variables in topological order.
Practice can now change with tutoring. Drawing the outcomes of two interventions this way gives population
distributions. For a counterfactual about one student, specify how the same unobserved inputs generate both outcomes,
infer those inputs given the evidence, then change the equation and predict. Separate conditional regressions do
not determine that coupling.

## Bind models without guessing their meaning

[RegressionSpec](../numerics/src/Axiotypic.Statistics.Modeling/RegressionSpec.cs) is the common input to
[Regression](../numerics/src/Axiotypic.Statistics.Regression/GeneralizedLinearModel.cs) and
[Bayesian observation](../bayesian/src/Axiotypic.Statistics.Bayesian/Model.cs). Named formulas, series formulas and the
design builder all reach this type. Inspect it after binding. Keep a report of the mapping so a user can review which
inputs the check counted.

| Existing information | How the check uses it |
| --- | --- |
| `Response.Name`, family, link | Require the intended outcome and a supported observation unit. A response built from values with no name takes a default name, `response` or `successes`. The bound specification does not record who chose the name, so treat a default name as ambiguous until the caller maps it. |
| [DesignSchema](../numerics/src/Axiotypic.Statistics.Modeling/DesignSchema.cs) terms and their `Inputs` | Take the union of source variables. The intercept contributes none. An interaction uses both sources. An indicator column for a category adds no variable. |
| `DesignInput.Name`, `ItemType`, centers, scales and coding | Match unique ordinal names by default. Preserve the fitted encoding. Reject ambiguous aliases, type conflicts and unsupported levels. Never split a display label at punctuation. |
| `Varying`, group indices and local designs | List grouping variables and all local inputs. A varying intercept does not by itself justify adjustment for a group. Require an explicit within-group or population target in a later adapter. |
| `Offset`, `BinomialResponse.Trials`, `TrialsName` | Identify extra dependencies and the unit of analysis. A count of trials can change the weights. Read the denominators themselves, because a common denominator has no `TrialsName`, whether it is one or five. An exposure can itself change with treatment. Decline these fits until the analysis specifies their meaning. |
| `Missing`, row counts and caller-supplied unit IDs | Report missing inputs and mismatches. Equal lengths do not establish row identity. Do not drop incomplete rows or silently restrict the target population. |

A precomputed column such as `log_income` needs declared source variables and a rule for recalculating it. Even if the
source is known, a coarse income band may leave confounding within each band. Record any claim that an encoding
preserves the information needed for adjustment. The library cannot detect that a caller mislabeled a column.

For the first outcome adapter, require the exposure and take all other predictor variables as the proposed Z. If the
researcher supplied Z explicitly, require an exact match and report the differences. Check the actual set even if it
contains a known minimal set. A valid extra predictor need not be a parent of the outcome. For example, in
`T <- A -> B -> Y`, with `T -> Y`, either A or B alone blocks the back-door path.

```csharp
var names = VariableMap.Create()
    .Map(prior, "baseline_band")
    .Map(passed, "exam_pass");
var review = question.AdjustFor(prior).CheckOutcome(existingSpec, names);
```

Map from graph variables to source names once. Use the map for checking, prediction and plot labels. For an existing
specification, accept an explicit target frame only after checking names, levels, source rules and treatment support
against training evidence. Report missing evidence if the original inputs cannot be recovered. A saved
[regression fit](../numerics/src/Axiotypic.Statistics.Regression/RegressionFit.cs) lacks training observations. A saved
posterior cannot by itself prove which data or priors generated its draws.

### Bayesian models built without formulas

The Bayesian computation graph describes arithmetic, priors and likelihoods. An arrow from a coefficient to a mean
does not make the coefficient a cause in the study. A parameter can be shared across equations. A causal variable
can appear in several expressions or be hidden in an array.

Offer two levels of support.

- Have the fixed-effect adapter build the observation from the checked specification. Retain that exact specification
  and register the comparison before sampling. Report this check as covering that observation.
- Let authors of custom models declare named mechanisms, their inputs, unobserved disturbances and any extra
  predictors. Check those declarations against the graph. Mark dependencies that come from opaque code as
  `Unverified`. Even `Model.Observe` can accept an additional predictor outside the specification. A declaration
  alone cannot certify the compiled model or a custom log density.

### Diagnostics and data checks

Return a typed report with a scope, rule, outcome, severity, stable code, involved variables, model term or row,
directed edges for a path, and a sentence explaining a possible correction. Distinguish `Pass`, `Fail` and `Unverified`.
Report unsupported operations and incomplete searches explicitly. Do not give an unchecked plan the same type as a plan
ready to fit. The [catalog](#codes-for-the-first-release) lists the codes.

```text
OpenBackDoor       Tutoring <- Prior attainment -> Passed remains open.
                   Include prior attainment or justify a different graph.
BlockedCausalPath  Practice lies on Tutoring -> Practice -> Passed.
                   Remove practice from this adjustment set to keep the mediated effect.
UnverifiedInput    The extra Bayesian predictor has no declared sources.
                   Declare its inputs before relying on this check.
```

A useful data check follows from the example graph. Among students with the same tutoring status, practice should
be independent of prior attainment. Conditioning on tutoring blocks `prior -> tutoring -> practice`. Passing blocks
`prior -> passed <- practice` as a collider. A direct arrow from prior attainment to practice would remove this
implication. The four-cell example below lacks practice data, so this implication is untested.

`dag.ImpliedIndependencies(maxResults)` lists observed pairs and a smallest observed separating set for each.
The proposed `TestImplications` operation would test these statements against data. Start with partial correlations
under a joint Gaussian model or tests on discrete tables with adequate counts. Report effect sizes, uncertainty,
sample size, conditioning set, method, multiplicity policy and skipped tests.
A violation may reflect measurement, selection or a bad statistical test. Agreement cannot establish direction. For
example, `A -> B -> C` and `A <- B -> C` imply the same separation of A and C given B.

### Codes for the first release

A diagnostic carries one of three results. `Fail` means that the requested check did not pass, and the diagnostic names
what the check needs and lacks. It does not always mean a biased effect. An input that matches no variable fails the
check of the mapping, and says nothing about whether the effect exists. `Unverified` means that the check could not read
part of the model, so it could not decide. Neither result gives a plan to fit. An **advisory** leaves a pass in place
and says something about precision or about the meaning of a result. A report fails if any diagnostic fails. Otherwise
it is unverified if any diagnostic is. Tests compare codes, variables and paths, never sentences.

| Code | Raised by | Result | Meaning |
| --- | --- | --- | --- |
| `EmptyId`, `DuplicateId`, `ForeignHandle`, `SelfLoop`, `DuplicateArrow` | `TryBuild` | `Fail` | The builder rejects a declaration, and the diagnostic names it. |
| `Cycle` | `TryBuild` | `Fail` | Arrows lead from a variable back to itself. The diagnostic holds one such cycle. |
| `TimeOrder` | `TryBuild` | `Fail` | An arrow points from a later measurement to an earlier one. |
| `LatentEndpoint` | `TotalEffect` and reports on the question | `Fail` | A latent treatment or outcome makes the question unsupported. The diagnostic names the endpoint. |
| `NoAdjustmentSet` | `FindAdjustmentSet`, `MinimalAdjustmentSets`, `CheckOutcome` | `Fail` | No set of observed variables passes the criterion. Another rule may still identify the effect. |
| `ResponseMismatch` | `CheckOutcome`, `CheckMechanism` | `Fail` | The response is not the outcome of the question, or not the variable of the mechanism. |
| `TreatmentAbsent` | `CheckOutcome` | `Fail` | No input holds the treatment, so there is nothing to vary. |
| `UnknownInput` | `CheckOutcome`, `CheckMechanism` | `Fail` | An input matches no variable, so the mapping cannot be checked. The graph says nothing about it. |
| `LatentInput` | `CheckAdjustment`, `CheckOutcome`, `CheckMechanism` | `Fail` | A member of a supplied set, or an input, is a variable that the graph declares latent. |
| `SetMismatch` | `CheckOutcome` and `BindOutcome` after `AdjustFor`, `BindOutcome` on a checked formula | `Fail` | The inputs differ from the set that the researcher declared or checked. The diagnostic lists the differences. |
| `OpenBackDoor` | `CheckAdjustment`, `CheckOutcome` | `Fail` | A path with no collider stays open. Such a path enters the treatment. The diagnostic lists observed variables that would block it. |
| `OpenedCollider` | `CheckAdjustment`, `CheckOutcome` | `Fail` | The diagnostic lists every input that is a collider on the reported open path or descends from one. |
| `BlockedCausalPath` | `CheckAdjustment`, `CheckOutcome` | `Fail` | An input lies on a causal path, so the model holds part of the effect fixed. |
| `OutcomeDescendant` | `CheckAdjustment`, `CheckOutcome` | `Fail` | An input is forbidden as a descendant of the outcome. This applies where the treatment reaches the outcome. Where it cannot, no variable is forbidden. |
| `MediatorDescendant` | `CheckAdjustment`, `CheckOutcome` | `Fail` | An input descends from a mediator but lies off the causal paths and does not descend from the outcome. Conditioning on it can bias the estimate. |
| `UnexpectedInput` | `CheckMechanism` | `Fail` | An input is not a parent of the response. |
| `OmittedParent` | `CheckMechanism` | `Fail`, or an advisory in review mode | A parent of the response is not an input, which restricts the factor. |
| `MissingValues` | `CheckOutcome`, `BindOutcome` | `Fail` | A row lacks a value that the comparison needs. No row is dropped. |
| `EmptyStratum` | `BindOutcome` | `Fail` | A target stratum holds one treatment level only, so the comparison has no support there. |
| `NonBinaryTreatment` | `BindOutcome` | `Fail` | The treatment column does not hold exactly two observed levels under the training encoding. |
| `PostTreatmentInput` | `BindOutcome` | `Fail` | An adjustment variable is a descendant of the treatment. The first release estimates with baseline variables only. The graph report keeps its result, and the binding gives no plan. |
| `UnnamedResponse` | `CheckOutcome`, `CheckMechanism` | `Unverified` | The response carries a default name, `response` or `successes`. The specification does not record whether the author chose it, so its identity is ambiguous. Map it to a variable. |
| `UnsupportedTerm` | `CheckOutcome`, `CheckMechanism`, `BindOutcome` | `Unverified` | The check cannot interpret a dependency or encoding, such as an offset, a varying term or grouped counts. Binding also requires a supported outcome, discrete baseline inputs and distinguishable treatment levels. |
| `UnverifiedInput` | `WithUnverifiedInput` on a report | `Unverified` | A predictor comes from code that the check cannot read, and it has no declared sources. |
| `NoCausalPath` | `TotalEffect` and reports on the question | Advisory | No causal path leads from the treatment to the outcome, so the graph implies a total effect of zero. Adjustment checks stay available, and no optimal set is offered. |
| `TreatmentDescendant` | `CheckAdjustment`, `CheckOutcome` | Advisory | A treatment descendant is outside the forbidden set and opens no path in this check. Review whether the set needs it. `BindOutcome` declines it with `PostTreatmentInput`. |
| `TreatmentInteraction` | `CheckOutcome` | Advisory | The treatment main effect depends on the coding and reference of another input. Include the interaction when predicting at other values. |
| `ConditionalOddsRatio` | `CheckOutcome` | Advisory | The logit coefficients describe conditional log odds in the fitted coding. For a binary treatment coded −1 and +1, the contrast at the reference values is twice the main coefficient. Average paired predictions to compare probabilities. |
| `PrecisionCost` | `CheckOutcome` | Advisory | An input is likely to make the treatment coefficient less precise, and the set stays valid without it. This applies to a Gaussian outcome and a model with an intercept and one linear term for each input. |
| `PrecisionGain` | `CheckOutcome` | Advisory | An observed variable that is not an input is likely to make the treatment coefficient more precise, and the set stays valid with it. The same limits apply. |

Give each input one code for what it is, in this order: `BlockedCausalPath`, `OutcomeDescendant`, `MediatorDescendant`.
Add `OpenedCollider` where the input also opens a path. Report at most one path for each of the two path codes, the
first in a stable order, because a graph can have very many open paths. Some mistakes are in the call and carry no code.
A call throws `ArgumentException` for a handle from another graph, for identical endpoints, for a set that holds an
endpoint, and for treatment values in `Compare` that are equal or that the data lack.

The formula of the example passes with `TreatmentInteraction` and `ConditionalOddsRatio`, which is why the example
averages predictions. Its treatment coefficient is `log(8/3)`, about 0.981. That is the log odds ratio in the lower
attainment group, where prior attainment is 0. For the higher group, add the interaction coefficient, which gives
`log(12/7)`, about 0.539. Neither number is the change of 0.15 in the pass probability.

The two advisories on precision each suggest one change to a valid set S. Write T for the treatment and Y for the outcome.

| Code | Conditions |
| --- | --- |
| `PrecisionCost`, for Z in S | Z is separated from Y given T and the rest of S. Z is not separated from T given the rest of S. |
| `PrecisionGain`, for an observed W outside S | S with W is valid. W is separated from T given S. W is not separated from Y given T and S. |

Theorem 3.4 of [Henckel, Perković and Maathuis](https://arxiv.org/abs/1907.02435v2) says that neither change raises the
asymptotic variance of the treatment coefficient. Theorem 3.9 says that S stays valid without Z. Both numbers come from
version 2 of the preprint, and the [published article](https://doi.org/10.1111/rssb.12451) can differ. The last condition
of each rule leaves out variables that would change nothing.

The theorems cover least squares in a linear model with independent errors, so each message names that estimator. They
compare models with an intercept and one linear term for each variable. Following the advice can raise the variance in
other models:

| Model | Change | Variance of the treatment coefficient, times the number of rows |
| --- | --- | --- |
| No intercept, in `T -> Y <- W` | Add W | Rises from 401/200 to 8/3 |
| Product `A * Z`, in `U -> A -> Z -> T -> Y <- U` | Remove Z | Rises from 57/35 to 500/303 |
| Z as a factor of six levels, in the same graph | Remove Z | Rises from 1 to 500/303 |

`PrecisionTests.cs` describes the distributions behind these numbers. Give no advice for such a model, for another
outcome family, or in a report that fails or is unverified. A factor of two levels has one column, so it counts as a
linear term. The check cannot see how the reader would add W, so the message asks for one linear term.

A test of directed paths alone gets both wrong. In `U -> Z -> T -> Y` with `U -> Y` and latent U, every directed path
from Z to Y passes through T. Yet Z is the only observed variable that blocks `T <- Z <- U -> Y`, so a warning against
it would be wrong. In `Z -> T -> Y`, Z is also an indirect cause of the outcome, and advice based on directed paths would
contradict itself.

Each finding holds for one change. In `T -> Z -> W <- U -> Y` with `T -> Y` and latent U, a model with T and Z gets both
advisories. Removing Z and adding W together opens the path through W, so tell the reader to check again after each
change. No advisory does not mean that no set is better. In the same graph a model with T alone gets neither, but adding
both Z and W can lower the variance. `OptimalAdjustmentSet` offers no set there, because U is a latent parent of Y. It
also offers none if the treatment cannot affect the outcome, although the two advisories can still appear.

The [catalog of good and bad controls](https://doi.org/10.1177/00491241221099552) separates a gain in precision from the
amplification of bias, and it supplies test graphs for the codes that concern an input. Later stages add codes with
their features.

## Check the calculation with existing libraries

Run the [C# reference example](causal-modeling-reference.cs) from the repository root.

```shell
dotnet run --file docs/causal-modeling-reference.cs -c Release --
```

The [calculation](TutoringExample.cs) expands the invented counts into individual outcomes, checks the chosen inputs,
fits the same specification twice and writes an SVG in memory. It runs independently of the graph library. The
[reference test](../eng/test/Axiotypic.Engineering.Tests/TutoringExampleTests.cs) runs the calculation with a short
chain and checks the probability difference at each draw.

| Prior attainment | No tutoring | Tutoring | Difference in pass rates |
| --- | ---: | ---: | ---: |
| Lower | 4/20 = 20% | 32/80 = 40% | +20 points |
| Higher | 56/80 = 70% | 16/20 = 80% | +10 points |
| Observed mix | 60/100 = 60% | 48/100 = 48% | −12 points |
| Same 50/50 mix in both groups | 45% | 60% | +15 points |

Students with lower prior attainment make up 80% of the tutored group and 20% of the other group. **Standardization**
gives each attainment group the same weight under both choices. Here the calculation is
`0.5 × (0.40 − 0.20) + 0.5 × (0.80 − 0.70) = 0.15`. The reversal is arithmetic. A causal interpretation still needs
the stated assumptions.

For a binary treatment, let `m(t, z)` be the fitted mean for treatment t and adjustment values z. For a fixed target
population with normalized weights w, calculate the following quantity.

```text
Average difference = sum over students i of w[i] × (m(1, z[i]) − m(0, z[i]))
```

1. Snapshot the raw inputs when binding. Require discrete baseline inputs and both treatment levels in every target
   stratum. An empty cell rules out this comparison. Observed overlap alone cannot establish that every student
   could receive either treatment.
2. Set treatment to 1 and 0 in separate copies. Apply the same training `DesignSchema.Transform` to both. This
   recomputes interactions and respects centering and coding. Do not refit the formula or edit an encoded column.
3. Average the paired differences on the outcome scale. The reference uses `PredictMean` on both designs. The
   logistic adapters also use the linear predictors to preserve small differences when both probabilities round
   to the same value. The treatment coefficient here is a conditional log odds ratio at prior attainment 0.

### Uncertainty in the two fits

**Frequentist.** The interaction gives one fitted probability per cell. For independent students and fixed target
weights, the four sample proportions give a check on the standard error. Sum `p(1 − p)/n` over the four cells, take
the square root and divide by two. This gives 0.0735. The approximate 95% confidence interval is [0.0059, 0.2941].

The example also uses the delta method. This approximates the change in the answer for small changes in the fitted
coefficients. Each logistic prediction contributes `p(1 − p) × design row` to its derivative. Average the paired
differences of these derivatives and use the result as weights for `Contrast.Linear`. Take only the standard error
from that contrast. Center the interval on the probability difference. This preserves the covariance of the two
predictions. For a bootstrap, recompute the whole comparison per refit and disclose failures. The current
[PairsBootstrap](../numerics/src/Axiotypic.Statistics.Regression/PairsBootstrap.cs) summarizes coefficients or linear
contrasts. It needs an extra calculation per replicate for this nonlinear comparison.

**Bayesian.** The example assigns independent Normal priors with mean 0 and standard deviation 2 to the four logit
coefficients. At each joint draw it computes both sets of probabilities with
[RegressionExpressions](../bayesian/src/Axiotypic.Statistics.Bayesian/RegressionExpressions.cs), then records their average
difference with `Model.Deterministic`. Keep draws paired. Averaging coefficients first generally changes the answer.

With seed 8128, four chains, 500 warmup iterations and 1,000 retained draws per chain, one run gave a posterior mean
of 0.1272 and a central 95% credible interval of [−0.0194, 0.2591]. For the difference, rank-normalized R-hat was
1.0006 and effective sample sizes were 1,967 for the bulk and 2,636 for the tails. The sampler reported no divergences
or depth limits reached. These checks describe sampling behavior. The prior and uncertainty calculation differ from
the frequentist analysis. Neither interval accounts for uncertainty about the graph or the chosen target mix.

## Plot the assumptions and the estimates

Use two kinds of output. A graph diagram has directed edges, labels and layout constraints. An effect plot has
quantitative axes, values and uncertainty. Share the observation names, query and report between them.

```csharp
var layout = DagLayout.Layered(dag).Pin(prior, x: 160, y: 40);
var original = CausalPlot.Diagram(dag).WithLayout(layout);
var problem = original.Highlight(question.CheckOutcome(unadjustedSpec));
var intervention = original.Intervene(tutoring, value: 1);

var picture = problem.Layout(size, textStyle).Picture;
SvgWriter.Write(picture, stream);
```

- Put causes before their effects, from top to bottom or from left to right. Order each layer to reduce crossings,
  and let a long arrow pass between nodes. Measure labels before placing nodes. Route arrows to the node boundary.
  Pass the same page size to keep positions fixed across views. Without a size, the layout looks for a small page
  that fits. Its bounded search can miss a smaller page.
- Show observed and latent nodes with different outlines. Label the treatment and outcome. Mark adjusted nodes with
  a second outline. Emphasize the exact path from the report. Keep arrowheads even when the traversal runs backward.
- The adjustment and intervention views omit different arrows. Each view has its own caption and lists the omitted
  arrows in `HiddenArrows`. The text summary includes nodes, arrows, decisions and highlighted paths.
- Return a [Drawing picture](../drawing/src/Axiotypic.Drawing/README.md) for a diagram. Use
  [Drawing.Text](../drawing/src/Axiotypic.Drawing.Text/README.md) for labels and `SvgWriter` for export. Let the
  caller supply the font. Compose the diagram and the laid-out plot with `PictureBuilder.DrawPicture`.
- Return a [Plot figure](../plot/src/Axiotypic.Plot/README.md) and the underlying numeric rows for estimates. Start with
  the two standardized probabilities or means as points. In a second panel, layer the differences over `Mark.RangeY`
  with `caps: true`. Label each interval as confidence or credible, with its level if known. Show the target, units,
  direction of subtraction and zero reference for differences.

Later plots can show treatment overlap, differences by subgroup, response curves and sensitivity to a changed arrow.
Recompute the analysis for each graph. If an alternative has no supported adjustment set, show its diagnostic instead
of drawing an effect at zero.

## Design choices

| Option | What it makes easy | Cost or limit | Recommendation |
| --- | --- | --- | --- |
| Extend `Formula` with causal arrows | Describe one equation next to its terms. | A predictor may be an adjustment variable, a proxy or an interaction input. No formula describes all omitted causes. | Keep names and operators for statistical terms. |
| Read the Bayesian expression graph as a causal graph | Inspect computations without another declaration. | Parameters, transformations and distributions have different roles from study variables. Frequentist analyses would need a second implementation. | Inspect declared dependencies only. |
| Define an independent DAG and check existing models | Review assumptions without data and reuse a graph across questions and fitters. | Requires a reliable map between variables and model inputs. | Start here. |
| Generate equations from the DAG | Avoid omissions in simulations and whole-system models. | The graph cannot determine a distribution, functional form, coding, prior or disturbance model. | Later, offer editable templates with explicit choices. |
| Start with a text language | Copy diagrams from other tools. | Parsing, quoting, positions and unsupported edge types complicate error handling. | Start with handles and named methods. Add a strict import and export subset later. |
| Start with the back-door criterion | Follow most textbooks, with a short proof to review. | It rejects some valid sets, so its answers differ from DAGitty's. A second rule would arrive later with a second set of names. | Use the adjustment criterion from the start. Name back-door paths in the reports. |

[DAGitty](https://dagitty.net/manual-3.x.pdf) is a useful reference for minimal sets, paths and implied independencies.
[DoWhy](https://www.pywhy.org/dowhy/v0.13/user_guide/causal_tasks/estimating_causal_effects/index.html) separates
identification from estimation and sensitivity checks. Adopt that separation and let existing Axiotypic libraries
own their models, fitting options and diagnostics. Neither tool needs to be a runtime dependency.

### Project boundaries

Use a [family](development.md#layout-of-a-family) under `causal/`. A graph user should be able to ask an independence
question without installing a sampler or a drawing library. Keep all dependency arrows pointing from the new
adapters to the existing libraries.

| Project | References and responsibility |
| --- | --- |
| `Axiotypic.Causal` | Content for text, Markdown and HTML. Variables, immutable graphs, queries, adjustment, typed reports and common effect rows. |
| `Axiotypic.Causal.Modeling` | Causal and Modeling. Bind formulas, check specifications, track sources, prepare paired designs and weights. |
| `Axiotypic.Causal.Regression` | Causal.Modeling and Statistics.Regression. Fit, propagate covariance and report failures. |
| `Axiotypic.Causal.Bayesian` | Causal.Modeling and Bayesian. Register observations, paired deterministic quantities and draw summaries. |
| `Axiotypic.Causal.Plot` | Causal, Causal.Modeling, Plot, Drawing and Drawing.Text. Draw reports and consume effect rows without depending on a fitter. |

Each fitter keeps its own result and supplies common effect rows with numeric values, scale, intervention labels,
target and the kind, level and limits of any interval. C# and F# use the same assemblies.

## Implementation sequence

| Stage | Feature set | Evidence needed |
| --- | --- | --- |
| Graph and review | Builder, latent causes, time order, graph queries, separation, path explanations and a labeled diagram | Cycle witness, isolated node, chain, fork, collider, descendant of a collider and stable layout. |
| Check existing models | Single-treatment total effect, supplied, minimal and optimal adjustment sets, formula and builder inputs, local parent checks, typed reports with their [codes](#codes-for-the-first-release) | Both languages reproduce the tutoring table. Unknown inputs, unsupported models and incomplete searches cannot pass. |
| First end-to-end estimate | One binary treatment, measured discrete baseline variables, independent complete rows, fixed target mix, Bernoulli logistic regression, two inference methods and probability plot | Match the four hand calculations, including the standard error. Show diagnostics for an empty cell, an adjustment variable that follows treatment, separation in the fit and an invalid mapping. |
| Wider estimation | Gaussian outcomes, counts with explicit denominators and exposure rules, continuous covariates, new targets, bootstrap, subgroup effects and model diagnostics | Verify units, weights, overlap, paired uncertainty and failure behavior for each addition. |
| Structural models | Whole-system review, simulation from explicit mechanisms, interventions, implied independence tests and sensitivity across graphs | Check a small discrete model by exact enumeration. Confirm that changing treatment replaces only its own equation. |

The [implementation plan](causal-modeling-plan.md) starts with independent reference answers and gives each stage
its tests. A check of a `RegressionSpec` needs no fit.

### Tests that can expose a wrong answer

For the graph `T -> Y`, hiding the arrow always separates the endpoints. Test both `CheckAdjustment` with an empty set
and `MinimalAdjustmentSets` in each case. Only the first case should return an adjustment formula. Check that
`CheckOutcome` and `BindOutcome` report the same unsupported queries even if a column happens to match the latent
variable's name. Identical endpoints and a handle from another graph must throw. A latent member of a supplied set must
give `LatentInput`.

| Treatment T | Outcome Y | Expected result |
| --- | --- | --- |
| Observed | Observed | The empty set passes and is the only minimal set. |
| Latent | Observed | Unsupported query. Identify T as the latent treatment. |
| Observed | Latent | Unsupported query. Identify Y as the latent outcome. |

- Fix an order on five nodes. Each of the ten possible forward arrows can be present or absent. Compare the queue with a
  separate simple-path search for all 1,024 graphs, 20 ordered endpoint pairs and eight subsets of the other nodes. That
  gives 163,840 checks. Verify each trail and its arrows. Apply the adjustment criterion from its definition with the
  same path search, and compare it with `CheckAdjustment` for the same graphs, pairs and subsets. Compare minimal sets
  with DAGitty, which uses the same criterion. Store fixtures locally so the .NET tests need no external program.
- Include `T <- A -> C <- B -> Y`. With no other back-door paths the empty set works. Adding C alone opens the path.
  Adding only a child of C can open it too. In `T <- U -> Y` with latent U, no observed set works. Keep these outcomes
  distinct from a list that a limit cut short. In `T <- A -> B -> Y` with `T -> Y`, a limit of one returns one of {A}
  and {B}, reports that a set exists and reports that the list is incomplete. In the tutoring graph the same limit
  returns {prior} and a complete list.
- Include the graphs where the two criteria differ. In `T -> Y` with `T -> D`, the set {D} passes with
  `TreatmentDescendant`. In `T -> M -> Y` with `M -> D`, it fails with `MediatorDescendant`. In the first graph,
  `BindOutcome` with D as a predictor keeps the passing graph report, adds `PostTreatmentInput` and gives no plan. Test
  it beside the empty cell.
- Include `Y -> D -> T`, where T cannot reach Y. The question reports `NoCausalPath`. The set {D} passes, although D is
  a descendant of the outcome. The empty set fails with `OpenBackDoor`, and no optimal set is offered. On the five-node
  graphs, run `CheckAdjustment` on every minimal set and every optimal set that the library returns. Applied where T
  cannot reach Y, the formula for the optimal set gives an invalid empty set in 3,507 of the 20,480 combinations of a
  graph and an ordered pair, although a valid set exists. The test must find none.
- Check each accepted set against a linear model, with no simulation. Give every arrow a coefficient and every variable
  its own variance. The implied covariance gives the coefficient of T in a regression of Y on T and Z. For a valid Z it
  equals the sum, over the causal paths, of the products of their coefficients.
- Bind equivalent formulas and builders with aliases, centered terms, categorical levels and interactions. Include
  a literal column named `a:b` alongside an interaction of a and b. Change the original frame after binding. Verify
  that the plan, diagram and target rows keep their original values.
- Bind `Formula.Bernoulli("successes")` and an equal specification built from `Response.Bernoulli(values)`. Both expose
  the name `successes`, so both must give `UnnamedResponse` until a map names the outcome. A common denominator of five
  must give `UnsupportedTerm`, and one trial per row must not.
- With fixed coefficients compare the two prediction calculations before sampling. Swap the two treatment levels and
  require the sign to change. Call `Compare` with a treatment value that the data lack and with two equal values, and
  require both to throw. Check simulated estimates against independent reference values with tolerances chosen before
  the run. Monitor sampler diagnostics separately from numerical agreement.
- Check both source languages, a missing label, a long label, a hidden cause and a highlighted path. Verify the
  text alternative, arrow endpoints and node positions as well as the rendered picture.

### Extensions with separate assumptions

The [front-door rule](../causal/src/Axiotypic.Causal/README.md#read-the-front-door-formula) can identify some effects
that adjustment cannot. The graph check returns a formula and the support condition to verify before estimating it.
Further extensions could include the general identification algorithm, explicit bidirected
edges for unobserved common causes, joint or repeated interventions, weighting and doubly robust estimators.
Each method needs its own identification result and model checks. A treatment model for weighting predicts
treatment, so it cannot use the outcome regression check unchanged.

Keep mediation, individual counterfactuals, interference between units, selection, missing-data mechanisms and
discovery of candidate graphs outside the initial contract. Each changes what must be specified or what can be
learned. For persistence, save graph IDs and arrows, query, criterion, mapping, target rule and model assumptions
separately from layout and fitted files. Follow the [saved-file rules](saved-files.md). The proposed
[analysis plan](statistical-replication.md) could carry this information across studies. Recheck the bindings and
support on each new cohort.
