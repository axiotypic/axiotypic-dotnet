// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>One count that a calculation changes and a <see cref="ProgressDisplay"/> reads. It starts at zero.</summary>
/// <remarks>
/// All members are safe to use from several threads. The counter writes nothing itself, so it works without a display
/// and after the display stops.
/// </remarks>
public sealed class ProgressCounter : IProgress<long>
{
    private const long Unknown = -1;

    private readonly string _name;
    private long _completed;

    // A long? takes two words, so another thread could see half of a change.
    private long _total;

    /// <summary>Creates a counter at zero.</summary>
    /// <param name="name">The name of the work, such as a file or a set of replicates. It can be empty.</param>
    /// <param name="total">How many there are, or <see langword="null"/> if that is not known yet.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="total"/> is negative.</exception>
    public ProgressCounter(string name, long? total = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _total = Stored(total, nameof(total));
        _name = name;
    }

    /// <summary>
    /// How many there are, or <see langword="null"/> if that is not known. Set it when the work finds out. The count can
    /// exceed it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long? Total
    {
        get => Volatile.Read(ref _total) is var total and not Unknown ? total : null;
        set => Volatile.Write(ref _total, Stored(value, nameof(value)));
    }

    /// <summary>Sets how many have finished since the start. This replaces the count and does not add to it.</summary>
    /// <param name="value">
    /// The whole count, not the change since the last report. It can be lower than before, for example after a retry.
    /// </param>
    /// <remarks>
    /// The last report to arrive wins, even if it is lower. Workers that share a counter should call
    /// <see cref="Increment"/> instead, because none of them knows the whole count.
    /// </remarks>
    public void Report(long value) => Interlocked.Exchange(ref _completed, value);

    /// <summary>Adds to how many have finished.</summary>
    /// <param name="count">How many more have finished since the last call. A negative number takes some back.</param>
    /// <remarks>No call is lost when several threads add at once. A later <see cref="Report"/> replaces the sum.</remarks>
    public void Increment(long count = 1) => Interlocked.Add(ref _completed, count);

    /// <summary>Reads the latest count, for example to show several counters in one display.</summary>
    /// <returns>A copy that does not change. If another thread sets the total meanwhile, it can have the old or the new one.</returns>
    public ProgressStep Read() => new(_name, Volatile.Read(ref _completed), Total);

    private static long Stored(long? total, string parameter)
    {
        if (total is not { } value)
        {
            return Unknown;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(value, parameter);
        return value;
    }
}
