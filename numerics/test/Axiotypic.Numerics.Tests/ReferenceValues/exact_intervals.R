# Write exact_intervals.json from R's binom.test and poisson.test. README.md says how to run this. With --check, compare
# the file with new results instead, and write nothing.
source("reference_file.R")
use_locked_packages()

binomial_case <- function(name, successes, trials, level = 0.95) {
  # The limits do not depend on p. This value saves binom.test from adding up a billion probabilities for its p-value.
  limits <- binom.test(successes, trials, p = successes / trials, conf.level = level)$conf.int
  list(name = name, successes = successes, trials = trials, level = level, lower = limits[1], upper = limits[2])
}

poisson_case <- function(name, count, exposure, level = 0.95) {
  limits <- poisson.test(count, exposure, conf.level = level)$conf.int
  list(name = name, count = count, exposure = exposure, level = level, lower = limits[1], upper = limits[2])
}

cases <- list(
  # Round seeds among all seeds, and yellow seeds among all seeds, from Mendel (1866). README.md gives the source.
  binomial_case("roundSeeds", 5474, 7324),
  binomial_case("yellowSeeds", 6022, 8023),
  # The first plant of the same experiment on the shape of seeds.
  binomial_case("roundSeedsOfOnePlant", 45, 57, level = 0.99),
  binomial_case("noSuccesses", 0, 10),
  binomial_case("noFailures", 10, 10),
  binomial_case("oneTrial", 1, 1, level = 0.5),
  binomial_case("rare", 1, 1e9),
  # Deaths of Hispanic mothers aged 40 or over in the United States in 2018, and their births, from maternal_deaths.csv.
  # The source gives no rate, because fewer than 20 deaths are too few for its standards.
  poisson_case("maternalDeaths", 12, 31104),
  poisson_case("threeCases", 3, 2000),
  poisson_case("noCases", 0, 1),
  poisson_case("tenCases", 10, 1),
  poisson_case("fractionalExposure", 7, 0.125, level = 0.8),
  poisson_case("manyCases", 123456789, 1e6, level = 0.99))

# R and the .NET library find these limits as quantiles. Check instead that each limit gives the probability in the tail
# that defines it.
check_tail <- function(actual, case) stopifnot(abs(actual / ((1 - case$level) / 2) - 1) < 1e-6)
for (case in cases) {
  binomial <- !is.null(case$trials)
  observed <- if (binomial) case$successes else case$count
  below <- if (binomial) {
    function(count, limit) pbinom(count, case$trials, limit)
  } else {
    function(count, limit) ppois(count, limit * case$exposure)
  }
  above <- if (binomial) {
    function(count, limit) pbinom(count - 1, case$trials, limit, lower.tail = FALSE)
  } else {
    function(count, limit) ppois(count - 1, limit * case$exposure, lower.tail = FALSE)
  }
  if (observed > 0) check_tail(above(observed, case$lower), case) else stopifnot(case$lower == 0)
  if (!binomial || observed < case$trials) check_tail(below(observed, case$upper), case) else stopifnot(case$upper == 1)
}

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
expected <- unlist(lapply(cases, function(case) {
  setNames(c(case$lower, case$upper), paste0("cases.", case$name, c(".lower", ".upper")))
}))
save_or_check("exact_intervals.json", cases, packages = character(),
              tolerance = function(path) if (path %in% names(expected)) 1e-13 * expected[[path]] else 0)
