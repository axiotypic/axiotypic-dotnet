// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian.Comparison;

internal sealed record Reference(string Name, double Mean, double MeanSquare, double MeanError = 0,
    double MeanSquareError = 0);

internal sealed record Target(string Name, CompiledModel Model, Reference[] Quantities)
{
    private const double Small = 0.25;
    private const double Large = 4;

    // Bou-Rabee et al., equation 29. The model graph differentiates both parameterizations.
    // https://www.jmlr.org/papers/volume27/25-1452/25-1452.pdf
    internal static Target Funnel(bool centered)
    {
        var model = new Model();
        var omega = model.Parameter("omega", new Normal(0, 3));
        var prior = centered ? new Normal(0, Functions.Exp(omega * 0.5)) : new Normal(0, 1);
        model.Parameter(centered ? "x" : "z", prior, new Dimension("coordinate", 9));
        return new(centered ? "centered" : "noncentered", model.Compile(), [new("omega", 0, 9)]);
    }

    internal static Target Gaussian(bool rotated)
    {
        var model = new Model();
        const double Narrow = Small * Small;
        const double Wide = Large * Large;
        if (!rotated)
        {
            model.Parameter("x", new Normal(0, Small));
            model.Parameter("y", new Normal(0, Large));
            return new("independent", model.Compile(), [new("x", 0, Narrow), new("y", 0, Wide)]);
        }

        // Sampling in x and y leaves the correlation in the target. Project onto both axes for scoring.
        var x = model.FreeParameter("x");
        var y = model.FreeParameter("y");
        var a = model.Deterministic("a", (x + y) / Math.Sqrt(2));
        var b = model.Deterministic("b", (x - y) / Math.Sqrt(2));
        model.AddLogDensity(-0.5 * ((a * a / Narrow) + (b * b / Wide)));
        const double Marginal = (Narrow + Wide) / 2;
        return new("rotated", model.Compile(),
            [new("x", 0, Marginal), new("y", 0, Marginal), new("a", 0, Narrow), new("b", 0, Wide)]);
    }

    internal static Target Radon(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var reference = document.RootElement.GetProperty("cases").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == PublishedRadon.Name);
        var parameters = reference.GetProperty("parameters");
        var quantities = new Reference[parameters.GetArrayLength()];
        for (var i = 0; i < quantities.Length; i++)
        {
            double Value(string name) => reference.GetProperty(name)[i].GetDouble();
            quantities[i] = new(parameters[i].GetString()!, Value("mean"), Value("meanSquare"),
                Value("meanError"), Value("meanSquareError"));
        }

        return new(PublishedRadon.Name, PublishedRadon.Build(reference.GetProperty("data")).Compile(), quantities);
    }
}
