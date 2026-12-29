# Record what DAGitty makes of our texts, and ask it to read the library's output for every graph in graphs.json.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

inside <- c(
  "dag {}",
  "dag { X -> {} }",
  'dag { X -> Y -> {} [pos="1,2"] }',
  "dag{;z;\t->;\r\n y.2 <- 3_X;; -1 -> y.2; solo}",
  'dag { "first visit" -> "say \\"yes\\"; β" -> "C\\study" }',
  'dag { X [exposure, pos="1.5,-2"] Y [outcome] U [latent pos="-.25, 3"] Z [adjusted] U -> {X Y} X -> Y }',
  "dag { A -> B A [e] B [o] A [adjusted] A [latent] }",
  "dag { {X Y} <- {A {B C}} -> {Z [o] D} }",
  "dag { A -> {B -> C; B -> {D E}} -> F }",
  'dag { bb="0,0,3,4" A -> B [pos="2,1"] B [pos="1,2"] B [pos="3,4"] }',
  "dag { {A B} -> {C D} -> {E F} }"
)

# These parse in DAGitty 0.3-4. The subset must report the fault at the given line and column.
outside <- list(
  list(";dag { X -> Y }", 1, 1),
  list("dag ;{ X -> Y }", 1, 5),
  list("dag { X -> Y };", 1, 15),
  list("dag {\n A <-> B }", 2, 4),
  list("dag { A -- B }", 1, 9),
  list("mag { A -> B }", 1, 1),
  list("pdag { A -> B }", 1, 1),
  list("pag { A -> B }", 1, 1),
  list("dag { A [e, other] }", 1, 13),
  list("dag { A -> B [outcome] }", 1, 15),
  list("dag { A -> B\n B <- A }", 2, 4),
  list("dag { A -> B -> C\n C -> A }", 2, 4),
  list("dag { A -> A }", 1, 9),
  list("dag { A -> B } trailing", 1, 16)
)

read_graph <- function(text, line = 0, column = 0) {
  graph <- dagitty::dagitty(text)
  edges <- dagitty::edges(graph)
  points <- dagitty::coordinates(graph)
  positions <- lapply(which(!is.na(points$x)), function(i) {
    list(id = names(points$x)[i], x = points$x[[i]], y = points$y[[i]])
  })
  arrows <- lapply(seq_len(nrow(edges)), function(i) {
    list(from = edges$v[i], mark = edges$e[i], to = edges$w[i])
  })
  list(text = text, line = line, column = column, variables = as.list(names(graph)),
       latent = as.list(dagitty::latents(graph)), treatments = as.list(dagitty::exposures(graph)),
       outcomes = as.list(dagitty::outcomes(graph)), adjusted = as.list(dagitty::adjustedNodes(graph)),
       positions = unname(positions), arrows = arrows)
}

cases <- c(lapply(inside, read_graph), lapply(outside, function(item) do.call(read_graph, item)))
stopifnot(all(vapply(cases[seq_along(inside)], function(case) {
  all(vapply(case$arrows, function(edge) edge$mark == "->", TRUE))
}, TRUE)))

graphs <- jsonlite::read_json("graphs.json")$graphs
written <- jsonlite::read_json("dagitty-written.json")
stopifnot(length(graphs) > 0, identical(names(written), vapply(graphs, function(graph) graph$name, "")))
for (graph in graphs) {
  dag <- dagitty::dagitty(written[[graph$name]])
  ids <- vapply(graph$variables, function(variable) variable$name, "")
  latent <- vapply(graph$variables, function(variable) variable$latent, TRUE)
  arrows <- vapply(graph$arrows, function(edge) paste(edge$from, "->", edge$to), "")
  edges <- dagitty::edges(dag)
  stopifnot(setequal(ids, names(dag)), setequal(ids[latent], dagitty::latents(dag)),
            setequal(arrows, paste(edges$v, edges$e, edges$w)))
}

versions <- list(R = as.character(getRversion()), dagitty = packageDescription("dagitty", fields = "Version"))
json <- function(value) as.character(jsonlite::toJSON(value, auto_unbox = TRUE))
text <- paste0('{\n  "command": "Rscript dagitty.R",\n  "versions": ', json(versions), ',\n  "cases": [\n    ',
               paste(vapply(cases, json, ""), collapse = ",\n    "), "\n  ]\n}")
check_loaded_packages()

arguments <- commandArgs(trailingOnly = TRUE)
if (identical(arguments, "--check")) {
  stopifnot(identical(readLines("dagitty.json"), strsplit(text, "\n")[[1]]))
  cat("dagitty.json matches. DAGitty read all", length(graphs), "written graphs.\n")
} else if (length(arguments) == 0 && !"--check" %in% commandArgs()) {
  writeLines(text, "dagitty.json", useBytes = TRUE)
} else {
  stop("Run Rscript dagitty.R with no arguments or with --check after the script name.")
}
