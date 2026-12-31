# Write gaps.json from the R package mirt. ../README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing. Run ../shape.py first, because this script takes the answers from its file.
source("../../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# mirt finds some of its own functions by name, so the search path must hold the package.
suppressPackageStartupMessages(library(mirt))

data <- jsonlite::read_json("../shape.json", simplifyVector = TRUE)
answers <- as.data.frame(t(vapply(strsplit(data$answers, ""), as.numeric, numeric(10))))
theta <- seq(-9, 9, length.out = 121)
density <- dnorm(theta) / sum(dnorm(theta))

run <- function(...) {
  mirt(answers, ..., verbose = FALSE, TOL = 1e-10, quadpts = length(theta),
       technical = list(NCYCLES = 20000, theta_lim = range(theta)))
}

# Fit item `i` again with ability squared in its log odds, and leave every other item where it was. Then return the typical
# distance between the two curves, over the abilities of the people on the new one.
find_gap <- function(i, slopes, intercepts) {
  model <- mirt.model(sprintf("F = 1-%d\n(F*F) = %d", ncol(answers), i))
  values <- run(model, itemtype = "2PL", pars = "values")
  for (j in seq_along(slopes)) {
    here <- values$item == names(answers)[j]
    values$value[here & values$name == "a1"] <- slopes[j]
    values$value[here & values$name == "d"] <- intercepts[j]
    values$est[here] <- j == i & values$name[here] %in% c("a1", "a2", "d")
  }
  values$value[values$item == names(answers)[i] & values$name == "a2"] <- 0

  bent <- run(model, itemtype = "2PL", pars = values)
  odds <- outer(theta, slopes) + rep(intercepts, each = length(theta))
  before <- plogis(odds[, i])
  new <- coef(bent, simplify = TRUE)$items[i, ]
  odds[, i] <- new[["a1"]] * theta + new[["a2"]] * theta^2 + new[["d"]]
  given <- as.matrix(answers)
  joint <- exp(plogis(odds, log.p = TRUE) %*% t(given) + plogis(-odds, log.p = TRUE) %*% t(1 - given)) * density
  people <- rowSums(sweep(joint, 2, colSums(joint), "/"))
  sqrt(sum(people * (plogis(odds[, i]) - before)^2) / nrow(answers))
}

find_gaps <- function(name, slopes, intercepts) {
  gaps <- vapply(seq_along(slopes), find_gap, numeric(1), slopes, intercepts)
  list(name = name, gaps = I(gaps))
}

# mirt fits a Rasch model with a slope of 1 and a free variance, so the slope on our scale is the standard deviation.
rasch <- coef(run(1, itemtype = "Rasch"), simplify = TRUE)
two <- coef(run(1, itemtype = "2PL"), simplify = TRUE)$items
cases <- list(
  find_gaps("rasch", rep(sqrt(rasch$cov[1, 1]), ncol(answers)), unname(rasch$items[, "d"])),
  find_gaps("twoParameter", unname(two[, "a1"]), unname(two[, "d"]))
)

save_or_check("gaps.json", cases, packages = "mirt", tolerance = function(path) 1e-6)
