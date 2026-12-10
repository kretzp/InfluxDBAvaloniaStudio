#!/usr/bin/env bash
set -euo pipefail
# Run inside an SDK container with /source read-only and /reports writable.
mkdir -p /work
# Avoid reusing Windows build outputs or changing the source checkout.
tar -C /source --exclude=.git --exclude=bin --exclude=obj --exclude=artifacts --exclude=plan -cf - . | tar -C /work -xf -
cd /work
if [ -d /nuget-cache ]; then
    dotnet restore --locked-mode -p:RestoreFallbackFolders=/nuget-cache
else
    dotnet restore --locked-mode
fi
dotnet test --no-restore --configuration Release --logger trx --results-directory /reports -warnaserror
