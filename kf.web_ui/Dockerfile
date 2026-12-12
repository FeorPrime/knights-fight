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
COPY kf.sdk/CMakeLists.txt kf.sdk/
COPY kf.sdk/cmake kf.sdk/cmake
COPY kf.sdk/include kf.sdk/include
COPY kf.sdk/src kf.sdk/src
COPY kf.sdk/tests kf.sdk/tests
COPY kf.sdk/wrappers kf.sdk/wrappers
COPY kf.sdk/docs/*.md kf.sdk/docs/kf-sdk-usage-guide*.pptx kf.sdk/docs/kf-game-rules*.pptx kf.sdk/docs/
COPY kf.web_ui/scripts/package-sdk.sh kf.web_ui/scripts/package-sdk.sh
RUN sh kf.web_ui/scripts/package-sdk.sh

FROM quay.io/rockylinux/rockylinux:9-minimal AS build
RUN microdnf install -y bash ca-certificates curl unzip \
    && microdnf clean all \
    && curl -fsSL https://bun.sh/install | bash
ENV PATH="/root/.bun/bin:${PATH}"
WORKDIR /app/kf.web_ui
COPY kf.web_ui/package.json kf.web_ui/bun.lock ./
RUN bun install --frozen-lockfile
COPY kf.web_ui/ ./
COPY --from=sdk /package/kf.web_ui/public/sdk ./public/sdk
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
