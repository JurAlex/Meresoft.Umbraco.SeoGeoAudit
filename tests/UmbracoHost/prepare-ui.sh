#!/usr/bin/env bash
# The fixture must consume only the referenced project's static web assets.
set -euo pipefail
site="${SEOGEO_TEST_HOME:?Provide an isolated test directory}"
if [[ -e "$site/wwwroot/App_Plugins/SeoGeoAudit" ]]; then
    echo "Manual plugin files would mask a broken ProjectReference. Use a clean test directory." >&2
    exit 1
fi
