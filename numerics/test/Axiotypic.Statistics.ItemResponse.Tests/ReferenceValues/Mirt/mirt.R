# Write mirt.json from the R package mirt. ../README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing. Run ../groups.py first, because this script takes the answers from its file.
source("../../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# mirt finds some of its own functions by name, so the search path must hold the package.
suppressPackageStartupMessages(library(mirt))

data <- jsonlite::read_json("../groups.json", simplifyVector = TRUE)
answers <- strsplit(gsub(".", "?", data$answers, fixed = TRUE), "")
answers <- as.data.frame(t(vapply(answers, function(answer) match(answer, c("0", "1")) - 1, numeric(8))))
groups <- factor(c("younger", "older")[data$groups + 1], levels = c("younger", "older"))

# mirt gives the first group a mean of 0 and a standard deviation of 1. Move the result to the scale of the library, where
# that holds for everyone together.
describe <- function(name, model) {
  fit <- multipleGroup(answers, model, groups, itemtype = "2PL", verbose = FALSE, TOL = 1e-10, quadpts = 121,
                       invariance = c("slopes", "intercepts", "free_means", "free_var"),
                       technical = list(NCYCLES = 20000, theta_lim = c(-9, 9)))
  values <- coef(fit, simplify = TRUE)
  slopes <- values$younger$items[, "a1"]
  places <- -values$younger$items[, "d"] / slopes
  means <- c(0, values$older$means[[1]])
  deviations <- c(1, sqrt(values$older$cov[[1]]))
  shares <- as.vector(table(groups)) / length(groups)
  center <- sum(shares * means)
  spread <- sqrt(sum(shares * (deviations^2 + (means - center)^2)))
  list(name = name, logLikelihood = extract.mirt(fit, "logLik"), discrimination = I(unname(slopes * spread)),
       difficulty = I(unname(places - center) / spread), means = I((means - center) / spread),
       deviations = I(deviations / spread))
}

cases <- list(describe("Rasch", mirt.model("F = 1-8\nCONSTRAIN = (1-8, a1)")), describe("two-parameter", 1))

# mirt stops when no value changes by more than 1e-10 in a round, which leaves an error of up to 1e-4.
save_or_check("mirt.json", cases, packages = "mirt", tolerance = function(path) 1e-6)
