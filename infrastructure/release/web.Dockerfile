FROM node:24.22.1-bookworm-slim@sha256:be8204d4bd327363357f532187b752ff62759c31bedf98e9e18fc08c9cbd605c AS build
WORKDIR /source
COPY src/frontend/enterprise-web/package*.json ./
RUN npm ci --ignore-scripts
COPY src/frontend/enterprise-web/ ./
RUN npm run typecheck && npm run build

FROM nginx:1.30.9-alpine@sha256:83cc137be6094da4a311e2882a048eb15d463ff06250f4c05dd611d27468bdce
RUN apk add --no-cache --repositories-file /dev/null \
    --repository https://dl-2.alpinelinux.org/alpine/v3.23/main \
    busybox=1.37.0-r34 busybox-binsh=1.37.0-r34 ssl_client=1.37.0-r34 zlib=1.4-r0
ARG VERSION=v0.1.0-rc.1
ARG REVISION=local
LABEL org.opencontainers.image.source="https://github.com/intech-digital/intech-enterprise-platform" org.opencontainers.image.version=$VERSION org.opencontainers.image.revision=$REVISION
COPY infrastructure/release/web.nginx.conf /etc/nginx/nginx.conf
COPY --from=build /source/dist/ /usr/share/nginx/html/
USER 101:101
EXPOSE 8080
STOPSIGNAL SIGQUIT
HEALTHCHECK --interval=15s --timeout=3s CMD wget -q -O /dev/null http://127.0.0.1:8080/health/live || exit 1
ENTRYPOINT ["nginx", "-g", "daemon off;"]
