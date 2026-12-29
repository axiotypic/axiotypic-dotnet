# Write graphs.json from the dagitty package. README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# Read text such as "T <- A -> B" as one record for each arrow.
read_arrows <- function(text) {
  words <- strsplit(text, " ")[[1]]
  names <- words[c(TRUE, FALSE)]
  marks <- words[c(FALSE, TRUE)]
  stopifnot(length(names) == length(marks) + 1, marks %in% c("->", "<-"))
  Map(function(left, mark, right) {
    if (mark == "->") list(from = left, to = right) else list(from = right, to = left)
  }, head(names, -1), marks, tail(names, -1), USE.NAMES = FALSE)
}

# Declare the variables in the order used for the members of each set.
graph <- function(name, source, variables, arrows, latent = character()) {
  variables <- strsplit(variables, " ")[[1]]
  arrows <- do.call(c, lapply(arrows, read_arrows))
  ends <- vapply(arrows, function(arrow) c(arrow$from, arrow$to), character(2))
  stopifnot(!anyDuplicated(variables), setequal(variables, ends), !anyDuplicated(t(ends)), latent %in% variables)
  list(name = name, source = source,
       variables = lapply(variables, function(variable) list(name = variable, latent = variable %in% latent)),
       arrows = arrows)
}

# A model from Cinelli, Forney and Pearl (2022), with what the paper says about bias when a regression of Y on X adds Z.
control <- function(model, verdict, variables, arrows, latent = character(), variation = FALSE) {
  name <- paste0("controlsModel", model, if (variation) "Variation")
  source <- paste0("Cinelli, Forney and Pearl (2022), ", if (variation) "variation of ", "Model ", model,
                   ". https://doi.org/10.1177/00491241221099552")
  c(graph(name, source, variables, arrows, latent),
    list(control = list(treatment = "X", outcome = "Y", variable = "Z", verdict = verdict)))
}

proposal <- "The proposal for causal modeling, docs/causal-modeling.md"
plan <- "The plan for causal modeling, docs/causal-modeling-plan.md"
own <- "Written for these tests"

tutoring <- c("prior -> tutoring", "prior -> passed", "tutoring -> practice -> passed", "tutoring -> passed",
              "tutoring -> reply <- passed")

graphs <- list(
  graph("tutoring", proposal, "prior tutoring practice passed reply", tutoring),
  graph("tutoringLatentResources", proposal, "resources prior tutoring practice passed reply",
        c("tutoring <- resources -> passed", tutoring), latent = "resources"),

  # The patterns that every path is made of.
  graph("chain", plan, "A B C D", "A -> B -> C -> D"),
  graph("fork", plan, "A B C", "A <- B -> C"),
  graph("collider", plan, "A B C", "A -> B <- C"),
  graph("colliderDescendant", plan, "A B C D", c("A -> B <- C", "B -> D")),

  # The proposal's tests that can expose a wrong answer.
  graph("effect", proposal, "T Y", "T -> Y"),
  graph("effectLatentTreatment", proposal, "T Y", "T -> Y", latent = "T"),
  graph("effectLatentOutcome", proposal, "T Y", "T -> Y", latent = "Y"),
  graph("colliderPath", proposal, "T A C B Y", "T <- A -> C <- B -> Y"),
  graph("colliderPathChild", proposal, "T A C B Y D", c("T <- A -> C <- B -> Y", "C -> D")),
  graph("latentCause", proposal, "T U Y", "T <- U -> Y", latent = "U"),
  graph("twoMinimalSets", proposal, "T A B Y", c("T <- A -> B -> Y", "T -> Y")),
  graph("treatmentDescendant", proposal, "T Y D", c("T -> Y", "T -> D")),
  graph("mediatorDescendant", proposal, "T M Y D", c("T -> M -> Y", "M -> D")),
  graph("noCausalPath", proposal, "Y D T", "Y -> D -> T"),

  # Several latent variables. No observed set is valid for T and Y in the first graph. In the second, C alone opens a
  # path that P or Q closes. In the third, D is a descendant of a latent variable on the causal path. The fourth has
  # minimal sets of different sizes, and more variables than the limit for separation.
  graph("latentButterfly", own, "T C Y U1 U2", c("T <- U1 -> C <- U2 -> Y", "T <- C -> Y", "T -> Y"),
        latent = c("U1", "U2")),
  graph("latentButterflyMeasured", own, "T P C Q Y U1 U2",
        c("T <- P <- U1 -> C <- U2 -> Q -> Y", "T <- C -> Y", "T -> Y"), latent = c("U1", "U2")),
  graph("latentMediator", own, "T D A Y L U", c("T -> L -> Y", "L -> D", "T <- U -> A -> Y"), latent = c("L", "U")),
  graph("unequalSizes", own, "T A B1 B2 D Y U1 U2",
        c("T <- A -> B1 -> Y", "A -> B2 -> Y", "T <- U1 -> D <- U2 -> Y", "T -> Y"), latent = c("U1", "U2")),

  # A alone separates X and Y, and so do B1 and B2 together. The larger set comes first in the order of the variables, so
  # that order cannot give the smallest set by chance.
  graph("unequalSeparators", own, "X B1 B2 A Y", c("X -> A -> B1 -> Y", "A -> B2 -> Y")),

  control(1, "good", "X Y Z", c("X <- Z -> Y", "X -> Y")),
  control(2, "good", "X Y Z U", c("X <- Z <- U -> Y", "X -> Y"), latent = "U"),
  control(3, "good", "X Y Z U", c("X <- U -> Z -> Y", "X -> Y"), latent = "U"),
  control(4, "good", "X M Y Z", c("X <- Z -> M", "X -> M -> Y")),
  control(5, "good", "X M Y Z U", c("X <- Z <- U -> M", "X -> M -> Y"), latent = "U"),
  control(6, "good", "X M Y Z U", c("X <- U -> Z -> M", "X -> M -> Y"), latent = "U"),
  control(7, "bad", "X Y Z U1 U2", c("X <- U1 -> Z <- U2 -> Y", "X -> Y"), latent = c("U1", "U2")),
  control(7, "undecidable", "X Y Z U1 U2", c("X <- U1 -> Z <- U2 -> Y", "Z -> Y", "X -> Y"),
          latent = c("U1", "U2"), variation = TRUE),
  control(8, "neutral", "X Y Z", c("X -> Y", "Z -> Y")),
  control(9, "neutral", "X Y Z", c("X -> Y", "Z -> X")),
  control(10, "bad", "X Y Z U", c("Z -> X <- U -> Y", "X -> Y"), latent = "U"),
  control(11, "bad", "X Z Y", "X -> Z -> Y"),
  control(11, "bad", "X Z Y U", c("X -> Z -> Y", "Z <- U -> Y"), latent = "U", variation = TRUE),
  control(12, "bad", "X M Y Z", c("X -> M -> Y", "M -> Z")),
  control(13, "neutral", "X M Y Z", c("X -> M -> Y", "Z -> M")),
  control(14, "neutral", "X Y Z", c("X -> Y", "X -> Z")),
  control(15, "neutral", "X Y Z W U", c("X -> Y", "X -> Z -> W <- U -> Y"), latent = "U"),
  control(16, "bad", "X Y Z U", c("X -> Y", "X -> Z <- U -> Y"), latent = "U"),
  control(17, "bad", "X Y Z", c("X -> Y", "X -> Z <- Y")),
  control(18, "bad", "X Y Z", "X -> Y -> Z")
)

# Every subset, from the smallest to the largest. Sets of one size follow the order of the variables.
subsets <- function(variables) {
  do.call(c, lapply(0:length(variables), function(size) combn(variables, size, simplify = FALSE)))
}

# Put sets from dagitty in the order above, and stop if one repeats or holds another variable.
in_order <- function(sets, variables) {
  sets <- lapply(unname(unclass(sets)), as.character)
  ordered <- Filter(function(subset) any(vapply(sets, setequal, TRUE, subset)), subsets(variables))
  stopifnot(length(ordered) == length(sets))
  ordered
}

# jsonlite writes a list as an array, even when it has one item or none.
as_arrays <- function(sets) lapply(sets, as.list)

# Ask dagitty about one graph.
answers <- function(graph) {
  names <- vapply(graph$variables, function(variable) variable$name, "")
  latent <- vapply(graph$variables, function(variable) variable$latent, TRUE)
  arrows <- vapply(graph$arrows, function(arrow) paste(arrow$from, "->", arrow$to), "")
  dag <- dagitty::dagitty(paste(c("dag {", paste0(names, ifelse(latent, " [latent]", "")), arrows, "}"),
                                collapse = "\n"))
  edges <- dagitty::edges(dag)
  stopifnot(dagitty::isAcyclic(dag), setequal(names(dag), names), setequal(dagitty::latents(dag), names[latent]),
            setequal(paste(edges$v, edges$e, edges$w), arrows))

  observed <- names[!latent]
  relatives <- lapply(names, function(name) {
    found <- list(parents = dagitty::parents(dag, name), children = dagitty::children(dag, name),
                  ancestors = dagitty::ancestors(dag, name, proper = TRUE),
                  descendants = dagitty::descendants(dag, name, proper = TRUE))
    c(list(variable = name), lapply(found, function(relatives) as.list(names[names %in% relatives])))
  })

  separation <- if (length(names) <= 7) {
    combn(names, 2, simplify = FALSE, FUN = function(pair) {
      sets <- Filter(function(set) dagitty::dseparated(dag, pair[1], pair[2], set), subsets(setdiff(names, pair)))
      list(first = pair[1], second = pair[2], separatedBy = as_arrays(sets))
    })
  }

  # Each statement has one minimal set for one pair, in either order.
  statements <- dagitty::impliedConditionalIndependencies(dag, type = "missing.edge", max.results = Inf)
  observed_pairs <- if (length(observed) > 1) combn(observed, 2, simplify = FALSE)
  separators <- lapply(observed_pairs, function(pair) {
    matching <- Filter(function(statement) setequal(c(statement$X, statement$Y), pair), statements)
    sets <- in_order(lapply(matching, function(statement) statement$Z), setdiff(observed, pair))
    list(first = pair[1], second = pair[2], sets = as_arrays(sets))
  })
  stopifnot(sum(lengths(lapply(separators, function(pair) pair$sets))) == length(statements))

  questions <- do.call(c, lapply(observed_pairs, function(pair) list(pair, rev(pair))))
  adjustment <- lapply(questions, function(ends) {
    others <- setdiff(observed, ends)
    valid <- Filter(function(set) dagitty::isAdjustmentSet(dag, set, ends[1], ends[2]), subsets(others))
    minimal <- dagitty::adjustmentSets(dag, ends[1], ends[2], type = "minimal", effect = "total", max.results = Inf)
    list(treatment = ends[1], outcome = ends[2], valid = as_arrays(valid),
         minimal = as_arrays(in_order(minimal, others)))
  })

  c(graph, list(relatives = relatives, separation = separation, minimalSeparators = separators,
                adjustment = adjustment))
}

json <- function(value) as.character(jsonlite::toJSON(value, auto_unbox = TRUE, null = "null"))

# Give each record of a list its own line, so that a change to one answer changes one line.
graph_text <- function(graph) {
  fields <- Map(function(name, value) {
    if (!is.list(value) || !is.null(names(value)) || length(value) == 0) {
      return(sprintf('      "%s": %s', name, json(value)))
    }
    records <- paste0("        ", vapply(value, json, ""), collapse = ",\n")
    sprintf('      "%s": [\n%s\n      ]', name, records)
  }, names(graph), graph)
  paste0("    {\n", paste(fields, collapse = ",\n"), "\n    }")
}

arguments <- commandArgs(trailingOnly = TRUE)
if (!all(arguments == "--check")) {
  stop("The only option is --check.")
}
# Rscript takes an option before the name of the script as its own.
if ("--check" %in% setdiff(commandArgs(), arguments)) {
  stop("Put --check after the name of the script.")
}
stopifnot(!anyDuplicated(vapply(graphs, function(graph) graph$name, "")))

versions <- list(R = as.character(getRversion()), dagitty = packageDescription("dagitty", fields = "Version"))
text <- paste0('{\n  "command": "Rscript graphs.R",\n  "versions": ', json(versions), ',\n  "graphs": [\n',
               paste(vapply(lapply(graphs, answers), graph_text, ""), collapse = ",\n"), "\n  ]\n}")
check_loaded_packages()

if (length(arguments) == 0) {
  file <- file("graphs.json", "wb")
  writeLines(text, file, sep = "\n")
  close(file)
} else {
  # Every value is a name or a flag, so nothing can differ by rounding.
  saved <- readLines("graphs.json")
  computed <- strsplit(text, "\n")[[1]]
  lines <- max(length(saved), length(computed))
  changed <- which(!mapply(identical, saved[seq_len(lines)], computed[seq_len(lines)], USE.NAMES = FALSE))
  if (length(changed) > 0) {
    message("graphs.json differs from this run on ", length(changed), " lines. The first is line ", changed[1], ".\n",
            "The file has: ", saved[changed[1]], "\nThis run gives: ", computed[changed[1]])
    quit(status = 1)
  }
  cat("graphs.json matches.\n")
}
