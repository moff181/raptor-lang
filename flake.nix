{
  description = "Raptor NixOS dev environment";

  inputs = {
    nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";
  };

  outputs = { self, nixpkgs }:
    let
      supportedSystems = [
        "x86_64-linux"
        "aarch64-linux"
        "x86_64-darwin"
        "aarch64-darwin"
      ];
      forAllSystems = nixpkgs.lib.genAttrs supportedSystems;
    in
    {
      devShells = forAllSystems (system:
        let
          pkgs = nixpkgs.legacyPackages.${system};
        in
        {
          default = pkgs.mkShell {
            # pkgs.mkShell automatically provides gcc, g++, and binutils
            packages = with pkgs; [
              cmake
              ninja
              pkg-config
              dotnet-sdk_11

              # LLVM 18 headers, libraries, llvm-config, and CMake config files
              llvmPackages_18.llvm
              llvmPackages_18.llvm.dev
              llvmPackages_18.libllvm

              # Common LLVM compression/terminfo dependencies needed when linking LLVM
              zlib
              zstd
              ncurses
              libxml2
            ];

            # Ensures the dotnet CLI finds the SDK inside the Nix store
            DOTNET_ROOT = "${pkgs.dotnet-sdk_11}/share/dotnet";
          };
        });
    };
}
