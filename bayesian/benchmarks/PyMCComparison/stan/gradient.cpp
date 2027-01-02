// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#include <cmdstan/command.hpp>
#include <chrono>
#include <cmath>
#include <iomanip>
#include <iostream>
#include <memory>
#include <string>
#include <vector>

// CmdStan's log_prob reads points and writes gradients as text. For timings only,
// keep the model and points in memory and return one elapsed time per batch.
static void time_gradients() {
  auto data = cmdstan::get_var_context("data.json");
  std::unique_ptr<stan::model::model_base> model(&new_model(*data, 77, &std::cerr));
  auto points = cmdstan::get_uparams_r("gradients.json", *model);
  std::vector<int> integers;
  std::vector<double> gradient;
  using clock = std::chrono::steady_clock;
  int rounds;
  while (std::cin >> rounds) {
    const auto start = clock::now();
    for (int i = 0; i < rounds; ++i) {
      for (auto& point : points) {
        const double density = stan::model::log_prob_grad<true, true>(
            *model, point, integers, gradient, &std::cerr);
        if (!std::isfinite(density))
          throw std::runtime_error("Nonfinite Stan log density.");
      }
    }
    const std::chrono::duration<double> elapsed = clock::now() - start;
    std::cout << std::setprecision(17) << elapsed.count() << std::endl;
  }
}

int main(int argc, const char* argv[]) {
  try {
    if (argc == 2 && std::string(argv[1]) == "time_gradients") {
      time_gradients();
      return 0;
    }
    return cmdstan::command(argc, argv);
  } catch (const std::exception& error) {
    std::cerr << error.what() << std::endl;
    return 1;
  }
}
