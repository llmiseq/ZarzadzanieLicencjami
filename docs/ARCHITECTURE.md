# Architektura

Nginx serwuje aplikację Angular i przekazuje żądania `/api/` do ASP.NET Core. Aplikacja i API działają pod jednym adresem. Wariant jednokontenerowy zawiera także PostgreSQL 17. Wariant wielokontenerowy uruchamia te same składniki jako osobne usługi.

| Katalog | Odpowiedzialność |
|---|---|
| `frontend/src/app` | Widoki, formularze, stan obszaru pracy i komunikacja HTTP |
| `backend/LicenseManager.Api/Controllers` | Obsługa API i weryfikacja dostępu |
| `backend/LicenseManager.Api/Services` | Operacje na tabelach, sesje, audyt, retencja, raporty i kopie |
| `backend/LicenseManager.Api/Data` | DbContext i migracje schematu systemowego |
| `database/initialization` | Utworzenie roli aplikacji w nowej bazie |
| `deploy` | Uruchomienie składników w jednym kontenerze |

## Przepływ danych

- EF Core zapisuje dane systemowe. `DynamicTableService` używa Npgsql do obsługi fizycznych tabel według metadanych `_lm_tables` i `_lm_columns`. Nazwy są walidowane i cytowane, a wartości przekazywane jako parametry.
- Sesja wiąże konto z rolą i opcjonalnym wpisem pracownika. Uprawnienia do konkretnych tabel i kolumn są sprawdzane przez API. Przejście do kolejnego rekordu w historii ponownie sprawdza dostęp do tabeli docelowej.
- Archiwizacja tabeli zapisuje datę w katalogu `_lm_tables`. Aktywne listy i usługi rekordów pomijają odłożoną tabelę. Fizyczna relacja i przydziały zostają na miejscu, więc przywrócenie polega na wyczyszczeniu daty.
- Akcja archiwizacji tabel z interfejsu korzysta z endpointu archiwum. Starszy `DELETE /tables/{id}` zachowuje zgodność z poprzednimi klientami, ale także ustawia datę archiwizacji i nie usuwa relacji ani wpisów bufora.
- Bufor zapisuje migawki rekordów i terminy ich wygaśnięcia. Dziennik rejestruje wykonane operacje. Załączniki są powiązane z tabelą i kluczem rekordu.
- PDF generuje Python z ReportLab, a archiwum dokumentów jest przechowywane w PostgreSQL. Kopie bazy i tabel tworzą narzędzia PostgreSQL 17. Pliki kopii i klucze uwierzytelniania są w osobnych wolumenach.
- Grupa pracownicza uzupełnia ustawienia widoczności instalacji. Opcjonalny szablon grupy zasila wyłącznie formularz użytkownika. API listy grup pomija w szablonie zarchiwizowane i usunięte tabele. Zapis konta utrwala indywidualne przydziały i to z nich korzysta autoryzacja. Zmiana grupy w profilu oraz zmiana widoczności modułów grupy unieważniają sesje osób objętych zmianą.
- Kontakt ma przełącznik grupowy i wspólne tematy. Zgłoszenie zapamiętuje grupę przy utworzeniu. Rozmowę widzą jej autor i administrator. Filtrowanie powiadomień według grupy wykorzystuje tabele przypisane jej aktywnym członkom.
- Przełączniki widoczności obszaru roboczego są odczytywane przez `GET /api/support/status`. Uprawnienia sprawdzane przez kontrolery API są osobnym mechanizmem. Preferencje przycisków i zapisane widoki są przechowywane w przeglądarce dla danego konta.
- Rozmowy i odpowiedzi są w PostgreSQL. Po archiwizacji termin usunięcia zależy od daty przeniesienia wątku i ustawionej retencji. Dziennik zapisuje zdarzenia i powody zmiany statusu.
- Samouczek korzysta z odizolowanego podglądu aplikacji i przykładowych danych. Wywołania z podglądu nie trafiają do produkcyjnego API.

Migracje EF Core są wykonywane przy uruchomieniu API. Szczegóły startu i przenoszenia danych opisuje [instrukcja wdrożenia](TECHNICAL_DOCUMENTATION.md).

## Gdzie zacząć zmianę

- Zmiany formularza lub widoku zacznij od komponentu Angulara. Kontrakty HTTP dla wspólnych ekranów są w `api.service.ts`. Komponenty z własnym API, takie jak kontakt, deklarują swoje żądania obok widoku.
- Przy zmianie zapisu najpierw znajdź kontroler danego endpointu. Operacje współdzielone są w `Services`. Zachowanie schematu w istniejącej instalacji zmienia kolejna migracja EF Core.
- Ekrany ćwiczeń wybierane są w `tutorial.component.ts` i otwierane przez `openTutorialWorkspace`. Dane i obsługiwane akcje ćwiczeń są w `tutorial-preview.ts`. Lista i kroki są filtrowane po roli, grantach i widoczności modułów. Po odświeżeniu ramka zaczyna od danych początkowych oraz ustawień widoczności przekazanych przez aplikację.
