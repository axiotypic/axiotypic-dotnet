// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

public sealed class TutoringTests
{
    private readonly Variable _prior;
    private readonly Variable _tutoring;
    private readonly Variable _practice;
    private readonly Variable _passed;
    private readonly Variable _reply;
    private readonly Dag _graph;
    private readonly TotalEffectQuestion _question;
    private readonly DataFrame _students =
    [
        Series.Create([0, 1, 0, 1], name: "tutoring"),
        Series.Create([0, 0, 1, 1], name: "prior"),
        Series.Create([0, 1, 1, 1], name: "practice"),
        Series.Create([1, 0, 1, 0], name: "reply"),
        Series.Create([0, 1, 0, 1], name: "passed"),
    ];

    public TutoringTests()
    {
        var builder = new DagBuilder();
        _prior = builder.Observed("prior");
        _tutoring = builder.Observed("tutoring");
        _practice = builder.Observed("practice");
        _passed = builder.Observed("passed");
        _reply = builder.Observed("reply");
        _graph = builder.Arrow(_prior, _tutoring).Arrow(_prior, _passed).Arrow(_tutoring, _practice)
            .Arrow(_practice, _passed).Arrow(_tutoring, _passed).Arrow(_tutoring, _reply).Arrow(_passed, _reply).Build();
        _question = _graph.TotalEffect(_tutoring, _passed);
    }

    [Fact]
    public void FiveRegressionsAnswerTwoDifferentQuestions()
    {
        var t = Formula.Continuous<int>("tutoring");
        var s = Formula.Continuous<int>("prior");
        var m = Formula.Continuous<int>("practice");
        var r = Formula.Continuous<int>("reply");
        Check(t, [ModelCode.OpenBackDoor], [], [_prior, _practice]);
        Check(t + s, [], [], [_practice]);
        Check(t + s + m, [ModelCode.BlockedCausalPath], [], []);
        Check(t + s + r, [ModelCode.OutcomeDescendant, ModelCode.OpenedCollider], [_reply], [_practice]);
        Check(s + m, [ModelCode.TreatmentAbsent], [], [_tutoring]);

        void Check(TermSet terms, ModelCode[] errors, Variable[] extra, Variable[] omitted)
        {
            var spec = Bind(terms);
            var outcome = _question.CheckOutcome(spec);
            Assert.Equal(errors.Length == 0, outcome.Report.Passed);
            Assert.Equal(errors.Length == 0, outcome.Formula is not null);
            Assert.Equal(errors, outcome.Report.Diagnostics.Where(d => d.Severity != ModelSeverity.Advisory).Select(d => d.Code));
            var local = _graph.CheckMechanism(_passed, spec);
            Assert.Equal(extra.Length + omitted.Length == 0, local.Report.Passed);
            Assert.Null(local.Formula);
            Assert.Equal(extra, local.Report.Diagnostics.Where(d => d.Code == ModelCode.UnexpectedInput).SelectMany(d => d.Variables));
            Assert.Equal(omitted, local.Report.Diagnostics.Where(d => d.Code == ModelCode.OmittedParent).SelectMany(d => d.Variables));
            Assert.Equal(extra.Length + omitted.Length, local.Report.Diagnostics.Count);
        }
    }

    [Fact]
    public void ReviewAllowsOmissionsButKeepsUnexpectedInputsAsErrors()
    {
        var t = Formula.Continuous<int>("tutoring");
        var r = Formula.Continuous<int>("reply");
        var local = _graph.CheckMechanism(_passed, Bind(t), MechanismMode.Review);
        Assert.True(local.Report.Passed);
        Assert.Equal(2, local.Report.Diagnostics.Count);
        Assert.All(local.Report.Diagnostics, d => Assert.Equal(ModelSeverity.Advisory, d.Severity));
        var extra = _graph.CheckMechanism(_passed, Bind(t + r), MechanismMode.Review);
        Assert.Equal(ModelStatus.Fail, extra.Report.Status);
        Assert.Contains(extra.Report.Diagnostics, d => d.Code == ModelCode.UnexpectedInput && d.Severity == ModelSeverity.Failure);
    }

    [Fact]
    public void AnExplicitSetDoesNotHideTheActualColliderOrItsArrowDirections()
    {
        var request = _question.AdjustFor(_prior, _practice);
        var spec = Bind(Formula.Continuous<int>("tutoring") + Formula.Continuous<int>("prior") + Formula.Continuous<int>("reply"));
        var result = request.CheckOutcome(spec);
        Assert.Equal([_practice, _reply], result.Report.Diagnostics.Single(d => d.Code == ModelCode.SetMismatch).Variables);
        var collider = result.Report.Diagnostics.Single(d => d.Code == ModelCode.OpenedCollider).Adjustment!;
        Assert.Equal([_tutoring, _reply, _passed], collider.Path);
        Assert.Equal([(_tutoring, _reply), (_passed, _reply)], collider.Arrows);
        Assert.Equal([_prior, _practice], result.RequestedAdjustment);
        Assert.Null(result.Formula);
    }

    [Fact]
    public void APassingSetMustAlsoMatchTheRequestAndReusingTheRequestDoesNotReadTheArrayAgain()
    {
        var spec = Bind(Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior"));
        Variable[] request = [_prior, _prior];
        var adjusted = _question.AdjustFor(request);
        request[0] = _reply;
        Assert.Equal([_prior], adjusted.CheckOutcome(spec).Formula!.Variables);
        var mismatch = _question.AdjustFor().CheckOutcome(spec);
        Assert.Null(mismatch.Formula);
        Assert.Contains(mismatch.Report.Diagnostics, d => d.Code == ModelCode.SetMismatch);
        Assert.Throws<ArgumentException>(() => _question.AdjustFor(_tutoring));
        Assert.Throws<ArgumentException>(() => _question.AdjustFor(_passed));
        Assert.Throws<ArgumentException>(() => _question.AdjustFor(new DagBuilder().Observed("prior")));
    }

    [Fact]
    public void TheTreatmentCoefficientUsesTheFittedReferenceOnTheLogOddsScale()
    {
        var t = Formula.Continuous<int>("tutoring");
        var s = Formula.Continuous<int>("prior", Center.Mean, Scale.By(2));
        var result = _question.CheckOutcome(Bind(t * s));
        Assert.True(result.Report.Passed);
        Assert.Equal([ModelCode.TreatmentInteraction, ModelCode.ConditionalOddsRatio], result.Report.Diagnostics.Select(d => d.Code));
        Assert.All(result.Report.Diagnostics, item =>
        {
            Assert.Equal(Link.Logit, item.Link);
            Assert.Equal(ModelSeverity.Advisory, item.Severity);
            Assert.Contains(("prior", "0.5"), item.ReferenceValues);
        });
        Assert.Equal(TermKind.Interaction, result.Report.Diagnostics[0].Term!.Kind);
    }

    private RegressionSpec Bind(TermSet terms) => Formula.Bernoulli("passed").On(Formula.Intercept + terms).Bind(_students);
}
