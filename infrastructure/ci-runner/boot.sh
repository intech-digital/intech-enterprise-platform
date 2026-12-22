#!/usr/bin/env bash
set -euo pipefail
umask 077
cd /vm

# The rules below live only in this container's network namespace.
iptables -P OUTPUT DROP
iptables -A OUTPUT -o lo -j ACCEPT
iptables -A OUTPUT -m conntrack --ctstate ESTABLISHED,RELATED -j ACCEPT
for range in 0.0.0.0/8 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 192.0.0.0/24 192.168.0.0/16 198.18.0.0/15 224.0.0.0/4 240.0.0.0/4; do
  iptables -A OUTPUT -d "$range" -j REJECT
done
iptables -A OUTPUT -p tcp -m multiport --dports 80,443 -j ACCEPT
iptables -A OUTPUT -p udp --dport 53 -j ACCEPT
iptables -A OUTPUT -p tcp --dport 53 -j ACCEPT
ip6tables -P OUTPUT DROP

if [ ! -f provisioned ]; then
  image=ubuntu-24.04-server-cloudimg-amd64.img
  origin=https://cloud-images.ubuntu.com/releases/noble/release-20261213
  curl -fsSL --retry 2 --max-time 120 "$origin/SHA256SUMS" -o SHA256SUMS
  curl -fsSL --retry 2 --max-time 120 "$origin/SHA256SUMS.gpg" -o SHA256SUMS.gpg
  gpgv --keyring /usr/share/keyrings/ubuntu-cloudimage-keyring.gpg SHA256SUMS.gpg SHA256SUMS
  curl -fsSL --retry 2 --max-time 900 "$origin/$image" -o "$image"
  echo "ce8aacfc51dca2628edf87901336f21d0443bb9961d8523e727f33d76c2c77e2 *$image" | sha256sum -c
  grep -F "ce8aacfc51dca2628edf87901336f21d0443bb9961d8523e727f33d76c2c77e2 *$image" SHA256SUMS >/dev/null
  mv "$image" runner.qcow2
  qemu-img resize runner.qcow2 38G
  ssh-keygen -q -t ed25519 -N '' -f operator
  ssh-keygen -q -t ed25519 -N '' -f guest-host
  {
    printf '#cloud-config\nssh_pwauth: false\ndisable_root: true\nssh_deletekeys: true\n'
    printf 'ssh_keys:\n  ed25519_private: |\n'
    sed 's/^/    /' guest-host
    printf '  ed25519_public: %s\nusers:\n  - name: cioperator\n    groups: [sudo]\n    shell: /bin/bash\n    sudo: "ALL=(ALL) NOPASSWD:ALL"\n    ssh_authorized_keys:\n      - %s\n' "$(cat guest-host.pub)" "$(cat operator.pub)"
  } > user-data
  printf 'instance-id: intech-ci-runner\nlocal-hostname: intech-ci-runner\n' > meta-data
  cloud-localds seed.img user-data meta-data
  printf '[127.0.0.1]:2222 %s\n' "$(cat guest-host.pub)" > known_hosts
  rm -f guest-host guest-host.pub user-data meta-data
  touch provisioned
fi
test -f runner.qcow2 && test -f seed.img && test -f known_hosts
qemu-img info --output=json runner.qcow2 | grep -F '"virtual-size": 40802189312' >/dev/null
chmod 0711 /vm
chown 1000:"$(stat -c %g /dev/kvm)" runner.qcow2 seed.img
exec setpriv --reuid=1000 --regid="$(stat -c %g /dev/kvm)" --clear-groups --bounding-set=-all --no-new-privs \
  qemu-system-x86_64 -enable-kvm -machine q35,accel=kvm -cpu host -smp 4 -m 8192 \
  -drive file=runner.qcow2,format=qcow2,if=virtio -drive file=seed.img,format=raw,if=virtio,readonly=on \
  -netdev user,id=net0,ipv6=off,hostfwd=tcp:127.0.0.1:2222-:22 -device virtio-net-pci,netdev=net0 \
  -display none -serial stdio -monitor none -no-reboot
