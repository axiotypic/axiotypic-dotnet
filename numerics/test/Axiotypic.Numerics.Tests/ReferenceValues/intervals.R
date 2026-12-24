# Write intervals.json from R's own functions. README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing.
source("reference_file.R")
use_locked_packages()

# A bias-corrected and accelerated bootstrap interval, from fixed replicates and the estimates that leave out one value
# of 1, 3, 4, 7 and 10. Replicates equal to the estimate count half.
bootstrap_case <- function() {
  estimate <- 5
  replicates <- c(5, 3, 4, 9, 7, 2, 6, 4, 2, 7, 6, 5, 3, 4, 5, 7, 4, 2, 3, 5)
  jackknife <- c(6, 5.5, 5.25, 4.5, 3.75)
  bias <- qnorm(mean(replicates < estimate) + mean(replicates == estimate) / 2)
  deviations <- mean(jackknife) - jackknife
  acceleration <- sum(deviations^3) / (6 * sum(deviations^2)^1.5)
  scores <- bias + qnorm(c(0.1, 0.9))
  limits <- quantile(replicates, pnorm(bias + scores / (1 - acceleration * scores)), type = 7)
  list(name = "bootstrap", standardError = sd(replicates), lower = limits[1], upper = limits[2])
}

# The extra hours of sleep that two drugs gave ten patients, from Student (1908), https://doi.org/10.2307/2331554.
# A work published in 1908 is in the public domain in the United States.
paired_t_case <- function() {
  first <- c(0.7, -1.6, -0.2, -1.2, -0.1, 3.4, 3.7, 0.8, 0, 2)
  second <- c(1.9, 0.8, 1.1, 0.1, -0.1, 4.4, 5.5, 1.6, 4.6, 3.4)
  test <- t.test(first, second, paired = TRUE)
  list(name = "pairedT", statistic = test$statistic, pValue = test$p.value,
       lower = test$conf.int[1], upper = test$conf.int[2])
}

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("intervals.json", list(bootstrap_case(), paired_t_case()),
              packages = character(), tolerance = function(path) 5e-14)
