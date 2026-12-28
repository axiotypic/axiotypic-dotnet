# Check a regression against a causal graph

`Axiotypic.Causal.Modeling` inspects a bound `RegressionSpec` before fitting. It is in development and has no package yet.

Suppose prior attainment affects who receives tutoring and who passes. Tutoring can help directly and through
practice. Both tutoring and passing can affect whether a student replies to a survey.

- `CheckOutcome` asks whether the actual predictors support adjustment for the total effect. Prior attainment
  blocks the path `tutoring <- prior -> passed`. Holding practice fixed would block part of the effect.
- `CheckMechanism` asks whether the predictors are exactly the direct causes of passing. Omitting practice
  restricts that model. In `MechanismMode.Review` omissions give advisories. Unexpected inputs still fail.

## C#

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
var question = graph.TotalEffect(tutoring, passed);
DataFrame students = [
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 1, 1], name: "passed")
];
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var spec = Formula.Bernoulli("passed").On(Formula.Intercept + t * s).Bind(students);
var effect = question.CheckOutcome(spec);
var direct = graph.CheckMechanism(passed, spec);
var review = graph.CheckMechanism(passed, spec, mode: MechanismMode.Review);
```

## F\#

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

let question = graph.TotalEffect(tutoring, passed)
let students = DataFrame()
students.Add(Series.Create([| 0; 1; 0; 1 |], name = "tutoring"))
students.Add(Series.Create([| 0; 0; 1; 1 |], name = "prior"))
students.Add(Series.Create([| 0; 1; 1; 1 |], name = "passed"))
let t = Formula.Continuous<int>("tutoring")
let s = Formula.Continuous<int>("prior")
let spec = Formula.Bernoulli("passed").On(Formula.Intercept + Formula.Cross(t, s)).Bind(students)
let effect = question.CheckOutcome(spec)
let direct = graph.CheckMechanism(passed, spec)
let review = graph.CheckMechanism(passed, spec, mode = MechanismMode.Review)
```

## Read the results

`effect.Result` is `Pass`. The treatment interacts with prior attainment, so its coefficient is a conditional
log odds ratio at prior attainment zero. The `TreatmentInteraction` advisory names the reference for the other
predictor. The `ConditionalOddsRatio` advisory gives the fitted references for the treatment and the other
population predictors, even without an interaction. To compare probabilities, average predictions at each treatment level.

For a centered predictor the reference is its fitted center. Treatment coding uses the reference level.
Sum coding uses an average over levels, so no single level supplies the reference. If the checker cannot
read a required reference for a custom input type, it reports `UnsupportedTerm` and leaves the check unverified.

`direct.Result` is `Fail` with `OmittedParent` for practice. The review reports the same omission and passes.
Only a passing outcome check returns a graph adjustment `Formula`. It does not establish data support, fit a
model or estimate an effect.

[Run the tutoring sample](../../samples/Tutoring/README.md) to compare five sets of predictors in either language.

## Match sources

The report's `Mapping` lists the response, the original typed design inputs and their terms, grouping variables,
local predictors, offsets and named denominators. An interaction uses its two recorded inputs. A literal column
named `a:b` remains a single source. Centering, scaling and categorical coding stay with the input.

Names match graph IDs exactly, including case. For a frame with different column names, declare aliases and
optionally require a specific adjustment set.

```csharp
var names = VariableMap.Create().Map(prior, "baseline_band").Map(passed, "exam_pass");
var check = question.AdjustFor(prior).CheckOutcome(existingSpec, names);
```

```fsharp
let names = VariableMap.Create().Map(prior, "baseline_band").Map(passed, "exam_pass")
let check = question.AdjustFor([| prior |]).CheckOutcome(existingSpec, names)
```

An alias replaces the default ID for that variable. Each name must identify only one variable. A response named
`response` or `successes` needs an explicit map even when that is also its graph ID. The specification cannot
tell whether the author chose the name.

The mechanism response must be observed. A column or alias cannot make a latent variable observable.
An explicit adjustment set must also contain only observed variables. A latent member gives `LatentInput`
even when it is absent from the regression, in which case the check also reports `SetMismatch`.

Inspect `Diagnostics` for the source, row, term and graph evidence. An unknown predictor fails the check. An
offset, varying effects or a trial count other than one leaves the check `Unverified`. A failure takes precedence
over an unverified finding. Missing observations remain in the specification and have zero-based row numbers.
