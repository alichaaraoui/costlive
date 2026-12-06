#!/usr/bin/env bash
# Builds the Rhino 8 plug-in and packs it as a Yak package (spec 11 §1). Usage:
#   tools/package-rhino.sh            → artifacts/rhino/costlive-<version>-rh8-any.yak
#   tools/package-rhino.sh --install  → also unpacks it into Rhino 8's package folder (macOS), as `yak install` would
# Close Rhino before --install: it loads packages at startup.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/artifacts/rhino"
stage="$out/stage"
yak="/Applications/Rhino 8.app/Contents/Resources/bin/yak"
[[ -x "$yak" ]] || yak="$(command -v yak || true)"
[[ -n "$yak" ]] || { echo "yak not found (it ships with Rhino 8)"; exit 1; }

dotnet build "$root/src/CostLive.Connector.Rhino/CostLive.Connector.Rhino.csproj" -c Release -o "$stage" --nologo -v quiet
cp "$root/tools/rhino/manifest.yml" "$stage/"
cp "$root/src/CostLive.Connector.Rhino/Resources/CostLive.ico" "$stage/icon.ico" 2>/dev/null || true
find "$stage" -name '*.pdb' -delete

(cd "$stage" && "$yak" build --platform any)
mv -f "$stage"/*.yak "$out/"
package="$(ls -t "$out"/*.yak | head -1)"
echo "Built $package"

if [[ "${1:-}" == "--install" ]]; then
  version="$(awk '/^version:/ {print $2}' "$root/tools/rhino/manifest.yml")"
  target="$HOME/Library/Application Support/McNeel/Rhinoceros/packages/8.0/CostLive"
  mkdir -p "$target/$version"
  unzip -oq "$package" -d "$target/$version"
  echo "$version" > "$target/manifest.txt"
  echo "Installed into $target/$version (restart Rhino 8)"
fi
