FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY LicenseManager.Api/ ./
RUN dotnet publish -c Release -o /app/publish
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl gnupg python3-reportlab python3-pypdf fonts-dejavu-core tzdata libgssapi-krb5-2 qrencode \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc | gpg --dearmor -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.gpg \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.gpg] https://apt.postgresql.org/pub/repos/apt noble-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update && apt-get install -y --no-install-recommends postgresql-client-17 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
RUN install -d -m 0700 -o "$APP_UID" -g "$APP_UID" /app/backups /app/keys
ENV BACKUP_DIRECTORY=/app/backups
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "LicenseManager.Api.dll"]
