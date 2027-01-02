// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class DiagramSampleTests
{
    [Fact]
    public async Task BothProgramsDrawTheSameTrailsAndHideTheCorrectArrows()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var output = await SamplePictures.CompareOutputAsync(root, "Diagram");
            var svg = SamplePictures.Svg;
            var interest = await Check("interest.svg", "A common cause of study time and exam results",
                "study <- interest -> result", "Study time");
            Assert.Single(interest.Descendants(svg + "path"), path => path.Attribute("stroke-dasharray") is not null);

            var original = await Check("unadjusted.svg", "Tutoring without adjustment",
                "tutoring <- prior -> passed", "Treatment");
            var adjustment = await Check("adjustment.svg", "Adjust for prior attainment",
                "Hidden arrows\ntutoring -> passed", "Adjustment check hides the first arrow on each causal path.");
            var intervention = await Check("intervention.svg", "Give everyone tutoring",
                "Hidden arrows\nprior -> tutoring", "Intervention at 1 hides arrows into the treatment.");

            var across = await Check("across.svg", "Tutoring from left to right",
                "tutoring (Weekly\\u000Atutoring) [observed]", "attainment in", hasChosenPage: true);
            Assert.True((double)across.Attribute("width")! > (double)across.Attribute("height")!);

            Assert.Contains("Failed. The report has 1 failure.", output, StringComparison.Ordinal);
            Assert.Contains("Variable: prior. Path: tutoring <- prior -> passed.", output, StringComparison.Ordinal);

            // In declaration order the arrows are prior -> tutoring, prior -> passed and tutoring -> passed.
            // Compare the visible routes as well as the descriptions. Only the hidden arrow should disappear.
            var routes = Arrows(original);
            Assert.Equal(3, routes.Length);
            Assert.Equal(routes[..2], Arrows(adjustment));
            Assert.Equal(routes[1..], Arrows(intervention));
            Assert.Equal(2, Arrows(interest).Length);

            string[] Arrows(XElement diagram) => diagram.Elements(svg + "path")
                .Where(path => path.Attribute("stroke") is not null)
                .Select(path => path.Attribute("d")!.Value)
                .Where(route => route[^1] != 'Z') // Node outlines end with the SVG close-path command.
                .ToArray();

            async Task<XElement> Check(string name, string title, string detail, string label, bool hasChosenPage = false)
            {
                var diagram = await SamplePictures.CompareSvgAsync(root, name, title);
                var viewBox = diagram.Attribute("viewBox");
                Assert.NotNull(viewBox);
                Assert.Equal(hasChosenPage, viewBox.Value != "0 0 320 180");
                Assert.Contains(detail, diagram.Element(svg + "desc")!.Value, StringComparison.Ordinal);
                Assert.Contains(label, diagram.Descendants(svg + "title").Select(node => node.Value));
                // The file adds the labels in the drawing below the description.
                var description = diagram.Element(svg + "desc")!.Value.Split("\n\n")[0];
                Assert.Contains($"\n{name}\n\n{description}\n", output + "\n", StringComparison.Ordinal);
                return diagram;
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
