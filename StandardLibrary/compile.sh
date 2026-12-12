#!/usr/bin/env bash
# Linux equivalent of compile.bat: builds the standard library and copies it next to the compiler.
#
# Pass --library-only to skip copying Raptor.raptormanifest, which is the same on every platform and committed.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")"

COMPILER="${RAPTOR_COMPILER:-../Compiler/Raptor.Console/bin/Debug/net11.0/Raptor.Console}"

"$COMPILER" /meta Meta.raptor -noStandardLibrary

cp bin/Raptor.a ../Compiler/Raptor.Compilation/Raptor.a
if [[ "${1:-}" != "--library-only" ]]; then
    cp bin/Raptor.raptormanifest ../Compiler/Raptor.Compilation/Raptor.raptormanifest
fi
