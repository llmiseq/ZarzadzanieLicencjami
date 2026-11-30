# Instrukcja obsługi Zarządzania Licencjami

## Konto

1. Zaloguj się danymi startowymi. Przy pierwszym logowaniu ustaw własne hasło, a otrzymane kody odzyskiwania zachowaj poza aplikacją.
2. Jeśli nie pamiętasz hasła, wybierz **Nie pamiętam hasła**. Najpierw spróbuj użyć jednego z zapisanych kodów odzyskiwania. Jeśli ich nie masz, wyślij administratorowi prośbę o reset. Administrator zweryfikuje Twoją tożsamość i przekaże nowe hasło tymczasowe.
3. W menu **Konto** możesz zmienić alias, hasło i sposób wyświetlania wartości logicznych. W panelu weryfikacji dwuskładnikowej dodasz TOTP przez kod QR lub ręcznie wpisany klucz. Możesz użyć Google Authenticator, Microsoft Authenticator albo innej aplikacji zgodnej z TOTP.
4. Polecenie wylogowania znajdziesz w menu użytkownika w prawym górnym rogu. Dłuższa bezczynność kończy sesję.

## Codzienna praca

- **Przeglądaj tabele** otwiera dane dostępne na Twoim koncie. Użyj wyszukiwania, filtrów i sortowania. Własny układ możesz zachować jako zapisany widok.
- Tryby **Przegląd** i **Edycja** pozwalają oglądać i modyfikować dane. Dostępne akcje zależą od uprawnień do tabeli, kolumn i funkcji.
- **Historia zmian**, **Aktywność rekordu** i **Zasoby** pokazują dostępne powiązania, zdarzenia i pliki dla rekordu.
- **Powiadomienia** pokazują rekordy i zdarzenia spełniające skonfigurowane reguły. **Eksport danych** udostępnia CSV oraz raporty PDF, w tym raport łączący tabele.
- **Samouczek** zawiera instrukcje i ćwiczenia na przykładowych danych. W sekcji administracji znajdziesz konfigurację modułów, obsługę rozmów oraz katalog i prośby użytkowników. Zakres tematów i kroków zależy od modułów i uprawnień konta. „Od nowa” przywraca dane początkowe ćwiczenia.

W oknach aplikacji naciśnij `Esc`, aby zamknąć aktywne okno. `Enter` uruchamia domyślną akcję formularza albo przechodzi do następnego kroku kreatora. W polu wielowierszowym `Enter` wpisuje nową linię.

W **Ustawienia konta → Wyświetlanie** wybierz tekst lub ikony przycisków akcji. Preferencja jest zapisana dla konta w tej przeglądarce.

## Administracja

- **Zarządzanie → Zarządzaj tabelami** pozwala tworzyć i kopiować tabele oraz edytować ich strukturę. Zamiast usuwać całą tabelę, wybierz **Archiwizuj**. Dane i uprawnienia zachowują się w **Zarządzanie → Archiwum → Tabele**, skąd można przywrócić tabelę.
- **Zarządzanie → Ustawienia → Grupy pracownicze** pozwala ustawić widoczność modułów, w tym kontaktu z administratorem. Przypisz grupę podczas dodawania lub edycji użytkownika w sekcji „Dane użytkownika”. W sekcji **Zaawansowane** ustaw domyślne tabele i uprawnienia. Kreator nowego konta uzupełnia je po wyborze grupy i pozwala przejść od razu do podsumowania. W kroku **Tabele** widać, które pozycje pochodzą z szablonu. Możesz je odznaczyć lub ręcznie przydzielić inne tabele. Ręczny wybór zachowuje się także po zmianie grupy w kreatorze. Profil istniejącego konta pokazuje nazwy tabel z szablonu, których brakuje w przydziale. Możesz od razu dodać je i przejść do podsumowania. W kroku **Tabele** użyj **Dodaj brakujące tabele z grupy**, aby uzupełnić dostęp i zachować dotychczasowy zakres kolumn, albo **Zastąp dostęp szablonem**, aby wymienić cały zestaw. Przed zapisem sprawdź podsumowanie.
- **Eksport danych → Członkowie grupy** pozwala administratorowi pobrać listę aktywnych członków do CSV. W „Ustawieniach zaawansowanych” wybierz kolumny lub ukryj podgląd.
- Administrator może filtrować rozmowy i powiadomienia po grupie. Rozmowa zachowuje grupę z chwili zgłoszenia. Zdarzenia dotyczące całej instalacji są widoczne w powiadomieniach po wybraniu wszystkich grup.
- **Zarządzanie → Użytkownicy** otwiera kafelki „Zarządzaj użytkownikami” i „Zarządzaj prośbami”. Katalog umożliwia dodawanie, edycję i otwarcie profilu przyciskiem „Otwórz użytkownika”; archiwizację wykonuje pomarańczowa ikona w wierszu konta. Wybierz „Dodaj użytkownika”, uzupełnij profil, wybierz tabele, kolumny i uprawnienia, a potem sprawdź podsumowanie. Zapis tworzy konto i jednorazowy dokument startowy. Opcja „Logowanie i bezpieczeństwo” jest dostępna po otwarciu istniejącego użytkownika.
- Po potwierdzeniu tożsamości otwórz panel próśb. Możesz oznaczyć prośbę jako obsłużoną albo ją odrzucić; każda decyzja wymaga podania powodu i trafia do dziennika zdarzeń.
- Reset danych logowania wydaje hasło tymczasowe oraz nowy zestaw kodów odzyskiwania. Skopiuj lub wydrukuj dokument i przekaż go użytkownikowi bezpiecznym kanałem. Dane nie będą dostępne po zamknięciu dokumentu.
- Katalog udostępnia osobne przyciski „Dane logowania” i „Usuń użytkownika”. Trwałe usunięcie konta wymaga potwierdzenia i usuwa jego dostępy oraz powiązane rozmowy.
- Archiwizacja blokuje logowanie i unieważnia aktywne sesje, zachowując dane oraz uprawnienia. Konto można przywrócić w panelu **Archiwum**.
- **Powiadomienia** zawierają również prośby o reset hasła. Administrator może ustawić ich kolor w ustawieniach powiadomień i przejść bezpośrednio do panelu próśb.
- Administrator konfiguruje moduł w **Ustawienia → Moduły i komunikacja**: włącza go, ustala opcjonalny limit kont, tematy i czas przechowywania archiwum. Ustawienia zapisują się automatycznie. Rozmowy są rejestrowane i przechowywane w aplikacji; administrator może filtrować wątki, flagować je, oznaczać jako zrobione, odrzucać lub archiwizować. Każda ręczna zmiana statusu wymaga powodu w osobnym oknie. Archiwum rozmów jest czyszczone raz na dobę według ustawionej retencji (domyślnie 180 dni). Licznik w menu pokazuje nowe rozmowy.
- W **Ustawienia → Moduły i komunikacja** administrator decyduje, które moduły widać w przestrzeni roboczej. Ikona „i” przy nazwie wyświetla opis po najechaniu lub wybraniu klawiszem Tab. Włączone moduły z dodatkowymi ustawieniami mają opcję rozwinięcia konfiguracji. Przełączniki widoczności nie zmieniają uprawnień kont. Po ponownym włączeniu modułu jego zachowane dane są znów dostępne.
- W oknie decyzji o prośbie resetu administrator podaje powód obsłużenia lub odrzucenia. Profil użytkownika otwiera przyciskiem „Otwórz użytkownika”. Historia decyzji znajduje się w panelu próśb; archiwum kont otwiera się z **Zarządzanie → Archiwum**.
- W panelu **Zarządzanie → Użytkownicy → Zarządzaj prośbami** administrator przełącza widoki „Aktywne prośby” i „Historia decyzji”. Historia zawiera czas, osobę podejmującą decyzję i podany powód.
- **Zarządzanie → Archiwum** udostępnia dokumenty, dziennik zdarzeń oraz archiwum użytkowników i rozmów (gdy moduł kontaktu jest włączony). W dzienniku można filtrować wyniki, zmieniać kolejność i eksportować dane, w tym decyzje o prośbach, reset danych logowania oraz archiwizację i przywracanie kont.
- W **Ustawieniach** znajdują się panele przechowywania, wyświetlania, powiadomień i bezpieczeństwa sesji. Dostęp do paneli zależy od roli i przydzielonych uprawnień.
- **Zarządzanie → Archiwum → Tabele** to panel administratora. Archiwizacja odkłada całą tabelę z jej danymi i uprawnieniami. Przywrócenie ponownie udostępnia tabelę w przeglądaniu i eksporcie.
- **Bufor danych** pozwala przywrócić usunięty rekord lub cofnąć zmianę rekordu w okresie retencji. Nie przechowuje całych tabel. Tabele archiwizuje się i przywraca w osobnym panelu **Archiwum → Tabele**.
- **Kopie zapasowe** udostępniają listę kopii, podgląd tabel, porównanie i odtwarzanie. Na wybranych akcjach aplikacja wymaga ręcznego wpisania kodu potwierdzenia.

## Pola archiwizacji

Administrator wybiera **Ustawienia → Praca i automatyzacja → Pola archiwizacji**, a następnie tabelę. Ten sam panel jest dostępny w zarządzaniu tabelami.

- **Pokaż w starym rekordzie** udostępnia pole do edycji w pierwszym kroku archiwizacji.
- **Pokaż w nowym rekordzie** udostępnia pole do edycji w drugim kroku.
- Niezaznaczone pole nie znika z danych. Jego wartość jest kopiowana lub ustawiana przez skonfigurowaną automatykę.
- Rozwinięcie nazwy pola pokazuje reguły automatycznego ustawiania wartości i kopiowania z innych pól.

Na końcu wybierz **Zapisz konfigurację**. Powiązania historii w panelu wyświetlania służą do wyszukiwania powiązanych rekordów, a nie do wybierania pól formularza archiwizacji.


## Widoki eksportu

W eksporcie danych wybierz **Zapisane widoki**. Wpisz nazwę i kliknij **Zapisz ten widok**, aby zachować bieżący układ dla wybranej tabeli. Przy zapisanej pozycji możesz wybrać **Otwórz widok**, **Zmień nazwę** lub **Usuń**. Zmiana nazwy zachowuje ustawienia widoku. Lista jest zapisana w tej przeglądarce osobno dla każdego konta i tabeli.
