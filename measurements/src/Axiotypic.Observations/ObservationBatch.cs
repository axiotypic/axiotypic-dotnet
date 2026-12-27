// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>Creates ordered snapshots of observations for one variable and revision.</summary>
public static class ObservationBatch
{
    /// <summary>Snapshots an array of observations in order, retaining repeated attempts.</summary>
    /// <exception cref="ObservationBatchException">A row is null or does not match the definition.</exception>
    public static ObservationBatch<T> Create<T>(VariableDefinition<T> definition,
        params Observation<T>[] rows) where T : notnull => new(definition, rows);

    /// <summary>Consumes the source once, stopping at the first incompatible row.</summary>
    /// <remarks>If reading a row and disposing the enumerator both fail, the first exception reaches the caller.</remarks>
    /// <exception cref="ObservationBatchException">A row is null or does not match the definition.</exception>
    public static ObservationBatch<T> Create<T>(VariableDefinition<T> definition,
        IEnumerable<Observation<T>> rows) where T : notnull => new(definition, rows);
}
