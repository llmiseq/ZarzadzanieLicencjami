# PostgreSQL

Oba warianty Docker używają PostgreSQL 17. Przy inicjalizacji pustego wolumenu skrypt `initialization/010_create_app_role.sh` nadaje roli aplikacji dostęp do bazy oraz prawo utworzenia tabel w schemacie `public`. API uruchamia migracje EF Core podczas startu, a metadane aplikacji wskazują fizyczne tabele użytkowników.

W wariancie jednokontenerowym API łączy się z PostgreSQL przez loopback. W wariancie wielokontenerowym używa połączenia skonfigurowanego w `ConnectionStrings__Default`, domyślnie z hostem `db` w sieci Compose. Żaden wariant nie publikuje portu PostgreSQL na hoście.

Informacje o trwałych wolumenach i odtwarzaniu zawiera [instrukcja wdrożenia](../docs/TECHNICAL_DOCUMENTATION.md).
