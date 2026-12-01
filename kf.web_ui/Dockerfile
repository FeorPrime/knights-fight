# syntax=docker/dockerfile:1

FROM oven/bun:1-alpine AS web-toolchain

FROM debian:trixie-slim AS sdk
COPY --from=web-toolchain /etc/ssl/certs/ca-certificates.crt /etc/ssl/certs/ca-certificates.crt
RUN --mount=type=secret,id=build_ca \
    if [ -s /run/secrets/build_ca ]; then \
        cp /run/secrets/build_ca /usr/local/share/ca-certificates/build-ca.crt; \
        cat /run/secrets/build_ca >> /etc/ssl/certs/ca-certificates.crt; \
    fi \
    && sed -i 's|http://deb.debian.org|https://deb.debian.org|g' /etc/apt/sources.list.d/debian.sources \
    && apt-get update --error-on=any && apt-get install -y --no-install-recommends \
    ca-certificates cmake g++ git libcurl4-openssl-dev libssl-dev make \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app/kf.web_ui
COPY kf.sdk/CMakeLists.txt /app/kf.sdk/
COPY kf.sdk/cmake /app/kf.sdk/cmake
COPY kf.sdk/include /app/kf.sdk/include
COPY kf.sdk/src /app/kf.sdk/src
COPY kf.sdk/docs /app/kf.sdk/docs
COPY kf.web_ui/scripts/package-sdk.sh scripts/
RUN sh scripts/package-sdk.sh -DKF_SDK_BUILD_TESTS=OFF

FROM web-toolchain AS build
WORKDIR /app/kf.web_ui
COPY kf.web_ui/package.json kf.web_ui/bun.lock ./
RUN bun install --frozen-lockfile
COPY kf.web_ui/ ./
COPY --from=sdk /app/kf.web_ui/public/sdk ./public/sdk
RUN bun run tsc -b && bun run vite build

FROM nginx:alpine AS runtime

ENV NGINX_ENTRYPOINT_QUIET_LOGS=1
COPY --from=build /app/kf.web_ui/dist /usr/share/nginx/html
COPY kf.web_ui/nginx-main.conf /etc/nginx/nginx.conf
COPY kf.web_ui/nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 80

HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
    CMD wget --quiet --tries=1 --spider http://127.0.0.1/ || exit 1

CMD ["nginx", "-g", "daemon off;"]
