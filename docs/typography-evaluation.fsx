// Optional comparison of candidate providers. See typography-evaluation.md for inputs and invocation.
// This script reads local files only. The solution and its tests do not run it.
open System
open System.IO
open System.Globalization
open System.Security.Cryptography
open System.Text
open System.Text.Json
open Meziantou.Framework
open SharpAstro.Fonts
open SharpAstro.Fonts.IO
open SharpAstro.Fonts.Shaping

let data =
    match fsi.CommandLineArgs |> Array.tail with
    | [| path |] -> Path.GetFullPath path
    | _ -> failwith "Supply the directory containing the Unicode test files and fonts."

let file name = Path.Combine(data, name)
let words (s: string) = s.Split([| ' '; '\t' |], StringSplitOptions.RemoveEmptyEntries)
let scalar (hex: string) = Char.ConvertFromUtf32(Int32.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
let decode s = words s |> Array.map scalar |> String.concat ""
let rows name =
    File.ReadLines(file (name + ".txt"))
    |> Seq.map (fun line -> line.Split('#').[0].Trim())
    |> Seq.filter (String.IsNullOrEmpty >> not)

let check name results =
    let mutable total, failures = 0, 0
    for ok in results do
        total <- total + 1
        if not ok then failures <- failures + 1
    printfn "%s matched %d of %d" name (total - failures) total
    if total = 0 || failures > 0 then failwithf "Check %s" name

let mutable runtimeDifferences = 0
let breaks grapheme line =
    let expected = ResizeArray<int>()
    let input = StringBuilder()
    for token in words line do
        match token with
        | "÷" -> expected.Add input.Length
        | "×" -> ()
        | hex -> input.Append(scalar hex) |> ignore
    let s = input.ToString()
    let actual = ResizeArray<int>()
    if grapheme then
        for range in Unicode.EnumerateGraphemeClusters(s.AsSpan()) do
            actual.Add range.Start.Value
        actual.Add s.Length
        let runtime = Array.append (StringInfo.ParseCombiningCharacters s) [| s.Length |]
        if runtime <> expected.ToArray() then runtimeDifferences <- runtimeDifferences + 1
    else
        for br in Unicode.EnumerateLineBreaks(s.AsSpan()) do
            actual.Add br.Index
    actual.ToArray() = expected.ToArray()

for name in [ "GraphemeBreakTest"; "LineBreakTest" ] do
    rows name |> Seq.map (breaks (name = "GraphemeBreakTest")) |> check name

printfn "StringInfo grapheme differences %d" runtimeDifferences

let normalized (line: string) =
    let cols = line.Split(';', StringSplitOptions.TrimEntries) |> Array.take 5 |> Array.map decode
    let cases =
        [
            NormalizationForm.FormC, [ 1; 1; 1; 3; 3 ]
            NormalizationForm.FormD, [ 2; 2; 2; 4; 4 ]
            NormalizationForm.FormKC, [ 3; 3; 3; 3; 3 ]
            NormalizationForm.FormKD, [ 4; 4; 4; 4; 4 ]
        ]
    cases
    |> List.forall (fun (form, targets) ->
        targets |> List.mapi (fun i j -> UnicodeNormalization.Normalize(cols[i], form) = cols[j]) |> List.forall id)

rows "NormalizationTest" |> Seq.filter (fun s -> s[0] <> '@') |> Seq.map normalized |> check "NormalizationTest"

let scriptValues (line: string) =
    let fields = line.Split(';', StringSplitOptions.TrimEntries)
    let range = fields[0].Split("..") |> Array.map (fun h -> Convert.ToInt32(h, 16))
    seq {
        for cp in range[0] .. Array.last range do
            yield cp, fields[1]
    }

rows "Scripts"
|> Seq.collect scriptValues
|> Seq.map (fun (cp, name) ->
    let actual = UnicodeScripts.GetScript(cp).ToString()
    String.Equals(actual, name.Replace("_", ""), StringComparison.OrdinalIgnoreCase))
|> check "Scripts"

let scripts = Array.zeroCreate<UnicodeScript>(Enum.GetValues<UnicodeScript>().Length)
rows "ScriptExtensions"
|> Seq.collect scriptValues
|> Seq.map (fun (cp, codes) ->
    let count = UnicodeScripts.GetScriptExtensions(cp, scripts.AsSpan())
    let actual = scripts |> Array.take count |> Array.map UnicodeScripts.GetIso15924Code |> Array.sort
    actual = Array.sort (words codes))
|> check "ScriptExtensions"

let numbers s =
    words s
    |> Array.map (function
        | "x" -> -1
        | x -> int x)
let bidi (s: string) direction expectedBase (expected: int[]) order =
    let levels = Array.zeroCreate<byte> s.Length
    let para = UnicodeBidi.ResolveLevels(s.AsSpan(), direction, levels.AsSpan())
    UnicodeBidi.ResetLineLevels(s.AsSpan(), para, levels.AsSpan())
    let indices = Array.zeroCreate<int> s.Length
    UnicodeBidi.GetVisualOrder(s.AsSpan(), levels.AsSpan(), indices.AsSpan())
    // UCD vectors use scalar indices. Skip the second code unit and positions marked x.
    let starts =
        [|
            for i in 0 .. s.Length - 1 do
                if not (Char.IsLowSurrogate s[i]) then yield i
        |]
    let visual =
        indices
        |> Array.choose (fun index ->
            let k = Array.IndexOf(starts, index)
            if k >= 0 && expected[k] >= 0 then Some k else None)
    (expectedBase < 0 || expectedBase = para)
    && order = visual
    && Array.forall2 (fun start level -> level < 0 || int levels[start] = level) starts expected

let directions = [| UnicodeBidiDirection.LeftToRight; UnicodeBidiDirection.RightToLeft; UnicodeBidiDirection.Auto |]
rows "BidiCharacterTest"
|> Seq.map (fun line ->
    let c = line.Split(';')
    bidi (decode c[0]) directions[int c[1]] (int c[2]) (numbers c[3]) (numbers c[4]))
|> check "BidiCharacterTest"

let representatives =
    Map
        [
            "L", 'a'
            "R", '\u05D0'
            "EN", '1'
            "ES", '+'
            "ET", '$'
            "AN", '\u0661'
            "CS", ','
            "B", '\u2029'
            "S", '\t'
            "WS", ' '
            "ON", '!'
            "LRE", '\u202A'
            "LRO", '\u202D'
            "AL", '\u0627'
            "RLE", '\u202B'
            "RLO", '\u202E'
            "PDF", '\u202C'
            "NSM", '\u0301'
            "BN", '\u00AD'
            "LRI", '\u2066'
            "RLI", '\u2067'
            "FSI", '\u2068'
            "PDI", '\u2069'
        ]

seq {
    let mutable levels, order = [||], [||]
    for line in rows "BidiTest" do
        if line.StartsWith("@Levels:", StringComparison.Ordinal) then
            levels <- numbers line[8..]
        elif line.StartsWith("@Reorder:", StringComparison.Ordinal) then
            order <- numbers line[9..]
        elif line[0] <> '@' then
            let c = line.Split(';')
            let s = words c[0] |> Array.map (fun k -> representatives[k]) |> String
            let mask = Convert.ToInt32(c[1].Trim(), 16)
            for bit, dir in [ 1, 2; 2, 0; 4, 1 ] do
                if mask &&& bit <> 0 then yield bidi s directions[dir] -1 levels order
}
|> check "BidiTest"

let value (element: JsonElement) (name: string) = element.GetProperty(name).GetString()
let array (element: JsonElement) (name: string) = element.GetProperty(name).EnumerateArray() |> Seq.toArray

let compareShapes () =
    let cases = "../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json"
    use doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(__SOURCE_DIRECTORY__, cases)))
    let mutable total, matches = 0, 0
    for face in array doc.RootElement "fonts" do
        let name = value face "file"
        let bytes = File.ReadAllBytes(file name)
        if Convert.ToHexString(SHA256.HashData bytes) <> value face "sha256" then
            failwithf "Different bytes for %s" name
        let font = OpenTypeFont.Load(bytes)
        if int font.UnitsPerEm <> face.GetProperty("unitsPerEm").GetInt32() then
            failwithf "Unexpected units for %s" name
        let shaper = ShapingFont.Create font
        for sample in array face "cases" do
            let buffer = ShapeBuffer()
            let text = value sample "text"
            buffer.Direction <-
                if value sample "direction" = "rtl" then ShapeDirection.RightToLeft else ShapeDirection.LeftToRight
            buffer.AddText(text.AsSpan())
            Shaper.Shape(shaper, buffer, Tag.Parse(value sample "script"))
            let actual =
                Array.init buffer.Length (fun i ->
                    let gid = buffer.GlyphIds[i]
                    let advance = int (font.Hmtx.GetAdvanceWidth gid) + buffer.XAdvanceDeltas[i]
                    [| int gid; buffer.Clusters[i]; advance; buffer.XOffsets[i]; buffer.YOffsets[i] |])
            let expected =
                array sample "glyphs"
                |> Array.map (fun row -> row.EnumerateArray() |> Seq.map (fun x -> x.GetInt32()) |> Seq.toArray)
            total <- total + 1
            if actual = expected then matches <- matches + 1 else printfn "Different glyph run for %s %A" name text
    printfn "Exact shaping matches %d of %d (differences require review)" matches total

compareShapes ()
