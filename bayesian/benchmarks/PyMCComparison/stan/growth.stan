// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  int<lower=1> words;
  vector[n] age;
  array[n] int<lower=0, upper=words> score;
}
transformed data {
  // The sine basis on the interval centered at 60 with half-width 128.
  vector[28] frequency;
  matrix[n, 28] waves;
  for (j in 1:28) {
    frequency[j] = j * pi() / (2 * 128);
    waves[, j] = sin(frequency[j] * (age - 60 + 128)) / sqrt(128.0);
  }
}
parameters {
  real<lower=0, upper=1> early;
  real<lower=0, upper=1> late;
  real<lower=0, upper=1> position;
  real<lower=0> amplitude;
  vector[28] departure_z;
  real<lower=0> concentration;
}
model {
  real length_scale = 8 + 32 * position;
  // Square root of the spectral density of the squared exponential kernel.
  vector[28] root = amplitude * sqrt(sqrt(2 * pi()) * length_scale)
                    * exp(-0.25 * square(length_scale * frequency));
  real slope = (logit(late) - logit(early)) / 72;
  vector[n] eta = logit(early) + slope * (age - 24) + waves * (root .* departure_z);
  early ~ beta(2, 10);
  late ~ beta(5, 2);
  position ~ beta(3, 3);
  amplitude ~ normal(0, 0.5);
  departure_z ~ std_normal();
  concentration ~ lognormal(log(10.0), 1);
  score ~ beta_binomial(words, inv_logit(eta) * concentration, inv_logit(-eta) * concentration);
}
