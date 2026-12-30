// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

public sealed class LogitDiagnosticsTests
{
    // Synthetic readings. Each of the two independent groups has ten trials and two design rows.
    private static BinomialFit Readings()
    {
        var design = new DesignMatrixBuilder(4).Intercept()
            .Continuous<double>("reading", [50, 50, 70, 70], center: Center.Mean).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 3, 2, 4], 5), Link.Logit,
            Offset.Fixed([0.2, 0.2, -0.1, -0.1]));
        return GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
    }

    [Fact]
    public void C07PredictionsKeepTheTrialScaleAndFlagExtrapolation()
    {
        var fit = Readings();
        var diagnostics = new LogitDiagnostics(fit);
        var row = diagnostics.Rows[0];
        Near(0.4, row.Probability);
        Near(2, row.Expected);
        Near(0.5, row.Leverage);
        Near(-1 / Math.Sqrt(0.6), row.StandardizedPearson!.Value);
        Near(-Math.Sqrt(4 * (Math.Log(0.5) + 4 * Math.Log(4.0 / 3))), row.StandardizedDeviance!.Value);

        ReadOnlyDataFrame data = [ReadOnlySeries.Create([31d, 50, 60, 70], name: "reading")];
        var rows = fit.Schema.Transform(data);
        var offsets = Offset.Fixed([0, 0.2, 0, -0.1]);
        var individual = diagnostics.Predict(rows, offset: offsets);
        var groups = diagnostics.Predict(rows, [4, 6, 3, 5], offsets);
        var slope = (2 * Math.Log(1.5) + 0.3) / 20;
        Near(1 / (1 + Math.Exp(0.05 + 29 * slope)), individual[0].Probability);
        Near(individual[0].Probability, individual[0].Expected);
        Near(4 * individual[0].Probability, groups[0].Expected);
        Near(2.4, groups[1].Expected);
        Near(3, groups[3].Expected);
        Assert.Equal([true, false, false, false], groups.Select(p => p.Extrapolated));
        Assert.Throws<ArgumentException>(() => diagnostics.Predict(rows));
        Assert.Throws<ArgumentException>("trials", () => diagnostics.Predict(rows, [1], offsets));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => diagnostics.Predict(rows, [1, 2, 0, 1], offsets));
    }

    [Fact]
    public void ExpectedCountsCanSurviveWhenTheProbabilityRoundsToZero()
    {
        const int Trials = 1000000000;
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 1], 2), Link.Logit, Offset.Fixed([0, 0]));
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        var predicted = new LogitDiagnostics(fit).Predict(design, [Trials, 1], Offset.Fixed([-750, 0]));
        // The probability underflows, but the expected count is representable.
        var expected = Math.Exp(Math.Log(Trials) - 750);
        Assert.Equal(0d, predicted[0].Probability);
        Assert.Equal(expected, predicted[0].Expected, 5 * double.Epsilon);

        // The last training row has fixed log odds −750 regardless of the slope.
        var x = new DesignMatrixBuilder(3).Continuous<int>("x", [1, 1, 0]).Build();
        var training = new RegressionSpec(x, Response.Binomial([1, 1, 0], [2, 2, Trials]), Link.Logit,
            Offset.Fixed([0, 0, -750]));
        var row = new LogitDiagnostics(GeneralizedLinearModel.FitBinomial(training).GetFitOrThrow()).Rows[2];
        Assert.Equal(0d, row.Probability);
        Assert.Equal(expected, row.Expected, 5 * double.Epsilon);
    }

    [Fact]
    public void C13AssociationCountsWithinGroupTiesAndMatchesIndividualTrials()
    {
        var grouped = new LogitDiagnostics(Readings()).Association;
        var design = new DesignMatrixBuilder(20).Intercept()
            .Continuous<int>("x", [.. Enumerable.Repeat(0, 10), .. Enumerable.Repeat(1, 10)]).Build();
        var y = Response.Binomial([.. Enumerable.Repeat(0, 6), .. Enumerable.Repeat(1, 10), .. Enumerable.Repeat(0, 4)], 1);
        var spec = new RegressionSpec(design, y, Link.Logit);
        var individual = new LogitDiagnostics(GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow()).Association;
        foreach (var association in new[] { grouped, individual })
        {
            Assert.Equal((Int128)36, association.Concordant);
            Assert.Equal((Int128)16, association.Discordant);
            Assert.Equal((Int128)48, association.Tied);
            Near(0.6, association.Auc);
            Near(0.2, association.SomersD);
            Near(20.0 / 52, association.Gamma);
            Near(20.0 / 190, association.KendallTauA);
            Near(0.2, association.Pearson);
            Near(0.2, association.Spearman);
        }
    }

    [Fact]
    public void PearsonSurvivesProbabilitiesWhoseSquaresUnderflow()
    {
        // The two failures have the same probability by symmetry and the success has a lower one.
        var design = new DesignMatrixBuilder(3).Continuous<int>("x", [-1, 1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([0, 0, 1], 1), Link.Logit,
            Offset.Fixed([-400, -400, -401]));
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        Near(-1, new LogitDiagnostics(fit).Association.Pearson);
    }

    [Fact]
    public void TiedPredictionsGiveHalfCreditEvenWhenPairCountsExceedLong()
    {
        const int Half = 1_000_000_000;
        var spec = new RegressionSpec(new DesignMatrixBuilder(4).Intercept().Build(),
            Response.Binomial([Half, Half, Half, Half], 2 * Half), Link.Logit);
        var association = new LogitDiagnostics(GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow()).Association;
        Assert.Equal((Int128)16 * Half * Half, association.Tied);
        Near(0.5, association.Auc);
        Near(0, association.SomersD);
        Assert.True(double.IsNaN(association.Gamma));
        Assert.True(double.IsNaN(association.Pearson));
        Assert.True(double.IsNaN(association.Spearman));
    }

    [Fact]
    public void C13TheAggregateCheckUsesSuccessCountsAndFixedMidpoints()
    {
        // An allocation consistent with the six published totals, 26 events and the rounded discrepancy.
        // This checks only the bin arithmetic. The probabilities here are invented.
        var counts = Response.Binomial([5, 10, 2, 5, 2, 2], [99, 60, 22, 10, 7, 2]);
        var calibration = Calibration.FixedBins(counts, [0.04, 0.1, 0.2, 0.3, 0.4, 0.5], 10);
        Near(4.13795094, calibration.MidpointDiscrepancy);
        Near(4.95, calibration.Bins[0].Midpoint);
        Near(3.96, calibration.Bins[0].Fitted);
        Near(5.0 / 99, calibration.Bins[0].Proportion);
        Near(1.04 * 1.04 / 3.96 + 16.0 / 6 + 2.4 * 2.4 / 4.4 + 4.0 / 3 + 0.64 / 2.8 + 1,
            calibration.FittedDiscrepancy);
        Assert.Equal(10, calibration.Bins.Length);
        Assert.All(calibration.Bins.Skip(6), bin =>
        {
            Assert.Equal(0, bin.Trials);
            Assert.True(double.IsNaN(bin.Proportion));
        });
    }

    [Fact]
    public void BinsRespectBothEndpointsAndTheNeighborsOfABoundary()
    {
        var counts = Response.Binomial([0, 0, 1, 1, 1], 1);
        var bins = Calibration.FixedBins(counts, [0, double.BitDecrement(0.9), 0.9, double.BitIncrement(0.9), 1], 10);
        Assert.Equal(1, bins.Bins[0].Trials);
        Assert.Equal(1, bins.Bins[8].Trials);
        Assert.Equal(3, bins.Bins[9].Observed);
        Assert.Equal(1, Calibration.FixedBins(counts, [0.29, 0, 0, 0, 0], 100).Bins[29].Trials);
        var impossible = Calibration.FixedBins(Response.Binomial([1], 1), [0], 1);
        Assert.Equal(double.PositiveInfinity, impossible.FittedDiscrepancy);
        var tiny = Calibration.FixedBins(Response.Binomial([0], 1), [1e-200], 1);
        Assert.Equal(1e-200, tiny.FittedDiscrepancy);
        var fitted = Calibration.FixedBins(Readings(), 2);
        Near(0, fitted.FittedDiscrepancy);
        Near(1.2, fitted.MidpointDiscrepancy);
        Assert.Throws<ArgumentException>("probabilities", () => Calibration.FixedBins(counts, [0], 5));
        Assert.Throws<ArgumentOutOfRangeException>("binCount", () => Calibration.FixedBins(Readings(), 0));
        Assert.Throws<ArgumentOutOfRangeException>("probabilities",
            () => Calibration.FixedBins(counts, [0, 0, 0, double.NaN, 0], 5));
    }

    [Fact]
    public void C13DeletingAGroupChangesOneLogOddsAndKeepsTheOriginalCenter()
    {
        var fit = Readings();
        var step = CaseDeletion.OneStep(fit, 0);
        var refit = CaseDeletion.Refit(fit, 0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(step.IsOneStep);
        Assert.False(refit.IsOneStep);
        // After removing one success in five trials, the first group has three in five.
        // Newton's update from p = 0.4 is (3 − 5p) / (5p(1 − p)). The other group stays fixed.
        var change = 1 / 1.2;
        var exact = 2 * Math.Log(1.5);
        foreach (var (deletion, delta) in new[] { (step, change), (refit, exact) })
        {
            Assert.Equal(FitStatus.Success, deletion.Status);
            Assert.Same(fit.Schema, deletion.Coefficients!.Schema);
            Near([-0.05 + delta / 2, (exact + 0.3 - delta) / 20], deletion.Coefficients.AsReadOnlySpan());
            Near([delta / 2, -delta / 20], deletion.CoefficientChanges.AsSpan());
            var difference = 1 / (1 + 1.5 * Math.Exp(-delta)) - 0.4;
            Near([difference, difference, 0, 0], deletion.ProbabilityChanges.AsSpan());
        }

        Assert.True(Math.Abs(step.Coefficients![0] - refit.Coefficients![0]) > 0.01);
    }

    [Fact]
    public void OneStepUsesTheRetainedScoreEvenWhenTheFitStoppedEarly()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([260000, 1], [1000000, 4]), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec, tolerance: 0.01).GetFitOrThrow();
        // The intercept is the only parameter. The remaining group contributes all the score and information.
        var p = fit.FittedValues[1];
        var expected = (1 - 4 * p) / (4 * p * (1 - p));
        var step = CaseDeletion.OneStep(fit, 0);
        Near(expected, step.CoefficientChanges[0]);
        Near(fit.Coefficients[0] + expected, step.Coefficients![0]);
    }

    [Fact]
    public void OneStepKeepsTheSameLogOddsChangeAtLargePredictorScales()
    {
        foreach (var x in new[] { 1, 1e308 })
        {
            var design = new DesignMatrixBuilder(3).Continuous<double>("x", [x, x, x]).Build();
            var spec = new RegressionSpec(design, Response.Binomial([1, 9, 5], 10), Link.Logit);
            var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
            // At p = 1/2 the retained score in log odds is 14 − 10 and the information is 20/4.
            var step = CaseDeletion.OneStep(fit, 0);
            Assert.Equal(FitStatus.Success, step.Status);
            Near(0.8, x * step.CoefficientChanges[0]);
            Near(1 / (1 + Math.Exp(-0.8)) - 0.5, step.ProbabilityChanges[0]);
        }
    }

    [Fact]
    public void AlmostUnitLeverageStillLeavesAnEstimableSlope()
    {
        const double Large = 20000000;
        var design = new DesignMatrixBuilder(2).Continuous<double>("x", [Large, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 1], [2, 3]), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        // With just one column, 1 − h is the retained share of the total information.
        var p = fit.FittedValues[0];
        var q = fit.FittedValues[1];
        var retained = 3 * q * (1 - q);
        var scale = Math.Sqrt(retained / (2 * p * (1 - p) * Large * Large + retained));
        var step = CaseDeletion.OneStep(fit, 0);
        Assert.Equal(FitStatus.Success, step.Status);
        Near((1 - 3 * q) / retained, step.CoefficientChanges[0]);
        var row = new LogitDiagnostics(fit).Rows[0];
        Near(fit.PearsonResiduals[0] / scale, row.StandardizedPearson!.Value);
        Near(fit.DevianceResiduals[0] / scale, row.StandardizedDeviance!.Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.5)]
    public void StandardizedResidualsSurviveAnOverflowingRowProduct(double retained)
    {
        const double Large = 1.3e308;
        var design = new DesignMatrixBuilder(2).Continuous<double>("x", [Large, retained]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 1], 2), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        // Both root weights are 1/√2. The unweighted product overflows for either retained value,
        // and the weighted length overflows for 0.5. The scale is retained / hypot(retained, Large).
        var row = new LogitDiagnostics(fit).Rows[0];
        Assert.Equal(0d, row.StandardizedPearson);
        Assert.Equal(0d, row.StandardizedDeviance);
        Near(retained, Large * CaseDeletion.ResidualScale(fit, 0));
    }

    [Fact]
    public void SingletonIndicatorsDoNotRequireCopiesOfTheRetainedDesign()
    {
        const int Rows = 48;
        var builder = new DesignMatrixBuilder(Rows).Intercept();
        for (var i = 0; i < Rows - 2; i++)
        {
            var indicator = new int[Rows];
            indicator[i] = 1;
            builder.Continuous<int>($"level{i}", indicator);
        }

        var spec = new RegressionSpec(builder.Build(), Response.Binomial([.. Enumerable.Repeat(1, Rows)], 2), Link.Logit);
        var diagnostics = new LogitDiagnostics(GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow());
        Assert.All(diagnostics.Rows.Take(Rows - 2), row =>
        {
            Assert.Null(row.StandardizedPearson);
            Assert.Null(row.StandardizedDeviance);
        });
        Assert.All(diagnostics.Rows.TakeLast(2), row => Assert.Equal(0d, row.StandardizedPearson));

        // Deleting a singleton zeros a column. Diagnostics should allocate less than even one
        // copy of the remaining (Rows − 1) by (Rows − 1) design.
        var allocated = AllocationCounter.Allocated(() => GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow(),
            static fit => new LogitDiagnostics(fit));
        Assert.True(allocated < sizeof(double) * (Rows - 1) * (Rows - 1), $"Allocated {allocated} bytes.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AUniqueIndicatorLosesRankEvenWithResidualDegreesOfFreedom(int shift)
    {
        // Dropping row zero leaves a zero column or a copy of the intercept. Only the first
        // case can be detected without factoring the retained design.
        var design = new DesignMatrixBuilder(3).Intercept().Continuous<int>("x", [1 + shift, shift, shift]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 1, 2], 3), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        Assert.Equal(FitStatus.RankDeficient, CaseDeletion.OneStep(fit, 0).Status);
        var diagnostics = new LogitDiagnostics(fit);
        Assert.Null(diagnostics.Rows[0].StandardizedPearson);
        Assert.Null(diagnostics.Rows[0].StandardizedDeviance);
        Assert.NotNull(diagnostics.Rows[1].StandardizedPearson);
    }

    [Fact]
    public void AFiniteStepCanHideSeparationOnDeletion()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<int>("x", [0, 0, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([0, 1, 0, 1], 1), Link.Logit);
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        Assert.Equal(FitStatus.Success, CaseDeletion.OneStep(fit, 0).Status);
        var exact = CaseDeletion.Refit(fit, 0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(FitStatus.Separated, exact.Status);
        Assert.Null(exact.Coefficients);
        Assert.Empty(exact.ProbabilityChanges);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => CaseDeletion.OneStep(fit, 4));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void UnitLeverageLeavesNoStandardizedResidualOrDeletion(int rows)
    {
        var builder = new DesignMatrixBuilder(rows).Intercept();
        if (rows == 2)
        {
            builder.Continuous<int>("x", [0, 1]);
        }

        var response = Response.Binomial([.. Enumerable.Repeat(1, rows)], 3);
        var fit = GeneralizedLinearModel.FitBinomial(new RegressionSpec(builder.Build(), response, Link.Logit)).GetFitOrThrow();
        var row = new LogitDiagnostics(fit).Rows[0];
        Near(1, row.Leverage);
        Assert.Null(row.StandardizedPearson);
        Assert.Null(row.StandardizedDeviance);
        Assert.Equal(FitStatus.RankDeficient, CaseDeletion.OneStep(fit, 0).Status);
        var exact = CaseDeletion.Refit(fit, 0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(FitStatus.RankDeficient, exact.Status);
    }
}
