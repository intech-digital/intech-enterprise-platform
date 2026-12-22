#!/usr/bin/env sh
set -eu
case "$1" in
  *Username*github.com*) printf '%s\n' x-access-token ;;
  *Password*github.com*) printf '%s\n' "$INTECH_DELIVERY_TOKEN" ;;
  *) exit 1 ;;
esac
