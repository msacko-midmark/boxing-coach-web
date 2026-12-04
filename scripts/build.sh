#!/usr/bin/env bash
set -Eeuo pipefail
trap 'printf "ERROR: Build failed at line %s (exit %s).\n" "$LINENO" "$?" >&2' ERR

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd -- "$repo_root"

if ! command -v dotnet >/dev/null 2>&1; then
    printf 'ERROR: Install the .NET 10 SDK before building.\n' >&2
    exit 1
fi

printf 'Restoring repository tools and NuGet dependencies...\n'
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet restore BoxingCoach.Web.slnx

printf 'Building the Blazor app and test project in Release mode...\n'
dotnet build BoxingCoach.Web.slnx --configuration Release --no-restore

printf 'Running the existing MSTest suite...\n'
dotnet test BoxingCoach.Web.Tests/BoxingCoach.Web.Tests.csproj --configuration Release --no-build --no-restore

printf 'Publishing the production app...\n'
dotnet publish BoxingCoach.Web/BoxingCoach.Web.csproj --configuration Release --no-build --no-restore
printf 'Build, tests, and publish completed. Output: BoxingCoach.Web/bin/Release/net10.0/publish\n'
