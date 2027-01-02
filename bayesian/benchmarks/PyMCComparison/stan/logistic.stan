// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  int<lower=1> k;
  matrix[n, k] x;
  array[n] int<lower=0, upper=1> y;
}
parameters {
  vector[k] beta;
}
model {
  beta ~ std_normal();
  y ~ bernoulli_logit_glm(x, 0, beta);
}
