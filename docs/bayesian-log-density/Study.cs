#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Statistics.Bayesian.NutsComparison
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../bayesian-diagnosis/Faults.cs
#:include ../bayesian-diagnosis/UnseenFaults.cs
#:include ../bayesian-diagnosis/Published.cs
#:include ../bayesian-diagnosis/Putts.cs
#:include ../bayesian-diagnosis/Twin.cs
#:include Cases.cs
#:include Fits.cs
#:include Report.cs
#:include HeavyTail.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using LogDensityStudy;

// The assembly name gives the shared cases of the diagnosis trial the library's internals.
switch (args)
{
    case ["fits", var first, var count, .. var names]:
        Array.ForEach(Fits.Run(int.Parse(first, CultureInfo.InvariantCulture), int.Parse(count, CultureInfo.InvariantCulture), names), Console.WriteLine);
        break;
    case ["report", var path]:
        Report.Write(Report.Read(File.ReadAllLines(path)), Console.Out);
        break;
    case ["heavy-tail", var first, var count]:
        HeavyTail.Write(int.Parse(first, CultureInfo.InvariantCulture), int.Parse(count, CultureInfo.InvariantCulture), Console.Out);
        break;
    default:
        throw new ArgumentException("Give fits, the first dataset and the number of datasets, with the names of cases to run only those. Or give report and a file, "
            + "or heavy-tail, the first dataset and the number of datasets.");
}
