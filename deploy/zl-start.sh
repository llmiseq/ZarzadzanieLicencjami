#!/usr/bin/env bash
set -euo pipefail

db_pid=
api_pid=
web_pid=

stop_services() {
    # Allow in-flight API requests to finish before shutting down PostgreSQL.
    if [[ -n "$web_pid" ]]; then kill -QUIT "$web_pid" 2>/dev/null || true; fi
    if [[ -n "$api_pid" ]]; then kill -TERM "$api_pid" 2>/dev/null || true; fi
    if [[ -n "$web_pid" ]]; then wait "$web_pid" 2>/dev/null || true; fi
    if [[ -n "$api_pid" ]]; then wait "$api_pid" 2>/dev/null || true; fi
    if [[ -n "$db_pid" ]]; then
        kill -INT "$db_pid" 2>/dev/null || true
        wait "$db_pid" 2>/dev/null || true
    fi
}

trap stop_services EXIT
trap 'exit 0' TERM INT

install -d -m 0755 -o postgres -g postgres /var/run/postgresql
postgres-entrypoint postgres -c listen_addresses=127.0.0.1 &
db_pid=$!

# During initialization the official entrypoint opens only a Unix socket.
until pg_isready -q -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"; do
    kill -0 "$db_pid" 2>/dev/null || exit 1
    sleep 1
done

gosu app zl-api &
api_pid=$!
nginx -g 'daemon off;' &
web_pid=$!

# If a service stops on its own, let Docker report the failure for the whole stack.
wait -n "$db_pid" "$api_pid" "$web_pid" || exit $?
exit 1
