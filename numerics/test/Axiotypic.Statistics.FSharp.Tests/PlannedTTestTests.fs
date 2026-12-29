// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.PlannedTTestTests

open System
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Xunit

[<Fact>]
let ``a planned t-test gives the power, the size and the smallest effect`` () =
    let test = PlannedTTest.TwoSample(standardDeviation = 10.)
    Assert.Equal(0.801459557922254, test.GetPower(64, 5.), 1e-12)
    Assert.Equal(Nullable 86, test.FindSize(0.9, 5.).Size)
    Assert.Equal(0.8, test.GetPower(40, test.FindEffect(40, 0.8)), 1e-10)
    Assert.Equal(0.828470372880174, test.GetProbabilityOfWidth(71, 7.), 1e-12)

[<Fact>]
let ``an uncertain effect needs a larger study, and can put a target out of reach`` () =
    let upward = PlannedTTest.TwoSample(10., AlternativeHypothesis.Greater, level = 0.025)
    let gain = NormalDistribution(5., 3.)
    Assert.Equal(0.666861006247886, upward.GetProbabilityOfSuccess(64, gain), 1e-9)
    Assert.Equal(Nullable 148, upward.FindSize(0.8, gain).Size)

    let ambitious = upward.FindSize(0.96, gain, largestSize = 1_000)
    Assert.Equal(PlannedSizeStatus.OutOfReach, ambitious.Status)
    Assert.False ambitious.Size.HasValue

    let limited = upward.FindSize(0.8, gain, largestSize = 100)
    Assert.Equal(PlannedSizeStatus.LargestSizeTooSmall, limited.Status)

[<Fact>]
let ``a published standard error shows how far a significant estimate can mislead`` () =
    let published = PlannedTTest.FromStandardError(effect = 2., standardError = 8.1)
    Assert.Equal(0.239617654455, published.WrongSignRate, 1e-10)
    Assert.Equal(9.5366275940348, published.Exaggeration, 1e-9)

[<Fact>]
let ``a noncentral t distribution gives the power of a one-sided test`` () =
    let critical = StudentTDistribution(126.).UpperQuantile 0.025
    let statistic = NoncentralStudentTDistribution(degreesOfFreedom = 126., noncentrality = sqrt 8.)
    let power = PlannedTTest.TwoSample(1., AlternativeHypothesis.Greater, 0.025).GetPower(64, 0.5)
    Assert.Equal(power, statistic.UpperProbability critical, 1e-14)
