# syntax=docker/dockerfile:1

FROM quay.io/rockylinux/rockylinux:9-minimal AS sdk
RUN --mount=type=secret,id=build_ca \
    set -eux; \
    microdnf install -y ca-certificates cmake; \
    if [ -s /run/secrets/build_ca ]; then \
        mkdir -p /usr/local/share/ca-certificates; \
        cp /run/secrets/build_ca /usr/local/share/ca-certificates/build-ca.crt; \
        cat /run/secrets/build_ca >> /etc/ssl/certs/ca-certificates.crt; \
    fi \
    && update-ca-trust \
    && microdnf clean all
WORKDIR /package
COPY kf.sdk/CMakeLists.txt source/
COPY kf.sdk/cmake source/cmake
COPY kf.sdk/include source/include
COPY kf.sdk/src source/src
COPY kf.sdk/tests source/tests
COPY kf.sdk/docs/*.md kf.sdk/docs/kf-sdk-usage-guide*.pptx downloads/docs/
RUN set -eu; \
    platform="$(uname -s)-$(uname -m)"; \
    archive_dir="kf-sdk-$platform"; \
    mkdir "$archive_dir"; \
    mv source "$archive_dir/source"; \
    cp -R downloads/docs "$archive_dir/docs"; \
    printf '%s\n' "KnightFight SDK for $platform" '' \
        'Use CMake 3.28 or later and a compatible C++23 compiler and standard library.' \
        "Install the platform's OpenSSL and libcurl development packages." \
        'Build and install the SDK from the CMake project in source/.' \
        'See docs/build-from-source.md for macOS, Windows, and Linux commands.' \
        'See docs/build-from-source.ru.md for the Russian build guide.' \
        'Then point -DCMAKE_PREFIX_PATH to the install prefix and link kf::sdk (C++)' \
        'or kf::sdk_c (C ABI). See docs/getting-started.md for examples.' \
        > "$archive_dir/INSTALL.txt"; \
    cmake -E tar cf downloads/kf-sdk.zip --format=zip "$archive_dir"

FROM quay.io/rockylinux/rockylinux:9-minimal AS build
RUN microdnf install -y bash ca-certificates curl unzip \
    && microdnf clean all \
    && curl -fsSL https://bun.sh/install | bash
ENV PATH="/root/.bun/bin:${PATH}"
WORKDIR /app/kf.web_ui
COPY kf.web_ui/package.json kf.web_ui/bun.lock ./
RUN bun install --frozen-lockfile
COPY kf.web_ui/ ./
COPY --from=sdk /package/downloads ./public/sdk
RUN bun run tsc -b && bun run vite build

FROM quay.io/rockylinux/rockylinux:9-minimal AS runtime

RUN microdnf install -y ca-certificates nginx wget \
    && microdnf clean all

ENV NGINX_ENTRYPOINT_QUIET_LOGS=1
COPY --from=build /app/kf.web_ui/dist /usr/share/nginx/html
COPY kf.web_ui/nginx-main.conf /etc/nginx/nginx.conf
COPY kf.web_ui/nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 80

HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
    CMD wget --quiet --tries=1 --spider http://127.0.0.1/ || exit 1

CMD ["nginx", "-g", "daemon off;"]
