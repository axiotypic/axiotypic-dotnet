// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace SchoolMethods;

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
