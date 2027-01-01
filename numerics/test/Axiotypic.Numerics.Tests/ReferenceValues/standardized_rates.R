# Write standardized_rates.json from epitools. README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing.
source("reference_file.R")
source("maternal_deaths.R")
use_locked_packages()

rate_case <- function(name, counts, populations, weights, level = 0.95) {
  result <- epitools::ageadjust.direct(counts, populations, stdpop = weights, conf.level = level)
  share <- weights / sum(weights)
  list(name = name, counts = I(counts), populations = I(populations), weights = I(weights), level = level,
       rate = result[["adj.rate"]], standardError = sqrt(sum(counts * (share / populations)^2)),
       lower = result[["lci"]], upper = result[["uci"]])
}

table <- read_maternal_deaths()
total <- table[table$group == "total", ]
hispanic <- table[table$group == "hispanic", ]
standard <- total$births2018

cases <- list(
  rate_case("total2022", total$deaths2022, total$births2022, standard),
  # The weights are in proportion to the births, so this is the exact interval for all the deaths together.
  rate_case("total2018", total$deaths2018, total$births2018, standard),
  rate_case("hispanic2018", hispanic$deaths2018, hispanic$births2018, standard),
  rate_case("hispanic2022", hispanic$deaths2022, hispanic$births2022, standard, level = 0.99),
  # One death among few births with a large weight.
  rate_case("sparse", c(0, 2, 1), c(1200, 350, 40), c(0.5, 0.3, 0.2)))

plain <- poisson.test(sum(total$deaths2018), sum(total$births2018))$conf.int
stopifnot(abs(c(cases[[2]]$lower, cases[[2]]$upper) / plain - 1) < 1e-12)

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
expected <- unlist(lapply(cases, function(case) {
  fields <- c("rate", "standardError", "lower", "upper")
  setNames(unlist(case[fields]), paste0("cases.", case$name, ".", fields))
}))
save_or_check("standardized_rates.json", cases, packages = "epitools",
              tolerance = function(path) if (path %in% names(expected)) 1e-13 * expected[[path]] else 0)
