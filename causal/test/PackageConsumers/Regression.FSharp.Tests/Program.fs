// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Program

open System
open System.Globalization
open System.Threading
open Axiotypic.Causal
open Axiotypic.Causal.Modeling
open Axiotypic.Causal.Regression
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling

let check condition (message: string) = if not condition then failwith message

let near (expected: float) (actual: Nullable<float>) tolerance =
    // A missing value and NaN both fail this comparison.
    let value = actual.GetValueOrDefault nan
    check (abs (value - expected) <= tolerance) ("Expected " + expected.ToString("R") + ", got " + value.ToString("R"))
    Console.WriteLine(value.ToString("F6", CultureInfo.InvariantCulture))

// The four groups have proportions 4/20, 32/80, 56/80 and 16/20. The fractions follow from those counts, and R agrees.
let comparison = TutoringStudy.compareTutoring ()
let tutoring = comparison.FitLogistic()
tutoring.Fit.GetFitOrThrow() |> ignore
near (9. / 20.) (Nullable tutoring.Summary[0].Value) 1e-12
near (3. / 5.) (Nullable tutoring.Summary[1].Value) 1e-12
near (3. / 20.) (Nullable tutoring.Summary[2].Value) 1e-12
let error = sqrt (173. / 32000.)
near error tutoring.StandardError 1e-12
check (tutoring.Summary[2].Interval = EffectInterval.Confidence) "The difference has a confidence interval."
check ((nonNull tutoring.Summary[2].Uncertainty).Level = Nullable 0.95) "The row must carry the level of its interval."
near (0.15 - 1.959963984540054 * error) tutoring.Summary[2].Lower 1e-12
near (0.15 + 1.959963984540054 * error) tutoring.Summary[2].Upper 1e-12

// The original entry point gives the same estimate, and a canceled token stops the new one.
check (comparison.FitGlm().StandardError = tutoring.StandardError) "Both entry points fit the same model."
let canceled = CancellationToken(canceled = true)

try
    comparison.FitLogistic canceled |> ignore
    failwith "The fit must stop."
with :? OperationCanceledException as stopped ->
    check (stopped.CancellationToken = canceled) "The exception holds the caller's token."
    Console.WriteLine "Stopped a canceled fit"

// Twelve scores. The means of the four groups are 40, 50, 70 and 66, and lm in R gives the same interval.
let builder = DagBuilder()
let t = builder.AddObservedVariable "tutoring"
let s = builder.AddObservedVariable "prior"
let y = builder.AddObservedVariable "score"
builder.AddArrow(s, t)
builder.AddArrow(s, y)
builder.AddArrow(t, y)
let question = builder.Build().TotalEffect(t, y)
let students = DataFrame()
students.Add(Series.Create([| 0; 0; 0; 0; 0; 0; 0; 0; 1; 1; 1; 1 |], name = "prior"))
students.Add(Series.Create([| 0; 0; 1; 1; 1; 1; 1; 1; 0; 0; 1; 1 |], name = "tutoring"))
students.Add(Series.Create([| 38.; 42.; 46.; 54.; 48.; 52.; 49.; 51.; 67.; 73.; 64.; 68. |], name = "score"))
let treatment = Formula.Continuous<int>("tutoring")
let baseline = Formula.Continuous<int>("prior")
let recipe = Formula.Gaussian("score").On(Formula.Intercept + Formula.Cross(treatment, baseline))
let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
let scores = plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0).FitGaussian()
check (scores.Fit.GetFitOrThrow().DegreesOfFreedom = 8) "Twelve rows less four coefficients."
near 50. (Nullable scores.Summary[0].Value) 1e-10
near (166. / 3.) (Nullable scores.Summary[1].Value) 1e-10
near (16. / 3.) (Nullable scores.Summary[2].Value) 1e-10
near (sqrt (209. / 54.)) scores.StandardError 1e-10
near 0.7966721569958164 scores.Summary[2].Lower 1e-10
near 9.86999450967081 scores.Summary[2].Upper 1e-10

// A model that leaves out prior attainment fails before any fit.
let unadjusted = Formula.Gaussian("score").On(Formula.Intercept + treatment)
let binding = question.BindOutcome(unadjusted, students)
let failure = binding.Report.Diagnostics |> Seq.filter (fun d -> d.Severity = ModelSeverity.Failure) |> Seq.exactlyOne
check (failure.Code = ModelCode.OpenBackDoor && not binding.Report.Passed) failure.Message

try
    binding.RequirePlan() |> ignore
    failwith "The binding must not have a plan."
with :? OutcomeBindingException as refused ->
    check (Object.ReferenceEquals(refused.Binding, binding)) "The exception must hold the binding."
    Console.WriteLine "Refused an open back door"
