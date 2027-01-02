# Write differences.json from the R package mirt. ../README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing. Run ../unequal.py first, because this script takes the answers from its file.
source("../../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# mirt finds some of its own functions by name, so the search path must hold the package.
suppressPackageStartupMessages(library(mirt))

data <- jsonlite::read_json("../unequal.json", simplifyVector = TRUE)
answers <- strsplit(gsub(".", "?", data$answers, fixed = TRUE), "")
answers <- as.data.frame(t(vapply(answers, function(answer) match(answer, c("0", "1")) - 1, numeric(6))))
names(answers) <- paste0("i", seq_along(answers))
groups <- factor(c("first", "second")[data$groups + 1], levels = c("first", "second"))
shares <- as.vector(table(groups)) / length(groups)

# Fit every item with the same values in both groups, except the ones in `free`. Newton-Raphson ends much closer to the best
# values than the default optimizer, which was still 1e-4 away.
fit <- function(model, free = NULL) {
  multipleGroup(answers, model, groups, itemtype = "2PL", verbose = FALSE, TOL = 1e-8, quadpts = 61, optimizer = "NR",
                invariance = c(setdiff(names(answers), free), "free_means", "free_var"),
                technical = list(NCYCLES = 20000, theta_lim = c(-9, 9)))
}

# mirt gives the first group a mean of 0 and a standard deviation of 1. Move the differences to the scale of the library,
# where that holds for everyone together.
describe <- function(name, model) {
  same <- fit(model)
  results <- vapply(names(answers), function(item) {
    own <- fit(model, item)
    values <- coef(own, simplify = TRUE)
    first <- values$first$items[item, ]
    second <- values$second$items[item, ]
    means <- c(0, values$second$means[[1]])
    deviations <- c(1, sqrt(values$second$cov[[1]]))
    spread <- sqrt(sum(shares * (deviations^2 + (means - sum(shares * means))^2)))
    c(2 * (extract.mirt(own, "logLik") - extract.mirt(same, "logLik")),
      (first[["d"]] / first[["a1"]] - second[["d"]] / second[["a1"]]) / spread,
      (second[["a1"]] - first[["a1"]]) * spread)
  }, numeric(3))
  list(name = name, statistic = I(unname(results[1, ])), difficulty = I(unname(results[2, ])),
       discrimination = I(unname(results[3, ])))
}

cases <- list(describe("Rasch", mirt.model("F = 1-6\nCONSTRAIN = (1-6, a1)")), describe("two-parameter", 1))

save_or_check("differences.json", cases, packages = "mirt", tolerance = function(path) 1e-6)
