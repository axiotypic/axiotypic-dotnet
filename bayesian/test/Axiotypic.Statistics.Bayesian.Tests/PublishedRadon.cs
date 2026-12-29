// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian;

// Both the long reference check and the short sampler comparison fit this same Stan model.
internal static class PublishedRadon
{
    internal const string Name = "radon_mn-radon_pooled";

    internal static Model Build(JsonElement data)
    {
        double[] Column(string name) => [.. data.GetProperty(name).EnumerateArray().Select(e => e.GetDouble())];

        var model = new Model();
        var alpha = model.Parameter("alpha", new Normal(0, 10));
        var beta = model.Parameter("beta", new Normal(0, 10));
        var sigma = model.Parameter("sigma_y", new HalfNormal(1));
        var mean = alpha + (beta * Expr.Constant(Column("floor_measure")));
        model.Observe("log_radon", new Normal(mean, sigma), Column("log_radon"));
        return model;
    }
}
