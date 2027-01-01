# Write chain_diagnostics.json from the posterior package and R's acf. README.md says how to run this. With --check,
# compare the file with new results instead, and write nothing.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# Each column of a matrix is a chain, and each row of it in the file. A case records its chains before they are split.
# README.md defines each operation. The tolerances are absolute differences for the .NET tests and for ports.
rank_case <- function(name, chains) {
  list(
    name = name,
    operation = "rankDiagnostics",
    centering = "none",
    chains = t(chains),
    rHat = posterior::rhat(chains),
    # posterior warns when it caps a size, which one case is there to test.
    bulkEffectiveSampleSize = suppressWarnings(posterior::ess_bulk(chains), classes = "posterior_warning_ess_capped"),
    tailEffectiveSampleSize = posterior::ess_tail(chains),
    tolerances = list(rHat = 5e-13, bulkEffectiveSampleSize = 5e-11, tailEffectiveSampleSize = 5e-11)
  )
}

# Each column becomes two, its early half and its late half.
split_halves <- function(chains) {
  stopifnot(nrow(chains) %% 2 == 0)
  matrix(chains, nrow(chains) / 2)
}

# The diagnostics on the original scale. Autocorrelations add up in pairs of lags.
# The first pair that is not positive ends the sum, which then counts the even lag of that pair once if it is positive.
# No pair counts for more than the one before it. posterior ends the sum in another way, so it gives another size.
# As in posterior, the size is at most the number of draws times its base 10 logarithm.
split_case <- function(name, chains, centering, size_tolerance) {
  halves <- split_halves(chains)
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
  list(
    name = name,
    operation = "originalScaleDiagnostics",
    centering = centering,
    chains = t(chains),
    rHat = sqrt(pooled / within),
    effectiveSampleSize = size,
    tolerances = list(rHat = 5e-13, effectiveSampleSize = size_tolerance)
  )
}

ties <- sapply(0:3, function(chain) {
  i <- 0:64
  (i %/% 4 + 2 * chain) %% 13 + (3 * i + chain) %% 4
})
scales <- sapply(1:4, function(chain) {
  i <- 0:79
  (i %% 2 * 2 - 1) * (1 + (i %/% 2 + chain) %% 9) * chain^2
})
split <- cbind(
  c(0, 1, 1, 2, 3, 4, 5, 3, 4, 5, 3, 6, 6, 8, 7, 9),
  c(4, 4, 5, 2, 3, 1, 2, 3, 7, 6, 3, 4, 3, 5, 5, 8)
)
# Subtract the mean of each half, and join the halves again. Every mean is a multiple of 1/8, so nothing is rounded.
centered <- matrix(scale(split_halves(split), scale = FALSE), nrow(split))

cases <- list(
  rank_case("ties", ties),
  rank_case("scales", scales),
  split_case("split", split, "none", 5e-12),
  split_case("splitAndCentered", centered, "eachHalf", 5e-11)
)

# The inputs and the recorded tolerances must match exactly. Rounding of the results differs between processors. Every
# recorded tolerance is at least ten times larger than the difference allowed here.
save_or_check("chain_diagnostics.json", cases, packages = "posterior", tolerance = function(path) {
  if (grepl(".chains.", path, fixed = TRUE) || grepl(".tolerances.", path, fixed = TRUE)) {
    0
  } else if (endsWith(path, "rHat")) {
    5e-14
  } else if (startsWith(path, "cases.split")) {
    5e-13
  } else {
    5e-12
  }
})
