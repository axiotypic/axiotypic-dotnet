# Write chain_diagnostics.json from the posterior package and R's acf. README.md says how to run this. With --check,
# compare the file with new results instead, and write nothing.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# Each column of a matrix is a chain.
rank_case <- function(name, chains) {
  list(
    name = name,
    rHat = posterior::rhat(chains),
    # posterior warns when it caps a size, which one case is there to test.
    bulkEffectiveSampleSize = suppressWarnings(posterior::ess_bulk(chains), classes = "posterior_warning_ess_capped"),
    tailEffectiveSampleSize = posterior::ess_tail(chains)
  )
}

# The diagnostics on the original scale, for chains that are already split. Autocorrelations add up in pairs of lags.
# The first pair that is not positive ends the sum, which then counts the even lag of that pair once if it is positive.
# No pair counts for more than the one before it. posterior ends the sum in another way, so it gives another size.
# As in posterior, the size is at most the number of draws times its base 10 logarithm.
split_case <- function(name, halves) {
  draws <- nrow(halves)
  within <- mean(apply(halves, 2, var))
  pooled <- within * (draws - 1) / draws + var(colMeans(halves))
  covariances <- apply(halves, 2, function(half) acf(half, draws - 1, "covariance", plot = FALSE)$acf)
  correlations <- 1 - (within - rowMeans(covariances)) / pooled
  correlations[1] <- 1
  even <- correlations[seq(1, draws, by = 2)]
  pairs <- even + correlations[seq(2, draws, by = 2)]
  kept <- cumsum(pairs <= 0) == 0
  time <- 2 * sum(cummin(pairs[kept])) - 1
  if (!all(kept)) {
    time <- time + max(0, even[!kept][1])
  }
  size <- length(halves) / max(time, 1 / log10(length(halves)))
  list(name = name, rHat = sqrt(pooled / within), effectiveSampleSize = size)
}

ties <- sapply(0:3, function(chain) {
  i <- 0:64
  (i %/% 4 + 2 * chain) %% 13 + (3 * i + chain) %% 4
})
scales <- sapply(1:4, function(chain) {
  i <- 0:79
  (i %% 2 * 2 - 1) * (1 + (i %/% 2 + chain) %% 9) * chain^2
})
halves <- cbind(
  c(0, 1, 1, 2, 3, 4, 5, 3), c(4, 5, 3, 6, 6, 8, 7, 9),
  c(4, 4, 5, 2, 3, 1, 2, 3), c(7, 6, 3, 4, 3, 5, 5, 8)
)

cases <- list(
  rank_case("ties", ties),
  rank_case("scales", scales),
  split_case("split", halves),
  split_case("splitAndCentered", scale(halves, scale = FALSE))
)

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("chain_diagnostics.json", cases, packages = "posterior", tolerance = function(path) {
  if (endsWith(path, "rHat")) 5e-14 else if (startsWith(path, "cases.split")) 5e-13 else 5e-12
})
