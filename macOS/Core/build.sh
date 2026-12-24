#!/bin/bash
# Builds the core library in Rust and writes its Swift side for the package in this folder. "make core" and "make app" call this.
#
# usage: build.sh debug|release
#   debug    for this computer only, quick to build
#   release  for Apple silicon and Intel
# The app is linked with the one that was built last. On Linux it is always the shared library for the tests of the package.
#
# Files that would stay the same aren't written, so that Swift has nothing to do either.
set -euo pipefail

configuration=${1:-debug}
package=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
root=$(cd "$package/../.." && pwd)
products=$root/build/core
cargo=${CARGO:-cargo}

command -v "$cargo" > /dev/null || { echo "Rust is missing. Install it from https://rustup.rs, or run this in \"nix develop\"." >&2; exit 1; }
# Cargo finds its settings only from inside this folder.
cd "$root/Core"

# replace <new file> <file>
replace() {
  if cmp -s "$1" "$2"; then return; fi
  mkdir -p "$(dirname "$2")"
  cp "$1" "$2.new"
  mv "$2.new" "$2"
}

# build <kind of library> <options of cargo>
build() { "$cargo" rustc --quiet --locked --package ielts-core --lib --crate-type "$1" "${@:2}"; }

if [[ $(uname) == Linux ]]; then
  profile=dev
  build cdylib
  library=$products/libielts_core.so
  replace "$root/build/cargo/debug/libielts_core.so" "$library"
else
  profile=app
  library=$products/libielts_core.a
  if [[ $configuration == debug ]]; then
    build staticlib --profile app
    replace "$root/build/cargo/app/libielts_core.a" "$library"
  else
    # The messages of a crash name the files of the crates. Without this they would also name the user who has built the app.
    crates=${CARGO_HOME:-$HOME/.cargo}/registry/src
    parts=()
    for target in aarch64-apple-darwin x86_64-apple-darwin; do
      if command -v rustup > /dev/null; then rustup --quiet target add "$target"; fi
      CARGO_ENCODED_RUSTFLAGS="--remap-path-prefix=$crates=crates" build staticlib --release --target "$target"
      parts+=("$root/build/cargo/$target/release/libielts_core.a")
    done
    universal=$products/universal/libielts_core.a
    if [[ ! $universal -nt ${parts[0]} || ! $universal -nt ${parts[1]} ]]; then
      mkdir -p "$products/universal"
      lipo -create "${parts[@]}" -output "$universal.new"
      mv "$universal.new" "$universal"
    fi
    replace "$universal" "$library"
  fi
fi

# The generator reads the interface from the library.
swift=$package/Sources/IELTSCoreBindings/Generated/IELTSCore.swift
if [[ ! -f $swift || ! -f $products/IELTSCoreFFI.h || ! $products/bindings/IELTSCoreFFI.h -nt $library ]]; then
  "$cargo" run --quiet --locked --profile $profile --package bindgen --no-default-features --bin bindgen-swift -- --swift-sources --headers "$library" "$products/bindings"
  replace "$products/bindings/IELTSCore.swift" "$swift"
  replace "$products/bindings/IELTSCoreFFI.h" "$products/IELTSCoreFFI.h"
fi

# SwiftPM doesn't notice a new static library. With this file the tests of the package change too, so they are linked again.
stamp=$products/bindings/Library.swift
if [[ ! -f $stamp || ! $stamp -nt $library ]]; then
  echo "let libraryChecksum = \"$(cksum < "$library")\"" > "$stamp"
  replace "$stamp" "$package/Tests/IELTSCoreTests/Generated/Library.swift"
fi
