// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>A batch that can be inspected before selecting its typed representation.</summary>
public interface IObservationBatch
{
    /// <summary>The exact variable represented by this batch.</summary>
    IVariableDefinition Definition { get; }

    /// <summary>The number of observations, including missing results.</summary>
    int Count { get; }
}
