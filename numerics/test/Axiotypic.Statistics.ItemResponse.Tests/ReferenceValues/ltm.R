# Write ltm.json from the R package ltm. README.md says how to run this. With --check, compare the file with new results
# instead, and write nothing. Run fits.py first, because this script takes the answers from its file.
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# ltm finds its models by name, so the search path must hold the package.
suppressPackageStartupMessages(library(ltm))

# A row for each person, with NA for an item that was not asked.
read_answers <- function(set) {
  answers <- strsplit(gsub(".", "?", unlist(set$answers), fixed = TRUE), "")
  rows <- t(vapply(answers, function(answer) match(answer, c("0", "1")) - 1, numeric(nchar(set$answers[[1]]))))
  as.data.frame(rows[rep(seq_len(nrow(rows)), unlist(set$people)), ])
}

# ltm stops when the likelihood hardly changes, which leaves an error of up to 0.001 in a discrimination. Starting again
# from its own result brings that down to about 2e-6. More than eight repeats do not help, because the likelihood no longer
# changes by more than its rounding.
repeat_fit <- function(fit, start) {
  control <- list(GHk = 61, iter.qN = 2000, reltol = 1e-15, iter.em = 40)
  result <- fit(NULL, control)
  control$iter.em <- 0
  for (again in 1:8) {
    result <- fit(start(result$coefficients), control)
  }
  result
}

# The package lists the difficulties first and the discriminations after them.
describe <- function(name, fit, items) {
  values <- coef(summary(fit))
  places <- seq_len(items)
  slopes <- if (nrow(values) == 2 * items) items + places else rep(items + 1, items)
  list(name = name, logLikelihood = as.numeric(fit$log.Lik), difficulty = I(unname(values[places, 1])),
       difficultyError = I(unname(values[places, 2])), discrimination = I(unname(values[slopes, 1])),
       discriminationError = I(unname(values[slopes, 2])))
}

fit_both <- function(set) {
  answers <- read_answers(set)
  rasch <- repeat_fit(function(start, control) rasch(answers, na.action = NULL, start.val = start, control = control),
                      function(values) c(values[, 1], values[1, 2]))
  both <- repeat_fit(function(start, control) ltm(answers ~ z1, na.action = NULL, start.val = start, control = control),
                     identity)
  list(describe(paste0(set$name, ", Rasch"), rasch, ncol(answers)),
       describe(paste0(set$name, ", two-parameter"), both, ncol(answers)))
}

cases <- do.call(c, lapply(jsonlite::read_json("fits.json")$sets, fit_both))

# The tolerance in the .NET tests is ten times larger.
save_or_check("ltm.json", cases, packages = "ltm", tolerance = function(path) 1e-6)
