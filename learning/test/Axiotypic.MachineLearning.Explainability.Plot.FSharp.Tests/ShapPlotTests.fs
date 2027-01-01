// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Explainability.Plot.FSharp.Tests.ShapPlotTests

open System.IO
open System.Text
open Axiotypic.Content
open Axiotypic.Drawing.Raster
open Axiotypic.MachineLearning.Explainability.Plot
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Plot
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let PlotsHaveTheSameLabelsAndValuesAsInCSharp () =
    let reference = DataFrame()
    reference.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
    reference.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
    reference.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits"))
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
    let fit = GeneralizedLinearModel.FitBinomial(spec, tolerance = 1e-13).GetFitOrThrow()

    let query = DataFrame()
    query.Add(Series.Create([| "B"; "A" |], name = "group"))
    query.Add(Series.Create([| 12.; 8. |], name = "age"))
    let result = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability)

    let plots = ShapPlot.FromFormula(result, "Training rows")
    let waterfall = plots.Waterfall(0)
    let distribution = plots.Distribution()
    Assert.Equal("age", waterfall.Steps[0].Name)
    Assert.Equal("group", waterfall.Steps[1].Name)
    Assert.Equal(46.66666666666667, waterfall.BaseValue, 2e-10)
    Assert.Equal(18.283714669617768, waterfall.Steps[0].Change, 2e-10)
    Assert.Equal(5.04961866371556, waterfall.Steps[1].Change, 2e-10)
    Assert.Equal(70., waterfall.Prediction, 2e-10)
    Assert.Equal("age", distribution.Inputs[0].Name)
    Assert.Equal(18.283714669617768, distribution.Inputs[0].Values[0], 2e-10)
    Assert.True(distribution.Inputs[0].Values[1] < 0.)

    let svg (chart: ShapChart) =
        Assert.Equal(chart.Figure.ToString(), chart.ToString())
        Assert.Equal(TextContentWriter.Render(chart), chart.ToString())
        use stream = new MemoryStream()
        chart.Layout().WriteSvg(stream)
        Encoding.UTF8.GetString(stream.ToArray())

    let steps = svg waterfall
    Assert.Contains("Probability of success", steps)
    Assert.Contains("Training rows", steps)
    Assert.Contains("age   +18.28", steps)
    Assert.Contains("group   +5.05", steps)
    Assert.Contains("percentage points", svg distribution)

    let content = waterfall.ToContent ContentOptions.Default
    let image = content.Blocks[0] :?> ImageBlock
    Assert.Contains("<table", HtmlContentWriter.Render image.Data)

    let notes =
        ContentFormatters.Empty.With<Figure>(fun figure inner ->
            let note = ParagraphBlock "Made from the training rows."
            RichContent.Create [| note :> Block; yield! inner.GetContent(figure).Blocks |])

    let write formatters = HtmlContentWriter.Render(distribution, ContentOptions(Formatters = formatters))

    Assert.Contains("<p>Made from the training rows.</p>", write notes)

    let noted = notes.With<ShapChart>(fun chart _ -> chart.ToContent ContentOptions.Default)

    Assert.Equal(HtmlContentWriter.Render distribution, write noted)

    let images =
        ContentFormatters.Empty.With<ShapChart>(fun chart _ ->
            let image = chart.ToContent(ContentOptions.Default).Blocks[0] :?> ImageBlock
            let png = ImageSource.Png(fun stream -> PngWriter.Write(chart.Layout().Picture, stream, scale = 2.0))
            RichContent.Create(ImageBlock(image.Description, png, Title = image.Title, Data = image.Data)))

    Assert.Contains("data:image/png;base64,", write images)

    let retitled =
        ContentFormatters.Empty.With<ShapChart>(fun chart inner ->
            let size = chart.Layout().Picture.Size
            inner.GetContent(chart.Figure.WithTitle("Figure 1").Layout(size, Figure.DefaultTextStyle 14.)))

    Assert.Contains("<figcaption>Figure 1</figcaption>", write retitled)
