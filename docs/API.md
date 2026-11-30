# REST API

Prefiks to `/api`. Chronione endpointy wymagają ciasteczka sesji. Żądania modyfikujące dane wymagają nagłówka `X-ZL-Request: 1`.

| Metoda | Endpoint | Opis | Dostęp |
|---|---|---|---|
| POST | `/auth/login` | Logowanie, aktywacja konta lub odzyskiwanie hasła | Publiczny, limit prób |
| GET | `/auth/password-reset-request/status` | Dostępność próśb o reset hasła | Publiczny |
| POST | `/auth/password-reset-request` | Prośba o reset hasła, bez ujawniania czy konto istnieje | Publiczny, limit IP i raz na 24 godziny dla konta |
| GET/POST | `/admin/workgroups` | Lista grup z liczbą aktywnych członków lub utworzenie grupy z ustawieniami widoczności i szablonem dostępów | Admin |
| PUT | `/admin/workgroups/{id}` | Zapis nazwy, opisu, widoczności modułów i szablonu dostępów. Przypisanie grupy odbywa się przez zapis użytkownika | Admin |
| GET | `/admin/workgroups/{id}/members` | Podgląd aktywnych członków grupy do 25 wierszy lub plik CSV po podaniu `download=true`. Parametr `columns` wybiera pola spośród `firstName,lastName,department,position,group` | Admin |
| GET | `/support/status` | Stan kontaktu, próśb i archiwum kont oraz lista ukrytych modułów | Zalogowany |
| GET/PUT | `/support/settings` | Odczyt i zmiana przełączników modułów, limitu kont, tematów i retencji rozmów | Admin |
| GET | `/support/unread-count` | Liczba nowych rozmów administratora | Admin |
| GET/POST | `/support/tickets` | Lista własnych rozmów lub utworzenie nowej. Administrator może filtrować listę według `groupId` | Zalogowany |
| GET | `/support/tickets/{id}` | Odczyt własnego wątku albo dowolnego wątku administratora | Właściciel/Admin |
| POST | `/support/tickets/{id}/messages` | Odpowiedź w wątku | Właściciel/Admin |
| PATCH | `/support/tickets/{id}` | Zmiana flagi lub statusu z wymaganym powodem, w tym odrzucenie i archiwizacja | Admin |
| GET/PUT | `/notifications/password-reset-requests/settings` | Odczyt i zapis koloru próśb o reset hasła | Admin |
| POST | `/auth/activity` | Potwierdzenie aktywności użytkownika | Zalogowany |
| PUT | `/auth/profile` | Zmiana własnego aliasu | Zalogowany |
| POST | `/auth/password` | Zmiana własnego hasła | Zalogowany |
| POST | `/auth/two-factor/{operation}` | Konfiguracja lub wyłączenie TOTP | Zalogowany |
| GET/PUT | `/auth/session-policy` | Limit bezczynności i wymaganie TOTP dla kont | Admin |
| GET | `/auth/session` | Dane bieżącej sesji | Admin/User |
| POST | `/auth/logout` | Unieważnienie sesji konta | Admin/User |
| POST | `/auth/employees/{id}/reset` | Wydanie hasła tymczasowego i jednorazowych kodów odzyskiwania | Admin |
| POST | `/auth/employees/{id}/renew-recovery` | Odnowienie kodów przy następnym logowaniu | Admin |
| GET | `/admin/password-reset-requests` | Oczekujące prośby o reset hasła | Admin |
| GET | `/admin/password-reset-requests/history` | Ostatnie zatwierdzone i odrzucone prośby wraz z powodem i administratorem | Admin |
| POST | `/admin/password-reset-requests/{id}/resolve` | Decyzja `handled` lub `rejected` wraz z wymaganym powodem | Admin |
| GET | `/admin/employees/archive` | Lista zarchiwizowanych użytkowników | Admin |
| POST | `/admin/employees/{id}/archive` | Archiwizacja konta i unieważnienie sesji | Admin |
| DELETE | `/admin/employees/{id}/permanent` | Trwałe usunięcie konta i jego powiązanych danych | Admin |
| POST | `/admin/employees/{id}/restore` | Przywrócenie konta z archiwum | Admin |
| GET | `/tables/archive` | Lista tabel odłożonych do archiwum | Admin |
| POST | `/tables/{id}/archive` | Odłożenie tabeli z zachowaniem danych, struktury i uprawnień | Admin |
| POST | `/tables/{id}/restore` | Przywrócenie tabeli do obszaru pracy | Admin |
| POST | `/tables/{id}/copy` | Kopiowanie struktury i opcjonalnie danych | Admin |
| GET/PUT | `/tables/{id}/backups/settings` | Konfiguracja harmonogramu kopii tabeli | Admin |
| GET/POST | `/tables/{id}/backups` | Lista kopii lub utworzenie nowej | Admin |
| GET | `/tables/{id}/backups/{fileName}` | Pobranie archiwum PostgreSQL | Admin |
| GET | `/health` | Liveness | publiczny |
| GET | `/tables` | Lista tabel dostępnych dla aktora | Admin/User |
| POST | `/tables` | Utworzenie fizycznej tabeli i metadanych | Admin |
| PATCH | `/tables/{id}` | Zmiana nazwy i opisu tabeli | Admin |
| GET | `/tables/{id}/rows` | Paginacja, tekstowe search, sort, filtry JSON | Admin/grant |
| GET | `/tables/{id}/view-settings` | Ustawienia kolumn, filtra aktywności i powiązań (widoczne tylko powiązania do tabel z grantem) | Admin/grant |
| PUT | `/tables/{id}/view-settings` | Zapis ustawień wyświetlania i relacji historii | Admin |
| GET | `/tables/{id}/rows/{key}/history` | Rekordy z powiązanych tabel, z ponownym sprawdzeniem dostępu | Admin lub grant tabeli i `records.history` |
| GET | `/tables/{id}/export` | CSV z ochroną przed formułami; przyjmuje search/sort/descending/filters, limit 100 000 wierszy | Admin/grant |
| POST | `/tables/{id}/rows` | Dodanie rekordu | Admin lub grant tabeli i `records.create` |
| PUT | `/tables/{id}/rows/{key}` | Zmiana rekordu po PK | Admin lub grant tabeli i `records.edit` |
| DELETE | `/tables/{id}/rows/{key}` | Usunięcie rekordu po PK | Admin lub grant tabeli i `records.delete` |
| GET | `/tables/{id}/rows/{key}/activity` | Historia operacji i zasoby rekordu | Admin lub grant tabeli i `records.history` |
| POST | `/tables/{id}/rows/archive-batch` | Atomowa aktualizacja starych rekordów i dodanie nowych, 1–100 par | Admin lub grant `records.archive` do tabeli |
| GET | `/tables/{id}/archive-config` | Odczyt reguł archiwizacji potrzebnych do akcji w tabeli | Admin lub grant `records.archive` do tabeli |
| PUT | `/tables/{id}/archive-config` | Zapis ustawień edycji i automatycznych wartości archiwizacji | Admin |
| POST | `/tables/{id}/columns` | Dodanie kolumny | Admin |
| DELETE | `/tables/{id}/columns/{name}?confirmDataLoss=true` | Usunięcie kolumny i wartości | Admin |
| PATCH | `/tables/{id}/columns/{name}/rename` | Zmiana nazwy, body `{ "newName": "..." }` | Admin |
| PATCH | `/tables/{id}/columns/{name}/type` | Zmiana typu; niemożliwe konwersje i duplikaty naruszające UNIQUE stają się NULL; odpowiedź raportuje liczbę wyczyszczonych wartości | Admin |
| PATCH | `/tables/{id}/columns/order` | Zapis kolejności kolumn, body jest listą nazw kolumn. Nowa kolejność obowiązuje w widoku, edycji i eksporcie | Admin |
| PATCH | `/tables/{id}/columns/{name}/properties` | Zmiana PK/NULL/UNIQUE/default | Admin |
| DELETE | `/tables/{id}?confirmDataLoss=true` | Zgodność ze starszymi klientami; przenosi tabelę do archiwum, zachowując dane i uprawnienia | Admin |
| GET/POST | `/admin/employees` | Lista/tworzenie katalogu pracowników | Admin |
| PUT/DELETE | `/admin/employees/{id}` | Edycja/usunięcie pracownika | Admin |
| GET | `/admin/audit?page=1&pageSize=500` | Wpisy audytu (UI pokazuje maks. 500 najnowszych) | Admin |
| GET | `/access/me` | Uprawnienia funkcjonalne bieżącego aktora | Admin/User |
| GET | `/notifications` | Dopasowania reguł powiadomień z tabel dostępnych aktorowi | Admin lub uprawnienie `notifications.view` |
| GET/PUT | `/notifications/rules` | Odczyt i zapis powiadomień z własnymi poziomami `{label,color,lessThanDays}` (maks. 12) | Admin |
| GET/PUT | `/notifications/interaction-rules` | Reguły zdarzeń w grupach activity/data/security z progiem wystąpień, rekordów i oknem czasu | Admin |
| GET | `/notifications/interactions` | Dopasowane zdarzenia i incydenty, oceniane oddzielnie dla wykonawcy | Admin |
| GET | `/admin/change-buffer` | Niewygasłe wpisy bufora | Admin lub `records.restore` i grant tabeli |
| POST | `/admin/change-buffer/{id}/restore` | Cofnięcie operacji albo odtworzenie rekordu | Admin lub `records.restore` i grant tabeli |
| GET | `/admin/change-buffer/{id}/logs` | Zdarzenia związane z wpisem bufora | Admin lub `records.restore` i grant tabeli |
| GET/PUT | `/settings/general` | Odczyt/zapis lokalizacji, retencji i buforów; `dataBufferDays` (1–30) oraz `modificationBufferDays` (1–365), domyślnie 3 | Admin (PUT) |

Konfiguracja archiwizacji jest pełną listą reguł dla niekluczowych kolumn. `isEditable` udostępnia pole w formularzu starego rekordu; `isNewEditable` udostępnia je w formularzu nowego rekordu. Obie opcje domyślnie są wyłączone:

```json
[
  { "columnName": "active", "isEditable": true, "isNewEditable": false, "isAutomated": true, "defaultValue": false },
  { "columnName": "assigned_to", "isEditable": false, "isNewEditable": true, "isAutomated": false, "defaultValue": null }
]
```

`isEditable` domyślnie wynosi `false`. Widoczność pola do ręcznej edycji jest niezależna od automatyzacji: automat może działać także wtedy, gdy pole jest ukryte przed użytkownikiem. Reguła może wpisać stałą wartość albo skopiować wartość zgodnego pola tego samego rekordu. Przygotowanie nowego rekordu działa niezależnie przez `newRecordAction`.

### Tworzenie tabeli

```json
{
  "name": "licenses_service",
  "description": "Licencje aplikacji",
  "columns": [
    { "name": "id", "dataType": "BIGINT", "isPrimaryKey": true, "isAutoIncrement": true, "isNullable": false, "isUnique": false },
    { "name": "license_key", "dataType": "TEXT", "isNullable": false }
  ]
}
```

### Odczyt i filtry

Query: `page`, `pageSize` (1–200), `search`, `sort`, `descending`, `filters` i `filterLogic`. Wyszukiwanie fragmentowe dopasowuje tekstową reprezentację kolumn. Kreator zapytań wysyła warunki w JSON, na przykład:

```json
[
  { "column": "nazwa_licencji", "operator": "contains", "value": "Adobe" },
  { "column": "wazna_do", "operator": "gte", "value": "2026-01-01" }
]
```

Obsługiwane operatory to `eq`, `neq`, `contains`, `startsWith`, `endsWith`, `gt`, `gte`, `lt`, `lte`, `isEmpty` i `isNotEmpty`. Operatory tekstowe są dostępne dla tekstu, porównania zakresowe dla liczb i dat, a porównania równości dla pozostałych typów. `filterLogic=AND` wymaga spełnienia wszystkich warunków, `OR` dowolnego z nich. Tekst wyszukiwania pozostaje łączony z grupą filtrów przez AND. Backend waliduje nazwy kolumn i rodzaje operatorów oraz parametryzuje wartości.

Starszy format mapy filtrów jest nadal akceptowany dla zakresów: `nazwa__from`/`nazwa__to` dla dat i `nazwa__min`/`nazwa__max` dla liczb. Odpowiedź ma `items`, `page`, `pageSize`, `total`.

Wszystkie nazwy tabel/kolumn pochodzą z metadanych i przechodzą walidację. Zmiana typu zwraca `{ "clearedValues": 2, "nullabilityRelaxed": true, "defaultRemoved": false }`. Jeśli konieczne jest wyczyszczenie wartości w kolumnie `NOT NULL`, jej ograniczenie zostaje poluzowane i odnotowane w odpowiedzi. Nie można wyczyścić niepasujących lub zduplikowanych po konwersji wartości klucza głównego. Szczegółowe formaty błędów to `{ "message": "..." }`; odpowiednio 400, 403, 404 lub ogólny 500.

Uprawnienia do tabel i funkcji są zapisywane razem z pracownikiem przez `POST /admin/employees` i `PUT /admin/employees/{id}`. Body zawiera `tableIds: ["<UUID tabeli>"]` oraz listę uprawnień: `records.edit`, `records.archive`, `export.csv`, `export.pdf`, `export.expert`, `archive.documents`, `archive.logs`, `notifications.view`. Serwer sam generuje UUID pracownika i zwraca go w odpowiedzi. Lista pracowników (`GET /admin/employees`) zwraca też granty oraz `permissionsJson`. Administrator omija ograniczenia funkcjonalne; tabela nadal musi być przydzielona pracownikowi, aby mógł zobaczyć jej dane.

`GET /api/admin/audit/simulate/{employeeId}` (Admin) zwraca bieżące funkcje pracownika, tabele, widoczne kolumny, domyślny filtr aktywności, liczbę pasujących rekordów i próbkę do pięciu wierszy. To symulacja obecnych grantów; system nie wersjonuje historycznych przydziałów, więc nie rekonstruuje stanu dostępu w chwili zdarzenia. `GET /api/admin/audit/preview` (Admin lub `archive.logs`) pozwala przeglądać kto, kiedy i co zrobił, z filtrami daty, wykonawcy i frazy. Eksport CSV obejmuje operatora, UUID, dział, operację i zapisane szczegóły.

`POST /tables/{id}/rows/archive-batch` przyjmuje listę elementów `{ key, archivedValues, newValues }`. Wymaga automatycznego klucza głównego. Backend aktualizuje wskazany istniejący wiersz polami `archivedValues` bez zmiany ID, a następnie tworzy nowy wiersz z `newValues` i zwraca wygenerowane identyfikatory. Cała paczka działa w jednej transakcji PostgreSQL; błąd pojedynczego zapisu wycofuje wszystkie zmiany. Błędy ograniczeń unikalności i wymaganych pól zwracają czytelny komunikat 400. Limit wynosi 100 par rekordów.

Widok dziennika grupuje zdarzenia według lokalnego dnia, pracownika, a następnie sesji oddzielonych przerwą dłuższą niż 30 minut. Każda czynność ma krótki opis i osobny widok szczegółów. API zwraca imię i nazwisko, dział oraz UUID, jeśli wpis zawiera identyfikator `employee_id` powiązany z katalogiem pracowników. Bez takiego powiązania UI pokazuje „Administrator”; nazwa testowa nie jest używana jako tożsamość audytowa. Szczegóły zmian rekordów zawierają nazwy zmienionych pól, bez ich wartości.

Reguła pola w `archive-config` może zawierać `sourceColumnId` (UUID pola oryginału zamiast stałej wartości dla starego rekordu) oraz `newRecordAction` dla nowego rekordu. Przykładowa akcja ustawiająca wartość to `{"mode":"set","value":false}`. Przy kopiowaniu podaj `{"mode":"copy","sourceColumnId":"<UUID kolumny>"}`. W obu etapach źródłem jest rekord sprzed archiwizacji. Pola źródłowe muszą pochodzić z tej samej tabeli, mieć zgodny typ i dopuszczać puste wartości tylko wtedy, gdy pozwala na nie cel. Brak akcji dla nowego rekordu oznacza kopiowanie danego pola z wersji po edycji. PUT przyjmuje reguły dla wszystkich aktualnych pól z pominięciem klucza głównego i kolumn automatycznych.

`PUT /tables/{id}/view-settings` przyjmuje na przykład:

```json
{
  "activeColumnName": "czy_aktualne",
  "activeOnlyByDefault": true,
  "visibleColumns": ["id", "nazwa_hosta", "licencja_bazowa"],
  "historyRelations": [
    { "targetTableId": "<UUID tabeli archiwum>", "sourceColumnName": "nazwa_hosta", "targetColumnName": "nazwa_hosta", "label": "Historia licencji", "conditionColumnName": "czy_aktualne", "conditionOperator": "eq", "conditionValue": "true" }
  ]
}
```

`targetTableId` może wskazywać tę samą tabelę albo inną. `sourceColumnName` i `targetColumnName` wskazują pola o tym samym typie; równe wartości łączą rekordy. Ikona historii oraz endpoint historii są dostępne wyłącznie dla aktywnego rekordu: API używa skonfigurowanego `activeColumnName`, a gdy go nie ma, rozpoznaje typowe nazwy pól aktywności (`czy_aktualne`, `is_current`, `active`, `is_active`, `aktywne`). Opcjonalne `conditionColumnName`, `conditionOperator` (`eq`, `neq`, `isEmpty`, `isNotEmpty`) i `conditionValue` mogą dodatkowo ograniczyć wyświetlanie ikony przy rekordzie z wypełnionym polem źródłowym. Jeśli warunek „jest puste” wskazuje bezpośrednio to pole, aplikacja odczytuje go jako „nie jest puste”. Warunek ikony obowiązuje tylko przy rekordzie startowym. Po otwarciu historii wyszukiwanie przechodzi również przez rekordy archiwalne. Dla `eq` i `neq` można podać stałą `conditionValue` albo `conditionSourceColumnName`, aby porównać dwa pola tego samego rekordu bez przepisywania wartości. Endpoint historii przechodzi rekurencyjnie po regułach przypisanych do każdej odwiedzanej tabeli. Zatrzymuje cykle i powtórzenia rekordów; dla bezpieczeństwa zwraca maksymalnie 1000 rekordów, maksymalnie 100 dopasowań z jednego kroku i oznacza wynik jako ograniczony. Każdy odczyt tabeli docelowej ponownie sprawdza grant pracownika. Gdy włączony jest widok aktywnych rekordów, API dokłada warunek `TRUE` poza grupą filtrów użytkownika i stosuje go również do eksportu. Parametr `includeInactive=true` pozwala uprawnionemu czytelnikowi wyświetlić również nieaktywne pozycje. Widoczne kolumny w interfejsie można tymczasowo zmienić; przycisk czyszczenia przywraca konfigurację administratora.

### Dokumenty PDF

- `POST /api/reports` przyjmuje `tableId`, `title`, tablicę nazw `columns`, opcjonalne `search`, `filters`, `filterLogic` (`AND`/`OR`), `showHeaders`, `orientation` (`landscape`/`portrait`), `paper` (`A4`/`A3`), `reportDateTimeLocal` w formacie `yyyy-MM-ddTHH:mm` oraz opcjonalne `join` z polami `tableId`, `sourceKey`, `targetKey`, `columns`. Filtry mają format listy `{ "column": "data", "operator": "gte", "value": "2026-01-01" }`; obsługiwane operatory zależą od rodzaju kolumny i są walidowane przez API. Zwraca gotowy plik PDF; zapisuje jego kopię archiwalną. Pola powiązania wymagają zgodnego typu, a docelowe pole musi być unikalne. Brak dopasowania zachowuje rekord główny. Limit wynosi 1000 rekordów, 50 kolumn, 30 filtrów i 250 000 znaków wartości.
- `GET /api/settings/general` odczytuje globalną strefę, listę miejscowości i domyślne retencje. `PUT /api/settings/general` (Admin) przyjmuje `locationName`, `timeZoneId`, `reportRetentionDays`, `auditRetentionDays`, `dataBufferDays` oraz `modificationBufferDays`; wartość `null` dla retencji oznacza bezterminowe przechowywanie. Bufor zapisuje poprzedni stan modyfikowanego rekordu i pełną kopię usuwanego wiersza. Wpisy wygasają zgodnie z ustawionym okresem. Użytkownik z `records.restore` widzi wpisy dla przypisanych tabel. Migawki wartości na liście są dostępne dla administratora. Zasoby usuniętego rekordu pozostają związane z jego kluczem w okresie odzyskiwania.
- PDF zawiera sygnaturę dokumentu, numer strony i łączną liczbę stron, czas raportu w wybranej strefie i UTC oraz imię i nazwisko pracownika pobrane z `employee_id` w sesji; dział jest dodawany, jeśli jest dostępny. Bez przypisanej tożsamości dokument oznacza „Administrator”. Datę raportu można ustawić wstecz. Artykuł archiwum zapisuje rzeczywistą chwilę utworzenia niezależnie od daty wydrukowanej w raporcie. Szerokie raporty dzielą kolumny na kolejne zestawy stron, powtarzając pole identyfikujące wiersz. Rekordy na kolejnych zestawach mają zgodne pionowe podziały.
- `GET /api/reports` udostępnia listę, `GET /api/reports/{id}` pobiera plik, a `GET /api/reports/{id}/preview` otwiera jego podgląd. API sprawdza uprawnienie do akcji i uprawnienia do danych raportu.
- `GET /api/admin/documents` zwraca dokumenty dostępne na podstawie uprawnień do dokumentów lub dziennika. `DELETE /api/admin/documents/{id}` wymaga roli Admin. `GET/PUT /api/admin/documents/retention` pobiera i zapisuje reguły per tabela. Brak nadpisania per tabela oznacza regułę globalną; `retentionDays:null` w nadpisaniu oznacza przechowywanie bezterminowe.
- `GET /api/admin/audit/export` dostępny jest dla Admina lub osoby z uprawnieniem `archive.logs`; CSV pokazuje wykonawcę, UUID, dział, czynność, tabelę i szczegóły. Limit wynosi 100 000 wpisów. PDF jest dostępny pod `/api/admin/audit/export/pdf` z limitem 10 000 wpisów. Podgląd oraz oba eksporty obsługują filtry daty, wykonawcy, frazy, operacji i tabeli.
- Dokumenty są sprawdzane codziennie. Dla raportu obejmującego kilka tabel używany jest najkrótszy termin retencji spośród jego tabel.

### Pełne kopie zapasowe

Ścieżki poniżej mają prefiks `/api/admin/backups`.

| Metoda i ścieżka | Opis |
|---|---|
| GET `/` | Dostępne pliki dla osób z uprawnieniami do kopii |
| POST `/create`, GET/PUT `/settings` | Utworzenie kopii, odczyt lub zapis harmonogramu przez administratora |
| GET `/{fileName}/download` | Pobranie kopii z uprawnieniem `backups.download` |
| POST `/{fileName}/preview`, POST `/compare` | Podgląd i porównanie z uprawnieniem `backups.preview` |
| GET `/preview/{token}/table`, DELETE `/preview/{token}` | Odczyt stronicowanych wierszy po potwierdzeniu kodem lub zamknięcie podglądu |
| POST `/restore/challenge` | Wydanie kodu dla celu `saved` albo `upload` |
| POST `/{fileName}/restore`, POST `/restore` | Odtworzenie kopii przechowywanej przez instalację lub przesłanie pliku odpowiadającego takiej kopii. Każda akcja ma osobne uprawnienie i wymaga jednorazowego kodu. |

Przy przesyłaniu kopii obowiązuje także limit rozmiaru żądania proxy. Do odtwarzania większych plików dostępnych na serwerze użyj ścieżki dla zachowanej kopii.


Widoki przeglądania i eksportu są preferencjami przeglądarki, a nie danymi serwera. Klucz zawiera rolę, identyfikator użytkownika i tabelę, dlatego zapisane widoki pozostają indywidualne i nie wymagają zmian API ani migracji bazy.

Pole `workgroupId` w żądaniu tworzenia lub edycji użytkownika ustawia jego grupę. Wartość `null` oznacza brak grupy. Tabele, kolumny i uprawnienia użytkownika są przekazywane osobno. Administrator może zapisać w grupie opcjonalne `accessTemplate` z listami `tableIds` i `permissions`. Dwie puste listy oznaczają szablon bez dostępów, a `null` wyłącza szablon. Odczyt listy grup zwraca wyłącznie aktywne tabele w szablonie. Kreator przekazuje końcowe wybory wraz z danymi konta.
