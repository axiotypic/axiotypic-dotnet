# Write catr.json from the R package catR. README.md says how to run this. With --check, compare the file with new results
# instead, and write nothing. Run scores.py first, because this script takes the items and the answers from its file.
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# catR integrates over steps that the caller chooses. These are narrow enough for a test of 15 items.
steps <- c(-12, 12, 2401)

# catR's own search stops within 1.3e-4 of a score. This one searches the same equation, made from catR's functions, until
# it can get no closer.
score <- function(items, answers, method) {
  equation <- function(ability) {
    curves <- catR::Pi(ability, items)
    likelihood <- sum(curves$dPi * (answers - curves$Pi) / (curves$Pi * (1 - curves$Pi)))
    information <- sum(catR::Ii(ability, items)$Ii)
    likelihood + switch(method, BM = -ability, ML = 0, WL = sum(catR::Ji(ability, items)$Ji) / (2 * information))
  }
  value <- uniroot(equation, c(-8, 8), tol = 1e-14)$root
  stopifnot(abs(value - catR::thetaEst(items, answers, method = method, range = c(-8, 8))) < 2e-4)
  I(c(value, catR::semTheta(value, items, answers, method = method)))
}

catr_case <- function(case) {
  # The columns are the discrimination, the difficulty, the chance of a yes by guessing and the largest chance of a yes.
  items <- cbind(unlist(case$discrimination), unlist(case$difficulty), 0, 1)
  answers <- unlist(case$answers)
  mean <- catR::eapEst(items, answers, lower = steps[1], upper = steps[2], nqp = steps[3])
  error <- catR::eapSem(mean, items, answers, lower = steps[1], upper = steps[2], nqp = steps[3])
  result <- list(name = case$name, posteriorMean = I(c(mean, error)), posteriorMode = score(items, answers, "BM"),
                 weightedLikelihood = score(items, answers, "WL"))
  if (length(unique(answers)) == 2) {
    result$maximumLikelihood <- score(items, answers, "ML")
  }
  result
}

names <- c("easyItemsYes", "mixed", "hardItemsYes", "oneYes", "allYes", "allNo")
cases <- Filter(function(case) case$name %in% names, jsonlite::read_json("scores.json")$cases)

# The tolerance in the .NET tests is ten times larger.
save_or_check("catr.json", lapply(cases, catr_case), packages = "catR", tolerance = function(path) 1e-9)
