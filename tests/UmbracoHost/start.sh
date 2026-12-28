#!/usr/bin/env bash
set -euo pipefail
umask 077
cd "$(dirname "$0")/../.."
: "${SEOGEO_TEST_SQLSERVER:?Missing SEOGEO_TEST_SQLSERVER}"
export SEOGEO_TEST_HOME="${SEOGEO_TEST_HOME:-$(mktemp -d)}"
dotnet build tests/UmbracoHost
exec dotnet tests/UmbracoHost/bin/Debug/net10.0/UmbracoHost.dll
