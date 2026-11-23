# PostgreSQL

Obraz PostgreSQL tworzy konto `POSTGRES_USER` jako administratora wyłącznie do inicjalizacji. `initialization/010_create_app_role.sh` tworzy osobne konto aplikacji (`POSTGRES_APP_USER`) bez roli superusera i udziela mu połączenia oraz `USAGE, CREATE` w `public`. Ustaw silne, odrębne sekrety przez zmienne środowiskowe. API używa tylko konta aplikacji. Schemat systemowy jest tworzony przez migrację EF Core `InitialSystemSchema` przy starcie API. Tabele `_lm_*` zawierają metadane kreatora, katalog pracowników, granty i audyt. Fizyczne tabele użytkownika znajdują się w `public`, z nazwami zarejestrowanymi w `_lm_tables`.

Folder `initialization/` jest montowany do `/docker-entrypoint-initdb.d` dla dodatkowych skryptów inicjalizacji nowych wolumenów. Nie umieszczaj tam sekretów. PostgreSQL nie publikuje portu hosta w konfiguracji Compose. Kopie zapasowe oraz migracje w środowisku produkcyjnym wymagają kontrolowanego procesu.
