// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>All repetitions at one setting or training fraction.</summary>
/// <typeparam name="TSetting">The setting or requested training fraction.</typeparam>
/// <typeparam name="TModel">The type of each optional fitted model.</typeparam>
public sealed class CurvePoint<TSetting, TModel>
{
    internal CurvePoint(TSetting setting, ValidationRepetition<TModel>[] repetitions)
    {
        Setting = setting;
        Repetitions = ImmutableCollectionsMarshal.AsImmutableArray(repetitions);
    }

    /// <summary>Gets the setting used to build the plan, or the requested fraction before rounding.</summary>
    public TSetting Setting { get; }

    /// <summary>Gets every repetition in order. The same split index identifies its rows, training and test
    /// scores, optional times and optional model. See each split for actual row and group counts.</summary>
    public IReadOnlyList<ValidationRepetition<TModel>> Repetitions { get; }
}
