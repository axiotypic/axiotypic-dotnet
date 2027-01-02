// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class BindingTests
{
    private static DesignMatrix Design() => new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1]).Build();

    private static TotalEffectQuestion Question(string outcome = "y")
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable(outcome);
        builder.AddArrow(t, y);
        return builder.Build().TotalEffect(t, y);
    }

    [Fact]
    public void DefaultResponseNamesNeedConfirmationEvenWhenTheyMatchTheOutcome()
    {
        var question = Question("successes");
        DataFrame frame = [Series.Create([0, 1], name: "successes"), Series.Create([0, 1], name: "t")];
        var named = Formula.Bernoulli("successes").On(Formula.Intercept + Formula.Continuous<int>("t")).Bind(frame);
        var unnamed = new RegressionSpec(Design(), Response.Bernoulli([0, 1]), Link.Logit);
        foreach (var spec in new[] { named, unnamed })
        {
            var unverified = question.CheckOutcome(spec);
            Assert.Equal(ModelResult.Unverified, unverified.Result);
            Assert.Null(unverified.Formula);
            Assert.Null(unverified.Mapping[0].Variable);
            Assert.Contains(unverified.Diagnostics, d => d.Code == ModelCode.UnnamedResponse);
            Assert.Equal(ModelResult.Unverified, question.Graph.CheckMechanism(question.Outcome, spec).Result);
            var map = VariableMap.Create().Map(question.Outcome, "successes");
            var verified = question.CheckOutcome(spec, map);
            Assert.True(verified.Passed);
            Assert.True(verified.Mapping[0].IsExplicit);
            Assert.True(question.Graph.CheckMechanism(question.Outcome, spec, map).Passed);
        }

        var gaussian = new RegressionSpec(Design(), Response.Gaussian([0d, 1]), Link.Identity);
        Assert.Equal(ModelCode.UnnamedResponse, Assert.Single(question.CheckOutcome(gaussian).Diagnostics).Code);
        Assert.True(question.CheckOutcome(gaussian, VariableMap.Create().Map(question.Outcome, "response")).Passed);
    }

    [Fact]
    public void ReadEveryTrialCountRegardlessOfWhetherTheDenominatorHasAName()
    {
        var question = Question();
        var y = Series.Create([0, 1], name: "y");
        Check(Response.Binomial(y, 1), true);
        Check(Response.Binomial(y, 5), false);
        Check(Response.Binomial(y, Series.Create([1, 1], name: "n")), true);
        Check(Response.Binomial(y, Series.Create([1, 5], name: "n")), false);
        Check(Response.Binomial(y, Series.Create([0, 1], name: "n")), false);

        void Check(BinomialResponse response, bool supported)
        {
            var spec = new RegressionSpec(Design(), response, Link.Logit);
            var check = question.CheckOutcome(spec);
            Assert.Equal(supported ? ModelResult.Pass : ModelResult.Unverified, check.Result);
            Assert.Equal(supported, check.Formula is not null);
            Assert.Equal(!supported, check.Diagnostics.Any(d => d.Code == ModelCode.UnsupportedTerm));
            Assert.Equal(response.TrialsName, check.Mapping.SingleOrDefault(m => m.Role == SourceRole.Trials)?.Name);
        }
    }

    [Fact]
    public void MissingTrialsIdentifyTheSourceAndRowWithoutAssumingAZeroDenominator()
    {
        var successes = Series.Create([0, 1], name: "y");
        var trials = Series.Create<NaInt<int>>([1, NaInt<int>.Na], name: "n");
        var spec = new RegressionSpec(Design(), Response.Binomial(successes, trials), Link.Logit);
        var check = Question().CheckOutcome(spec);
        var missing = Assert.Single(check.Diagnostics, d => d.Code == ModelCode.MissingValues);
        Assert.Equal("n", missing.SourceName);
        Assert.Equal(1, missing.Row);
        Assert.DoesNotContain(check.Diagnostics, d => d.Code == ModelCode.UnsupportedTerm);
        Assert.Null(check.Formula);
    }

    [Fact]
    public void AnOffsetAloneLeavesTheOutcomeUnverified()
    {
        var response = Response.Poisson(Series.Create([0, 2], name: "y"));
        var offset = Offset.LogExposure(Series.Create([2d, 3], name: "time"));
        var check = Question().CheckOutcome(new RegressionSpec(Design(), response, Link.Log, offset));
        Assert.Equal(ModelResult.Unverified, check.Result);
        Assert.Equal("time", Assert.Single(check.Diagnostics).SourceName);
        Assert.Same(offset, check.Specification.Offset);
        Assert.Null(check.Formula);
    }

    [Fact]
    public void MissingRowsAreReportedAndFailureTakesPrecedenceOverUnverified()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("t", [0, double.NaN, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([0d, 1, double.NaN], name: "y")),
            Link.Identity, Offset.Fixed([double.NaN, 1, 2]));
        var check = Question().CheckOutcome(spec);
        Assert.Equal(ModelResult.Fail, check.Result);
        Assert.Null(check.Formula);
        var missing = check.Diagnostics.Where(d => d.Code == ModelCode.MissingValues).ToArray();
        Assert.Equal(spec.Missing.Select(m => (m.Input, m.Row)), missing.Select(m => (m.SourceName!, m.Row!.Value)));
        Assert.Equal(3, missing.Length);
        Assert.Contains(check.Diagnostics, d => d.Code == ModelCode.UnsupportedTerm);
        Assert.Contains(check.Mapping, m => m.Role == SourceRole.Offset);
        Assert.Equal(3, check.Specification.Design.RowCount);
    }

    [Fact]
    public void RemovingATermRetainsItsMissingRowForOutcomeChecksOnly()
    {
        var question = Question();
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1])
            .Continuous<double>("other", [1, double.NaN]).Build();
        var response = Response.Gaussian(Series.Create([0d, 1], name: "y"));
        var reduced = new RegressionSpec(design, response, Link.Identity).Without(design.Schema.Term("other"));

        var check = question.CheckOutcome(reduced);
        Assert.Equal(ModelResult.Fail, check.Result);
        Assert.Null(check.Formula);
        var missing = Assert.Single(check.Diagnostics);
        Assert.Equal(ModelCode.MissingValues, missing.Code);
        Assert.Equal("other", missing.SourceName);
        Assert.Equal(1, missing.Row);
        Assert.True(question.Graph.CheckMechanism(question.Outcome, reduced).Passed);
    }

    [Theory]
    [InlineData(MechanismMode.Exact)]
    [InlineData(MechanismMode.Review)]
    public void AResponseColumnCannotMakeALatentMechanismObserved(MechanismMode mode)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var hidden = builder.AddLatentVariable("hidden");
        builder.AddArrow(t, hidden);
        var graph = builder.Build();
        var spec = new RegressionSpec(Design(), Response.Gaussian(Series.Create([0d, 1], name: "y")), Link.Identity);
        var check = graph.CheckMechanism(hidden, spec, VariableMap.Create().Map(hidden, "y"), mode);

        Assert.Equal(ModelResult.Fail, check.Result);
        var mismatch = Assert.Single(check.Diagnostics);
        Assert.Equal(ModelCode.ResponseMismatch, mismatch.Code);
        Assert.Equal([hidden], mismatch.Variables);
        Assert.Equal("y", mismatch.SourceName);

        var unnamed = new RegressionSpec(Design(), Response.Gaussian([0d, 1]), Link.Identity);
        var unresolved = graph.CheckMechanism(hidden, unnamed, mode: mode);
        Assert.Equal(ModelResult.Fail, unresolved.Result);
        Assert.Contains(unresolved.Diagnostics, d => d.Code == ModelCode.UnnamedResponse);
        Assert.Contains(unresolved.Diagnostics, d => d.Code == ModelCode.ResponseMismatch);
    }

    [Fact]
    public void TheVaryingGroupAndLocalPredictorAreVisibleWithoutCountingTheGroupAsAdjustment()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        var school = builder.AddObservedVariable("school");
        var age = builder.AddObservedVariable("age");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var groups = GroupIndex.Create(Series.Create(["a", "b"], name: "school"), ["a", "b"]);
        var local = new DesignMatrixBuilder().Intercept().Continuous<int>("age", [8, 9]).Build();
        var spec = new RegressionSpec(Design(), Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity)
            .WithVarying(groups, local);
        var check = question.AdjustFor(age).CheckOutcome(spec);
        Assert.Equal(ModelResult.Unverified, check.Result);
        Assert.Null(check.Formula);
        Assert.Equal(ModelCode.UnsupportedTerm, Assert.Single(check.Diagnostics).Code);
        Assert.Same(school, Assert.Single(check.Mapping, s => s.Role == SourceRole.Group).Variable);
        var source = Assert.Single(check.Mapping, s => s.Role == SourceRole.VaryingPredictor);
        Assert.Same(age, source.Variable);
        Assert.Same(groups, source.Block!.Groups);
        Assert.Same(local.Schema.Inputs[0], source.Input);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MatchingNamesCannotTurnALatentEndpointIntoAnObservedVariable(bool latentT, bool latentY)
    {
        var builder = new DagBuilder();
        var t = latentT ? builder.AddLatentVariable("t") : builder.AddObservedVariable("t");
        var y = latentY ? builder.AddLatentVariable("y") : builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var spec = new RegressionSpec(Design(), Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var check = question.CheckOutcome(spec);
        Assert.False(check.Passed);
        Assert.Null(check.Formula);
        var finding = Assert.Single(check.Diagnostics);
        Assert.Equal(ModelCode.LatentEndpoint, finding.Code);
        Assert.Same(Assert.Single(question.Report.Diagnostics), finding.Adjustment);
        Assert.Same(latentT ? t : y, Assert.Single(finding.Variables));
    }

    [Fact]
    public void UnknownPredictorsAndTheWrongResponseFailBothChecks()
    {
        var question = Question();
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Continuous<int>("T", [1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([1d, 2], name: "other")), Link.Identity);
        foreach (var report in new[] { question.CheckOutcome(spec), question.Graph.CheckMechanism(question.Outcome, spec) })
        {
            Assert.Equal(ModelResult.Fail, report.Result);
            Assert.Contains(report.Diagnostics, d => d.Code == ModelCode.ResponseMismatch);
            Assert.Equal("T", Assert.Single(report.Diagnostics, d => d.Code == ModelCode.UnknownInput).SourceName);
            Assert.Null(report.Formula);
        }
    }
}
