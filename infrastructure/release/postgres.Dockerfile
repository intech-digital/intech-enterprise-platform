FROM postgres:17.12-alpine@sha256:af0fdbc877fc571fd90e131fc083cd84b6ab35e2123a34192592c016cffb8428
# Keep the existing PostgreSQL major/minor and patch BusyBox on its Alpine branch.
RUN apk add --no-cache --repositories-file /dev/null \
    --repository https://dl-2.alpinelinux.org/alpine/v3.25/main \
    busybox=1.38.0-r13 busybox-binsh=1.38.0-r13 ssl_client=1.38.0-r13
# The root-only gosu helper is unnecessary when the database starts directly as postgres.
RUN rm /usr/local/bin/gosu
USER 70:70
