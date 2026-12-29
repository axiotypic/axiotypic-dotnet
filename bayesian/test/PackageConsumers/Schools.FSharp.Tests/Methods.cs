// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace SchoolMethods;

/// <summary>C# methods that take what F# built. They use the core package and know nothing of F#.</summary>
public static class Methods
{
    /// <summary>Fits a model that the caller built.</summary>
    public static Posterior Fit(Model model, NutsOptions options)
    {
        return model.Sample(options);
    }

    /// <summary>Loads a fit that the caller saved.</summary>
    public static Posterior Load(Stream file)
    {
        return ParameterDraws.Load<Posterior>(file);
    }

    /// <summary>Builds the school model with a component from the caller, as docs/bayesian-csharp-api.md does.</summary>
    public static Model Build(RegressionSpec spec, Func<ModelScope, Expr> schoolEffects)
    {
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var delta = schoolEffects(model.Scope("school"));
        model.Observe("successes", spec, beta, additionalPredictor: delta);
        return model;
    }

    /// <summary>Evaluates each element of a component at one position of its coordinates.</summary>
    /// <remarks>A compiled model gives only a log density, so this adds one element at a time to the priors.</remarks>
    public static double[] Evaluate(Func<ModelScope, Expr> component, double[] position)
    {
        var gradient = new double[position.Length];
        var values = new double[component(new Model().Root).Length];
        for (var i = 0; i < values.Length; i++)
        {
            var model = new Model();
            var value = component(model.Root);
            var prior = model.Compile();
            model.AddLogDensity(Functions.Gather(value, [i]));
            values[i] = model.Compile().Evaluate(position, gradient) - prior.Evaluate(position, gradient);
        }

        return values;
    }
}
