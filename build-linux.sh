#!/usr/bin/env bash
# Builds the Raptor compiler and its libraries on Linux.
#
# On Windows the native dependencies and compiled Raptor libraries are committed, but on Linux they're built here:
#   1. The LLVM C layer (libRaptor.Llvm.so), with CMake
#   2. The compiler itself, with dotnet
#   3. The internals library (internals.a) and standard library (Raptor.a), with the compiler from step 2
#   4. The C library used by the tests (TestCLibrary.a)
#
# Requirements: the .NET 11 SDK, CMake, a C/C++ compiler, ar and the LLVM 18 development files.
# For example, on Ubuntu/Debian: apt install cmake clang llvm-18-dev
#
# Usage: ./build-linux.sh [Debug|Release]   (defaults to Debug, which is what the compile scripts and tests use)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CONFIGURATION="${1:-Debug}"

CXX="${CXX:-c++}"
AR="${AR:-ar}"

step() {
    echo
    echo "==> $*"
}

step "Building the LLVM C layer"
cmake -S "$ROOT/Compiler/Raptor.Llvm" -B "$ROOT/Compiler/Raptor.Llvm/build" -DCMAKE_BUILD_TYPE=Release ${RAPTOR_CMAKE_ARGS:-}
cmake --build "$ROOT/Compiler/Raptor.Llvm/build" --parallel

build_compiler() {
    dotnet build "$ROOT/Compiler/Raptor.Console/Raptor.Console.csproj" -c "$CONFIGURATION" --nologo -v quiet
}

step "Building the compiler"
build_compiler

export RAPTOR_COMPILER="$ROOT/Compiler/Raptor.Console/bin/$CONFIGURATION/net11.0/Raptor.Console"

# The manifests describe the libraries' contents rather than any platform specific details, so the committed ones are
# kept. Use the compile.sh scripts directly to update them after changing the libraries.
step "Building the internals library"
"$ROOT/Internals/compile.sh" --library-only
build_compiler

step "Building the standard library"
"$ROOT/StandardLibrary/compile.sh" --library-only
build_compiler

step "Building the test C library"
TEST_C_LIBRARY_OBJ="$(mktemp --suffix=.o)"
trap 'rm -f "$TEST_C_LIBRARY_OBJ"' EXIT
"$CXX" -c -O2 -fPIC "$ROOT/Compiler/TestCLibrary/TestCLibrary.cpp" -o "$TEST_C_LIBRARY_OBJ"
rm -f "$ROOT/Compiler/Raptor.Tests/TestCLibrary.a"
"$AR" rcs "$ROOT/Compiler/Raptor.Tests/TestCLibrary.a" "$TEST_C_LIBRARY_OBJ"

step "Done"
echo "The compiler is at $RAPTOR_COMPILER"
echo "Run the tests with: dotnet test $ROOT/Compiler/Raptor.Tests/Raptor.Tests.csproj"
