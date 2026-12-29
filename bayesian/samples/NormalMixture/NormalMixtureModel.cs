// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Samples;

internal static class NormalMixtureModel
{
    internal static Model Build(double[] readings)
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 1));
        var precise = Log(p) + new Normal(0, 1).LogDensities(readings);
        var coarse = Log(1 - p) + new Normal(0, 5).LogDensities(readings);

        // Each row has its own instrument choice. Combine the alternatives before adding rows.
        var rows = LogAddExp(precise, coarse);
        model.AddLogDensity(Sum(rows));
        model.Deterministic("precise", Exp(precise - rows));
        return model;
    }
}
