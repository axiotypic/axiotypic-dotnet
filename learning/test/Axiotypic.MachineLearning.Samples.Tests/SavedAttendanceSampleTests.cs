// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class SavedAttendanceSampleTests
{
    [Theory]
    [InlineData("SavedAttendance.cs", "SavedAttendance.fsx")]
    [InlineData("SavedAttendance.fsx", "SavedAttendance.cs")]
    public async Task CSharpAndFSharpExchangeThePredictorAcrossProcesses(string writer, string reader)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "visits.frame");
            var limit = SampleProgram.DefaultLimit;
            var original = await SampleProgram.RunSampleAsync(writer, limit, "save", path);
            original.EnsureSuccess();
            var reloaded = await SampleProgram.RunSampleAsync(reader, limit, "load", path);
            reloaded.EnsureSuccess();

            // Both programs print every digit. A change of one bit changes the printed value.
            Assert.Equal([
                "Visit | Predicted score",
                "Site A, hours missing | 6.181818181818182",
                "Site B, two hours | 7.5606060606060606"
            ], SampleOutput.Rows(original.StandardOutput.Split('\n')));
            Assert.Equal(original.StandardOutput, reloaded.StandardOutput);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
