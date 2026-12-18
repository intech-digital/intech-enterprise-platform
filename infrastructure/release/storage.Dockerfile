FROM rustfs/rustfs:1.0.7@sha256:d56a18b722567850f35bb11f9767d145809e5a98548d4fd3b20fd77318db8774
USER 0:0
RUN apk add --no-cache --repositories-file /dev/null \
    --repository https://dl-2.alpinelinux.org/alpine/v3.24/main \
    busybox=1.37.0-r35 busybox-binsh=1.37.0-r35 ssl_client=1.37.0-r35 libcrypto3=3.5.10-r0 libssl3=3.5.10-r0 zlib=1.4-r0
USER 10001:10001
