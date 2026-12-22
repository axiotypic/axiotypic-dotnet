open System.IO
open HybridTrial

let folder = fsi.CommandLineArgs[1]
let face = Face(File.ReadAllBytes(Path.Combine(folder, "NotoSans-Regular.ttf")))
let shape (text: string) (script: string) (language: string) (options: string[]) =
    face.Shape(text, script, language, false, options)

let serbian = shape "б" "cyrl" "sr" [||]
let plain = shape "б" "cyrl" "und" [||]
let digits = shape "01" "latn" "und" [| "pnum=1" |]
if serbian.Glyphs[0].Id <> 2090u || plain.Glyphs[0].Id <> 457u then failwith "Language selection"
if digits.Glyphs |> Array.map _.Advance <> [| 584; 441 |] then failwith "Proportional figures"
printfn "F# matched Serbian, default Cyrillic and proportional figures."
