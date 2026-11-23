# Architektura

## Przepływ

Angular korzysta wyłącznie z REST API. ASP.NET Core udostępnia systemowe encje przez EF Core, a `DynamicTableService` zarządza fizycznymi tabelami PostgreSQL przez Npgsql. Metadane (`_lm_tables`, `_lm_columns`) są źródłem prawdy dla nazw i struktury; nie ma endpointu przyjmującego dowolny SQL.

```text
Angular → ASP.NET Core Controllers → DynamicTableService → PostgreSQL (dynamiczne tabele)
                                      ↘ EF Core → _lm_* (metadane, pracownicy, granty, ustawienia widoku, audyt)
```

## Dynamiczny schemat

- Nazwy tabel i kolumn przechodzą walidację allow-list regex i rezerwację prefiksu `_lm_`.
- Typ jest mapowany ze ścisłej mapy kodu na typ PostgreSQL.
- Identyfikatory są cytowane przez backend, wartości rekordów są parametrami Npgsql.
- Kreator wykonuje tylko kontrolowane `CREATE TABLE`, `ALTER TABLE` i `DROP TABLE/COLUMN`.
- Metadane są utrwalane w EF Core; przy błędzie zapisu metadanych po utworzeniu tabela jest sprzątana.
- Operacje rekordów wymagają klucza głównego; stronicowanie ma limit.

## Odpowiedzialności katalogów

- `frontend/src/app`: widoki, modele DTO, wywołania API i nagłówki lokalnego trybu testowego.
- `backend/LicenseManager.Api/Controllers`: transport HTTP i wymagane role.
- `Services`: reguły dynamicznego DDL/DML, uprawnień, audytu i retencji.
- `Data`: DbContext i migracje systemowego schematu.
- `database`: pliki inicjalizacyjne i dokumentacja połączenia.

Katalog pracowników nie jest kontem uwierzytelniającym. Granty wiążą rekord katalogowy z metadanymi tabeli.

Konfiguracja wyświetlania jest przechowywana per tabela w `_lm_table_view_settings`: wskazuje domyślne kolumny, opcjonalny filtr aktywności oraz powiązania historii. Powiązania korzystają z typowanych nazw kolumn, a nie dowolnego SQL. Endpoint historii przechodzi po tych powiązaniach rekurencyjnie, pomija już odwiedzone rekordy, ogranicza wielkość odpowiedzi i ponownie sprawdza uprawnienia przy odczycie każdej tabeli docelowej.

## Uruchamianie i wdrożenie

Compose uruchamia trzy usługi; baza jest osiągalna w sieci Compose i nie ma opublikowanego portu hosta. Elementy można uruchamiać oddzielnie, przekazując API connection string i CORS, a frontend adres API. Migracje schematu systemowego uruchamia backend na starcie. Produkcyjne wdrożenie powinno mieć kontrolowanego operatora migracji i osobne runtime uprawnienia DB.

Migracja `InitialSystemSchema` ustanawia systemowe tabele. `SnapshotBaseline` nie wykonuje DDL; dostarcza pełny snapshot EF, z którego kolejne migracje mogą bezpiecznie wyliczać różnice.
