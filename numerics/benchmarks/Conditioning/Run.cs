#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Forecasting
#:property NoWarn=$(NoWarn);CS0436;CS1574;CA1515
#:project ../../src/Axiotypic.DataFrames/Axiotypic.DataFrames.csproj
#:project ../../src/Axiotypic.Numerics/Axiotypic.Numerics.csproj
#:project ../../src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
#:include ../../src/Axiotypic.Numerics/Conditioning/GaussianConditioning.cs
#:include ../../src/Axiotypic.Numerics/Conditioning/GaussianConditioning.InnovationFactor.cs
#:include ../../src/Axiotypic.Numerics/Conditioning/GaussianConditioning.Validation.cs
#:include ../../src/Axiotypic.Numerics/Conditioning/GaussianConditioningResult.cs
#:include ../../src/Axiotypic.Numerics/Conditioning/GaussianConditioningStatus.cs
#:include ../../src/Axiotypic.Numerics/Conditioning/GaussianCovarianceResult.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/Forecast.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/Forecaster.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/ForecastModel.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/ForecastValue.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/History.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelEstimation.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelForecaster.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelMean.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelMixture.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelModel.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelProfile.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelProposal.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelScore.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/LocalLevelWeighting.cs
#:include ../../src/Axiotypic.Statistics.Forecasting/StudentTQuantile.cs
#:include ../../test/Axiotypic.Statistics.Forecasting.Tests/LevelDifferences.cs
#:include ../../../eng/test/AllocationCounter.cs
#:include ../Axiotypic.Numerics.Benchmarks/BenchmarkCheck.cs
#:include ../Axiotypic.Numerics.Benchmarks/ConditioningSequence.cs
#:include Checks.cs
#:include Reuse.cs
#:include Stages.cs
#:include Study.cs
#:include Work.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// This compiles the library's source under the name of the Forecasting library, which already has access to the
// internals of Numerics and Statistics. Three rules do not suit library source in an app: the conditioning types here
// hide those in Numerics (CS0436), some documentation names types left out (CS1574), and an app need not have public
// types (CA1515).
using System.Globalization;
using ConditioningStudy;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args)
{
    case ["child", var part, .. var rest]:
        Study.Child(part, rest);
        return 0;
    case ["check"]:
        Checks.Run();
        Console.Out.WriteLine("All checks passed.");
        return 0;
    case ["reuse"]:
        Reuse.Run();
        return 0;
    case ["startup" or "repeated" or "weighted" or "settings"]:
        Checks.Run();
        Study.Run(args[0], processes: args[0] == "startup" ? 15 : 5);
        return 0;
    default:
        Console.Error.WriteLine("Usage: Run.cs check | startup | repeated | weighted | settings | reuse");
        return 2;
}
