# Dokumentacja techniczna Zarządzanie Licencjami

**Stan kodu:** wydanie 1.5.0.

**Zakres:** aplikacja webowa, REST API, model PostgreSQL, wdrożenie kontenerowe i główne przepływy danych.

Dokument opisuje implementację znajdującą się w repozytorium. Aplikacja pozwala administratorowi definiować tabele, a następnie udostępniać ich dane przez przydziały użytkowników. Metadane systemowe opisują strukturę i dostęp, natomiast rekordy biznesowe znajdują się w osobnych tabelach PostgreSQL. Ten rozdział wyjaśnia granice modułów, przepływy i ograniczenia, które należy uwzględnić przy utrzymaniu.

## Technologie i rola

| Warstwa | Technologia | Rola w aplikacji |
|---|---|---|
| Interfejs | Angular 20, TypeScript, RxJS | Ekrany, formularze, stan wybranego widoku i wywołania HTTP. |
| Style | Bootstrap 5.3 oraz `frontend/src/styles.css` | Siatka, kontrolki, paleta, motyw i responsywność. |
| API | ASP.NET Core Web API na .NET 10 | Walidacja, autoryzacja, logika żądań i pliki PDF/CSV. |
| Dane systemowe | Entity Framework Core 10, Npgsql | Metadane tabel, uprawnienia, ustawienia, reguły, audyt i załączniki. |
| Dane użytkownika | PostgreSQL 17 | Fizyczne tabele tworzone na żądanie administratora. |
| Raport PDF | Python 3 i ReportLab w obrazie backendu | Renderowanie raportów PDF i tekstów z polskimi znakami. |
| Uruchamianie | Docker Compose, Nginx | Lokalny zestaw usług i serwowanie zbudowanego frontendu. |

Wersje i zależności źródłowe są w `frontend/package.json`, `backend/LicenseManager.Api/LicenseManager.Api.csproj`, `frontend/Dockerfile`, `backend/Dockerfile` i `docker-compose.yml`.

## Architektura żądania

```text
Przeglądarka Angular
        │ REST / JSON / pliki
        ▼
ASP.NET Core Controllers ── EmployeeAccessService ── sprawdzenie uprawnień
        │                              │
        ├── DynamicTableService        └── _lm_employees / _lm_table_grants
        │          │
        │          ├── tabele biznesowe PostgreSQL (zwalidowane nazwy i parametry)
        │          └── EF Core → _lm_tables, _lm_columns, ustawienia i reguły
        ├── AuditService → _lm_audit_events
        └── ReportsController → Python/ReportLab → _lm_reports
```

Frontend nie wysyła SQL. Kontroler identyfikuje aktora i zakres operacji. `EmployeeAccessService` sprawdza funkcje, a `DynamicTableService` potwierdza przydział do tabeli, filtruje metadane kolumn i realizuje kontrolowane zapytania. Dla identyfikatorów SQL stosuje się walidację i cytowanie, a wartości rekordów trafiają do zapytań jako parametry Npgsql.

## Moduły backendu

### Uruchomienie i tożsamość

`Program.cs` konfiguruje EF Core, sesje ASP.NET Core, limity żądań i nagłówki bezpieczeństwa. `AccountController` obsługuje logowanie oraz odzyskiwanie hasła. `AccountService` wydaje dane tymczasowe i zapisuje skróty haseł, a `AdministratorOtp` weryfikuje drugi składnik administratora. `TableBackupsController` obsługuje kopiowanie tabel i ustawienia harmonogramu. `BackupJobService` uruchamia zaplanowane kopie i pilnuje retencji.

### Kontrolery API

| Klasa | Odpowiedzialność |
|---|---|
| `AccessController` | Zwraca bieżącą rolę, nazwę i kontekst aktora (`/api/access/me`). |
| `TablesController` | Tabele, rekordy, wyszukiwanie, widoki osobiste, historia, załączniki, archiwizacja paczkowa i zmiany struktury. |
| `AdminController` | Katalog użytkowników, przydziały, dziennik, symulacja dostępu, eksport logów i archiwum dokumentów. |
| `NotificationsController` | Konfiguracja reguł i ich ewaluacja dla dostępnych tabel. |
| `ReportsController` | Generowanie PDF, eksport CSV, zapis i odczyt dokumentów. |
| `GeneralSettingsController` | Strefa czasowa, lokalizacja i retencja dokumentów/logów. |

Kontrolery przyjmują DTO zamiast modeli bazy. Wrażliwe reguły są sprawdzane ponownie po stronie API; ukryty przycisk w UI nie stanowi kontroli dostępu.

### Serwisy i dane

| Klasa | Odpowiedzialność i ważne zachowanie |
|---|---|
| `DynamicTableService` | Waliduje nazwy, mapuje typy do PostgreSQL, wykonuje DDL/DML i sprawdza granty tabel/kolumn. Filtry, sortowanie, stronicowanie i historia korzystają z metadanych. |
| `EmployeeAccessService` | Odczytuje listę funkcji z rekordu użytkownika; administrator ma nadrzędny dostęp. |
| `AuditService` | Zapisuje operację, tabelę i szczegóły JSON bez przechowywania wartości zmienianych pól. |
| `AuditRetentionService` | Okresowo usuwa wpisy audytu przekraczające skonfigurowany okres retencji. |
| `AppDbContext` | Mapuje encje systemowe do tabel `_lm_*`, klucze, relacje i kaskady usuwania. |
| `AppDbContextFactory` | Dostarcza kontekst dla narzędzi projektowych EF Core. |

`SystemModels.cs` definiuje `ManagedTable`, `ManagedColumn`, `Employee`, `TableGrant`, `NotificationRule`, `RecordAttachment`, `ArchiveFieldRule`, ustawienia widoków, retencję, ustawienia globalne i `AuditEvent`. Rekord raportu jest trzymany w tabeli dokumentów systemowych (`_lm_reports`). Migracje w `Data/Migrations` aktualizują schemat systemowy; zmiany metadanych wymagają migracji. Zmiany fizycznych tabel biznesowych przechodzą przez `DynamicTableService`.

### Dynamiczny schemat i typy

Nazwy tabel/kolumn są ograniczone do wzorca ASCII `[A-Za-z][A-Za-z0-9_]{0,62}`; prefiks `_lm_` jest zastrzeżony. Typy są pobierane ze ścisłej mapy: `VARCHAR`, `TEXT`, `RESOURCE`, `INTEGER`, `BIGINT`, `DECIMAL/NUMERIC`, `DOUBLE PRECISION`, `BOOLEAN`, `DATE`, `TIME`, `TIMESTAMP` i `UUID`. Pola auto-increment są ograniczone do typów całkowitych. Zapytania o rekordy wymagają klucza głównego.

Zmiana typu może wyczyścić wartości niezgodne z nowym typem i złagodzić `NOT NULL`, jeżeli dane nie spełniają nowego ograniczenia. To zachowanie jest raportowane z API. Usuwanie kolumny i tabeli jest trwałe.

## Moduły frontendu

| Plik / klasa | Rola |
|---|---|
| `app.component.ts` / `AppComponent` | Powłoka aplikacji, pulpit, wybrana tabela, wyszukiwanie, filtry, rekordy, widoki zapisane lokalnie, historia, załączniki i dialogi. |
| `app.component.html` | Nawigacja i widoki tabel, formularze, modale oraz pulpit. |
| `api.service.ts` / `ApiService` | Jedno miejsce mapujące operacje interfejsu na endpointy REST i obsługujące nagłówki Development. |
| `models.ts` | Typy odpowiedzi i obiektów frontendu. |
| `helpers.ts` | Funkcje prezentacji kolumn, paginacji i wejść formularzy. |
| `archive-actions.ts` | Czyste funkcje budujące wartości pary archiwizacyjnej i dobierające zgodne pola. |
| `notifications.component.ts` | Edycja wielu reguł per tabela oraz widok ich dopasowań. |
| `reports.component.ts` | Kreator CSV/PDF, filtry, wybór kolumn, układ i połączenia tabel. |
| `admin-archive.component.ts` | Przeglądanie, otwieranie i pobieranie zapisanych dokumentów. |
| `general-settings.component.ts` | Ustawienia strefy czasu, lokalizacji i retencji. |
| `tutorial.component.ts` | Kurs z działami, lekcjami, warunkami widoczności i animowanym diagramem kroku. |
| `styles.css` oraz lokalne pliki CSS | Wspólna paleta i style komponentów, tryb ciemny oraz układy responsywne. |

### Stan widoku i pierwszeństwo widoczności

Administrator ustawia domyślne widoczne kolumny i domyślny filtr aktywnych rekordów. Użytkownik może zapisać własne widoczne kolumny dla tabeli; lista jest ograniczona grantem kolumn. Własna lista użytkownika zastępuje domyślną listę administratora, nie rozszerza dostępu. Zapisane widoki wyszukiwania/filtrów są osobnymi preferencjami przeglądarki przechowywanymi w `localStorage` i zawierają m.in. sortowanie, rozmiar strony i kolumny.

## Ważne przepływy

### Dodanie i archiwizacja rekordu

Nowy rekord jest walidowany w API i wstawiany do tabeli dynamicznej. Po uzyskaniu klucza głównego formularz może dodawać załączniki; do plików dopuszczone są typy wskazane przez API, a linki zasobów muszą być HTTPS. Przy archiwizacji przygotowana para starego i nowego rekordu jest przesyłana do endpointu paczki i zapisywana transakcyjnie. Nowy wpis otrzymuje nowy klucz. Dla pól daty dodania kopia dostaje aktualny czas w skonfigurowanej strefie, o ile administrator nie ustawił jawnej wartości.

### Powiadomienia

Reguła należy do konkretnej tabeli, może obejmować pole daty, wiele warunków, ikonę, priorytet i maksymalnie 12 poziomów. Każdy poziom ma własną nazwę działania, kolor i próg dni; nazwa nie jest związana z konkretną barwą ani semantyczną kategorią. Przy regule bez daty warunki tworzą jeden stan opisany przez użytkownika. Warunki reguły są łączone koniunkcyjnie. `NotificationsController` sprawdza typy/operatorów, ocenia warunki wobec rekordów i filtruje wyniki według uprawnień. Ustawiony tryb sortowania porządkuje wyniki algorytmem pilności/czasu, według priorytetów albo pozostawia kolejność bazową. Konfiguracja poziomów jest zapisywana jako JSON w `NotificationRule.LevelsJson`, a migracja zachowuje starsze progi i kolory. Powiadomienia są wewnątrz aplikacji; kod nie wysyła e-maili ani push.

### Raporty, logi i dokumenty

`ReportsController` używa generatora PDF z `backend/LicenseManager.Api/Reports/render.py`, zapisuje gotowy plik w bazie i zwraca uprawnionemu użytkownikowi podgląd/pobranie. Zasoby są dołączane do PDF tylko po zaznaczeniu opcji eksportu. Dziennik ma osobny przepływ podglądu/CSV/PDF i dane wykonawcy; logi oraz raporty mają oddzielne ustawienia retencji. Załącznik, raport i wpis logu to osobne typy danych.

### Audyt i symulacja

`AdminController` udostępnia eksport dziennika, wyszukiwanie aktywności oraz symulację dostępu użytkownika. Symulacja pokazuje uprawnienia aktualne w chwili odczytu; system nie archiwizuje historycznych snapshotów uprawnień. Dziennik rejestruje wykonawcę przez ID pracownika/subject zaufanego claimu, operację, tabelę i szczegóły. Nie zapisuje zmienionych wartości pól rekordów.

## API w skrócie

Wszystkie endpointy mają prefiks `/api`. Szczegóły DTO i parametrów są opisane w [`API.md`](API.md).

| Obszar | Endpointy |
|---|---|
| Stan i aktor | `GET /health`, `GET /access/me` |
| Tabele/wiersze | `/tables`, `/tables/{id}/rows`, `/record/{key}`, `/export`, `/archive-batch` |
| Struktura | `/tables/{id}/columns` i podścieżki `order`, `rename`, `type`, `properties` |
| Załączniki i aktywność | `/tables/{id}/rows/{key}/attachments`, `/activity`, `/history` |
| Reguły | `/notifications`, `/notifications/rules`, `/notifications/settings` |
| Użytkownicy i audyt | `/admin/employees`, `/admin/audit`, `/admin/audit/export`, `/admin/audit/simulate/{employeeId}` |
| Dokumenty | `/reports`, `/reports/{id}`, `/admin/documents` |
| Ustawienia | `/settings` |

Wszystkie poza `health` wymagają uwierzytelnienia; role i granularne granty zależą od akcji. Ograniczenia poziomu endpointu są opisane w kodzie kontrolerów.

## Schemat systemowy i migracje

Główne tabele: `_lm_tables`, `_lm_columns`, `_lm_employees`, `_lm_table_grants`, `_lm_archive_field_rules`, `_lm_table_view_settings`, `_lm_employee_table_view_settings`, `_lm_application_settings`, `_lm_document_retention`, `_lm_audit_events`, `_lm_notification_rules`, `_lm_record_attachments` i `_lm_reports`.

Każda migracja EF Core zmienia schemat systemowy. Podczas startu API wywołuje `Database.MigrateAsync()`. W środowisku produkcyjnym należy koordynować migracje przy wielu replikach i rozważyć dedykowaną rolę migracyjną. Migracje z prefiksem daty pokazują kolejność powstawania funkcji, ale same nazwy plików nie są formalnym changelogiem wersji produktu.

## Budowanie i uruchomienie

`docker-compose.yml` uruchamia PostgreSQL 17, API na porcie 8080 i frontend Nginx na 4200. Baza nie wystawia portu hosta. Wymagane hasła oraz connection string należy trzymać w lokalnym `.env` ignorowanym przez Git. Compose powinien zostać wywołany w katalogu zawierającym `docker-compose.yml`.

```sh
cp .env.example .env
docker compose up --build -d
curl -i http://localhost:8080/api/health
```

Frontend buduje się poleceniem `npm run build` w `frontend`; rozwiązanie .NET buduje się przez `dotnet build LicenseManager.sln`. Raport PDF wymaga zależności Python zawartych w obrazie backendu.

## Historia wydań i udokumentowane zmiany

Wersja frontendu i API w źródłach to **1.4.0**. Repozytorium zawiera migawki i migracje funkcji, ale nie zawiera kompletnego changeloga przypisującego każdą zmianę do numeru wersji. Dlatego poniżej oddzielamy potwierdzony numer bieżący i wcześniejszy widoczny w interfejsie od kolejności funkcjonalnej wynikającej z historii migracji.

| Wersja / etap | Potwierdzony zakres |
|---|---|
| 1.1.1 | Numer wydania widoczny na wcześniejszym zrzucie interfejsu. Repozytorium nie zachowuje osobnej listy zmian dla tej wersji, więc nie przypisujemy jej niezweryfikowanych funkcji. |
| 1.2.0 | Poprzednie metadane wydania. Obejmowało dynamiczne tabele, uprawnienia do funkcji/tabel/kolumn, widoki osobiste, konfigurację powiadomień, archiwizację paczkową, załączniki i linki, historię, raporty PDF/CSV, dziennik, retencję, samouczek i pulpit. |
| 1.3.0 | Konfigurowalne poziomy powiadomień: do 12 własnych nazw działań, progów i kolorów dla reguł datowych; zachowanie kompatybilności ze starszymi regułami przez migrację `20261123100000_NotificationLevels`. |
| 1.4.0 | Reguły interakcji i incydentów liczone per wykonawca, zdarzenie i okno czasu; progi odczytów/eksportów; bufory poprzednich wersji modyfikacji i usunięć z administracyjnym przywracaniem; tryb przeglądu rekordu i podwójne potwierdzenia operacji ryzykownych. Migracja `20261123130000_InteractionAlertsAndBuffers`. |
| Iteracje migracji | Migracje `2026-11-19` dodają reguły pól archiwum, ustawienia widoków i historię. Migracje `2026-11-20` dodają ustawienia raportów, reguły/wyświetlanie powiadomień, uprawnienia i załączniki. Migracje `2026-11-22` dodają linki do zewnętrznych zasobów. Nazwy i daty są techniczną historią schematu, nie formalną granicą semver. |

Szczegóły wersji użytkowej są również w [`CHANGELOG.md`](CHANGELOG.md). Przy następnym wydaniu należy dopisać numer i opis zmian do tego pliku w tym samym commicie, w którym zmieniają się `frontend/package.json` i wersja projektu API.

## Ograniczenia wdrożenia

- Produkcja wymaga skonfigurowania TLS, trwałych kluczy Data Protection oraz procedur odzyskiwania kont administratora.
- Brak szyfrowania end-to-end załączników; bajty pliku są zapisywane w bazie. TLS, szyfrowanie dysków i backupów trzeba skonfigurować na infrastrukturze.
- Link zewnętrzny przechowuje adres HTTPS; aplikacja nie może potwierdzić tożsamości ani uprawnień dostępu w SharePoint/iCloud/innym systemie.
- Uprawnienia nie mają historii wersji, więc symulacja pokazuje bieżący stan.
- Raporty i załączniki w dużym stopniu buforują dane w pamięci; limity eksportu ograniczają rozmiar, ale duże wdrożenia wymagają monitoringu i testów obciążenia.
- TLS, kopie zapasowe, tajne dane, role PostgreSQL i monitoring wymagają konfiguracji środowiska wdrożeniowego.
