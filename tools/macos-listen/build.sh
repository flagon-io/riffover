#!/bin/sh
# Builds riffover-listen (main.swift) as a universal binary for macOS 13 or later: build.sh <output path>.
# Run on a Mac with the Xcode command line tools; CI and the dev build run it on macos-latest.
set -eu
out=${1:?usage: build.sh <output path>}
dir=$(cd "$(dirname "$0")" && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
for arch in arm64 x86_64; do
  xcrun swiftc -O -swift-version 5 -target "$arch-apple-macos13" -o "$tmp/riffover-listen-$arch" "$dir/main.swift"
done
lipo -create -output "$out" "$tmp/riffover-listen-arm64" "$tmp/riffover-listen-x86_64"
lipo -archs "$out"
