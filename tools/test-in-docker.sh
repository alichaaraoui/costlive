#!/usr/bin/env bash
# Runs `dotnet test` inside the official .NET 10 SDK image on a scratch copy of the repo.
# Needed on machines whose local ASP.NET Core runtime is broken (see CLAUDE.md toolchain note).
# Testcontainers starts Postgres through the mounted Docker socket.
#   tools/test-in-docker.sh                       # whole solution
#   tools/test-in-docker.sh tests/CostLive.Api.Tests
set -euo pipefail
repo="$(cd "$(dirname "$0")/.." && pwd)"
target="${1:-CostLive.sln}"

docker run --rm \
  -v "$repo":/src:ro \
  -v /var/run/docker.sock:/var/run/docker.sock \
  -v costlive-nuget:/root/.nuget/packages \
  -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
  -e TESTCONTAINERS_RYUK_DISABLED=true \
  mcr.microsoft.com/dotnet/sdk:10.0 sh -c "
    set -e
    mkdir /work && cd /src
    tar --exclude=./web --exclude='*/bin' --exclude='*/obj' --exclude=./.git -cf - . | tar -xf - -C /work
    cd /work
    dotnet test '$target' --nologo -v q
  "
