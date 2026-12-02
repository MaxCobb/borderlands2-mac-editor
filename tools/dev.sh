#!/bin/sh
set -eu
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
export DOTNET_CLI_HOME="$ROOT/.local/dotnet-home"
export NUGET_PACKAGES="$ROOT/.local/nuget/packages"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export AVALONIA_TELEMETRY_OPTOUT=1
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_ROOT="$ROOT/.local/dotnet"
if [ -z "${BL2_ASSET_CATALOG:-}" ]; then
    export BL2_ASSET_CATALOG="$ROOT/.local/upstream/Gibbed.Borderlands2/projects/Gibbed.Borderlands2.GameInfo/Resources/Dumps/Asset Library Manager.json"
fi
if [ -z "${BL2_ZH_NAMES:-}" ] && [ -f "$ROOT/.local/zh-CN-names.json" ]; then
    export BL2_ZH_NAMES="$ROOT/.local/zh-CN-names.json"
fi
cd "$ROOT"
exec "$DOTNET_ROOT/dotnet" "$@"
