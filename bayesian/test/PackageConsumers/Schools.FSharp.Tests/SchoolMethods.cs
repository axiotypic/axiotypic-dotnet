// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using Axiotypic.Bayesian;
using Axiotypic.Modeling;

namespace SchoolMethods;

/// <summary>The effect of each school, from docs/bayesian-csharp-api.md.</summary>
public sealed record VaryingEffect(Expr Scale, Expr ByGroup, Expr ByRow);

/// <summary>The C# component from docs/bayesian-csharp-api.md, for a model that F# builds.</summary>
public static class Effects
{
    public static VaryingEffect AtScale<T>(ModelScope scope, GroupIndex<T> groups, Expr scale)
        where T : notnull, IEquatable<T>
    {
        var z = scope.Parameter("z", new Normal(0, 1), Dimension.ForGroups(groups));
        var effect = scope.Deterministic("effect", scale * z);
        return new(scale, effect, Functions.ByRow(groups, effect));
    }

    public static VaryingEffect Varying<T>(ModelScope scope, GroupIndex<T> groups, double priorScale)
        where T : notnull, IEquatable<T>
    {
        var scale = scope.Parameter("scale", new HalfNormal(priorScale));
        return AtScale(scope, groups, scale);
    }

    public static Expr School(ModelScope scope, GroupIndex<string> schools, Expr age)
    {
        var a = Varying(scope.Scope("intercept"), schools, 1);
        var b = Varying(scope.Scope("slope"), schools, 0.5);
        return a.ByRow + age * b.ByRow;
    }
}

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
