// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A fit or rejection and the controls that produced it.</summary>
public sealed class RecordedFit<TFit> where TFit : class
{
    internal RecordedFit(FitResult<TFit> result, FitRecord record)
    {
        Result = result;
        Record = record;
        record.Complete(result);
    }

    /// <summary>Gets the original result, including the detailed reason for a rejection.</summary>
    public FitResult<TFit> Result { get; }
    /// <summary>Gets the record even when there are no estimates.</summary>
    public FitRecord Record { get; }
    /// <inheritdoc cref="FitResult{TFit}.GetFitOrThrow"/>
    public TFit GetFitOrThrow() => Result.GetFitOrThrow();
}
