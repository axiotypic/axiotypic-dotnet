# Check a regression against a causal graph

`Axiotypic.Causal.Modeling` reads an existing
[regression specification](../../../numerics/src/Axiotypic.Modeling/README.md) and a
[causal graph](../Axiotypic.Causal/README.md). It checks the model before fitting. The library is in development
and has no package yet.

## Two questions about tutoring

Suppose students with different prior attainment are both more likely to receive tutoring and more likely to pass.
Tutoring can affect the result directly and through practice. Students learn their result before replying to a survey.

- **Total effect.** To compare tutoring with no tutoring, adjust for prior attainment. Leave practice free to change
  with tutoring. Holding it fixed would block part of the effect.
- **Mechanism.** To model passing given all its direct causes, include tutoring, prior attainment and practice.

The examples use four rows to show how a model is read. They do not estimate a pass rate.

### C#

```csharp
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

var builder = new DagBuilder();
var prior = builder.Observed("prior");
var tutoring = builder.Observed("tutoring");
var practice = builder.Observed("practice");
var passed = builder.Observed("passed");
var reply = builder.Observed("reply");
var graph = builder.Arrow(prior, tutoring).Arrow(prior, passed)
    .Arrow(tutoring, practice).Arrow(practice, passed).Arrow(tutoring, passed)
    .Arrow(tutoring, reply).Arrow(passed, reply).Build();

DataFrame students =
[
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 0, 1], name: "exam"),
];
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var spec = Formula.Bernoulli("exam").On(Formula.Intercept + t * s).Bind(students);

var names = VariableMap.Create().Map(passed, "exam");
var question = graph.TotalEffect(tutoring, passed);
var outcome = question.AdjustFor(prior).CheckOutcome(spec, names);
var local = graph.CheckMechanism(passed, spec, names: names);
```

### F\#

```fsharp
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Modeling
open Axiotypic.Numerics

let builder = DagBuilder()
let prior = builder.Observed "prior"
let tutoring = builder.Observed "tutoring"
let practice = builder.Observed "practice"
let passed = builder.Observed "passed"
let reply = builder.Observed "reply"

let graph =
    builder
        .Arrow(prior, tutoring)
        .Arrow(prior, passed)
        .Arrow(tutoring, practice)
        .Arrow(practice, passed)
        .Arrow(tutoring, passed)
        .Arrow(tutoring, reply)
        .Arrow(passed, reply)
        .Build()

let students = DataFrame()
students.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
students.Add(Series.Create([| 0; 0; 1; 1 |], name = "prior"))
students.Add(Series.Create([| 0; 1; 0; 1 |], name = "exam"))

let t = Formula.Continuous<int> "tutoring"
let s = Formula.Continuous<int> "prior"
let spec = Formula.Bernoulli("exam").On(Formula.Intercept + t * s).Bind students

let names = VariableMap.Create().Map(passed, "exam")
let question = graph.TotalEffect(tutoring, passed)
let outcome = question.AdjustFor([| prior |]).CheckOutcome(spec, names)
let local = graph.CheckMechanism(passed, spec, names = names)
```

`outcome.Report.Status` is `Pass`. The treatment interacts with prior attainment, so the treatment coefficient is a
conditional log odds ratio at prior attainment zero. `TreatmentInteraction` and `ConditionalOddsRatio` record the
link and reference values. To compare pass probabilities, average the predictions under each tutoring choice.

`local.Report.Status` is `Fail`. Its `OmittedParent` diagnostic names practice. With `MechanismMode.Review` the same
omission is an advisory. An unexpected input still fails in either mode.

[Run both tutoring programs](../../samples/Tutoring/README.md) to compare all five specifications.

## Read the evidence

- Use `question.CheckOutcome(spec, names)` to check the actual predictors without declaring a set. `AdjustFor`
  also requires an exact match. `SetMismatch` names the differences. Compare `Inputs` with `RequestedAdjustment`,
  leaving the treatment out of the comparison. Only a passing outcome check returns an adjustment `Formula`.
- `Mapping` lists each use of a source, including the response, grouping keys, local inputs, offset and named
  denominators. Inspect `Input` for the fitted center, divisor or categorical levels. An interaction contributes
  both sources. A literal column called `a:b` stays a single source. The intercept contributes none.
- Match names exactly, including case. `Map` replaces a variable's ID for lookup. Use a distinct name for each
  variable. The names `response` and `successes` require an explicit response mapping even if the author chose
  them. A bound specification does not record who chose the name.
- `Report.Diagnostics` includes source names and zero-based missing rows. For a graph finding, follow
  `Adjustment.Path` and `Adjustment.Arrows` to inspect the evidence. A missing value fails the check, even if a
  subsequent reduction removed its term. The check never drops rows.
- Offsets, varying terms and binomial counts other than one trial per observation give `UnsupportedTerm`.
  Group membership alone supplies no adjustment variable. If nothing fails but some part cannot be checked,
  the status is `Unverified`. An unknown predictor fails the mapping.
- A pass concerns the variables and the graph assumptions. It cannot establish that a derived column captures
  its source, that observations align across data sets, that the treatment has support or that a fit is adequate.
