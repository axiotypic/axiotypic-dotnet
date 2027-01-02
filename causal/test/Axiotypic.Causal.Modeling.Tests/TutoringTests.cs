// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class TutoringTests
{
    [Fact]
    public void TheFiveRegressionsDistinguishAdjustmentFromDirectCauses()
    {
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
        Check(Formula.Intercept + t, [ModelCode.OpenBackDoor], [prior, practice]);
        Check(Formula.Intercept + t + s, [], [practice]);
        Check(Formula.Intercept + t + s + m, [ModelCode.BlockedCausalPath], []);
        Check(Formula.Intercept + t + s + r, [ModelCode.OutcomeDescendant, ModelCode.OpenedCollider], [practice], reply);
        Check(Formula.Intercept + s + m, [ModelCode.TreatmentAbsent], [tutoring]);

        var spec = Formula.Bernoulli("passed").On(Formula.Intercept + t + s + r).Bind(students);
        var check = question.AdjustFor(prior, practice).CheckOutcome(spec);
        Assert.Equal([practice, reply], Assert.Single(check.Diagnostics, d => d.Code == ModelCode.SetMismatch).Variables);
        var collider = Assert.Single(check.Diagnostics, d => d.Code == ModelCode.OpenedCollider);
        Assert.Equal([tutoring, reply, passed], collider.Adjustment!.Path);
        Assert.Equal([(tutoring, reply), (passed, reply)], collider.Adjustment.Arrows.Select(arrow => (arrow.From, arrow.To)));
        Assert.Null(check.Formula);
        Assert.False(graph.CheckMechanism(passed, spec, mode: MechanismMode.Review).Passed);

        void Check(TermSet terms, ModelCode[] failures, DagVariable[] omissions, DagVariable? unexpected = null)
        {
            var spec = Formula.Bernoulli("passed").On(terms).Bind(students);
            var effect = question.CheckOutcome(spec);
            var local = graph.CheckMechanism(passed, spec);
            Assert.Equal(failures, effect.Diagnostics.Where(d => d.Severity == ModelSeverity.Failure).Select(d => d.Code));
            Assert.Equal(failures.Length == 0, effect.Passed);
            Assert.Equal(effect.Passed, effect.Formula is not null);
            Assert.Equal(omissions, local.Diagnostics.Where(d => d.Code == ModelCode.OmittedParent)
                .Select(d => Assert.Single(d.Variables)));
            Assert.Equal(unexpected, local.Diagnostics.SingleOrDefault(d => d.Code == ModelCode.UnexpectedInput)
                ?.Variables.Single());
            Assert.Equal(omissions.Length == 0 && unexpected is null, local.Passed);
        }
    }
}
