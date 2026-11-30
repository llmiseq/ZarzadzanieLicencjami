# Historia zmian

## Rebranding — SZKL
- Nazwa widoczna w aplikacji to **SZKL — System Zarządzania Kluczami Licencyjnymi**. Zmiana obejmuje ekran logowania, nagłówki, tytuł karty przeglądarki, raporty i dokumenty do wydruku.

## 1.5.2 — 2026-11-30

- Archiwizacja z katalogu tabel przenosi tabelę do **Archiwum → Tabele**, zachowując dane i uprawnienia. Starszy endpoint usuwania tabel również kieruje do archiwum, zamiast usuwać dane.
- Doprecyzowano, że bufor odzyskiwania obejmuje rekordy, a całe tabele przywraca się z osobnego archiwum.
- Dodano obsługę `Esc` do zamykania aktywnego okna oraz `Enter` do uruchamiania akcji lub przechodzenia dalej w formularzach.
- Poprawiono zawijanie filtrów bufora i dopasowanie paneli do wąskich ekranów.

## 1.5.1

- Dodano eksport aktywnych członków grupy z wyborem kolumn i opcjonalnym podglądem. Zmniejszono szerokość i odstępy panelu grup.

- Kreator oznacza tabele z szablonu grupy i zachowuje indywidualne wybory. Zapisane tabele widać w katalogu użytkowników.
- Dodano szablony tabel i uprawnień grup roboczych. Wybór grupy uzupełnia formularz nowego użytkownika, a dostęp istniejących kont zmienia się dopiero po zatwierdzeniu edycji.
- Dodano grupy pracownicze z widocznością modułów oraz filtrami zgłoszeń i powiadomień. Grupę przypisuje się w profilu użytkownika, z indywidualnym dostępem do tabel i czynności.

- Dodano osobny kafelek do archiwizacji i przywracania całych tabel oraz ćwiczenie w samouczku.

- Uzupełniono samouczek i przykładowe dane o moduły, kontakt, obsługę próśb oraz ustawienia przycisków.

- Dodano przełączniki widoczności modułów i rozwijaną konfigurację.
- Przywrócono dostęp do danych logowania i osobną akcję usuwania konta.
- Dodano wybór między ikonami a tekstem na przyciskach akcji i odrzucanie zgłoszeń z podaniem powodu.

## Powiadomienia i kontakt z administratorem

- Dodano osobne przełączniki kontaktu, próśb o reset hasła i archiwum kont w ustawieniach administratora.

- Rozbudowano kontakt do rozmów: dodano konfigurowalne tematy, filtrowanie, archiwum i automatyczne odświeżanie. Administrator widzi licznik nowych rozmów.
- Dodano automatycznie zapisywany limit aktywnych kont użytkowników. Limit jest opcjonalny i sprawdzany przy tworzeniu konta.
- Uporządkowano zarządzanie kontami: strona główna prowadzi do katalogu lub próśb, historia decyzji jest pod prośbami, a archiwum kont jest dostępne w sekcji Archiwum.
- Dodano zakładkę historii obsłużonych i odrzuconych próśb o reset hasła oraz osobny kafelek ustawień kontaktu z administratorem.
- Uaktywniono na ekranie odzyskiwania prośbę o reset hasła; jest wyróżniona czerwienią i prosi o login, jeśli pole jest puste.
- Administrator otwiera profil z katalogu przyciskiem „Otwórz użytkownika”; archiwizację wykonuje ikoną archiwum w wierszu konta. Prośby o reset nadal wymagają podania powodu obsłużenia lub odrzucenia.
- Reset danych logowania wydaje jednorazowo nowe kody odzyskiwania. Login, hasło tymczasowe i kody są wyświetlane razem tylko w dokumencie przekazywanym użytkownikowi.
- Archiwizacja zachowuje dane i uprawnienia, blokuje logowanie oraz unieważnia aktywne sesje. Konto można przywrócić z archiwum.
- Prośby, decyzje, reset danych logowania i operacje archiwizacji są zapisywane w dzienniku zdarzeń, który można eksportować.
- Rejestrowane są też działania w module zgłoszeń, bez kopiowania treści wiadomości do dziennika.
- Dodano prośby o reset do powiadomień administratora i ustawienie ich koloru.
- Dodano opcjonalny moduł rozmów z administratorami: wątki odpowiedzi, filtrowanie, flagowanie, oznaczanie jako zrobione i archiwizację z wymaganym powodem w osobnym oknie. Archiwum rozmów znajduje się w sekcji Archiwum, a jego retencję administrator ustawia w dniach. Zmiany modułu, tematów, limitu kont i retencji zapisują się automatycznie.

## Odzyskiwanie konta i kod 2FA

- Uporządkowano ekran kodu 2FA i dodano instrukcję użycia Google Authenticator, Microsoft Authenticator lub aplikacji zgodnej z TOTP.
- Dodano ekran „Nie pamiętam hasła”: prowadzi do kodu odzyskiwania albo pozwala poprosić administratora o reset hasła.
- Dodano administratorowi listę oczekujących próśb z limitem jednej prośby na konto na 24 godziny i limitem żądań z adresu IP. Prośba nie zmienia hasła automatycznie.

## Widoki eksportu

- Dodano panel zapisanych widoków w eksporcie danych. Układ jest oddzielny dla użytkownika i tabeli, współdzieli magazyn z widokami przeglądania i obejmuje filtry, pola oraz ustawienia aktywności.
- Uzupełniono instrukcję obsługi o zapis i stosowanie widoków eksportu.

## Poprawki formularzy

- Poprawiono zapis i edycję liczb przesyłanych z formularzy jako tekst, bez utraty dokładności BIGINT.
- Dodano komunikaty wskazujące błędne lub wymagane pole zamiast ogólnego błędu serwera.
- Dodano skrót do pól archiwizacji w ustawieniach i doprecyzowano wybór pól starego i nowego rekordu.

## Przygotowanie do wdrożenia

- Dodano wariant Docker Compose uruchamiający aplikację, API i PostgreSQL w jednym kontenerze.
- Uproszczono obsługę odpowiedzi API, filtrowanie i grupowanie dziennika.
- Ujednolicono dokumentację uruchomienia, obsługi i utrzymania.

## 1.5.0

- Uporządkowano katalog użytkowników. Lista ma wyszukiwanie po loginie i stronicowanie, a okno zarządzania rozdziela profil, dostęp do tabel, uprawnienia i bezpieczeństwo konta.
- Uporządkowano wybór kolumn i funkcji. Operacje resetowania hasła, 2FA i kodów odzyskiwania są dostępne w zakładce bezpieczeństwa konta.
- Poprawiono obsługę ciasteczek na lokalnym adresie HTTP w trybie Development. Pulpit otwiera się po potwierdzeniu sesji przez API.
- Zmiana hasła lub 2FA wydaje nową sesję w bieżącej przeglądarce i unieważnia poprzednie sesje. Zapis limitu bezczynności aktualizuje sesję administratora.

## 1.4.0 · 23 listopada 2026

- Dodano reguły powiadomień o interakcjach i incydentach, pogrupowane na aktywność użytkowników, zmiany danych i bezpieczeństwo. Reguły mogą reagować na progi liczby zdarzeń lub rekordów w konfigurowanym oknie czasu i są oceniane osobno dla każdego wykonawcy.
- Dodano propozycje reguł dla dużych odczytów, wyszukiwań, eksportów, serii modyfikacji/usunięć, zmian uprawnień i odmów dostępu.
- Dodano bufor poprzednich wersji rekordów dla modyfikacji i usunięć. Administrator może cofnąć zmianę lub przywrócić usunięty rekord do końca ustawionego okresu; wartości domyślne to 3 dni. Pliki pozostają powiązane z rekordem podczas jego okresu odzyskiwania.
- Dodano oddzielny tryb przeglądu rekordu i tryb edycji oraz podwójne potwierdzenia przed archiwizacją, usunięciem i wejściem w edycję.
- Dodano migrację `20261123130000_InteractionAlertsAndBuffers`.

Ten plik zapisuje funkcje potwierdzone w kodzie i artefaktach projektu. Kiedy repozytorium nie zawierało dokładnego przypisania zmiany do wydania, pozostawiono ją jako etap migracji zamiast dopisywać domysł do semver.

## 1.3.0

- Poziomy powiadomień są konfigurowalne: administrator może dodawać wiele poziomów dla reguły datowej, nadawać im własne nazwy działań, ustawiać progi i wybierać dowolny kolor.
- Reguły bez daty mają konfigurowalny opis działania i kolor dla stanu wywołanego warunkami.
- Zachowano odczyt istniejących reguł dwupoziomowych; ich kolory i progi są mapowane na edytowalne poziomy.
- Dodano migrację `20261123100000_NotificationLevels` z polem `LevelsJson`.

## 1.2.0

Wersja oznaczona w `frontend/package.json` oraz `backend/LicenseManager.Api/LicenseManager.Api.csproj`.

- Dynamiczne tabele i kolumny z walidowanym schematem PostgreSQL.
- Katalog użytkowników, osobne granty tabel/kolumn oraz granularne uprawnienia do funkcji i struktury.
- Widoki tabel administratora i indywidualne ustawienia widoczności użytkownika; zapisane widoki wyszukiwania w przeglądarce.
- Historia relacji rekordów, aktywność rekordu, załączniki plikowe i bezpieczne linki HTTPS.
- Konfiguracja reguł powiadomień per tabela, dodatkowe warunki, ikony, kolory, pilność i trzy tryby sortowania.
- Archiwizacja rekordów w transakcyjnej paczce z regułami przepisania wartości.
- Eksport PDF/CSV i raport ekspercki łączący tabele, zapisane dokumenty, podgląd i retencja.
- Dziennik zdarzeń, sprawdzenie aktywności użytkownika, symulacja dostępu oraz eksport logów.
- Ustawienia strefy czasowej, pulpit startowy i samouczek.

## 1.1.1

Numer wydania występował w interfejsie przed aktualizacją metadanych projektu do 1.2.0. Brak zachowanych release notes uniemożliwia wiarygodne przypisanie szczegółowych zmian do tego numeru.

## Etapy migracji schematu

Wpisy poniżej pochodzą z nazw migracji EF Core, dlatego wskazują kolejność zmian danych systemowych, a nie osobne wersje aplikacji.

- **2026-11-19:** reguły pól archiwum, akcje archiwizacji i ustawienia widoków tabel.
- **2026-11-20:** ustawienia raportów, uprawnienia użytkowników, ograniczenia kolumn, załączniki, reguły i opcje wyświetlania powiadomień, osobiste ustawienia widoku.
- **2026-11-22:** linki do zewnętrznych zasobów przy rekordzie.

## Zasada dalszego prowadzenia historii

Każda nowa wersja powinna mieć datę, numer semver, krótkie podsumowanie zmian oraz informację o migracji kompatybilności. Numer w dokumentacji, `frontend/package.json` i `.csproj` powinien zmieniać się razem.
