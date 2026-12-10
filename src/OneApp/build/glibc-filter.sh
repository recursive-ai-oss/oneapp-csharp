#!/bin/sh
# Writes the part of a glibc compatibility file (glibc-x64.s, glibc-arm64.s) that the machine's libm needs.
#
# A stub binds a function to its oldest symbol version, which only differs from the default on a libm whose newest release gave the function a
# new default version. On a libm where the oldest version is still the default, the stub would be a definition of the very name it imports, the
# linker would bind the import to the stub itself, and the function would jump to itself forever. So a stub is kept only when libm lists its
# version without the double @ (a non-default version). When libm cannot be read, no stub is kept: the program then needs the building machine's
# glibc, which is the lesser problem.
#
# usage: glibc-filter.sh <in.s> <out.s> <sysroot or empty>
in=$1
out=$2
sysroot=$3

libm=
if [ -n "$sysroot" ]; then
  libm=$(find "$sysroot" -name 'libm.so.6' 2>/dev/null | head -n 1)
else
  for cc in "${CC:-}" clang gcc cc; do
    [ -n "$cc" ] || continue
    p=$("$cc" -print-file-name=libm.so.6 2>/dev/null) || continue
    if [ -f "$p" ]; then libm=$p; break; fi
  done
fi

syms=
if [ -n "$libm" ]; then
  syms=$(nm -D --with-symbol-versions "$libm" 2>/dev/null | awk 'NF >= 2 { s = $NF; if (index(s, "@@") == 0 && index(s, "@") > 0) print s }')
fi

if [ -z "$syms" ]; then
  echo "OneApp: could not read libm's symbol versions; the program will need the building machine's glibc." >&2
fi

printf '%s\n' "$syms" > "$out.versions"
awk '
  FNR == NR { have[$0] = 1; next }
  function flush() {
    if (inblock && keep) printf "%s", block
    block = ""; keep = 0
  }
  /^\t\.section \.text\.oneapp_glibc\./ { flush(); inblock = 1 }
  /^\t\.section \.note\.GNU-stack/ { flush(); inblock = 0 }
  {
    if (!inblock) { print; next }
    block = block $0 "\n"
    if ($1 == ".symver") { split($2, p, ","); if (p[2] in have) keep = 1 }
  }
  END { flush() }
' "$out.versions" "$in" > "$out"
rm -f "$out.versions"
