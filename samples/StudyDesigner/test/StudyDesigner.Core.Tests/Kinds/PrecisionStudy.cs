// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Distributions;
using StudyDesigner.Core.Forms;
using StudyDesigner.Core.Pages;

namespace StudyDesigner.Core.Kinds;

/// <summary>
/// A kind of study that only the tests have: how far can the mean of each of two tests be from the true one? It shows that a new
/// kind needs no change to the core or the window. It has a small table, which no kind of the app has yet.
/// </summary>
internal sealed class PrecisionStudy : StudyKind<PrecisionInputs>
{
    private static readonly ImmutableArray<string> s_measures = ["Reading", "Spelling"];

    private PrecisionStudy()
        : base("How precise a mean is")
    {
    }

    public static PrecisionStudy Instance { get; } = new();

    public override StudyInputs CreateInputs() => new PrecisionInputs();

    protected override ImmutableArray<FormSection> GetForm(PrecisionInputs inputs)
    {
        var fields = FieldFactory.For(inputs);
        return
        [
            new("The study",
            [
                fields.Number(nameof(PrecisionInputs.People), "People", inputs.People,
                    static (old, value) => old with { People = value }) with { IsWhole = true },
                fields.Table(nameof(PrecisionInputs.Spreads), "How much people differ", ["SD"],
                    [.. s_measures.Zip(inputs.Spreads, (name, spread) => (name, ImmutableArray.Create(spread)))],
                    static (old, row, _, value) => old with { Spreads = old.Spreads.SetItem(row, value) }),
            ]),
        ];
    }

    protected override Func<PrecisionInputs, CancellationToken, StudyPage> CreateCalculation() => static (inputs, _) =>
    {
        var errors = new NormalDistribution(0, 1).UpperQuantile(0.025) / Math.Sqrt(inputs.People);
        return new()
        {
            Inputs = inputs,
            Tiles = [.. s_measures.Zip(inputs.Spreads, (name, spread) =>
                new ResultTile(name, StudyText.Rounded(errors * spread), "points from the true mean, or less, in 95% of studies"))],
        };
    };

    protected override IEnumerable<Assumption> GetAssumptions(PrecisionInputs inputs) =>
    [
        new("Design", Name),
        new("People", StudyText.Count((int)inputs.People)),
        .. s_measures.Zip(inputs.Spreads, (name, spread) => new Assumption($"Standard deviation of {name}", StudyText.Points(spread))),
    ];

    protected override string CreateCode(PrecisionInputs inputs) => $$"""
        #:package Axiotypic.Statistics@*

        using Axiotypic.Statistics.Distributions;

        var errors = new NormalDistribution(0, 1).UpperQuantile(0.025) / Math.Sqrt({{CodeText.Write(inputs.People)}});
        Console.WriteLine($"Reading: {errors * {{CodeText.Write(inputs.Spreads[0])}}:F2}");
        Console.WriteLine($"Spelling: {errors * {{CodeText.Write(inputs.Spreads[1])}}:F2}");

        """;
}
