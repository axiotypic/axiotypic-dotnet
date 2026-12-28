// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content.Samples;

/// <summary>Compare each language with the same files that Quarto includes in the worked example.</summary>
[Trait("Tier", "Functional")]
public sealed class TripTimesTests
{
    [Theory]
    [InlineData("TripTimes.cs")]
    [InlineData("TripTimes.fsx")]
    public async Task WritesTheFilesOnTheSite(string sample)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var result = await SampleProgram.RunSampleAsync(sample, SampleProgram.DefaultLimit, directory.FullName);
            result.EnsureSuccess();

            string[] names = ["_route.md", "_trip-times.md", "time-by-distance.svg"];
            Assert.Equal(names, directory.GetFiles().Select(file => file.Name).Order(StringComparer.Ordinal));
            var token = TestContext.Current.CancellationToken;
            foreach (var name in names)
            {
                // Compare every displayed digit. A Windows checkout can have different line endings.
                var saved = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TripTimes", name), token);
                var actual = await File.ReadAllTextAsync(Path.Combine(directory.FullName, name), token);
                Assert.Equal(saved, actual, ignoreLineEndingDifferences: true);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
