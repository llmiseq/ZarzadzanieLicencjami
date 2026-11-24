FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/LicenseManager.Api/ ./
RUN dotnet publish -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS api-dependencies
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl gnupg python3-reportlab python3-pypdf fonts-dejavu-core tzdata libgssapi-krb5-2 qrencode \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc | gpg --dearmor -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.gpg \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.gpg] https://apt.postgresql.org/pub/repos/apt noble-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update && apt-get install -y --no-install-recommends postgresql-client-17 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
RUN install -d -m 0700 -o "$APP_UID" -g "$APP_UID" /app/backups /app/keys
ENV BACKUP_DIRECTORY=/app/backups

FROM api-dependencies AS backend
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "LicenseManager.Api.dll"]

FROM node:22-alpine AS frontend-build
WORKDIR /src
COPY frontend/package*.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/angular.json frontend/tsconfig*.json ./
COPY frontend/src ./src
RUN printf "export const environment = { apiUrl: '/api' };\n" > src/environments/environment.ts && npm run build

FROM postgres:17-bookworm AS postgres-entrypoint

FROM api-dependencies AS standalone
RUN apt-get update && apt-get install -y --no-install-recommends postgresql-17 nginx gosu tini \
    && pg_dropcluster --stop 17 main \
    && rm -rf /var/lib/apt/lists/* /etc/nginx/sites-enabled/default \
    && ln -sf /dev/stdout /var/log/nginx/access.log \
    && ln -sf /dev/stderr /var/log/nginx/error.log
COPY --from=postgres-entrypoint /usr/local/bin/docker-entrypoint.sh /usr/local/bin/postgres-entrypoint
COPY --from=frontend-build /src/dist/license-manager/browser /usr/share/nginx/html
COPY frontend/nginx.conf /etc/nginx/conf.d/zl.conf
RUN sed -i 's|http://backend:8080|http://127.0.0.1:8080|' /etc/nginx/conf.d/zl.conf
COPY database/initialization/ /docker-entrypoint-initdb.d/
COPY --chmod=755 deploy/zl-api.sh /usr/local/bin/zl-api
COPY --chmod=755 deploy/zl-start.sh /usr/local/bin/zl-start
ENV PATH="/usr/lib/postgresql/17/bin:${PATH}" \
    PGDATA=/var/lib/postgresql/data \
    POSTGRES_INITDB_ARGS="--auth=scram-sha-256" \
    ASPNETCORE_URLS=http://127.0.0.1:8080 \
    Authentication__KeyDirectory=/app/keys
COPY --from=build /app/publish .
EXPOSE 80
ENTRYPOINT ["tini", "--", "/usr/local/bin/zl-start"]
