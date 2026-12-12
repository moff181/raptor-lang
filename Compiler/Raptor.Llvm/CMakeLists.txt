# Builds the Raptor LLVM C layer as a shared library for non-Windows platforms
# (libRaptor.Llvm.so on Linux). Windows builds use Raptor.CLayer.vcxproj instead.
#
#   cmake -S Compiler/Raptor.Llvm -B Compiler/Raptor.Llvm/build -DCMAKE_BUILD_TYPE=Release
#   cmake --build Compiler/Raptor.Llvm/build
#
# LLVM 18 development files are required (e.g. `apt install llvm-18-dev`). If CMake cannot find
# them, pass -DLLVM_DIR=/usr/lib/llvm-18/lib/cmake/llvm (or wherever LLVMConfig.cmake lives).
cmake_minimum_required(VERSION 3.16)

project(RaptorLlvm LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

if(NOT CMAKE_BUILD_TYPE AND NOT CMAKE_CONFIGURATION_TYPES)
    set(CMAKE_BUILD_TYPE Release)
endif()

# Link against the static LLVM component libraries, producing a self-contained library with no
# runtime dependency on libLLVM. Off by default, as it makes the library considerably larger.
option(RAPTOR_STATIC_LLVM "Statically link LLVM into the Raptor C layer" ON)

# The system LLVM headers are used rather than the vendored ones next to this file, as those were
# generated for the Windows build and must match the LLVM library being linked against.
find_package(LLVM REQUIRED CONFIG
    HINTS /usr/lib/llvm-18/lib/cmake/llvm /usr/local/opt/llvm@18/lib/cmake/llvm)

message(STATUS "Using LLVM ${LLVM_PACKAGE_VERSION} from ${LLVM_DIR}")

if(NOT LLVM_VERSION_MAJOR EQUAL 18)
    message(FATAL_ERROR "LLVM 18 is required, but LLVM ${LLVM_PACKAGE_VERSION} was found. Set LLVM_DIR to an LLVM 18 install.")
endif()

add_library(Raptor.Llvm SHARED RaptorCLayer.cpp)

target_include_directories(Raptor.Llvm SYSTEM PRIVATE ${LLVM_INCLUDE_DIRS})
separate_arguments(RAPTOR_LLVM_DEFINITIONS NATIVE_COMMAND "${LLVM_DEFINITIONS}")
target_compile_definitions(Raptor.Llvm PRIVATE ${RAPTOR_LLVM_DEFINITIONS})

if(NOT LLVM_ENABLE_RTTI)
    target_compile_options(Raptor.Llvm PRIVATE -fno-rtti)
endif()

# Only the functions marked RAPTOR_C_LAYER_API are exported.
set_target_properties(Raptor.Llvm PROPERTIES
    CXX_VISIBILITY_PRESET hidden
    VISIBILITY_INLINES_HIDDEN ON)

if(RAPTOR_STATIC_LLVM OR NOT LLVM_LINK_LLVM_DYLIB)
    # Some distributions' (e.g. Ubuntu's) LLVM packages reference this target from LLVMSupport without defining it
    if(LLVM_ENABLE_ZSTD AND NOT TARGET zstd::libzstd_shared)
        find_library(RAPTOR_ZSTD_LIBRARY NAMES zstd libzstd.so.1 REQUIRED)
        add_library(zstd::libzstd_shared UNKNOWN IMPORTED)
        set_target_properties(zstd::libzstd_shared PROPERTIES IMPORTED_LOCATION ${RAPTOR_ZSTD_LIBRARY})
    endif()

    llvm_map_components_to_libnames(RAPTOR_LLVM_LIBS
        ${LLVM_TARGETS_TO_BUILD}
        core
        executionengine
        mcjit
        orcjit
        jitlink
        bitreader
        bitwriter
        object
        passes
        support
        target
        targetparser)
else()
    set(RAPTOR_LLVM_LIBS LLVM)
endif()

target_link_libraries(Raptor.Llvm PRIVATE ${RAPTOR_LLVM_LIBS})

if(NOT APPLE)
    # Don't depend on the system's libstdc++/libgcc versions, and keep the statically linked
    # LLVM symbols private to the library
    target_link_options(Raptor.Llvm PRIVATE -static-libstdc++ -static-libgcc -Wl,--exclude-libs,ALL)

    # Fail at build time rather than load time if anything is left unresolved
    target_link_options(Raptor.Llvm PRIVATE -Wl,--no-undefined)
endif()

# Copy the built library next to the C# compiler sources, where the other native dependencies live,
# so that it is copied into the compiler's output directory on build.
add_custom_command(TARGET Raptor.Llvm POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy $<TARGET_FILE:Raptor.Llvm> ${CMAKE_CURRENT_SOURCE_DIR}/../Raptor.Compilation/
    COMMENT "Copying $<TARGET_FILE_NAME:Raptor.Llvm> to Raptor.Compilation")
