#!/usr/bin/env bash
set -euo pipefail
# Only run in a disposable container/session with synthetic test credentials.
mkdir -p "$HOME/.local/share/keyrings"
chmod 700 "$HOME/.local/share/keyrings"
keyring_test_password=$(cat /proc/sys/kernel/random/uuid)
printf '%s' "$keyring_test_password" | gnome-keyring-daemon --unlock --components=secrets > /tmp/influx-keyring-environment
while IFS="=" read -r name value; do
    if [ "$name" = GNOME_KEYRING_CONTROL ]; then export GNOME_KEYRING_CONTROL="$value"; fi
done < /tmp/influx-keyring-environment
export INFLUX_TEST_KEYRING_PASSWORD="$keyring_test_password"
unset keyring_test_password
export INFLUX_TEST_SECRET_SERVICE=1
exec bash /source/tools/test-linux.sh
