// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Simulation;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core;

/// <summary>Writes a share of simulated studies.</summary>
internal static class ShareText
{
    /// <summary>"63.0%", or "61.5–63.0%" if studies without an answer leave a range.</summary>
    public static string Value(SimulatedShare share) => share.Lowest == share.Highest
        ? Fixed(share.Lowest)
        : $"{Fixed(share.Lowest)[..^1]}–{Fixed(share.Highest)}";

    /// <summary>The interval for the simulation error: "60.9% to 65.1%".</summary>
    public static string Interval(SimulatedShare share) => $"{Fixed(share.Lower)} to {Fixed(share.Upper)}";

    /// <summary>Both, for a cell of a table: "63.0% (60.9 to 65.1)".</summary>
    public static string Cell(SimulatedShare share) => $"{Value(share)} ({Fixed(share.Lower)[..^1]} to {Fixed(share.Upper)[..^1]})";

    // A count of studies can be exactly none or all, so this can say 0.0% and 100.0%.
    private static string Fixed(double share) => share.ToString("P1", Culture);
}
