// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class ModelCheckTests
{
    [Fact]
    public void PriorAttainmentSufficesForAdjustmentButPracticeIsAlsoAParent()
    {
        var builder = new DagBuilder();
        var tutoring = builder.Observed("tutoring");
        var prior = builder.Observed("prior");
        var practice = builder.Observed("practice");
        var passed = builder.Observed("passed");
        var dag = builder.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed)
            .Arrow(tutoring, practice).Arrow(practice, passed).Build();
        var t = Formula.Continuous<int>("tutoring");
        var s = Formula.Continuous<int>("prior");
        DataFrame students = [
            Series.Create([0, 1, 0, 1], name: "tutoring"),
            Series.Create([0, 0, 1, 1], name: "prior"),
            Series.Create([0, 1, 1, 1], name: "passed")
        ];
        var spec = Formula.Bernoulli("passed").On(Formula.Intercept + t * s).Bind(students);
        var check = dag.TotalEffect(tutoring, passed).CheckOutcome(spec);
        Assert.True(check.Passed);
        Assert.Equal([prior], check.Formula!.Variables);
        Assert.Equal([ModelCode.TreatmentInteraction, ModelCode.ConditionalOddsRatio],
            check.Diagnostics.Select(d => d.Code));
        var local = dag.CheckMechanism(passed, spec);
        Assert.Equal(ModelResult.Fail, local.Result);
        var omission = Assert.Single(local.Diagnostics);
        Assert.Equal(ModelCode.OmittedParent, omission.Code);
        Assert.Equal([practice], omission.Variables);
        var review = dag.CheckMechanism(passed, spec, mode: MechanismMode.Review);
        Assert.True(review.Passed);
        Assert.Equal(ModelSeverity.Advisory, Assert.Single(review.Diagnostics).Severity);
    }
}
