# LKMS · License Key Management System 1.5.2

**LKMS** (License Key Management System) to aplikacja do ewidencji licencji w tabelach projektowanych przez administratora. Obejmuje uprawnienia do tabel i kolumn, historię rekordów, powiadomienia, raporty PDF i CSV, archiwum, bufor odzyskiwania oraz kopie zapasowe bazy i poszczególnych tabel. Konta działają na podstawie loginu, hasła i opcjonalnego drugiego składnika TOTP.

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

Dostępność modułów zmienisz w **Zarządzanie → Ustawienia → Moduły i komunikacja**. Przy nazwach na liście są krótkie opisy. **Ustawienia konta → Wyświetlanie** pozwalają wybrać tekst lub ikony przycisków. Administrator może odłożyć całą tabelę i przywrócić ją z poziomu **Zarządzanie → Archiwum → Tabele**. Samouczek pokazuje dostępne dla konta funkcje na przykładowych danych.

Widoczność modułów dla zespołów ustawisz w **Zarządzanie → Ustawienia → Grupy pracownicze**. W sekcji **Zaawansowane** możesz zapisać szablon tabel i uprawnień. Wybór grupy uzupełnia dostęp w formularzu nowego użytkownika. Dla istniejącego konta szablon można wczytać ręcznie i zatwierdzić po porównaniu zmian.

Całą tabelę przeniesiesz do **Archiwum → Tabele** i przywrócisz z zachowaniem danych oraz uprawnień. **Bufor danych** służy do przywracania rekordów i cofania zmian w rekordach. W oknach aplikacji `Esc` zamyka aktywne okno, a `Enter` uruchamia dostępną akcję lub przechodzi dalej w kreatorze.

## Dokumentacja

- [Instrukcja obsługi](docs/INSTRUKCJA_OBSLUGI.md)
- [Wdrożenie i utrzymanie](docs/TECHNICAL_DOCUMENTATION.md)
- [Architektura](docs/ARCHITECTURE.md)
- [API](docs/API.md)
- [Bezpieczeństwo](docs/SECURITY.md)
- [Historia zmian](docs/CHANGELOG.md)

PostgreSQL może działać na osobnym serwerze. Instrukcja konfiguracji połączenia, TLS i dostępu API do zewnętrznej bazy znajduje się w sekcji [PostgreSQL na osobnym serwerze](docs/TECHNICAL_DOCUMENTATION.md#postgresql-na-osobnym-serwerze).

## Dla programistów

- **Uprawnienia i widoczność.** API rozstrzyga dostęp na podstawie sesji, roli i grantów do tabel oraz kolumn. Widoczność modułu steruje obszarem roboczym. Ukrycie pozycji w menu nie zmienia uprawnień konta.
- **Samouczek.** Tematy i pojedyncze kroki filtruje `tutorial.component.ts`. Ćwiczenia korzystają ze stanu menu, roli, grantów funkcji i informacji o dostępnych tabelach. Nowy krok administracyjny oznacz jako taki nawet wtedy, gdy należy do wspólnego tematu. Przy braku dostępnych lekcji nie ma ekranu zastępczego ani ramki.
- **Ramka ćwiczeń.** `tutorial-preview.ts` odpowiada z pamięci na żądania próbnej wersji aplikacji. Parametry ramki określają widoczność interfejsu ćwiczenia. Żądania ramki nie trafiają do produkcyjnego API, a zapisane w niej preferencje nie nadpisują preferencji użytkownika.
- **Zapis rekordów.** Kontroler pilnuje uprawnień, a `DynamicTableService` wykonuje zapytania do fizycznych tabel. Gdy operacja zapisuje migawkę bufora, blokada i transakcja wiążą stan rekordu z zapisanym wpisem. Szczegóły warstw i ścieżki do kodu są opisane w [architekturze](docs/ARCHITECTURE.md).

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
