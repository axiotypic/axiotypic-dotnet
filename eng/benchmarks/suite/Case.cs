// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Benchmarking.Suite;

/// <summary>
/// One calculation to time, with the same inputs for Axiotypic and for the other library. Put each case in a file of its
/// own in the Cases directory of the suite, and add a function for it to cases.py.
/// </summary>
internal abstract class Case
{
    /// <summary>The name in the results and on the command line, such as "least-squares".</summary>
    internal abstract string Name { get; }

    /// <summary>What a size counts, such as "columns".</summary>
    internal abstract string Unit { get; }

    /// <summary>
    /// At least two sizes. A small one shows the cost of a call, and a large one the speed of the calculation.
    /// </summary>
    internal abstract int[] Sizes { get; }

    /// <summary>The largest <see cref="Gap"/> between two answers that still count as the same.</summary>
    internal abstract double Tolerance { get; }

    /// <summary>Whether cases.py has this case. Without it, a run times Axiotypic alone.</summary>
    internal virtual bool HasPython => true;

    /// <summary>Whether Axiotypic can use more than one thread. Without this, a run times it on one thread only.</summary>
    internal virtual bool UsesThreads => false;

    /// <summary>Makes the arrays that both libraries get. The same size must always give the same numbers.</summary>
    internal abstract Dictionary<string, double[]> Inputs(int size);

    /// <summary>
    /// Does the work that is not timed, and returns the call to time. The call may use at most the given number of threads.
    /// </summary>
    internal abstract Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads);

    /// <summary>
    /// How far one answer is from another. By default, it is the largest difference divided by the largest number, or 0
    /// when every number is 0.
    /// </summary>
    internal virtual double Gap(double[] ours, double[] theirs)
    {
        var scale = Math.Max(ours.Max(Math.Abs), theirs.Max(Math.Abs));
        return scale == 0 ? 0 : ours.Zip(theirs, (a, b) => Math.Abs(a - b)).Max() / scale;
    }

    /// <summary>
    /// Says why two answers differ, or returns null when they agree. An answer that is missing or not finite never agrees.
    /// </summary>
    internal string? Disagreement(double[] ours, double[] theirs)
    {
        if (ours.Length == 0 || ours.Length != theirs.Length)
        {
            return $"different lengths, {ours.Length} and {theirs.Length}";
        }

        // Max ignores NaN, so the gap cannot show it.
        if (!ours.Concat(theirs).All(double.IsFinite))
        {
            return "an answer that is not finite";
        }

        var gap = Gap(ours, theirs);
        return gap <= Tolerance ? null : FormattableString.Invariant($"different answers, {gap:G3} apart with a tolerance of {Tolerance:G3}");
    }
}

/// <summary>A call to time, which keeps its last result.</summary>
internal abstract class Calculation
{
    internal abstract void Run();

    /// <summary>The numbers of the last result to compare with the other library. This is not timed.</summary>
    internal abstract double[] Answer();

    internal static Calculation Of<T>(Func<T> call, Func<T, double[]> answer) => new Kept<T>(call, answer);

    // Keeping the result stops the compiler from removing the work.
    private sealed class Kept<T>(Func<T> call, Func<T, double[]> answer) : Calculation
    {
        private T? _last;

        internal override void Run() => _last = call();

        internal override double[] Answer() => answer(_last!);
    }
}
