#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DIST="$ROOT/dist"
mkdir -p "$DIST"
for browser in chrome firefox; do
  OUT="$DIST/$browser"
  rm -rf "$OUT"
  mkdir -p "$OUT"
  cp -R "$ROOT/shared/." "$OUT/"
  cp "$ROOT/manifests/$browser.json" "$OUT/manifest.json"
  (cd "$DIST" && zip -qr "$browser.zip" "$browser")
  echo "Pacote pronto: $OUT e $DIST/$browser.zip"
done
