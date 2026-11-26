# Bezpieczeństwo Zarządzania Licencjami

## Logowanie i odzyskiwanie dostępu

- Konto pracownika ma login związany z istniejącym identyfikatorem pracownika i jego grantami. Hasło tymczasowe jest losowe, ważne przez 24 godziny i wymaga zmiany przed wydaniem sesji.
- Hasła są przechowywane jako solone skróty z ASP.NET Core Identity (PBKDF2, 600 000 iteracji). Polityka wymaga 15 znaków i obsługuje rozszerzenie listy odrzucanych haseł przez konfigurację `Authentication:PasswordBlocklist`.
- Zapisane kody odzyskiwania mają po 128 bitów losowości. Baza przechowuje ich skróty. Użycie kodu unieważnia poprzedni zestaw i dotychczasowe sesje. Każde wydanie nowych danych logowania tworzy nowy zestaw kodów. Administrator widzi je tylko w jednorazowym dokumencie przekazania.
- Formularz „Nie pamiętam hasła” najpierw podpowiada użycie kodu odzyskiwania. Bez kodu użytkownik może poprosić administratora o nowe hasło tymczasowe. Publiczny endpoint zawsze zwraca ten sam komunikat, nie resetuje hasła samodzielnie, ogranicza ruch z jednego adresu IP i zapisuje najwyżej jedną prośbę na konto w ciągu 24 godzin. Oczekujące prośby administrator obsługuje lub odrzuca z wymaganym powodem; decyzje i ich powody są zapisywane w dzienniku zdarzeń.
- Archiwizacja użytkownika zachowuje powiązane granty i dane, blokuje nowe logowanie oraz unieważnia sesje. Przywrócenie ponownie udostępnia konto i jest logowane. Dziennik zdarzeń można filtrować i eksportować.
- Kontakt z administratorem jest wewnętrznym modułem zgłoszeń, bez wysyłania e-maili. Użytkownik odczytuje wyłącznie swoje wątki, administrator widzi wszystkie. Wiadomości są dostępne tylko po zalogowaniu; wyłączenie kontaktu wstrzymuje dostęp do rozmów. Wątki w archiwum podlegają ustawionej retencji.
- TOTP można włączyć w ustawieniach konta. Administrator może wymagać go dla wszystkich kont w ustawieniach sesji. Włączenie i wyłączenie wymaga potwierdzenia hasłem oraz aktualnym kodem. QR jest generowany lokalnie na serwerze. Klucz TOTP jest zaszyfrowany kluczami ASP.NET Core Data Protection, a użyty krok czasowy nie może zostać ponownie wykorzystany. Odzyskiwanie hasła konta z aktywnym TOTP nadal wymaga aktualnego kodu. Po weryfikacji tożsamości pracownika administrator może wydać nowe hasło tymczasowe i odpiąć utracony klucz TOTP. Przy utracie aplikacji TOTP przez administratora operator infrastruktury może wydać nowe dane z prywatnego terminala zgodnie z README.
- Ciasteczko sesji ma atrybuty `HttpOnly`, `SameSite=Strict` i produkcyjnie `Secure`. Sesja ma maksymalnie cztery godziny i domyślnie wygasa po 10 minutach bezczynności. Administrator może ustawić limit od 1 do 60 minut. API weryfikuje sesję na każdym chronionym żądaniu, a odczyty w tle jej nie przedłużają. Wylogowanie kończy bieżącą sesję. Zmiana hasła lub 2FA unieważnia dotychczasowe sesje i wydaje nową w bieżącej przeglądarce.
- Po sześciu błędnych próbach konto jest blokowane na 15 minut. API ma również limit żądań, w tym osobny limit dla logowania. Przy pracy za proxy odpowiednio ustaw limity na brzegu sieci, aby wiele osób nie dzieliło jednego limitu dostępu.
- API nie przyznaje tożsamości na podstawie nagłówków deweloperskich. Żądania modyfikujące dane wymagają nagłówka aplikacji, którego obca strona internetowa nie może wysłać bez udanej kontroli CORS. Przeglądarka komunikuje się z API pod tym samym adresem. Nie zezwalaj na CORS z niezaufanych domen na reverse proxy.

## Kopie i uprawnienia

- Ustawienie widoczności modułów określa układ obszaru roboczego. Dostęp do danych i operacji nadal wynika z roli oraz uprawnień.
- Dla członka grupy dostęp do tabel wynika z przydziału grupy. Profile grupowe nie nadają uprawnień do kopii całej bazy, dziennika ani gotowych dokumentów w archiwum instalacji. Można generować własne raporty z tabel grupy, jeśli profil zezwala na eksport.
- Uprawnienia do tabel i funkcji są egzekwowane w API. Kopiowanie tabeli i obsługa kopii pojedynczej tabeli wymagają roli administratora.
- Pliki kopii należy przechowywać w chronionym wolumenie. Nowe pełne kopie nie zawierają danych uwierzytelniających. Utrzymuj osobną, szyfrowaną kopię infrastruktury uwierzytelniania oraz oddzielnie chronione klucze Data Protection.
- Przesłana pełna kopia musi odpowiadać plikowi przechowywanemu przez tę instalację. Serwis porównuje skrót całego pliku. Zewnętrzne archiwa wymagają osobnej, zatwierdzonej procedury operatorskiej. Odtworzenie pełnej kopii przywraca także historyczne dane katalogu i uprawnienia tabel. Zweryfikuj je po odtworzeniu.
- Kopia pojedynczej tabeli to archiwum fizycznej relacji PostgreSQL. Odtwarzanie tej kopii do osobnego środowiska należy do procedury operatorskiej.

## Warunki wdrożenia

Wymagaj TLS i HSTS w reverse proxy. W wariancie jednokontenerowym PostgreSQL i API nasłuchują wewnątrz kontenera, a na hoście jest publikowany lokalny port WWW. Nowa baza w tym wariancie wymaga uwierzytelnienia SCRAM także przez gniazdo lokalne. W wariancie wielokontenerowym ogranicz port API do infrastruktury aplikacji. Zabezpiecz i kontroluj dostęp do kluczy, kopii, wydruków oraz logów. Przed odbiorem potwierdź działanie migracji, kopii, procedury utraty składników logowania i uprawnień na docelowej instalacji. TOTP jest drugim składnikiem, lecz nie zapewnia odporności na phishing. W środowisku z takim wymaganiem rozważ klucze FIDO2, passkeys albo firmową usługę tożsamości.

Punkty odniesienia: [NIST SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html), [OWASP ASVS 5.0](https://asvs.owasp.org/) i [RFC 6238](https://www.rfc-editor.org/rfc/rfc6238). Zgodność wymaga oceny całego wdrożenia, procedur i konfiguracji.
