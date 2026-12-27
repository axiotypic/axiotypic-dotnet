# Base R only. Run from this directory. Keep this calculation independent of both language examples.
options(warn = 2, contrasts = c("contr.treatment", "contr.poly"))
original <- list(age = c(8, 10, 12), trials = 10, A = c(2, 3, 4), B = c(3, 5, 7), C = c(4, 6, 8))
replication <- list(age = c(10, 12, 14), trials = 20, A = c(6, 9, 12), B = c(11, 14, 17), C = c(9, 13, 16))

# Independent two-parameter Newton fits in age-12 coordinates. Return intercept and its variance.
line <- function(data, y) {
  design <- cbind(1, data$age - 12)
  beta <- c(0, 0)
  for (step in seq_len(30)) {
    p <- plogis(drop(design %*% beta))
    weight <- data$trials * p * (1 - p)
    variance <- solve(crossprod(design, design * weight))
    change <- drop(variance %*% crossprod(design, y - data$trials * p))
    if (max(abs(change)) < 1e-13) {
      return(c(beta[1], variance[1, 1]))
    }
    beta <- beta + change
  }
  stop("Newton iteration did not converge")
}

wald <- function(data) {
  y <- c(data$A, data$B, data$C)
  x <- rep(data$age - 10, 3)
  groups <- c("A", "B", "C")
  group <- factor(rep(groups, each = 3), levels = groups)
  fit <- glm(cbind(y, data$trials - y) ~ x * group, family = binomial(), control = glm.control(epsilon = 1e-13))
  stopifnot(fit$converged)
  design <- model.matrix(fit)
  contrast <- c(0, 0, 1, 0, 2, 0)
  p <- fitted(fit)
  # Recompute information at the final iterate rather than use the previous working weights.
  variance <- solve(crossprod(design * sqrt(data$trials * p * (1 - p))))
  result <- c(sum(contrast * coef(fit)), drop(contrast %*% variance %*% contrast))
  a <- line(data, data$A)
  b <- line(data, data$B)
  stopifnot(max(abs(result - c(b[1] - a[1], b[2] + a[2]))) < 1e-10)
  result
}

interval <- function(pair) {
  se <- sqrt(pair[2])
  c(pair[1], se, pair[1] + qnorm(c(0.025, 0.975)) * se)
}

normalize <- function(w) {
  stopifnot(all(is.finite(w)), sum(w) > 0, sum(abs(w[w < 0])) < 1e-11 * sum(w))
  w / sum(w)
}

posterior <- function(data, n, width) {
  h <- 4 * width / n
  index <- seq_len(n) - 1
  index[index >= n / 2] <- index[index >= n / 2] - n
  a <- matrix(h * index, n, n)
  b <- t(a) / 2
  prior <- exp(-(a^2 + b^2) / 2)
  outside <- abs(a) > width | abs(b) > width / 2
  likelihood <- function(y) {
    value <- 0
    for (i in seq_along(y)) {
      eta <- a + (data$age[i] - 10) * b
      value <- value + y[i] * eta - data$trials * log1p(exp(eta))
    }
    value[outside] <- -Inf
    exp(value - max(value))
  }
  inverse <- function(x) Re(fft(x, inverse = TRUE)) / n^2
  nuisance <- inverse(fft(likelihood(data$C)) * fft(prior))
  base <- prior * likelihood(data$A) * nuisance
  mass <- prior * inverse(fft(likelihood(data$B)) * Conj(fft(base)))
  # Sum along i + j without wrapping. Include both endpoints so the middle entry is exactly zero.
  k <- as.vector(outer(index, index, "+"))
  bins <- rowsum(matrix(as.vector(normalize(mass)), ncol = 1), k)
  c(as.vector(bins), 0, 0)
}

summaries <- function(weights, h) {
  w <- normalize(weights)
  zero <- (length(w) + 1) / 2
  left <- c(0, w[-length(w)])
  right <- c(w[-1], 0)
  cumulative <- cumsum(left) + w / 2 + (left - right) / 24
  endpoint <- function(p) {
    j <- which(cumulative >= p)[1] - 1
    stopifnot(j >= 2, j + 2 <= length(w))
    nodes <- cumulative[j + (-1:2)]
    stopifnot(nodes[2] < p, nodes[3] >= p)
    # Cubic through the four nodes. Its minimum derivative is at an endpoint or the interior vertex.
    a <- diff(nodes, differences = 3) / 6
    b <- diff(nodes, differences = 2)[1] / 2
    c1 <- (nodes[3] - nodes[1]) / 2 - a
    points <- c(0, 1)
    if (a > 0) {
      points <- c(points, min(1, max(0, -b / (3 * a))))
    }
    stopifnot(all(3 * a * points^2 + 2 * b * points + c1 > 0))
    lo <- 0
    hi <- 1
    for (step in seq_len(50)) {
      t <- (lo + hi) / 2
      if (((a * t + b) * t + c1) * t + nodes[2] < p) {
        lo <- t
      } else {
        hi <- t
      }
    }
    (j - zero + (lo + hi) / 2) * h
  }
  c(sum((seq_along(w) - zero) * h * w), 1 - cumulative[zero], endpoint(0.025), endpoint(0.975))
}

grid <- function(n, width) {
  first <- posterior(original, n, width)
  second <- posterior(replication, n, width)
  # R's open convolution reverses its second argument.
  change <- convolve(second, first, type = "open")
  h <- 4 * width / n
  rbind(summaries(first, h), summaries(second, h), summaries(change, h))
}

first <- wald(original)
second <- wald(replication)
change <- c(second[1] - first[1], second[2] + first[2])
main <- grid(1024, 12)
coarse <- grid(512, 12)
wide <- grid(1024, 15)

# Check the published table and both refinements before writing a new reference.
published <- rbind(
  c(0.916897163, 0.879621553, -0.603784498, 2.488215560),
  c(1.018959532, 0.996712708, 0.278744512, 1.788526405),
  c(0.102062369, 0.549334335, -1.635376432, 1.804361301)
)
limits <- c(mean = 1e-10, positive = 0.0000071, lower = 0.000054, upper = 0.000054)
shifts <- apply(pmax(abs(main - coarse), abs(main - wide)), 2, max)
names(shifts) <- names(limits)
stopifnot(max(abs(main - published)) < 5e-10, shifts < limits)

values <- rbind(interval(first), interval(second), interval(change), main, coarse, wide)
keys <- paste(rep(c("wald", "main", "coarse", "wide"), each = 3), c("original", "replication", "change"), sep = "-")
path <- "replication.csv"
print(sessionInfo())
print(shifts)
if (identical(commandArgs(trailingOnly = TRUE), "--check")) {
  saved <- read.csv(path, row.names = 1)
  stopifnot(identical(rownames(saved), keys), identical(dim(saved), dim(values)))
  discrepancy <- max(abs(as.matrix(saved) - values))
  stopifnot(discrepancy < 1e-10)
  cat(sprintf("Checked %d values. Maximum absolute difference %.9g\n", length(values), discrepancy))
} else {
  stopifnot(length(commandArgs(trailingOnly = TRUE)) == 0)
  rows <- apply(values, 1, function(row) paste(sprintf("%.17g", row), collapse = ","))
  writeLines(c("case,estimate,se_or_probability,lower,upper", paste(keys, rows, sep = ",")), path)
}
