# Write holm.json from R's p.adjust. README.md says how to run this. With --check, compare the file with new results
# instead, and write nothing.
source("reference_file.R")
source("maternal_deaths.R")
use_locked_packages()

holm_case <- function(name, p_values) {
  list(name = name, pValues = I(p_values), adjusted = I(p.adjust(p_values, "holm")))
}

# Whether each of nine groups of mothers had the same rate of maternal deaths in 2018 and 2022, by R's exact test.
table <- read_maternal_deaths()
groups <- table[table$group != "total", ]
p_values <- mapply(function(deaths2018, births2018, deaths2022, births2022) {
  poisson.test(c(deaths2018, deaths2022), c(births2018, births2022))$p.value
}, groups$deaths2018, groups$births2018, groups$deaths2022, groups$births2022)

cases <- list(
  holm_case("maternalDeaths", p_values),
  holm_case("ties", c(0.02, 0.01, 0.02, 0.5, 0.01, 1, 0)))

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("holm.json", cases, packages = character(), tolerance = function(path) 1e-13)
