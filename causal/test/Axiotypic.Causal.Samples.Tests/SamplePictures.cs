// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Causal.Samples;

/// <summary>Compares the text and SVG files from the C# and F# versions of a sample.</summary>
internal static class SamplePictures
{
    public static XNamespace Svg { get; } = "http://www.w3.org/2000/svg";

    public static async Task<string> CompareOutputAsync(DirectoryInfo root, string sample)
    {
        var output = await Run("cs");
        Assert.Equal(output, await Run("fsx"));
        return output;

        async Task<string> Run(string extension)
        {
            var directory = Path.Combine(root.FullName, extension);
            var result = await SampleProgram.RunSampleAsync(sample + "." + extension, SampleProgram.DefaultLimit, directory);
            result.EnsureSuccess();
            return result.StandardOutput;
        }
    }

    public static async Task<XElement> CompareSvgAsync(DirectoryInfo root, string name, string title)
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(root.FullName, "cs", name), token);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(root.FullName, "fsx", name), token));
        using var stream = new MemoryStream(bytes);
        var picture = XElement.Load(stream);
        Assert.Equal(Svg + "svg", picture.Name);
        Assert.Equal(title, picture.Element(Svg + "title")!.Value);
        return picture;
    }
}
