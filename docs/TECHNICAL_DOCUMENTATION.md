# Wdrożenie i utrzymanie LKMS

## Warianty uruchomienia

| Plik | Usługi | Porty hosta |
|---|---|---|
| `compose.single.yml` | Jeden kontener z Nginx, API i PostgreSQL 17 | WWW na `127.0.0.1:4200` |
| `docker-compose.yml` | Osobne kontenery WWW, API i PostgreSQL 17 | WWW na `127.0.0.1:4200`, API na `127.0.0.1:8080` |

Pierwsze uruchomienie opisuje [README](../README.md). Obie konfiguracje stosują te same migracje, reguły dostępu i zadania kopii. Aby zmienić domyślny port WWW, ustaw `FRONTEND_HOST_PORT`.

W istniejącej instalacji zachowaj dotychczasowy plik Compose i nazwę projektu. Wariant jednokontenerowy ma własną nazwę projektu `zl-standalone` i własne wolumeny. Wartości początkowe `POSTGRES_*` służą do inicjalizacji pustego wolumenu. Zmiana hasła w `.env` wymaga oddzielnej zmiany odpowiadającej mu roli w PostgreSQL.

W trybie jednokontenerowym PostgreSQL i API nasłuchują wyłącznie wewnątrz kontenera na adresie loopback. Nginx udostępnia Angular i przekazuje `/api/` do API. Serwer uruchamia migracje po starcie bazy, a Compose sprawdza `/api/health` przez Nginx. Status gotowości oznacza uruchomienie aplikacji, a przegląd funkcji bazodanowych jest częścią odbioru.

## PostgreSQL na osobnym serwerze

API korzysta z PostgreSQL wskazanego przez `ConnectionStrings__Default` (sterownik Npgsql), więc baza może działać poza Dockerem i poza serwerem aplikacji. W pliku `.env` ustaw adres osiągalny z procesu API, na przykład:

```dotenv
ConnectionStrings__Default=Host=db.example.internal;Port=5432;Database=license_manager;Username=license_app;Password=UZUPELNIJ;SSL Mode=VerifyFull;Root Certificate=/ścieżka/do/ca.crt
```

Utwórz wcześniej bazę i rolę aplikacji w PostgreSQL. Zezwól na połączenia z adresu serwera aplikacji w zaporze i `pg_hba.conf`, skonfiguruj certyfikat TLS oraz przechowuj hasło w chronionej konfiguracji wdrożenia. Migracje schematu wykonują się przy uruchomieniu API.

Plik `docker-compose.yml` nadal definiuje lokalną usługę `db` i uruchomi jej kontener, choć po zmianie `Host` API będzie korzystało z zewnętrznego serwera. Wariant `compose.single.yml` zawsze uruchamia PostgreSQL w swoim kontenerze i służy do instalacji lokalnej. Kopie i ich podgląd powinny być skonfigurowane oraz sprawdzone dla właściwego serwera bazy; operacje podglądu wymagają osobnych danych administratora bazy w `Backup__PreviewUsername` i `Backup__PreviewPassword`.

## Produkcja

1. Zabezpiecz `.env` i pliki kopii. Ustaw `ASPNETCORE_ENVIRONMENT=Production` oraz `ZL_ALLOW_LOCAL_HTTP=false`.
2. Udostępnij aplikację przez zaufany reverse proxy pod jednym adresem HTTPS. Skieruj ruch WWW i `/api/` na opublikowany port WWW. Skonfiguruj TLS, HSTS oraz limity na brzegu sieci zgodnie z zasadami środowiska.
3. Po wydaniu danych pierwszego administratora usuń ewentualny jednorazowy sekret `ZL_BOOTSTRAP_PASSWORD`. Wydaj go tylko w prywatnym terminalu i postępuj zgodnie z [zasadami bezpieczeństwa](SECURITY.md).
4. Sprawdź logowanie i wylogowanie, ustawienia 2FA, dostęp pracownika z ograniczonymi grantami, odczyt i zapis rekordów, generowanie PDF oraz utworzenie i odczyt kopii.

## Aktualizacja, logi i zatrzymanie

Poniższe polecenia dotyczą wariantu jednokontenerowego:

```sh
docker compose -f compose.single.yml ps
docker compose -f compose.single.yml logs --tail 100 app
docker compose -f compose.single.yml up -d --build --wait
docker compose -f compose.single.yml down
```

Przed aktualizacją zrób kopię trzech wolumenów. Polecenie `down` zachowuje wolumeny. Opcja `down -v` je kasuje. Śledź w logach start PostgreSQL, migracje, renderer PDF i zadania kopii. Gdy interfejs podaje identyfikator zgłoszenia, użyj go do znalezienia wpisu w logach serwera.

Aby odzyskać konto administratora w wariancie jednokontenerowym, uruchom `docker compose -f compose.single.yml exec --user app app zl-api --reset-admin-account`. W wariancie wielokontenerowym użyj `docker compose exec backend dotnet LicenseManager.Api.dll --reset-admin-account`. Polecenie wydaje nowe dane tymczasowe, nowy zestaw kodów odzyskiwania oraz unieważnia dotychczasowe sesje, kody i konfigurację TOTP tego konta. Zapisz wszystkie dane z terminala w bezpiecznym miejscu. Do wydania pierwszego konta użyj argumentu `--create-admin-account`.

## Dane i przeniesienie istniejącej instalacji

| Wolumen | Zawartość |
|---|---|
| `postgres_data` | Rekordy, metadane, konta, uprawnienia, pliki raportów i załączniki |
| `backup_data` | Pliki kopii dostępne w aplikacji |
| `authentication_keys` | Klucze ASP.NET Core Data Protection używane m.in. do odszyfrowania sekretów TOTP |

Kopia pełna tworzona w interfejsie pomija poświadczenia. Kopia pojedynczej tabeli obejmuje relację PostgreSQL. Do przeniesienia całej instalacji zachowaj spójny, zaszyfrowany eksport operatorski PostgreSQL wraz z rolami, zawartość katalogu kopii oraz klucze uwierzytelniania. Przećwicz odtworzenie w osobnym projekcie i sprawdź logowanie, liczby rekordów, uprawnienia i załączniki przed przełączeniem ruchu.

Wariant wielokontenerowy używa obrazu Alpine dla bazy, a jednokontenerowy pakietów PostgreSQL na Ubuntu. Do zmiany wariantu stosuj logiczny eksport i odtworzenie PostgreSQL. Zachowaj dotychczasowe wolumeny do potwierdzenia odbioru. Rejestr operacji i kopie trzymaj także poza hostem aplikacji.

## Kontrola po wdrożeniu

Po aktualizacji do 1.5.2 otwórz „Moduły i komunikacja” na koncie administratora. Ten ekran odczytuje ustawienia modułów zapisane przez nową migrację. Po każdej zmianie widoczności sprawdź menu na koncie z typowymi uprawnieniami.

- `GET /api/health` zwraca status 200.
- Pierwsze logowanie wymaga ustawienia własnego hasła, a wylogowanie unieważnia używaną sesję.
- Uprawnienia do kolumn, historii, dokumentów i kopii działają na koncie pracownika z ograniczonym dostępem.
- Usunięcie i przywrócenie testowego rekordu zachowuje powiązane zasoby w okresie retencji. Operację widać w dzienniku.
- Archiwizacja testowej tabeli ukrywa ją w aktywnych widokach bez utraty danych i uprawnień; przywrócenie z archiwum udostępnia ją ponownie.
- `Esc` zamyka widoczne okna dialogowe, a `Enter` uruchamia aktywną akcję formularza lub przechodzi dalej w kreatorze.
- Próbna kopia otwiera się w podglądzie. Odtwarzanie przećwicz w wydzielonej instalacji.
