{
  description = "Development environment of IELTS Expert";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixpkgs-unstable";

  outputs =
    { nixpkgs, ... }:
    let
      inherit (nixpkgs) lib;
      systems = [
        "aarch64-darwin"
        "aarch64-linux"
        "x86_64-linux"
      ];
    in
    {
      devShells = lib.genAttrs systems (
        system:
        let
          pkgs = nixpkgs.legacyPackages.${system};
        in
        {
          # No compiler from Nix: the app needs the SDK and the macros of Xcode, whose license doesn't allow Nix to provide it.
          default = pkgs.mkShellNoCC {
            packages = [
              # For the Windows app. Its core library and tests also run on Linux and macOS.
              pkgs.dotnetCorePackages.sdk_10_0-bin
              pkgs.gh
              pkgs.gnumake
              pkgs.python3
            ]
            # For the core library that both apps use. The Mac app is for two processors, and only rustup has the standard library of the other one.
            ++ (
              if pkgs.stdenv.hostPlatform.isDarwin then
                [ pkgs.rustup ]
              else
                [
                  pkgs.cargo
                  pkgs.clippy
                  pkgs.rustc
                  pkgs.rustfmt
                ]
            );

            shellHook = lib.optionalString pkgs.stdenv.hostPlatform.isDarwin ''
              # Downloaded when it is needed for the first time.
              export RUSTUP_TOOLCHAIN=''${RUSTUP_TOOLCHAIN:-stable}
              # Nix points these to its own SDK, which breaks xcodebuild and swift.
              unset DEVELOPER_DIR SDKROOT MACOSX_DEPLOYMENT_TARGET
              if ! /usr/bin/xcodebuild -version > /dev/null 2>&1; then
                # The command line tools are selected; use an installed Xcode without changing the system.
                for xcode in /Applications/Xcode*.app; do
                  if [ -d "$xcode/Contents/Developer" ]; then export DEVELOPER_DIR="$xcode/Contents/Developer"; fi
                done
              fi
              if ! /usr/bin/xcodebuild -version > /dev/null 2>&1; then
                echo "Xcode is missing. Without it only make pack, make sample and packaging a finished app with APP=<path> work." >&2
                echo "Install Xcode from the App Store and start this shell again." >&2
              elif ! /usr/bin/xcodebuild -checkFirstLaunchStatus > /dev/null 2>&1; then
                echo "Xcode isn't set up yet. Read and accept its license with: sudo xcodebuild -license" >&2
                echo "Then install its components with: sudo xcodebuild -runFirstLaunch" >&2
              fi
            '';
          };
        }
      );
    };
}
