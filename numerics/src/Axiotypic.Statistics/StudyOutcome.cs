// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Statistics;

/// <summary>What happened to one simulated study.</summary>
/// <typeparam name="TResult">The type that the analysis returns.</typeparam>
public sealed class StudyOutcome<TResult>
{
    private readonly TResult? _result;

    internal StudyOutcome(StudyReplicate study, StudyStatus status, double? truth = null, TResult? result = default,
        Exception? failure = null)
    {
        (Study, Status, Truth, _result, Failure) = (study, status, truth, result, failure);
    }

    /// <summary>Gets the size and the number of the study, and the seed of its analysis.</summary>
    public StudyReplicate Study { get; }

    /// <summary>Gets how far the study got.</summary>
    public StudyStatus Status { get; }

    /// <summary>Gets the true effect that the data were made from, or null if there are no data.</summary>
    public double? Truth { get; }

    /// <summary>Gets what the analysis returned.</summary>
    /// <exception cref="InvalidOperationException">The study has no result. Read <see cref="Status"/> first.</exception>
    public TResult Result => TryGetResult(out var result)
        ? result
        : throw new InvalidOperationException($"This study has no result. Its status is {Status}.");

    /// <summary>Gets the exception that ended the study, or null. Its message can hold data of the caller.</summary>
    public Exception? Failure { get; }

    /// <summary>Gets what the analysis returned, if it did.</summary>
    /// <param name="result">The result, or the default value if there is none.</param>
    /// <returns>Whether the study has a result.</returns>
    public bool TryGetResult([MaybeNullWhen(false)] out TResult result)
    {
        result = _result;
        return Status == StudyStatus.Completed;
    }
}
