#!/usr/bin/env bash
# Builds the Angular client and drops it into the API's wwwroot, so `dotnet run` serves the whole app
# from one origin (no CORS, no proxy, one URL to open).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root/frontend"
npm run build
rm -rf "$root/src/TripWarRoom.Api/wwwroot"
mkdir -p "$root/src/TripWarRoom.Api/wwwroot"
cp -r dist/frontend/browser/. "$root/src/TripWarRoom.Api/wwwroot/"
echo "client published to src/TripWarRoom.Api/wwwroot"
