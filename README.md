# Zarządzanie Licencjami 1.5.1

Zarządzanie Licencjami (ZL) to aplikacja do ewidencji licencji w tabelach projektowanych przez administratora. Obejmuje uprawnienia do tabel i kolumn, historię rekordów, powiadomienia, raporty PDF i CSV, archiwum, bufor odzyskiwania oraz kopie zapasowe bazy i poszczególnych tabel. Konta działają na podstawie loginu, hasła i opcjonalnego drugiego składnika TOTP.

## Uruchomienie lokalne w jednym kontenerze

Potrzebny jest Docker z wtyczką Compose. Z katalogu repozytorium:

1. Skopiuj `.env.example` do `.env` i ustaw osobne, silne wartości `POSTGRES_PASSWORD` oraz `POSTGRES_APP_PASSWORD`.
2. Uruchom:

   ```sh
   docker compose -f compose.single.yml up -d --build --wait
   ```

3. W prywatnym terminalu wydaj dane pierwszego administratora:

   ```sh
   docker compose -f compose.single.yml exec --user app app zl-api --create-admin-account
   ```

4. Otwórz [http://localhost:4200](http://localhost:4200). Zaloguj się loginem z terminala, zmień hasło tymczasowe i zapisz kody odzyskiwania w bezpiecznym miejscu.

Kontener zawiera Nginx, ASP.NET Core i PostgreSQL 17. Na hoście dostępny jest tylko port WWW, domyślnie lokalny port 4200. Baza, pliki kopii i klucze uwierzytelniania są w trzech trwałych wolumenach. Szczegóły zatrzymywania, aktualizacji, migracji i wdrożenia HTTPS opisuje [instrukcja wdrożenia](docs/TECHNICAL_DOCUMENTATION.md).

Dotychczasowy wariant uruchamiaj przez `docker compose up -d --build`. Korzysta z oddzielnych usług i wymaga ustawienia `ConnectionStrings__Default` zgodnie z hasłem roli aplikacji. Oba warianty domyślnie używają portu 4200, więc uruchamiaj je osobno lub ustaw osobne porty. Aktualizując istniejącą instalację, pozostań przy jej bieżącym pliku Compose do chwili zaplanowania przeniesienia danych.

## Najnowsze funkcje

Dostępność modułów zmienisz w **Zarządzanie → Ustawienia → Moduły i komunikacja**. Przy nazwach na liście są krótkie opisy. **Ustawienia konta → Wyświetlanie** pozwalają wybrać tekst lub ikony przycisków. Samouczek pokazuje te ekrany na przykładowych danych razem z obsługą zgłoszeń, próśb o reset i archiwum.

## Dokumentacja

- [Instrukcja obsługi](docs/INSTRUKCJA_OBSLUGI.md)
- [Wdrożenie i utrzymanie](docs/TECHNICAL_DOCUMENTATION.md)
- [Architektura](docs/ARCHITECTURE.md)
- [API](docs/API.md)
- [Bezpieczeństwo](docs/SECURITY.md)
- [Historia zmian](docs/CHANGELOG.md)

## Sprawdzanie zmian

```sh
cd frontend
npm ci
npm test
npm run build
```

Z katalogu repozytorium uruchom `dotnet test LicenseManager.sln` z .NET 10 SDK. Testy integracyjne uruchom osobno:

```sh
LICENSE_TEST_CONNECTION='Host=localhost;Database=license_test;Username=license_app;Password=...' \
  dotnet test backend/LicenseManager.Api.IntegrationTests
```

Wskaż połączenie do odrębnej bazy testowej. Do pracy bez kontenerów użyj `npm start` dla frontendu i `dotnet run --project backend/LicenseManager.Api` dla API. Skonfiguruj połączenie z PostgreSQL przez `ConnectionStrings__Default` i nasłuch API na porcie 8080.
