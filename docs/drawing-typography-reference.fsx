// Run with dotnet fsi --warnaserror+ --exec docs/drawing-typography-reference.fsx
// Synthetic design units test the boundary between layout and drawing without a font file.
open System
open System.Globalization
open System.Numerics
open System.Text

let check label condition =
    if not condition then failwith label
    printfn "%s" label

let sample = "A\u0301\U0001F4C8"
let scalars = [ for r in sample.EnumerateRunes() -> r ]
let starts = StringInfo.ParseCombiningCharacters sample
check "Four UTF-16 units, three scalars, two graphemes" (sample.Length = 4 && scalars.Length = 3 && starts = [| 0; 2 |])

// One synthetic glyph. Positive y points up in the font and down in the picture.
let em = 1000.f
let size = 20.f
let scale = size / em
let baseline = Vector2(40.f, 60.f)
let transform = Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(baseline)
let corners =
    [|
        for x in [ -50.f; 550.f ] do
            for y in [ -200.f; 700.f ] do
                yield Vector2.Transform(Vector2(x, y), transform)
    |]

let close (a: Vector2) (b: Vector2) = Vector2.Distance(a, b) < 0.0001f
let bounds (points: Vector2[]) =
    Array.reduce (fun a b -> Vector2.Min(a, b)) points, Array.reduce (fun a b -> Vector2.Max(a, b)) points

let topLeft, bottomRight = bounds corners
let nextOrigin = Vector2.Transform(Vector2(650.f, 0.f), transform)
check
    "Ink spans (39,46) to (51,64), next pen at (53,60)"
    (close topLeft (Vector2(39.f, 46.f))
     && close bottomRight (Vector2(51.f, 64.f))
     && close nextOrigin (Vector2(53.f, 60.f)))

let turn = Matrix3x2.CreateRotation(MathF.PI / 2.f, baseline)
let first, last = corners |> Array.map (fun p -> Vector2.Transform(p, turn)) |> bounds
check
    "Quarter turn about the baseline origin gives (36,59) to (54,71)"
    (close first (Vector2(36.f, 59.f)) && close last (Vector2(54.f, 71.f)))

// Premultiplied RGBA with encoded sRGB components, the working space SVG viewers use by default.
// Transparent blue under half-covered red.
let over (source: Vector4) (backdrop: Vector4) = source + backdrop * (1.f - source.W)
let red = Vector4(0.5f, 0.f, 0.f, 0.5f)
let blue = Vector4(0.f, 0.f, 0.5f, 0.5f)
check "Red over blue gives (0.5, 0, 0.25, 0.75)" (over red blue = Vector4(0.5f, 0.f, 0.25f, 0.75f))

let grouped = over (Vector4(1.f, 0.f, 0.f, 1.f)) (Vector4(0.f, 0.f, 1.f, 1.f)) * 0.5f
check "Half opacity on the whole group gives (0.5, 0, 0, 0.5)" (grouped = red && grouped <> over red blue)

// Half-covered black over white. Encoded sRGB gives the value an SVG viewer shows.
// Linear light would give a visibly lighter pixel, so the two writers would disagree.
let toByte (value: float) = int (Math.Round(255. * value, MidpointRounding.AwayFromZero))
let encode (linear: float) = if linear <= 0.0031308 then 12.92 * linear else 1.055 * Math.Pow(linear, 1. / 2.4) - 0.055
check
    "Half black over white is 128 in encoded sRGB and 188 in linear light"
    (toByte 0.5 = 128 && toByte (encode 0.5) = 188)
