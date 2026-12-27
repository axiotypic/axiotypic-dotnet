# Write spread.json from R's mad and IQR. README.md says how to run this. With --check, compare the file with new results
# instead, and write nothing.
source("reference_file.R")
use_locked_packages()

# R's own default is 1.4826, which is this constant to five digits.
normal_scale <- 1 / qnorm(0.75)

# The interquartile ranges are in the order of R's types 1 to 9.
spread_case <- function(name, sample) {
  ranges <- vapply(1:9, function(type) IQR(sample, type = type), 0)
  list(name = name, sample = I(sample), mad = mad(sample, constant = 1), scaledMad = mad(sample, constant = normal_scale),
       interquartileRanges = I(ranges))
}

# The extra hours of sleep that two drugs gave ten patients, from Student (1908), https://doi.org/10.2307/2331554.
# A work published in 1908 is in the public domain in the United States.
first <- c(0.7, -1.6, -0.2, -1.2, -0.1, 3.4, 3.7, 0.8, 0, 2)
second <- c(1.9, 0.8, 1.1, 0.1, -0.1, 4.4, 5.5, 1.6, 4.6, 3.4)

# The last two cases have an odd number of values, and only one value.
cases <- list(spread_case("firstDrug", first), spread_case("bothDrugs", c(first, second)),
              spread_case("ties", c(4, 1, 4, 9, 4, 2, 7)), spread_case("oneValue", 3))

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("spread.json", cases, packages = character(), tolerance = function(path) 5e-14)
