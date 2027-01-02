#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Globalization
open System.IO
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

// Row 1 has no time, so its point is left out. The other rows keep their numbers.
let readings =
    Plots.points [| 1.; nan; 3.; 4. |] [| 5.5; 6.; 7.25; 8. |]
    |> Panel.withX (Axis.linear |> Axis.withTitle "Time (h)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Reading")

let counts =
    Plots.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Count [| 0.; 1.; 1.; 2.; 4. |]
    |> Panel.withX (Axis.linear |> Axis.withTitle "Errors")

let prepared = Figure.grid 1 2 [ Some readings; Some counts ] |> Figure.prepare

let arguments = fsi.CommandLineArgs |> Array.skip 1

let directory = Directory.CreateDirectory(defaultArg (Array.tryHead arguments) "artifacts/plots")

let commands =
    if arguments.Length > 1 then
        Seq.ofArray arguments[1..]
    else
        printfn "Type a command, such as %O, or an empty line to stop." ViewAction.SelectNext
        Seq.initInfinite (fun _ -> Console.ReadLine()) |> Seq.takeWhile (String.IsNullOrEmpty >> not)

/// What the app keeps for one view.
type Window = { Number: int; View: ViewState; Layout: PlotLayout; Size: SizeD }

/// Draws a view and returns it with its layout, or returns None if it does not fit the page.
let show number (size: SizeD) (view: ViewState) =
    match view.VisibleFigure |> Figure.tryLayout size (Figure.CreateDefaultTextStyle()) with
    | Error diagnostics ->
        printfn "%s" diagnostics[0].Message
        None
    | Ok layout ->
        let drawing = PictureBuilder(size)
        drawing.DrawPicture(layout.Picture, Affine2D.Identity)

        View.selection view
        |> Option.bind (layout.GetBounds >> Option.ofNullable)
        |> Option.iter (fun box -> drawing.DrawRectangle(box, Pen(Colors.Red, 2.)))

        // The description gives a screen reader the same facts as the drawing.
        let item = View.selection view |> Option.map string |> Option.defaultValue "Nothing is selected."

        let text = $"{item} {view.VisibleFigure.Summary}"

        use output = File.Create(Path.Combine(directory.FullName, $"SelectAndZoom-{number}.svg"))

        SvgWriter.Write(drawing.Build(), output, SvgOptions(Title = $"View {number}", Description = text))
        printfn "View %d, %s: %s" number view.Panel text

        Some { Number = number; View = view; Layout = layout; Size = size }

/// Runs a command on the current view. It keeps the old view if the new one does not fit the page.
let run (current: int, windows: Window list) (command: string) =
    printfn "> %s" command
    let words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray
    let window = windows[current]

    let update size change =
        match window.View |> change |> show window.Number size with
        | Some next -> current, windows |> List.updateAt current next
        | None -> current, windows

    let numbers =
        words
        |> List.skip (min 1 words.Length)
        |> List.map (fun word -> Double.Parse(word, CultureInfo.InvariantCulture))

    match List.tryHead words, numbers with
    | Some "view", [ 1. | 2. as number ] -> int number - 1, windows
    // The next layout finds the new positions. The view itself does not depend on them.
    | Some "size", [ width; height ] -> update (SizeD(width, height)) id
    | Some "click", [ x; y ] -> update window.Size (View.selectAt window.Layout (PointD(x, y)))
    | Some "drag", [ x; y; toX; toY ] -> update window.Size (View.pan window.Layout (PointD(x, y)) (PointD(toX, toY)))
    | Some "wheel", [ x; y; factor ] -> update window.Size (View.zoom window.Layout (PointD(x, y)) factor)
    | Some name, [] when Enum.GetNames<ViewAction>() |> Array.contains name ->
        update window.Size (View.apply (Enum.Parse<ViewAction> name))
    | _ ->
        printfn "Unknown command: %s" command
        current, windows

// Each view has its own selection and ranges. Both start from the same prepared figure.
let windows = [ 1; 2 ] |> List.choose (fun number -> prepared |> View.create |> show number (SizeD(640., 320.)))

commands |> Seq.fold run (0, windows) |> ignore
