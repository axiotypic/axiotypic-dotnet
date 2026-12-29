#!/usr/bin/env -S dotnet --
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

// Generate the reference locally. Pass the observations only to the child process.
var folder = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
const string Generate = """
    import json
    import numpy as np
    from scipy.optimize import root
    from statsmodels import datasets, __version__
    from statsmodels.tsa.statespace.structural import UnobservedComponents

    y = datasets.nile.load_pandas().data.volume.to_numpy()
    model = UnobservedComponents(y, "local level", use_exact_diffuse=True)
    if model.param_names != ["sigma2.irregular", "sigma2.level"] or model.loglikelihood_burn != 0:
        raise ValueError("Unexpected parameter order or likelihood normalization")
    result = model.filter([15099.0, 1469.1])
    def score(log_variances):
        variances = np.exp(log_variances)
        return variances * model.score(variances, method="approx", approx_complex_step=True)

    # Solve the two full log-variance scores independently of the .NET profile.
    fits = []
    for start in ([15099., 1469.1], [10000., 1000.], [20000., 3000.]):
        solution = root(score, np.log(start), tol=1e-11)
        if not solution.success or np.max(np.abs(solution.fun)) > 1e-8:
            raise ValueError("Nile score equations failed to converge")
        fitted = np.exp(solution.x)
        fits.append(dict(variances=fitted.tolist(), likelihood=float(model.loglike(fitted))))
    print(json.dumps(dict(version=__version__, readings=y.tolist(), likelihood=float(result.llf), fits=fits),
                     allow_nan=False))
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

var project = Path.GetFullPath(Path.Combine(folder, "..", "..", "Axiotypic.Statistics.Forecasting.Tests.csproj"));
var compare = new ProcessStartInfo("dotnet")
{
    ArgumentList = { "test", "--project", project, "-c", "Release", "--explicit", "only",
        "--filter-class", "Axiotypic.Statistics.Forecasting.NileTests" },
};
compare.Environment["AXIOTYPIC_NILE_REFERENCE"] = json;
using var test = Process.Start(compare)!;
test.WaitForExit();
return test.ExitCode;
