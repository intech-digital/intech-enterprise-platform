FROM redis:7.4.12-alpine@sha256:7f7d30b7fdd09467bac58198a1f166dd69789d348d4fe859cccb20e0cf287fbe
RUN apk add --no-cache --repositories-file /dev/null \
    --repository https://dl-2.alpinelinux.org/alpine/v3.22/main \
    busybox=1.37.0-r24 busybox-binsh=1.37.0-r24 ssl_client=1.37.0-r24 libcrypto3=3.5.10-r0 libssl3=3.5.10-r0 zlib=1.4-r0
USER 999:1000
