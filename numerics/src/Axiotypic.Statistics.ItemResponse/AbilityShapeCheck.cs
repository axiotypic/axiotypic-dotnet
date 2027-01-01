// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Checks the normal curves of ability of a fit.</summary>
/// <remarks>
/// <see cref="AbilityShapeTest"/> gives the p-value. The size needs the best other curve, and one step from the normal curve is
/// too far from it. In a trial with two equal populations 3 standard deviations apart, one step gave a gap of 0.21 where the
/// truth was 0.06. So fit the answers again with an estimated shape, which gave 0.06.
/// </remarks>
internal static class AbilityShapeCheck
{
    internal static AbilityChecks Run(ItemFit fit, ItemResponses responses, IReadOnlyDictionary<string, string>? groups, int workers,
        CancellationToken cancellationToken)
    {
        if (fit.Shape == AbilityShape.Estimated)
        {
            throw new InvalidOperationException(
                "This fit estimated the shape of ability, so there is no normal curve to check. Check a fit with a normal curve.");
        }

        var answers = FittedAnswers.Create(fit, responses, groups, workers, cancellationToken);
        var evidence = AbilityShapeTest.Run(answers, fit.Model == ItemModel.Rasch, workers, cancellationToken);
        var checks = ImmutableArray.CreateBuilder<AbilityCheck>(evidence.Length);
        for (var curve = 0; curve < evidence.Length; curve++)
        {
            var group = fit.Groups.Count == 0 ? null : fit.Groups[curve].Name;
            var shape = Estimate(fit.Model, evidence.Length == 1 ? responses : responses.KeepPeople(name => groups![name] == group),
                workers, cancellationToken);
            checks.Add(new AbilityCheck(group, answers.Data.GroupCounts[curve], GetGap(shape), evidence[curve].PValue, GetLevels(shape)));
        }

        return new AbilityChecks(checks.MoveToImmutable());
    }

    private static BentNormal? Estimate(ItemModel model, ItemResponses responses, int workers, CancellationToken cancellationToken) =>
        ItemResponseModel.Fit(responses, model, AbilityShape.Estimated, workers, cancellationToken) is ItemFitResult.Fitted { Fit: var fit }
            ? fit.Bank.Prior.Bend
            : null;

    /// <summary>Gets the largest distance between the shares of people below an ability.</summary>
    private static double GetGap(BentNormal? shape)
    {
        if (shape is null)
        {
            return double.NaN;
        }

        // The distance is flat near its largest value, so the nearest point is wrong by less than 1e-4 of it.
        const int PointsPerUnit = 100;
        const int Points = (int)MarginalLikelihood.Range * PointsPerUnit;
        var largest = 0.0;
        for (var point = -Points; point <= Points; point++)
        {
            var ability = point / (double)PointsPerUnit;
            largest = Math.Max(largest,
                Math.Abs(shape.GetShareBelow(ability) - NormalDistribution.Standard.CumulativeProbability(ability)));
        }

        return largest;
    }

    private static ImmutableArray<AbilityCheckLevel> GetLevels(BentNormal? shape) =>
    [
        .. Enumerable.Range(0, AbilityRanges.Count).Select(AbilityRanges.GetBounds).Select(bounds => new AbilityCheckLevel(
            bounds.Lower, bounds.Upper,
            NormalDistribution.Standard.CumulativeProbability(bounds.Upper) - NormalDistribution.Standard.CumulativeProbability(bounds.Lower),
            shape is null ? double.NaN : shape.GetShareBelow(bounds.Upper) - shape.GetShareBelow(bounds.Lower))),
    ];
}
