// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Kinds;

public class StudyDraftTests
{
    private static readonly StudyDraft s_new = new([.. StudyKinds.All, PrecisionStudy.Instance]);

    [Fact]
    public void Kinds_HaveTheRegressionOnceThereIsOne()
    {
        string[] names = ["Two independent groups", "The same people twice", "One group"];

        // Without a graph there is no regression to choose.
        Assert.Equal(names, new StudyDraft(StudyKinds.All).Kinds.Select(kind => kind.Name));
        Assert.Throws<ArgumentException>(() => s_new.Choose(RegressionStudy.Instance));

        var draft = new StudyDraft(StudyKinds.All).Open(Examples.Regression.ToInputs());
        Assert.Equal([.. names, "From the causal graph"], draft.Kinds.Select(kind => kind.Name));
        Assert.Equal(Examples.Regression.ToInputs(), draft.Inputs);
        Assert.Equal(draft.Kinds, draft.Choose(MeansStudy.OneGroup).Kinds);
    }

    [Fact]
    public void AnotherKind_StartsWithTheSharedParts()
    {
        var entered = Examples.Simulation with { Gain = 6, Claim = StudyClaim.GainOrLoss, PriorMean = 2, TargetPercent = 90, NarrowWidth = 6 };
        var draft = s_new.Change(_ => entered.ToInputs());

        Assert.Equal((entered with { Design = StudyDesign.Paired }).ToInputs(), draft.Choose(MeansStudy.Paired).Inputs);
        Assert.Equal(6, draft.GetPart(new ExpectedGain()).Gain);
    }

    [Fact]
    public void KindThatSharesNothing_LosesNothing()
    {
        var draft = s_new.Change(_ => Examples.Simulation.ToInputs()).Choose(PrecisionStudy.Instance)
            .Change(_ => new PrecisionInputs { People = 50 });

        Assert.Equal(Examples.Simulation.ToInputs(), draft.Choose(MeansStudy.TwoGroups).Inputs);
        Assert.Equal((Examples.Simulation with { Design = StudyDesign.OneGroup }).ToInputs(), draft.Choose(MeansStudy.OneGroup).Inputs);
        Assert.Equal(50, Assert.IsType<PrecisionInputs>(draft.Choose(MeansStudy.OneGroup).Choose(PrecisionStudy.Instance).Inputs).People);
    }

    [Fact]
    public void Regression_KeepsWhatItDoesNotHave()
    {
        // A regression has no Bayesian analysis, so that choice and its prior wait for the next study of means.
        var draft = s_new.Change(_ => (Examples.Simulation with { PriorMean = 2 }).ToInputs()).Open(Examples.Regression.ToInputs());
        var means = Assert.IsType<MeansInputs>(draft.Choose(MeansStudy.Paired).Inputs);

        Assert.Equal((AnalysisKind.PosteriorProbability, 2), (means.Analysis, means.Bayesian.PriorMean));
        Assert.Equal((2, 150), (means.Expected.Gain, means.TTest.Size));
        var regression = Assert.IsType<RegressionInputs>(draft.Choose(MeansStudy.Paired).Choose(RegressionStudy.Instance).Inputs);
        Assert.Equal("Tutoring", regression.Regression.Cause);
    }

    [Fact]
    public void EditWithoutAChange_GivesTheSameDraft()
    {
        // The window draws again only for another draft.
        Assert.Same(s_new, s_new.Change(inputs => inputs with { }));
        Assert.Same(s_new, s_new.Choose(MeansStudy.TwoGroups));
    }

    [Fact]
    public void Draft_NeedsAKindToStartWith()
    {
        Assert.Throws<ArgumentException>(() => new StudyDraft([]));
        Assert.Throws<ArgumentException>(() => new StudyDraft([RegressionStudy.Instance]));
    }
}
