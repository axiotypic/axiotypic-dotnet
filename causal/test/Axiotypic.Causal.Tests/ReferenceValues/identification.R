# Ask the ID algorithm about every observed pair with a directed path. See README.md.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

identified <- function(treatment, outcome, edges) {
  result <- causaleffect::causal_effect(outcome, treatment, G = paste(edges, collapse = "; "),
                                      expr = FALSE, stop_on_nonid = FALSE)
  !is.null(result)
}

# In graphs.json no two latent variables are adjacent. Each latent variable transmits its parents' effects to
# its children and acts as an unobserved common cause of each pair of children.
answers <- function(graph) {
  variables <- vapply(graph$variables, function(v) v$name, "")
  observed <- variables[!vapply(graph$variables, function(v) v$latent, TRUE)]
  from <- vapply(graph$arrows, function(a) a$from, "")
  to <- vapply(graph$arrows, function(a) a$to, "")
  stopifnot(from %in% observed | to %in% observed)
  direct <- from %in% observed & to %in% observed
  edges <- c(observed, paste(from, "->", to)[direct])
  for (hidden in setdiff(variables, observed)) {
    children <- to[from == hidden]
    for (parent in from[to == hidden]) {
      if (length(children) > 0) edges <- c(edges, paste(parent, "->", children))
    }
    if (length(children) > 1) {
      edges <- c(edges, combn(children, 2, function(pair) paste(pair, collapse = " <-> ")))
    }
  }
  pairs <- character()
  for (entry in graph$relatives) {
    if (!entry$variable %in% observed) next
    for (outcome in intersect(observed, unlist(entry$descendants))) {
      if (identified(entry$variable, outcome, unique(edges))) pairs <- c(pairs, paste(entry$variable, outcome))
    }
  }
  as.list(pairs)
}

# The bits of the graph number select arrows in the order AB, AC, AD, AE, BC, BD, BE, CD, CE, DE.
# Add the hidden cause of the chosen pair only for that query.
nodes <- LETTERS[1:5]
arrows <- combn(nodes, 2)
ordered <- function(number) {
  keep <- as.logical(intToBits(number)[1:10])
  edges <- c(nodes, paste(arrows[1, ], "->", arrows[2, ])[keep])
  pairs <- character()
  for (treatment in nodes) {
    reached <- treatment
    for (i in which(keep)) {
      if (arrows[1, i] %in% reached) reached <- c(reached, arrows[2, i])
    }
    for (outcome in setdiff(unique(reached), treatment)) {
      if (identified(treatment, outcome, c(edges, paste(treatment, "<->", outcome)))) {
        pairs <- c(pairs, paste(treatment, outcome))
      }
    }
  }
  as.list(pairs)
}

arguments <- commandArgs(trailingOnly = TRUE)
if (!all(arguments == "--check") || "--check" %in% setdiff(commandArgs(), arguments)) {
  stop("The only option is --check, after the script name.")
}
graphs <- jsonlite::read_json("graphs.json")$graphs
names(graphs) <- vapply(graphs, function(graph) graph$name, "")
versions <- list(R = as.character(getRversion()), causaleffect = packageDescription("causaleffect", fields = "Version"))
json <- function(value) as.character(jsonlite::toJSON(value, auto_unbox = TRUE))
records <- paste0('"', names(graphs), '": ', vapply(graphs, function(g) json(answers(g)), ""))
# Keep 16 consecutive graph numbers on each line.
rows <- vapply(seq(0, 1023, by = 16), function(start) {
  paste(vapply(start + 0:15, function(number) json(ordered(number)), ""), collapse = ", ")
}, "")
text <- paste0('{\n  "command": "Rscript identification.R",\n  "versions": ', json(versions),
               ',\n  "graphs": {\n    ', paste(records, collapse = ",\n    "),
               '\n  },\n  "ordered": [\n    ', paste(rows, collapse = ",\n    "), '\n  ]\n}')
check_loaded_packages()
if (length(arguments) > 0) {
  stopifnot(identical(readLines("identification.json"), strsplit(text, "\n")[[1]]))
  cat("identification.json matches.\n")
} else {
  file <- file("identification.json", "wb")
  writeLines(text, file)
  close(file)
}
