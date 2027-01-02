// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

var builder = new DagBuilder();
var prior = builder.AddObservedVariable("prior");
var tutoring = builder.AddObservedVariable("tutoring");
var practice = builder.AddObservedVariable("practice");
var passed = builder.AddObservedVariable("passed");
var reply = builder.AddObservedVariable("reply");
builder.AddArrow(prior, tutoring);
builder.AddArrow(prior, passed);
builder.AddArrow(tutoring, practice);
builder.AddArrow(practice, passed);
builder.AddArrow(tutoring, passed);
builder.AddArrow(tutoring, reply);
builder.AddArrow(passed, reply);
var graph = builder.Build();
var question = graph.TotalEffect(tutoring, passed);
DataFrame students = [
    Series.Create([0, 1, 0, 1], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 1, 0], name: "practice"),
    Series.Create([0, 1, 1, 1], name: "passed"),
    Series.Create([1, 0, 0, 1], name: "reply")
];
var t = Formula.Continuous<int>("tutoring");
var s = Formula.Continuous<int>("prior");
var m = Formula.Continuous<int>("practice");
var r = Formula.Continuous<int>("reply");

// The five regressions of the Tutoring sample. Each check asks a different question about the same predictors.
Regression("Tutoring", Formula.Intercept + t, [ModelCode.OpenBackDoor], [ModelCode.OmittedParent, ModelCode.OmittedParent]);
Regression("Tutoring, prior", Formula.Intercept + t + s, [], [ModelCode.OmittedParent]);
Regression("Tutoring, prior, practice", Formula.Intercept + t + s + m, [ModelCode.BlockedCausalPath], []);
Regression(
    "Tutoring, prior, reply",
    Formula.Intercept + t + s + r,
    [ModelCode.OutcomeDescendant, ModelCode.OpenedCollider],
    [ModelCode.UnexpectedInput, ModelCode.OmittedParent]);
Regression("Prior, practice", Formula.Intercept + s + m, [ModelCode.TreatmentAbsent], [ModelCode.OmittedParent]);

// Before any fit, a comparison needs a passed check and both treatments in each baseline group.
var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + t * s);
var binding = question.AdjustFor(prior).BindOutcome(recipe, students);
Check(binding.Report.Passed && binding.DataReport.Passed, "The formula and the data support the comparison.");
var plan = binding.RequirePlan();
var comparison = plan.Compare(treated: 1, control: 0);
Check(plan.Target == "All 4 training rows, equally weighted", plan.Target);

// The log odds are 0 without tutoring and ln 3 with it, so the probabilities are 1/2 and 3/4.
var coefficients = plan.Specification.Design.Schema.BindCoefficients([0, Math.Log(3), 0, 0]);
var rows = comparison.Predict(coefficients);
Check(rows.Select(row => row.Measure).SequenceEqual(
    [EffectMeasure.ControlProbability, EffectMeasure.TreatedProbability, EffectMeasure.ProbabilityDifference]), "Three rows.");
Near(0.5, rows[0].Value);
Near(0.75, rows[1].Value);
Near(0.25, rows[2].Value);

// Without a tutored student who has high prior attainment, the data cannot support the comparison.
DataFrame sparse = [
    Series.Create([0, 1, 0, 0], name: "tutoring"),
    Series.Create([0, 0, 1, 1], name: "prior"),
    Series.Create([0, 1, 1, 1], name: "passed")
];
Refused(question.AdjustFor(prior).BindOutcome(recipe, sparse), ModelCode.EmptyStratum);

// A declared set that differs from the predictors is an error, even when the predictors are a valid set.
Refused(question.AdjustFor().BindOutcome(recipe, students), ModelCode.SetMismatch);

// A formula from the graph check binds without a repeat of the set, and the same checks apply.
var adjustment = question.FindAdjustmentSet().Formula ?? throw new InvalidOperationException("Prior attainment is enough.");
Check(adjustment.BindOutcome(recipe, students).TryGetPlan(out _), "The checked set supports the comparison.");
Refused(adjustment.BindOutcome(recipe, sparse), ModelCode.EmptyStratum);

void Regression(string predictors, TermSet terms, ModelCode[] effect, ModelCode[] local)
{
    var spec = Formula.Bernoulli("passed").On(terms).Bind(students);
    var total = question.CheckOutcome(spec);
    var direct = graph.CheckMechanism(passed, spec);
    Codes(predictors, effect, total);
    Codes(predictors, local, direct);
    Check(total.Formula is not null == total.Passed, "Only a model that passes has a formula.");
    Console.WriteLine($"{predictors}: total effect {Decision(total)}, direct inputs {Decision(direct)}");
}

static void Codes(string predictors, ModelCode[] expected, ModelCheck report)
{
    var actual = Failures(report);
    Check(expected.SequenceEqual(actual), $"{predictors}: expected {string.Join(", ", expected)}, got {string.Join(", ", actual)}");
    Check(report.Passed == (expected.Length == 0), predictors);
}

static void Refused(OutcomeBinding binding, ModelCode expected)
{
    Check(!binding.TryGetPlan(out _), "The binding must not have a plan.");
    try
    {
        binding.RequirePlan();
    }
    catch (OutcomeBindingException error)
    {
        var codes = binding.Report.Diagnostics.Concat(binding.DataReport.Diagnostics).Select(d => d.Code);
        Check(ReferenceEquals(error.Binding, binding) && codes.Contains(expected), error.Message);
        Console.WriteLine($"Refused {expected}");
        return;
    }

    throw new InvalidOperationException($"Expected {expected}.");
}

static IEnumerable<ModelCode> Failures(ModelCheck report) =>
    report.Diagnostics.Where(d => d.Severity == ModelSeverity.Failure).Select(d => d.Code);

static string Decision(ModelCheck report) => report.Passed ? "passes" : string.Join(", ", Failures(report));

static void Near(double expected, double actual) =>
    Check(Math.Abs(actual - expected) <= 1e-12, $"Expected {expected:R}, got {actual:R}.");

static void Check(bool condition, string? message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
