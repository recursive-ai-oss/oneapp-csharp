#!/bin/sh
# Checks a NativeAOT app published for linux-x64 against the glibc compatibility stubs (src/OneApp/build/glibc-x64.s).
#
# A stub that stays in the program defines a libm function name of its own. When the stub is there but the program does not import that function
# from libm, the linker bound the import to the stub, which jumps to itself. So every libm name a stub defines must also be an import.
#
# usage: aot-libm-check.sh <published dir> <app name>      (needs <dir>/<app> and its <app>.dbg symbols; nm and readelf)
# sort and comm must agree on one collation order whatever the caller's locale is.
export LC_ALL=C
dir=$1
app=$2
stubs=$(dirname "$0")/../src/OneApp/build/glibc-x64.s

names=$(sed -n 's/^\t\.symver [A-Za-z0-9_]*,\([A-Za-z0-9_]*\)@.*/\1/p' "$stubs" | sort -u)
defined=$(nm "$dir/$app.dbg" 2>/dev/null | awk '$2 ~ /^[TtWw]$/ { print $3 }' | sort -u)
imported=$(readelf --dyn-syms -W "$dir/$app" | awk '$7 == "UND" { s = $8; sub(/@.*/, "", s); print s }' | sort -u)

tmp=$(mktemp -d) || exit 2
printf '%s\n' "$names" > "$tmp/names"
printf '%s\n' "$defined" > "$tmp/defined"
printf '%s\n' "$imported" > "$tmp/imported"
# names a stub defines (names and defined, both sorted) that are not imports
bad=$(comm -12 "$tmp/names" "$tmp/defined" | comm -23 - "$tmp/imported")
rm -rf -- "$tmp"

if [ -n "$bad" ]; then
  echo "libm imports bound to a stub inside the app (they would loop): $(echo $bad)" >&2
  exit 1
fi
echo "ok: no libm import is bound to a stub inside $app"
