// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using LogDensityStudy;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Tests the scoring and the rule of the study in docs/bayesian-log-density, without its fits.</summary>
public sealed class LogDensityStudyTests
{
    [Theory]
    [InlineData(59, true)]
    [InlineData(60, false)]
    [InlineData(140, false)]
    [InlineData(141, true)]
    public void AnErrorOfExactlyOnePercentagePointIsAllowed(int above, bool misses) => Assert.Equal(misses, Fits.MissesTail(above, 4000));

    [Fact]
    public void NoTwoPlannedFitsShareADataset()
    {
        var plan = Fits.Plan(Fits.First, Fits.Count).ToArray();
        Assert.Equal(Cases.All.Length * Fits.Count, plan.Length);
        Assert.Equal(plan.Length, plan.Select(job => job.Dataset).Distinct().Count());
        Assert.Equal(Cases.All.Length, plan.Select(job => (job.Case.Case, job.Case.Variant.Name)).Distinct().Count());
    }

    [Theory]
    [InlineData(11, 65, false)]
    [InlineData(12, 65, true)]
    [InlineData(12, 66, false)]
    public void TheLimitsOfTheRuleAreTheOnesInThePlan(int hardWarned, int soundWarned, bool add) => Assert.Equal(add, Decision.From(
        [.. Repeat(Group.Hard, hardWarned, true), .. Repeat(Group.Hard, 130 - hardWarned, false),
            .. Repeat(Group.Sound, soundWarned, true), .. Repeat(Group.Sound, 4000 - soundWarned, false)]).AddTheCheck);

    // A warning on most wrong fits is no evidence if the accurate fits of the same variant get it as often.
    [Theory]
    [InlineData(6, 90, 1, false)]
    [InlineData(6, 54, 0.6386, false)]
    [InlineData(6, 9, 0.0006, true)]
    [InlineData(5, 0, 0, false)]
    public void AWarningMustTellWrongFitsFromAccurateOnes(int wrongWarned, int accurateWarned, double chance, bool finds)
    {
        var decision = Decision.From([.. Built("a", 10, wrongWarned, 90, accurateWarned), .. Repeat(Group.Sound, 4000, false)]);
        Assert.Equal((10, wrongWarned, 90, accurateWarned), (decision.Wrong, decision.WrongWarned, decision.Accurate, decision.AccurateWarned));
        Assert.Equal(chance, decision.ChanceOfAsMany, 4);
        Assert.Equal(finds, decision.FindsWrongFits);
        Assert.Equal(finds, decision.AddTheCheck);
    }

    // The variant with more wrong fits also has more warnings. Pooled, that would look like evidence. Within each variant there is none.
    [Fact]
    public void ADifferenceBetweenVariantsIsNotEvidence()
    {
        var decision = Decision.From([.. Built("a", 1, 0, 99, 0), .. Built("b", 50, 50, 50, 50), .. Repeat(Group.Sound, 4000, false)]);
        Assert.Equal((51, 50, 149, 50), (decision.Wrong, decision.WrongWarned, decision.Accurate, decision.AccurateWarned));
        Assert.Equal(1, decision.ChanceOfAsMany, 12);
        Assert.False(decision.FindsWrongFits);
    }

    [Fact]
    public void OnlyTheCompleteRunGetsADecision()
    {
        Fit[] all = [.. Fits.Plan(Fits.First, Fits.Count).Select(job =>
            new Fit(job.Case.Group, job.Case.Case, job.Case.Variant.Name, job.Dataset, true, false, double.NaN))];
        Assert.Contains("The rule says to keep the present check.", Text(all), StringComparison.Ordinal);
        Fit[][] others = [all[1..], [.. all, all[0]], [all[1], .. all[1..]], [all[0] with { Dataset = 1 }, .. all[1..]], [all[0] with { Group = Group.Named }, .. all[1..]]];
        Assert.All(others, fits =>
        {
            Assert.Contains("Exploratory.", Text(fits), StringComparison.Ordinal);
            Assert.DoesNotContain("The rule says", Text(fits), StringComparison.Ordinal);
        });
    }

    // The reference values come from adaptive integration with SciPy.
    [Fact]
    public void TheExactAnswersForHeavyTailMatchAnotherCalculation()
    {
        var exact = HeavyTail.Exact([-1, 0.5, 2, 0, 1.5]);
        Assert.Equal(6, exact.Length);
        Assert.Equal(0.494602, exact[0].Mean, 1e-5);
        Assert.Equal(0.424729, exact[0].Around.Sd, 1e-5);
        var (mean, around) = exact[3];
        Assert.Equal(2.098911, mean, 1e-3);
        Assert.Equal(7.752269, around.Sd, 1e-3);
        Assert.Equal(15.17203, mean + around.Exceeded(0.05), 1e-2);
        Assert.Equal(26.33872, mean + around.Exceeded(0.025), 1e-2);
    }

    private static string Text(Fit[] fits)
    {
        using var writer = new StringWriter();
        Report.Write(fits, writer);
        return writer.ToString();
    }

    private static IEnumerable<Fit> Repeat(Group group, int count, bool warned, string variant = "", double shareWrong = double.NaN) =>
        Enumerable.Repeat(new Fit(group, "case", variant, 0, true, warned, shareWrong), count);

    private static Fit[] Built(string variant, int wrong, int wrongWarned, int accurate, int accurateWarned) =>
        [.. Repeat(Group.Built, wrongWarned, true, variant, 1), .. Repeat(Group.Built, wrong - wrongWarned, false, variant, 1),
            .. Repeat(Group.Built, accurateWarned, true, variant, 0), .. Repeat(Group.Built, accurate - accurateWarned, false, variant, 0)];
}
