#!/usr/bin/env bash
# Builds the Revit connector for Revit 2025 and 2026 (Release) and zips it with the per-user installer
# (spec 06 §13). Runs on macOS, Linux or Windows (Git Bash). Output: artifacts/CostLive-Connector-<version>.zip
#   tools/package-connector.sh
# The DLLs are not code-signed yet; see docs/deploy-azure.md "Connector releases".
set -euo pipefail
repo="$(cd "$(dirname "$0")/.." && pwd)"
project="$repo/src/CostLive.Connector.Revit/CostLive.Connector.Revit.csproj"
version="$(sed -nE 's/.*ConnectorVersion = "([^"]+)".*/\1/p' "$repo/src/CostLive.Connector.Revit/App.cs")"
[[ -n "$version" ]] || { echo "Could not read ConnectorVersion from App.cs" >&2; exit 1; }

name="CostLive-Connector-$version"
stage="$repo/artifacts/package/$name"
zip="$repo/artifacts/$name.zip"
rm -rf "$stage" "$zip"
mkdir -p "$stage"

for rv in 2025 2026; do
  echo "Building connector $version for Revit $rv..."
  # Each Revit version restores its own Revit API package version, so build them one after the other.
  dotnet build "$project" -c Release -p:RevitVersion="$rv" -o "$stage/$rv" --nologo -v q
  # Revit provides its own API DLLs; never ship them.
  rm -f "$stage/$rv"/RevitAPI*.dll "$stage/$rv"/*.pdb "$stage/$rv"/*.xml
done

cp "$repo/src/CostLive.Connector.Revit/CostLive.addin" "$stage/"
cp "$repo/installer/Install-CostLive.ps1" "$repo/installer/Uninstall-CostLive.ps1" "$stage/"
echo "$version" > "$stage/VERSION"
cat > "$stage/README.txt" <<EOF
CostLive connector $version for Revit 2025 and 2026

Install (no admin rights needed; close Revit first):
  1. Right-click the zip > Properties > Unblock (if shown), then extract it.
  2. In the extracted folder run:
       powershell -ExecutionPolicy Bypass -File .\\Install-CostLive.ps1 -ServerUrl https://<your CostLive address>
  3. Start Revit and open the CostLive tab.

Uninstall:
       powershell -ExecutionPolicy Bypass -File .\\Uninstall-CostLive.ps1
EOF

(cd "$repo/artifacts/package" && zip -qr "$zip" "$name")
echo "Packaged $zip"
