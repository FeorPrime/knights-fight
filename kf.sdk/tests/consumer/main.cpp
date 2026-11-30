// A project that consumes the installed package. It is the proof that the
// export works: it knows nothing about the SDK's sources.

#include "kf/sdk/Client.hpp"
#include "kf/sdk/c/kf_sdk.h"

#include <iostream>

int main() {
    const kf::Config config;
    kf::Client client(config);
    (void)client;

    std::cout << "base url: " << config.baseUrl() << "\n";
    std::cout << "abi version: " << kf_sdk_abi_version() << "\n";
    std::cout << "kf::sdk is usable\n";
    return 0;
}
