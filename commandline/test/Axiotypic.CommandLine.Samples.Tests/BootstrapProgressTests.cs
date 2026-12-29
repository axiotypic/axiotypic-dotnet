// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Samples;

[Trait("Tier", "Functional")]
public sealed class BootstrapProgressTests
{
    [Fact]
    public async Task Both_samples_write_the_same_interval_without_progress_in_the_result()
    {
        var app = await SampleProgram.RunSampleAsync("BootstrapProgress.cs", SampleProgram.DefaultLimit, "99");
        var script = await SampleProgram.RunSampleAsync("BootstrapProgress.fsx", SampleProgram.DefaultLimit, "99");
        app.EnsureSuccess();
        script.EnsureSuccess();
        Assert.Equal("Mean 500.5. 95% interval [482.45715, 513.85615].", app.StandardOutput);
        Assert.Equal(app.StandardOutput, script.StandardOutput);
        Assert.DoesNotContain('\u001B', app.StandardError);
        Assert.DoesNotContain('\u001B', script.StandardError);
    }
}
