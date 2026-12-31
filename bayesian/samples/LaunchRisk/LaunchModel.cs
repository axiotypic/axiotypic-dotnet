// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

[assembly: SuppressMessage("Maintainability", "CA1515", Scope = "namespaceanddescendants",
    Target = "~N:Axiotypic.Statistics.Bayesian.Samples.Launches",
    Justification = "The paired F# script references this app to share its integrals.")]

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>Models of the chance of trouble. Each has a line with a height at 65 °F and a slope per 10 °F.</summary>
public static class LaunchModel
{
    // One row with a constant and nothing else: a line has a single height at one temperature.
    private static readonly DesignMatrix s_constant = new DesignMatrixBuilder().Continuous<double>("constant", [1]).Build();

    /// <summary>What we believe before the flights: trouble is likely at 55 °F and unlikely at 75 °F.</summary>
    /// <remarks>
    /// Every link and every set of flights uses these same two priors, so their evidence can be compared. The mean chances
    /// are 0.63 and 0.37. The shapes are from Christensen, https://doi.org/10.1007/978-3-031-69038-9, chapter 13.
    /// </remarks>
    public static ProfileProbabilityPrior Chances { get; } =
        ProfileProbabilityPrior.Create(Rows([55, 75]), new BetaDistribution(1, 0.577), new BetaDistribution(0.577, 1));

    /// <summary>Reads the flights in order of temperature.</summary>
    public static Flight[] Read(string path) => [.. File.ReadLines(path).Skip(1).Select(line =>
    {
        var fields = line.Split(',');
        int Number(int column) => int.Parse(fields[column], CultureInfo.InvariantCulture);
        return new Flight(fields[0], Number(1), Number(2));
    })];

    /// <summary>Encodes temperatures as the columns of the line. Tens of degrees keep both coefficients near one.</summary>
    public static DesignMatrix Rows(IReadOnlyList<int> temperatures) => new DesignMatrixBuilder().Intercept()
        .Continuous<double>("tens", [.. temperatures.Select(temperature => (temperature - 65) / 10.0)]).Build();

    /// <summary>Builds the model with a proper prior, and names each launch so that evidence can be compared.</summary>
    public static Model Build(LinkCurve link, IReadOnlyList<Flight> flights)
    {
        var (model, line) = Start(link, flights);
        var law = new Binomial(Chance(link, flights, line));
        model.Deterministic("logChance", law.LogProbabilities(Trouble(flights)));
        model.Observe("trouble", law, Trouble(flights));
        model.IdentifyObservations(Target(flights));
        return model;
    }

    /// <summary>Builds the model with only a part of the prior, or with none of it.</summary>
    /// <remarks>
    /// <para>
    /// Without a prior for the chance at 55 or 75 °F, every height of the line there is equally likely before the flights.
    /// The posterior still exists, because the flights with and without trouble overlap in temperature.
    /// </para>
    /// <para>
    /// The evidence does not exist. A flat density over every height has no total, so its constant is arbitrary.
    /// </para>
    /// </remarks>
    public static Model BuildPartial(LinkCurve link, IReadOnlyList<Flight> flights, bool keep55, bool keep75)
    {
        ArgumentNullException.ThrowIfNull(link);
        var model = new Model();
        var low = Height("height55", Chances.Probabilities[0], keep55);
        var high = Height("height75", Chances.Probabilities[1], keep75);
        var line = Functions.Concat((low + high) / 2, (high - low) / 2);
        Report(model, link, flights, line);
        model.Observe("trouble", new Binomial(Chance(link, flights, line)), Trouble(flights));
        model.IdentifyObservations(Target(flights));
        return model;

        Expr Height(string name, BetaDistribution chance, bool keep) => keep
            ? model.Coefficients(name, link.Prior(ProfileProbabilityPrior.Create(s_constant, chance))).Values[0]
            : model.FreeParameter(name);
    }

    /// <summary>Builds the model again without some flights. The prior stays the same.</summary>
    public static RefitModel Rebuild(LinkCurve link, IReadOnlyList<Flight> flights, RefitSplit split)
    {
        ArgumentNullException.ThrowIfNull(split);
        var omitted = split.HeldOut(flights);
        var (model, line) = Start(link, flights);
        var heldOut = new Binomial(Chance(link, omitted, line));

        // The average of this over the flights that remain, and its average over all of them, give both divergences.
        model.Deterministic("omittedLogChance", heldOut.LogProbabilities(Trouble(omitted)));
        return split.Prepare(model, new Binomial(Chance(link, split.Training(flights), line)), heldOut);
    }

    /// <summary>Names what the model predicts. Two evidences can be compared only if these agree.</summary>
    public static ObservationTarget Target(IReadOnlyList<Flight> flights) => new("trouble",
        [.. flights.Select(flight => flight.Launch)], "erosion or blowby in at least one O-ring, yes or no",
        "separate launches");

    public static BinomialResponse Trouble(IReadOnlyList<Flight> flights) =>
        Response.Binomial([.. flights.Select(flight => flight.Trouble)], 1);

    // Every model reports the slope in the usual unit and the chance of trouble at the temperature of every flight.
    private static (Model Model, Expr Line) Start(LinkCurve link, IReadOnlyList<Flight> flights)
    {
        ArgumentNullException.ThrowIfNull(link);
        var model = new Model();
        var line = model.Coefficients("line", link.Prior(Chances)).Values;
        Report(model, link, flights, line);
        return (model, line);
    }

    private static void Report(Model model, LinkCurve link, IReadOnlyList<Flight> flights, Expr line)
    {
        model.Deterministic("slope", line[1] / 10);
        model.Deterministic("chance", Chance(link, flights, line));
    }

    private static Expr Chance(LinkCurve link, IReadOnlyList<Flight> flights, Expr line) =>
        link.Chance(Functions.Dot(Rows([.. flights.Select(flight => flight.Temperature)]).AsTensorSpan(), line));
}
