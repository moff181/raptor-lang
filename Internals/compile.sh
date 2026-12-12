#!/usr/bin/env bash
# Linux equivalent of compile.bat: builds the internals library and copies it next to the compiler.
#
# Pass --library-only to skip copying internals.raptormanifest, which is the same on every platform and committed.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")"

COMPILER="${RAPTOR_COMPILER:-../Compiler/Raptor.Console/bin/Debug/net11.0/Raptor.Console}"

"$COMPILER" -outputName:internals -outputType:Lib -noInternals -noStandardLibrary -noUnsafeExtern Context.raptor String.raptor Reflection.raptor Allocators.raptor Panic.raptor Externs.raptor List.raptor CommandLine.raptor Maybe.raptor Result.raptor HashCodes.raptor Meta/Meta.raptor Meta/Analysis.raptor IO.raptor  TargetPlatform.raptor

cp bin/internals.a ../Compiler/Raptor.Compilation/internals.a
if [[ "${1:-}" != "--library-only" ]]; then
    cp bin/internals.raptormanifest ../Compiler/Raptor.Compilation/internals.raptormanifest
fi
