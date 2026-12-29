// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Counts and expected treatment coding for the age by group example in the API proposal.</summary>
internal static class GroupExample
{
    internal static ReadOnlySpan<double> Ages => [8, 10, 12, 8, 10, 12, 8, 10, 12];
    internal static ReadOnlySpan<char> Groups => "AAABBBCCC";
    internal static ReadOnlySpan<int> Successes => [2, 3, 4, 3, 5, 7, 4, 6, 8];
    internal static ReadOnlySpan<int> Trials => [10, 10, 10, 10, 10, 10, 10, 10, 10];
    internal static ReadOnlySpan<int> Terms => [0, 1, 2, 2, 3, 3];
    internal static ReadOnlySpan<double> Beta => [0, 0.25, 1, -0.5, 0.5, -0.25];
    internal static ReadOnlySpan<double> Contrast => [0, 0, 1, 0, 2, 0];

    internal static ReadOnlySpan<double> Row(int index) => Design.Slice(index * 6, 6);

    private static ReadOnlySpan<double> Design =>
    [
        1, -2, 0, 0,  0,  0,
        1,  0, 0, 0,  0,  0,
        1,  2, 0, 0,  0,  0,
        1, -2, 1, 0, -2,  0,
        1,  0, 1, 0,  0,  0,
        1,  2, 1, 0,  2,  0,
        1, -2, 0, 1,  0, -2,
        1,  0, 0, 1,  0,  0,
        1,  2, 0, 1,  0,  2,
    ];
}
