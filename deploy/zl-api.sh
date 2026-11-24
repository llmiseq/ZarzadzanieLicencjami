#!/usr/bin/env bash
set -euo pipefail

# Quote connection string values so passwords can contain spaces, quotes and semicolons.
postgres_value() {
    local value=${1//\"/\"\"}
    printf '"%s"' "$value"
}

export ConnectionStrings__Default="Host=127.0.0.1;Port=5432;Database=$(postgres_value "$POSTGRES_DB");Username=$(postgres_value "$POSTGRES_APP_USER");Password=$(postgres_value "$POSTGRES_APP_PASSWORD")"
export Backup__PreviewUsername="$POSTGRES_USER"
export Backup__PreviewPassword="$POSTGRES_PASSWORD"
exec dotnet /app/LicenseManager.Api.dll "$@"
