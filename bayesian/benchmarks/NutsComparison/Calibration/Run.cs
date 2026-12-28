#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../../../test/Axiotypic.Statistics.Bayesian.Tests/CalibrationFixture.cs
#:include ../Counter.cs
#:include Study.cs
#:include TrajectoryStudy.cs
#:include TailStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Family[] families = [Family.Poisson, Family.Gaussian, Family.Binomial];
// Report every batch even if an earlier one missed its expected rank checks.
var passed = true;
if (args is [])
{
    foreach (var seed in new uint[] { Seed, 20261223, 20261224 })
    {
        foreach (var family in families)
        {
            passed &= Study.Compare(family, seed == Seed ? Long : Long with { Datasets = 500 }, seed);
        }
    }
}
else if (args is ["--checks"])
{
    Study.CheckImproper("group.intercept.scale");
    Study.CheckImproper("group.slope.scale");
    foreach (var family in families)
    {
        passed &= Study.Compare(family, Short, Seed);
        passed &= Study.Compare(family, Short with { Datasets = 1000 }, Seed, new(OmittedJacobian: Correlation),
            result => result.Rejects("correlation"));
        passed &= Study.Compare(family, Short, Seed, new(IgnoresData: true),
            result => result.Quantities.All(q => result.Rejects(q) == (q == "log likelihood")));
        if (family != Family.Gaussian)
        {
            passed &= Study.Compare(family, Short, Seed, new(ExtraSize: 1),
                result => result.Rejects("population intercept"));
        }
    }

    passed &= Study.Compare(Family.Gaussian, Short with { Datasets = 3000 }, Seed, new(OmittedJacobian: "sigma"),
        result => result.Rejects("residual scale"));
}
else if (args is ["--trace"] or ["--tails"])
{
    (Family Family, int Index, Study.Arm Arm)[] cases =
    [
        (Family.Poisson, 1027, Study.Arm.Main),
        (Family.Gaussian, 1229, Study.Arm.Main),
        (Family.Binomial, 431, Study.Arm.Main),
        (Family.Poisson, 2512, Study.Arm.Step80),
        (Family.Gaussian, 3055, Study.Arm.Target95),
    ];
    foreach (var (family, index, arm) in cases)
    {
        var problem = Generate(family, Long, Seed, index, new());
        if (args is ["--tails"])
        {
            TailStudy.Compare(problem, index);
        }
        else
        {
            if (arm == Study.Arm.Main)
            {
                TrajectoryStudy.Trace(Generate(family, Long, Seed, 0, new()), 0, arm);
            }
            else
            {
                TrajectoryStudy.Trace(problem, index, Study.Arm.Main);
            }

            TrajectoryStudy.Trace(problem, index, arm);
        }
    }
}
else
{
    Console.Error.WriteLine("Usage: Run.cs [--checks | --trace | --tails]");
    return 2;
}

return passed ? 0 : 1;
