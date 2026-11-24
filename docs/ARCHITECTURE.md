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
- Bufor zapisuje migawki rekordów i terminy ich wygaśnięcia. Dziennik rejestruje wykonane operacje. Załączniki są powiązane z tabelą i kluczem rekordu.
- PDF generuje Python z ReportLab, a archiwum dokumentów jest przechowywane w PostgreSQL. Kopie bazy i tabel tworzą narzędzia PostgreSQL 17. Pliki kopii i klucze uwierzytelniania są w osobnych wolumenach.
- Samouczek korzysta z odizolowanego podglądu aplikacji i przykładowych danych. Wywołania z podglądu nie trafiają do produkcyjnego API.

Migracje EF Core są wykonywane przy uruchomieniu API. Szczegóły startu i przenoszenia danych opisuje [instrukcja wdrożenia](TECHNICAL_DOCUMENTATION.md).
