# System zarządzania licencjami

Aplikacja do katalogowania licencji w **tabelach definiowanych przez administratora**. Nie narzuca wspólnego schematu licencji dla wszystkich usług. Administrator projektuje kolumny w interfejsie, a backend tworzy fizyczną tabelę PostgreSQL i zapisuje jej metadane w tabelach systemowych.

> **Wersja 1.4.0.** Aplikacja obejmuje dynamiczne tabele i rekordy, uprawnienia użytkowników, konfigurowalne powiadomienia, bufor zmian, archiwizację, historię, dziennik zdarzeń, załączniki oraz eksporty PDF/CSV. Pakiet przekazania klientowi zawiera [dokumentację techniczną i wdrożeniową w Wordzie](docs/DOKUMENTACJA_TECHNICZNA.docx), [instrukcję obsługi w Wordzie](docs/INSTRUKCJA_OBSLUGI.docx), [prezentację klienta w PowerPoint](docs/PREZENTACJA_KLIENTA.pptx) oraz [pakiet ZIP](docs/PAKIET_KLIENTA_LICENSE_MANAGER_1.3.0.zip) (przed przekazaniem zaktualizuj pakiet do 1.4.0). Zakres i historia wydania są opisane również w [CHANGELOG.md](docs/CHANGELOG.md).

## Technologie

- Angular 20, TypeScript, Bootstrap 5.3, responsywny układ, motyw jasny i ciemny.
- ASP.NET Core Web API na .NET 10, Entity Framework Core 10 i Npgsql.
- PostgreSQL 17; migracje EF Core dla schematu systemowego, dynamiczne DDL kontrolowane przez backend.
- Docker Compose: frontend, API i baza. Port PostgreSQL nie jest publikowany.

## Wymagania

- Docker Engine i Docker Compose v2 – najprostsze uruchomienie.
- Do uruchamiania osobno: .NET 10 SDK, Node.js 22+ i npm, PostgreSQL 17.

## Struktura

```text
backend/LicenseManager.Api/  API, modele EF, migracja, serwisy i kontrolery
frontend/src/                aplikacja Angular i style
database/                    skrypty inicjalizacyjne oraz opis DB
docs/                        architektura, bezpieczeństwo, API
docker-compose.yml           wspólne środowisko
```

## Uruchomienie przez Docker

1. Skopiuj `.env.example` do `.env` i ustaw osobne, lokalne hasło administratora PostgreSQL oraz użytkownika aplikacji. Nie dodawaj `.env` do repozytorium.
2. Lokalnie ustaw `ASPNETCORE_ENVIRONMENT=Development` i `ZL_ALLOW_LOCAL_HTTP=true`.
3. Uruchom `docker compose up --build`.
4. W prywatnym terminalu wydaj dane pierwszego administratora poleceniem `docker compose exec backend dotnet LicenseManager.Api.dll --create-admin-account`. Jeśli konto już istnieje, polecenie je pozostawi. Do odzyskania istniejącego konta służy osobne polecenie `--reset-admin-account`, które unieważnia sesje, kody i konfigurację drugiego składnika.
5. Otwórz <http://localhost:4200>, zaloguj się jako `administrator`, ustaw własne hasło i zapisz wydane kody odzyskiwania. 2FA możesz włączyć w ustawieniach konta lub wymagać go dla wszystkich w ustawieniach sesji.
6. Aplikacja zachowuje dane po `docker compose down`. Wolumeny `postgres_data`, `backup_data` i `authentication_keys` wymagają osobnych kopii i kontroli dostępu.

Produkcja wymaga `ASPNETCORE_ENVIRONMENT=Production`, `ZL_ALLOW_LOCAL_HTTP=false` i zaufanego reverse proxy z TLS i HSTS. Domyślne porty Compose są dostępne tylko przez interfejs loopback. Reverse proxy udostępnia frontend i ścieżkę `/api` pod tym samym adresem HTTPS. Po ustawieniu hasła startowego z konfiguracji usuń sekret `ZL_BOOTSTRAP_PASSWORD`.

## Uruchomienie elementów osobno

### Baza

Uruchom PostgreSQL 17 i utwórz bazę oraz dedykowaną rolę aplikacji z ograniczonymi uprawnieniami. API potrzebuje uprawnień do migracji schematu systemowego oraz kontrolowanego DDL w schemacie tabel dynamicznych. W środowisku firmowym rozważ rozdzielenie roli migracyjnej od roli runtime i ograniczenie DDL po zatwierdzeniu migracji.

### Backend

```sh
cd backend/LicenseManager.Api
ConnectionStrings__Default='Host=localhost;Database=license_manager;Username=license_app;Password=...' \
ASPNETCORE_URLS=http://localhost:8080 Authentication__AllowLocalHttp=true ASPNETCORE_ENVIRONMENT=Development dotnet run
```

Migracja początkowa jest wykonywana przy starcie; marker `SnapshotBaseline` przechowuje model EF do tworzenia kolejnych migracji. Nie uruchamiaj wielu instancji aplikacji jednocześnie podczas pierwszej migracji bez koordynacji wdrożenia.

### Frontend

Uruchom `cd frontend && npm install && npm start`. Serwer Angular przekazuje żądania `/api` do lokalnego portu 8080 zgodnie z `frontend/proxy.conf.json`.

## Kreator tabel i dane

W roli administratora otwórz **Zarządzaj tabelami** i wybierz **Utwórz tabelę**. Nazwę tabeli wpisz technicznie (litery bez polskich znaków, cyfry i `_`, maks. 63 znaki; prefiks `_lm_` jest zarezerwowany). Nazwy kolumn możesz wpisać po polsku i ze spacjami; kreator zamienia je na bezpieczne nazwy, np. `Nazwa licencji` na `nazwa_licencji`. Obsługiwane typy: krótki/długi tekst (`VARCHAR` do 500 znaków, `TEXT`), liczby całkowite (`INTEGER`, `BIGINT`), stałoprzecinkowe (`DECIMAL/NUMERIC`, precyzja 18, skala 4), zmiennoprzecinkowe (`DOUBLE PRECISION`), Tak/Nie (`BOOLEAN`), data, data i godzina ze strefą (`TIMESTAMP`) oraz UUID. `AUTO INCREMENT` jest dostępne tylko dla liczb całkowitych i wykorzystuje identity PostgreSQL.

W nawigacji są oddzielne widoki **Przeglądaj tabele** i **Zarządzaj tabelami**. W zarządzaniu można zmienić nazwę/opis, otworzyć edytor struktury oraz usunąć tabelę wraz z danymi po potwierdzeniu.

Dodawanie kolumny `NOT NULL` do tabeli z danymi wymaga wartości domyślnej. Przy zmianie typu backend sprawdza wartości przed konwersją; niepasujące wartości i konwersje powodujące duplikaty w kolumnie UNIQUE czyści do `NULL` i zwraca ich liczbę. Jeżeli kolumna była wymagana, automatycznie dopuszcza puste wartości; nie pozwala wyczyścić klucza głównego. Niepasująca wartość domyślna jest usuwana i zgłaszana użytkownikowi. Właściwości istniejącej kolumny pozwalają zmienić PK/NULL/UNIQUE/default, o ile istniejące dane spełniają ograniczenia. Usunięcie kolumny/tabeli trwale kasuje jej dane i wymaga potwierdzenia w interfejsie.

Tabela do edycji i usuwania rekordów potrzebuje klucza głównego. Wyszukiwanie fragmentów działa po tekstowej reprezentacji dostępnych kolumn; sortowanie i filtry są generowane z metadanych aktualnej tabeli. Szczegółowy kreator filtrów jest zwinięty pod **Wyszukiwanie zaawansowane**. Pozwala budować warunki `równa się`, `zawiera`, porównania zakresowe i sprawdzenia pustej wartości, a następnie łączyć je jako „wszystkie” albo „dowolny”. Paginacja ma limit 200 rekordów na stronę. CSV zawiera bieżące filtry i sortowanie, z limitem 100 000 wierszy. **Ustawienia · Wyświetlanie** pozwalają ustawić widoczne kolumny, domyślnie pokazywać rekordy aktywne oraz definiować relacje historii między tabelami. Relacja łączy wybrane pole bieżącej tabeli z polem innej tabeli, gdy ich wartości są identyczne · nazwy kolumn nie muszą być takie same. Przed zapisem można sprawdzić przykładowe dopasowania. W przeglądaniu można chwilowo zmienić widoczne kolumny lub pokazać rekordy nieaktywne. Historia przy rekordzie grupuje wpisy z powiązanych tabel; API sprawdza przy każdym odczycie dostęp do tabeli docelowej. Przycisk **Wyczyść filtry i kolumny** przywraca domyślne ustawienia.

Administrator lub użytkownik z dostępem do tabeli może użyć akcji **Archiwizuj** przy rekordzie z automatycznym kluczem głównym. Najpierw poprawia stary rekord do archiwizacji · jego ID pozostaje bez zmian. Następnie formularz tworzy nowy rekord, pomijając stare ID i generując nowe przy zapisie. W podsumowaniu można ponownie edytować obie wersje. Operacje można zebrać w paczkę i zatwierdzić razem; backend wykonuje je w jednej transakcji, więc błąd wycofuje całą paczkę. W tabelach z ograniczeniami UNIQUE należy zmienić skopiowane wartości, które nie mogą się powtarzać; aplikacja pokaże komunikat, a paczkę będzie można poprawić i ponowić. Anulowanie paczki usuwa oczekujące zmiany z interfejsu, zanim zostaną zapisane.

Kolumny typu **Data**, **Godzina** i **Data i godzina** mogą mieć wartość domyślną bieżącej daty/godziny. W kreatorze tabeli wybiera się ją checkboxem przy wartości domyślnej; czas jest wyliczany według strefy czasowej ustawionej w **Ustawieniach → Ogólne**. W kreatorze automatyzacji archiwizacji można niezależnie ustawić bieżącą datę/godzinę dla starego i nowego rekordu. Daty wypełnione automatycznie można później zmienić w formularzu, jeśli pole udostępniono do edycji.

Historia powiązanych rekordów pokazuje iteracje od najstarszej do najnowszej, a bieżący rekord jest wyróżniony zielonym tłem i znajduje się na końcu. Zmodyfikowane wartości są oznaczone różowym tekstem na jasnoczerwonym tle.

**Powiadomienia** są ogólnym mechanizmem reguł dla tabel. Administrator konfiguruje tabelę, opcjonalne pole daty, dodatkowe warunki oraz dowolną liczbę poziomów datowych (maksymalnie 12). Każdy poziom ma własną nazwę działania, próg i kolor; poziomy wyświetlają się z nazwą tekstową, więc kolor nie jest jedyną wskazówką. Dla reguły bez daty konfiguruje się jeden opisany poziom działania. Wyniki są ograniczone do tabel dostępnych aktualnemu użytkownikowi. Powiadomienia są wyświetlane w aplikacji; system nie wysyła e-maili ani push.

Widok **Pracownicy** jest osobną stroną z tabelą, wyszukiwaniem po danych pracownika i akcjami edycji/usunięcia. **Dziennik zdarzeń** grupuje wpisy według dnia, pracownika i sesji (przerwa dłuższa niż 30 minut rozpoczyna nową sesję). W sesji widać opis każdej czynności, a szczegóły są dostępne osobno. Imię i nazwisko, dział oraz UUID są pokazywane, gdy wpis da się powiązać z pracownikiem przez zaufany claim `employee_id`. W przeciwnym razie aplikacja pokazuje „Administrator”, jeśli wpis nie wskazuje pracownika. Logi zmian rekordów zawierają nazwy pól, bez ich wartości.

W **Zarządzaj tabelami → Zarządzaj archiwum** administrator wybiera tabelę z listy, a następnie rozwija ustawienia poszczególnych pól. Osobne przełączniki **Edytuj stary** i **Edytuj nowy** są domyślnie wyłączone; użytkownik końcowy widzi w obu krokach tylko wybrane pola. W szczegółach każdego pola można ustawić automat dla starego albo nowego rekordu: wpisać stałą wartość lub wybrać **Skopiuj z innego pola** i wskazać pole źródłowe. Przykładowo automat pola `archiwum_licencji` może skopiować wartość `licencja_bazowa` z rekordu sprzed archiwizacji. Nowy formularz pozostawia miejsce na ręczną zmianę tylko dla pól udostępnionych przez administratora; automatycznie wypełnione pole można również udostępnić do ręcznej korekty. Zmiany sprawdza się w paczce przed zapisem. Osobny **Samouczek** w menu bocznym prowadzi krok po kroku przez funkcje dostępne dla wybranej roli.

## Uprawnienia i tożsamość

Administrator wydaje pracownikowi dane startowe podczas tworzenia konta. Wcześniej istniejący pracownicy wymagają wybrania **Wydaj / resetuj hasło** w katalogu. Użytkownik ustawia własne hasło i otrzymuje kody odzyskiwania. Aplikacja przyznaje dostęp do tabel na podstawie istniejących uprawnień pracownika.

W **Zarządzaj tabelami** opcja **Kopiuj tabelę** pozwala wybrać strukturę albo strukturę z rekordami i załącznikami. **Kopie zapasowe** pozwalają tworzyć i pobierać kopie PostgreSQL jednej tabeli oraz ustawić odstęp i liczbę przechowywanych plików. Pliki obejmują fizyczną strukturę i dane tabeli. Metadane aplikacji, uprawnienia i załączniki obejmuje pełna kopia aplikacji.

## Wdrożenie serwerowe

Udostępnij aplikację przez HTTPS i skonfiguruj monitoring logowania oraz kopii. Zachowaj trwały wolumen kluczy Data Protection. Utrata tego wolumenu unieważnia istniejące sesje i może wymagać ponownego wydania danych administratora. Pełne kopie w interfejsie celowo pomijają poświadczenia kont. Odzyskiwanie kont i zaszyfrowanych kluczy wymagają osobnej procedury operatorskiej i ograniczonego dostępu do kopii infrastrukturalnych.

## Testy i kontrola jakości

Frontend: `cd frontend && npm test` i `npm run build`. Testy jednostkowe backendu: `dotnet test LicenseManager.sln`. Test integracyjny PostgreSQL uruchom osobno po wskazaniu **testowej** bazy: `LICENSE_TEST_CONNECTION='Host=localhost;Database=license_test;Username=license_app;Password=...' dotnet test backend/LicenseManager.Api.IntegrationTests/LicenseManager.Api.IntegrationTests.csproj`. Test tworzy i usuwa tabelę o losowej nazwie. Kontenery kompilują się także przez `docker compose up --build`.

## Dla osoby przejmującej projekt

1. Przeczytaj `docs/ARCHITECTURE.md`, `docs/SECURITY.md` oraz `docs/API.md`.
2. Zweryfikuj konfigurację logowania, kopii poza serwerem i procedur dostępu z osobą odpowiedzialną za bezpieczeństwo.
3. Dodawaj zmiany do metadanych systemowych przez migracje EF Core. Zmiany fizycznych tabel dynamicznych utrzymuj w `DynamicTableService`, nie przyjmuj SQL z klienta.
4. Dodaj testy integracyjne PostgreSQL obejmujące tworzenie/edycję tabel oraz macierz uprawnień. Przejrzyj zmiany destrukcyjne z kopią danych testowych.

## Ograniczenia bieżącej wersji

Brak rzeczywistego uwierzytelniania i zarządzania kontami, brak edycji AUTO INCREMENT po utworzeniu kolumny, katalog dodatkowych pól pracownika przechowuje JSON bez osobnego kreatora definicji pól, a eksport CSV jest ograniczony do 100 000 wierszy i buforowany w pamięci. Testy nie pokrywają jeszcze całej macierzy kontrolerów i interakcji przeglądarkowych. Nie przedstawiaj tej wersji jako bezpiecznej aplikacji produkcyjnej.

### Raporty i eksport

W menu **Eksport danych** są trzy kafelki: szybki CSV, kreator PDF i tryb ekspercki PDF. Szybki CSV pozwala wybrać tabelę, frazę i warunki filtrów. Kreator PDF dodatkowo wybiera kolumny, ukrywa/pokazuje nagłówki oraz ustawia format A4/A3 i orientację pionową/poziomą. W **Ustawieniach ogólnych** administrator wybiera miejscowość i strefę czasową używaną w nowych raportach. Podczas tworzenia raportu można zmienić jego datę, także ustawić datę wcześniejszą. Data w raporcie jest oddzielona od rzeczywistego czasu utworzenia zapisanego w archiwum. Raport PDF zawiera sygnaturę, numerację stron, czas lokalny i UTC oraz pracownika rozpoznanego po UUID sesji. Tryb ekspercki dołącza kolumny jednej dodatkowej tabeli przez zgodny typ i unikalny klucz.

Gdy wybrane kolumny są zbyt szerokie dla strony, PDF rozkłada je na zestawy sąsiednich stron. Każdy zestaw powtarza wybraną kolumnę identyfikującą rekord, a pionowy podział rekordów jest identyczny między zestawami, więc wydruk można czytać obok siebie jak jedną szeroką tabelę. Generator ogranicza raport do 1000 rekordów, 50 kolumn, 30 filtrów oraz 250 000 znaków wartości na raport; przy większym zbiorze zawęź warunki.

Backend zapisuje gotowe pliki w PostgreSQL w tabeli `_lm_reports` i od razu zwraca wygenerowany PDF osobie, która go utworzyła. Przeglądanie i pobieranie dokumentów wymaga uprawnienia „Dokumenty PDF”; ich usuwanie pozostaje dostępne tylko dla administratora. Początkowa retencja dokumentów wynosi 365 dni, a logów 180 dni; administrator może zmienić oba okresy lub wybrać przechowywanie bezterminowe. Retencję dokumentów można też ustawić osobno dla tabel; przy raporcie łączącym tabele obowiązuje najkrótsza reguła. Przeterminowane dokumenty i logi są usuwane raz dziennie. Dziennik można przeglądać i eksportować osobno w trzech trybach; zakres dat i wykonawcę da się zawęzić przed pobraniem CSV.

Obraz backendu zawiera Python 3, ReportLab i fonty DejaVu. Przy uruchomieniu bez Dockera zainstaluj te zależności, ustaw opcjonalnie `ReportPython` na ścieżkę interpretera i `REPORT_FONT_DIR` na katalog z DejaVuSans.ttf i DejaVuSans-Bold.ttf. Aktualizacja wymaga przebudowania backendu i frontendu. Migracja archiwum wykonuje się przy starcie API.
