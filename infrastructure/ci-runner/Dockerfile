FROM ubuntu:24.04@sha256:541f4bc68ba6724c7bbf055e3f8e9fd1be134f690a5521a22e7904249ed82f09
RUN apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    qemu-system-x86=1:8.2.2+ds-0ubuntu1.20 qemu-utils=1:8.2.2+ds-0ubuntu1.20 \
    cloud-image-utils=0.33-1 iptables=1.8.10-3ubuntu2 openssh-client=1:9.6p1-3ubuntu13.20 \
    ca-certificates=20261130ubuntu0.24.04.1 curl=8.5.0-2ubuntu10.17 gnupg=2.4.4-2ubuntu17.7 \
    ubuntu-cloudimage-keyring=2023.11.28.1 util-linux=2.39.3-9ubuntu6.7 \
    && rm -rf /var/lib/apt/lists/*
COPY boot.sh /usr/local/bin/intech-ci-boot
RUN chmod 0755 /usr/local/bin/intech-ci-boot
ENTRYPOINT ["/usr/local/bin/intech-ci-boot"]
