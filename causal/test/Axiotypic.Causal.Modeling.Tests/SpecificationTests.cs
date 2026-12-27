// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

public sealed class SpecificationTests
{
    private static readonly DesignMatrix Treatment = new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1, 0]).Build();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AColumnCannotMakeALatentEndpointObserved(bool latentTreatment, bool latentOutcome)
    {
        var builder = new DagBuilder();
        var t = latentTreatment ? builder.Latent("t") : builder.Observed("t");
        var y = latentOutcome ? builder.Latent("y") : builder.Observed("y");
        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        var spec = new RegressionSpec(Treatment, Response.Gaussian(Series.Create([1d, 2, 3], name: "y")), Link.Identity);
        var result = question.CheckOutcome(spec);
        if (latentTreatment || latentOutcome)
        {
            Assert.Null(result.Formula);
            var finding = Assert.Single(result.Report.Diagnostics);
            Assert.Equal(ModelCode.LatentEndpoint, finding.Code);
            Assert.Same(latentTreatment ? t : y, Assert.Single(finding.Variables));
            Assert.Same(Assert.Single(question.Report.Diagnostics), finding.Adjustment);
        }
        else
        {
            Assert.True(result.Report.Passed);
            Assert.Empty(result.Formula!.Variables);
        }
    }

    [Fact]
    public void ExplicitAndDefaultSuccessesBothNeedAnExplicitMap()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("successes");
        var graph = builder.Arrow(t, y).Build();
        var question = graph.TotalEffect(t, y);
        DataFrame frame = [Series.Create([0, 1, 0], name: "t"), Series.Create([1, 0, 0], name: "successes")];
        var named = Formula.Bernoulli("successes").On(Formula.Intercept + Formula.Continuous<int>("t")).Bind(frame);
        var unnamed = new RegressionSpec(Treatment, Response.Bernoulli([1, 0, 0]), Link.Logit);
        var map = VariableMap.Create().Map(y, "successes");
        foreach (var spec in new[] { named, unnamed })
        {
            var outcome = question.CheckOutcome(spec);
            Assert.Equal(ModelStatus.Unverified, outcome.Report.Status);
            Assert.Null(outcome.Mapping[0].Variable);
            Assert.Null(outcome.Formula);
            Assert.Contains(outcome.Report.Diagnostics, d => d.Code == ModelCode.UnnamedResponse);
            Assert.Equal(ModelStatus.Unverified, graph.CheckMechanism(y, spec).Report.Status);
            Assert.True(graph.CheckMechanism(y, spec, names: map).Report.Passed);
            var resolved = question.CheckOutcome(spec, map);
            Assert.Same(y, resolved.Mapping[0].Variable);
            Assert.NotNull(resolved.Formula);
        }
    }

    [Fact]
    public void AliasesAreUniqueCaseSensitiveAndScopedToTheGraph()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var graph = builder.Arrow(t, y).Build();
        var question = graph.TotalEffect(t, y);
        var spec = new RegressionSpec(Treatment, Response.Gaussian([1d, 2, 3]), Link.Identity);
        var original = VariableMap.Create().Map(y, "response");
        var names = original.Map(t, "t");
        var unresolved = question.CheckOutcome(spec, original);
        Assert.Equal(ModelStatus.Fail, unresolved.Report.Status);
        Assert.Equal("t", unresolved.Report.Diagnostics.Single(d => d.Code == ModelCode.UnknownInput).Source);
        Assert.Null(unresolved.Formula);
        Assert.True(question.CheckOutcome(spec, names).Report.Passed);
        Assert.Equal(ModelStatus.Unverified, question.CheckOutcome(spec, VariableMap.Create().Map(t, "t")).Report.Status);
        Assert.Throws<ArgumentException>(() => names.Map(t, "other"));
        Assert.Throws<ArgumentException>(() => original.Map(t, "response"));
        Assert.Throws<ArgumentException>(() => question.CheckOutcome(spec, VariableMap.Create().Map(y, "T")));
        var foreign = new DagBuilder().Observed("Y");
        Assert.Throws<ArgumentException>(() => question.CheckOutcome(spec, VariableMap.Create().Map(foreign, "response")));
        Assert.Throws<ArgumentException>(() => graph.CheckMechanism(foreign, spec));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.CheckMechanism(y, spec, (MechanismMode)42));
    }

    [Fact]
    public void DenominatorsAreReadEvenWithoutATrialColumn()
    {
        var question = SingleArrow();
        var names = VariableMap.Create().Map(question.Outcome, "successes");
        var one = Check(Response.Binomial([0, 1, 0], 1));
        var five = Check(Response.Binomial([0, 1, 0], 5));
        var named = Check(Response.Binomial([0, 1, 0], [1, 1, 1]));
        var varying = Check(Response.Binomial([0, 1, 0], [1, 1, 2]));
        Assert.True(one.Report.Passed);
        Assert.True(named.Report.Passed);
        Assert.Contains(named.Mapping, source => source.Role == SourceRole.Trials && source.Name == "trials");
        foreach (var result in new[] { five, varying })
        {
            Assert.Equal(ModelStatus.Unverified, result.Report.Status);
            Assert.Contains(result.Report.Diagnostics, d => d.Code == ModelCode.UnsupportedTerm);
            Assert.Null(result.Formula);
        }

        ModelCheck Check(Response response) => question.CheckOutcome(new RegressionSpec(Treatment, response, Link.Logit), names);
    }

    [Fact]
    public void AGroupIsNotAnAdjustmentVariableAndLocalTermsKeepTheirOwnSchema()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("y");
        var site = builder.Observed("site");
        var age = builder.Observed("age");
        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        var groups = GroupIndex.Create(Series.Create([1, 2, 1], name: "site"), [1, 2]);
        var local = new DesignMatrixBuilder().Intercept().Continuous<double>("age", [3, 4, 5]).Build();
        var spec = new RegressionSpec(Treatment, Response.Gaussian(Series.Create([1d, 2, 3], name: "y")), Link.Identity)
            .WithVarying(groups, local);
        var check = question.CheckOutcome(spec);
        Assert.Equal(ModelStatus.Unverified, check.Report.Status);
        Assert.Null(check.Formula);
        Assert.Equal([t, age], check.Inputs);
        Assert.Same(site, check.Mapping.Single(m => m.Role == SourceRole.Group).Variable);
        var source = check.Mapping.Single(m => m.Role == SourceRole.Varying);
        Assert.Same(local.Schema.Term("age"), source.Term);
        Assert.Same(spec.Varying[0], source.Block);
        Assert.Equal("site", Assert.Single(check.Report.Diagnostics).Source);
    }

    [Fact]
    public void MissingRowsSurviveTermRemovalAndTakePrecedenceOverAnUnsupportedOffset()
    {
        var question = SingleArrow();
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1, 0])
            .Continuous<double>("other", [1, double.NaN, 3]).Build();
        var response = Response.Gaussian(Series.Create([1d, 2, double.NaN], name: "y"));
        var offset = Offset.Fixed(Series.Create([0d, 1, 2], name: "baseline"));
        var spec = new RegressionSpec(design, response, Link.Identity, offset).Without(design.Schema.Term("other"));
        var result = question.CheckOutcome(spec);
        Assert.Equal(ModelStatus.Fail, result.Report.Status);
        Assert.Null(result.Formula);
        Assert.Contains(result.Mapping, m => m.Role == SourceRole.Offset && m.Name == "baseline");
        Assert.Contains(result.Report.Diagnostics, d => d.Code == ModelCode.UnsupportedTerm && d.Source == "baseline");
        Assert.Contains(result.Report.Diagnostics, d => d.Code == ModelCode.MissingValues && d.Source == "other" && d.Row == 1);
        Assert.Contains(result.Report.Diagnostics, d => d.Code == ModelCode.MissingValues && d.Source == "y" && d.Row == 2);
        Assert.Equal(3, result.Specification.Design.RowCount);
    }

    [Fact]
    public void TheWrongResponseAndAnUnknownPredictorFailBothChecks()
    {
        var question = SingleArrow();
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Continuous<int>("unknown", [1, 2]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([0d, 1], name: "wrong")), Link.Identity);
        foreach (var result in new[] { question.CheckOutcome(spec), question.Graph.CheckMechanism(question.Outcome, spec) })
        {
            Assert.Equal(ModelStatus.Fail, result.Report.Status);
            Assert.Contains(result.Report.Diagnostics, d => d.Code == ModelCode.ResponseMismatch);
            Assert.Contains(result.Report.Diagnostics, d => d.Code == ModelCode.UnknownInput && d.Source == "unknown");
            Assert.Null(result.Formula);
        }
    }

    private static TotalEffectQuestion SingleArrow()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("y");
        return builder.Arrow(t, y).Build().TotalEffect(t, y);
    }
}
