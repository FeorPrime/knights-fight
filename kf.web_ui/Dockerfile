# syntax=docker/dockerfile:1

FROM alpine:3.23 AS sdk
RUN --mount=type=secret,id=build_ca \
    if [ -s /run/secrets/build_ca ]; then \
        mkdir -p /usr/local/share/ca-certificates; \
        cp /run/secrets/build_ca /usr/local/share/ca-certificates/build-ca.crt; \
        cat /run/secrets/build_ca >> /etc/ssl/certs/ca-certificates.crt; \
    fi \
    && apk add --no-cache ca-certificates cmake curl-dev g++ git make openssl-dev \
    && update-ca-certificates
WORKDIR /app/kf.web_ui
COPY kf.sdk/CMakeLists.txt /app/kf.sdk/
COPY kf.sdk/cmake /app/kf.sdk/cmake
COPY kf.sdk/include /app/kf.sdk/include
COPY kf.sdk/src /app/kf.sdk/src
COPY kf.sdk/tests /app/kf.sdk/tests
COPY kf.sdk/docs /app/kf.sdk/docs
COPY kf.web_ui/scripts/package-sdk.sh scripts/
RUN KF_SDK_PLATFORM_SUFFIX=-musl sh scripts/package-sdk.sh -DKF_SDK_BUILD_TESTS=OFF

FROM oven/bun:1-alpine AS build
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
