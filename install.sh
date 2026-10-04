#!/usr/bin/env bash
# Builds usagit and installs (or updates) it as a global dotnet tool, so `usagit` works from anywhere.
# The version comes from the git tags (MinVer): on the v1.0.0 tag it's 1.0.0, between tags e.g. 1.0.1-alpha.0.3.
set -euo pipefail
cd "$(dirname "$0")"

rm -rf nupkg
dotnet pack src -c Release -o nupkg --nologo -v quiet

# update installs it when it isn't there yet; --prerelease also accepts builds between tags (…-alpha.0.3)
dotnet tool update --global usagit --add-source ./nupkg --prerelease --no-cache

echo
echo "installed: $(usagit --version)"
for tool in git-graph delta chafa; do
  command -v "$tool" >/dev/null || echo "note: usagit uses '$tool', which isn't installed"
done
