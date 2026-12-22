#!/usr/bin/env bash
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive
apt-get install -y --no-install-recommends \
  docker.io=29.1.3-0ubuntu3~24.04.2 docker-buildx=0.30.1-0ubuntu1~24.04.1 docker-compose-v2=2.40.3+ds1-0ubuntu1~24.04.1 \
  gh=2.45.0-1ubuntu0.3 git=1:2.43.0-1ubuntu7.5 curl=8.5.0-2ubuntu10.17 unzip=6.0-28ubuntu4.1 \
  xz-utils=5.6.1+really5.4.5-1ubuntu0.4 python3=3.12.3-0ubuntu2.1 python3-venv=3.12.3-0ubuntu2.1 \
  jq=1.7.1-3ubuntu0.24.04.4 libicu74=74.2-1ubuntu3.3 libssl3t64=3.0.13-0ubuntu3.18 \
  libkrb5-3=1.20.1-6ubuntu2.13 liblttng-ust1t64=2.13.7-1.1ubuntu2 zlib1g=1:1.3.dfsg-3.1ubuntu2.3 \
  ca-certificates=20261130ubuntu0.24.04.1 openssl=3.0.13-0ubuntu3.18 libatomic1=14.2.0-4ubuntu2~24.04.2
systemctl enable --now docker
id ci-runner >/dev/null 2>&1 || useradd --create-home --shell /bin/bash ci-runner
usermod -aG docker ci-runner
printf 'ci-runner ALL=(ALL) NOPASSWD:ALL\n' >/etc/sudoers.d/intech-ci-runner
chmod 0440 /etc/sudoers.d/intech-ci-runner
visudo -cf /etc/sudoers.d/intech-ci-runner
install -d -m 0700 -o ci-runner -g ci-runner /opt/actions-runner /var/lib/intech-ci-handoff /home/ci-runner/dotnet
cd /opt/actions-runner
if [ ! -x run.sh ]; then
  curl -fsSL --retry 2 --max-time 240 https://github.com/actions/runner/releases/download/v2.339.1/actions-runner-linux-x64-2.339.1.tar.gz -o runner.tar.gz
  echo '54f810059f43463d2caf9d57fec2fc04fab8f57fd207c6d77be57ff7f07ba11f  runner.tar.gz' | sha256sum -c
  tar -xzf runner.tar.gz
  rm runner.tar.gz
fi
chown -R ci-runner:ci-runner /opt/actions-runner
runuser -u ci-runner -- docker version --format '{{.Server.Version}}'
runuser -u ci-runner -- docker compose version
runuser -u ci-runner -- docker buildx version
