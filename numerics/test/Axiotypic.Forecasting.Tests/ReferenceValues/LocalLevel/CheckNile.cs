#!/usr/bin/env -S dotnet --
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

// Generate the reference locally. Pass the observations only to the child process.
var folder = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
const string Generate = """
    import json
    from statsmodels import datasets, __version__
    from statsmodels.tsa.statespace.structural import UnobservedComponents

    y = datasets.nile.load_pandas().data.volume.to_numpy()
    model = UnobservedComponents(y, "local level", use_exact_diffuse=True)
    if model.param_names != ["sigma2.irregular", "sigma2.level"] or model.loglikelihood_burn != 0:
        raise ValueError("Unexpected parameter order or likelihood normalization")
    result = model.filter([15099.0, 1469.1])
    print(json.dumps(dict(version=__version__, readings=y.tolist(), likelihood=float(result.llf)), allow_nan=False))
    """;
var reference = new ProcessStartInfo("uv")
{
    ArgumentList = { "run", "--locked", "--project", folder, "python", "-c", Generate },
    RedirectStandardOutput = true,
};
using var generator = Process.Start(reference)!;
var json = generator.StandardOutput.ReadToEnd();
generator.WaitForExit();
if (generator.ExitCode != 0)
{
    return generator.ExitCode;
}

var project = Path.GetFullPath(Path.Combine(folder, "..", "..", "Axiotypic.Forecasting.Tests.csproj"));
var compare = new ProcessStartInfo("dotnet")
{
    ArgumentList = { "test", "--project", project, "-c", "Release", "--explicit", "only",
        "--filter-class", "Axiotypic.Forecasting.NileTests" },
};
compare.Environment["AXIOTYPIC_NILE_REFERENCE"] = json;
using var test = Process.Start(compare)!;
test.WaitForExit();
return test.ExitCode;
