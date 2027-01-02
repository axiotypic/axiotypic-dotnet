// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  vector[n] y;
}
parameters {
  real start;
  real<lower=0> step;
  real<lower=0> freedom;
  vector[n] z;
}
model {
  start ~ std_normal();
  step ~ exponential(10);
  freedom ~ exponential(0.1);
  z ~ std_normal();
  y ~ student_t(freedom, 0, exp(start + step * cumulative_sum(z)));
}
