// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The numbers that the inputs accept.</summary>
internal static class Amounts
{
    /// <summary>The smallest amount, for a value that has to be above zero.</summary>
    public const double Smallest = 0.001;

    /// <summary>The largest amount.</summary>
    public const double Largest = 100_000;

    /// <summary>What to enter for an amount that has to be above zero.</summary>
    public const string Message = "Enter a number from 0.001 to 100,000.";

    public static bool IsPositive(double value, double smallest = Smallest) => value >= smallest && value <= Largest;

    public static bool IsWhole(double value, int smallest, int largest) =>
        value >= smallest && value <= largest && double.IsInteger(value);
}
