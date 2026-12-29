// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

public sealed class RunEnvironmentTests
{
    [Fact]
    public void TheCurrentSystemHasEveryFact()
    {
        var current = RunEnvironment.Current;

        // The version in eng/Version.props, and then the commit if the build is in a clone of the repository.
        var version = typeof(RunEnvironment).Assembly.GetName().Version!;
        Assert.Matches($@"^{version.Major}\.{version.Minor}\.{version.Build}(-[0-9A-Za-z.-]+)?(\+[0-9a-f]+)?$", current.LibraryVersion);
        Assert.Equal((RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription), (current.Runtime, current.OperatingSystem));
        Assert.EndsWith("-" + current.Architecture, RuntimeInformation.RuntimeIdentifier, StringComparison.Ordinal);
        Assert.Equal((Vector512.IsHardwareAccelerated, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated),
            (current.VectorBits >= 512, current.VectorBits >= 256, current.VectorBits >= 128));
        Assert.True(current.VectorBits is 0 or 128 or 256 or 512);
    }

    [Fact]
    public void ItHasNoNameOfAComputerOrAPerson() =>
        // A new fact needs a look at what it can give away, because people share records.
        Assert.Equal(["Architecture", "LibraryVersion", "OperatingSystem", "Runtime", "VectorBits"],
            typeof(RunEnvironment).GetProperties().Where(property => !property.GetMethod!.IsStatic).Select(property => property.Name).Order(StringComparer.Ordinal));

    [Fact]
    public void AMissingFactIsUnknownAndControlCharactersAreEscapes()
    {
        var unknown = new RunEnvironment(null, "", " ", null, 0);
        Assert.Equal("Axiotypic unknown, unknown, unknown, unknown, no vectors", unknown.ToString());
        Assert.Equal("a\\u000Ab", new RunEnvironment("1", "2", "a\nb", "x64", 128).OperatingSystem);
    }

    [Fact]
    public void TheCultureDoesNotChangeTheText()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal("Axiotypic 1.2.3, .NET 11.0.1, Ubuntu, arm64, 128-bit vectors",
                new RunEnvironment("1.2.3", ".NET 11.0.1", "Ubuntu", "arm64", 128).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
