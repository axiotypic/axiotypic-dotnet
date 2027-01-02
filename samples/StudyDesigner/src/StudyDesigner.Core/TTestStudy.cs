// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core;

/// <summary>A study with a t test, as a planner needs it. A module makes one from its inputs.</summary>
public sealed record TTestStudy
{
    internal TTestStudy(TTestDesign design) => Design = design;

    /// <summary>What is true.</summary>
    public required ExpectedGain Expected { get; init; }

    /// <summary>The test and the size.</summary>
    public required TTestInputs TTest { get; init; }

    /// <summary>The chance of success that is wanted.</summary>
    public required TargetChance Target { get; init; }

    /// <summary>The gain that matters and the width of a narrow interval.</summary>
    public required StudyGoals Goals { get; init; }

    /// <summary>The words for the size.</summary>
    public required SizeWords Words { get; init; }

    /// <summary>The test.</summary>
    internal TTestDesign Design { get; }

    /// <summary>Creates the test that the person plans.</summary>
    internal StudyTest CreateTest() => CreateTest(Expected.StandardDeviation);

    /// <summary>Creates the test for scores that vary more or less than expected.</summary>
    internal StudyTest CreateTest(double standardDeviation) => Design.CreateTest(standardDeviation,
        TTest.Claim == StudyClaim.GainOnly ? AlternativeHypothesis.Greater : AlternativeHypothesis.TwoSided, TTest.Level);
}
