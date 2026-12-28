#!/bin/sh
set -eu
umask 077
# Never initialize a second profile in Flatpak's private XDG_DATA_HOME.
data="$HOME/.local/share"
profile="$data/LocalGPT"
if [ "${FLATPAK_ID:-}" != "io.github.Michi0403.LocalGPT" ] ||
   [ "${HOST_XDG_DATA_HOME:-$data}" != "$data" ] ||
   [ ! -O "$profile" ] || [ ! -w "$profile" ] || [ -L "$profile" ] ||
   ! mountpoint -q "$profile"; then
    echo "LocalGPT needs its own writable host folder at $profile. Check Flatpak permissions and the host XDG data directory." >&2
    exit 73
fi
export XDG_DATA_HOME="$data"
cd /app/lib/localgpt
exec ./LocalGPT "$@"
