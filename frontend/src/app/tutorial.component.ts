import { Component, ElementRef, HostListener, Input, ViewChild, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { tutorialPreviewPath } from './tutorial-preview';

type LessonModule = 'browse'|'notifications'|'reports'|'archive'|'account'|'support'|'password-reset'|'employee-archive';
type LessonStep = [title:string, instruction:string, path:string, access?:{
  admin?:boolean;
  module?:LessonModule;
  features?:string[];
  view?:string;
  needsTable?:boolean;
}];
interface Lesson {
  title: string;
  admin?: boolean;
  nonAdmin?: boolean;
  features?: string[];
  module?: LessonModule;
  anyFeature?: boolean;
  needsTable?: boolean;
  steps: LessonStep[];
}
// Kolejność tematów jest też kolejnością na liście samouczka.
const lessons: Lesson[] = [
  { title:'Przeglądanie i kopiowanie', module:'browse', needsTable:true, steps:[
    ['Wybierz tabelę','W bocznym menu kliknij „Przeglądaj tabele”, a potem nazwę tabeli na liście. Jeśli lista jest pusta, poproś administratora o przydzielenie dostępu.','Przeglądaj tabele → Nazwa tabeli'],
    ['Uporządkuj wyniki','Kliknij nagłówek kolumny, żeby posortować wiersze. Kolejne kliknięcie odwraca kolejność. Na dole wybierzesz liczbę wierszy i następną stronę.','Nagłówek kolumny → Wiersze na stronę'],
    ['Zachowaj własny widok','Rozwiń „Widoczne kolumny” i zaznacz pola, które chcesz oglądać. Twój wybór zapisuje się w tej przeglądarce i ma pierwszeństwo przed domyślnym widokiem administratora. Nadal możesz wybierać wyłącznie kolumny przydzielone Ci w dostępie. „Wyczyść filtry i kolumny” przywraca widok domyślny.','Widoczne kolumny → Twój widok'],
    ['Zapisz układ pracy','Przygotuj filtry, kolumny, sortowanie i rozmiar strony, a następnie otwórz „Zapisane widoki” i wybierz „Zapisz ten widok”. Zapisany układ możesz później otworzyć lub usunąć. Widoki są przechowywane lokalnie w tej przeglądarce.','Filtry i kolumny → Zapisane widoki → Zapisz ten widok'],
    ['Skopiuj wartość','Kliknij komórkę z potrzebną wartością. Po skopiowaniu możesz wkleić ją do innej aplikacji.','Komórka → Schowek']
  ]},
  { title:'Edycja rekordów', module:'browse', needsTable:true, features:['records.edit'], steps:[
    ['Popraw istniejący rekord','Otwórz tabelę, wybierz „Edytuj” przy wierszu, popraw dostępne pola i zapisz rekord. Pola identyfikatora oraz numerowane automatycznie są zablokowane.','Tabela → Edytuj → Zapisz rekord']
  ]},
  { title:'Archiwizacja rekordów', module:'browse', needsTable:true, features:['records.archive'], steps:[
    ['Utwórz kolejną wersję','Wybierz „Archiwizuj” przy rekordzie. Stara wersja zachowa swoje ID, a nowa otrzyma nowy numer. Sprawdź przygotowane dane starego i nowego rekordu.','Archiwizuj → Stary rekord → Nowy rekord'],
    ['Zatwierdź paczkę','Sprawdź tabelę podsumowania i wybierz „Zatwierdź i zapisz paczkę”. Jeśli paczka nie jest gotowa, anuluj ją · oczekujące zmiany nie zostaną zapisane.','Podsumowanie → Zatwierdź i zapisz paczkę']
  ]},
  { title:'Powiadomienia', module:'notifications', features:['notifications.view'], steps:[
    ['Utwórz własną regułę','Administrator wybiera tabelę i opcjonalnie pole daty, po czym klika „Dodaj regułę”. Powiadomienie otrzymuje własną nazwę · możesz zostawić „Licencje i terminy” albo wpisać nazwę pasującą do monitorowanych danych.','Ustawienia → Powiadomienia → Dodaj regułę',{admin:true, view:'notification-settings'}],
    ['Skonfiguruj i sprawdź regułę','Kliknij „Edytuj”, aby otworzyć konfigurację. Wybierz kolory, ikonę, progi dni, pilność i dodaj dowolną liczbę warunków. Warunki w jednej regule muszą być spełnione łącznie. Zapisz konfigurację przyciskiem „Zapisz powiadomienie”.','Karta powiadomienia → Edytuj → Zapisz powiadomienie',{admin:true, view:'notification-settings'}],
    ['Otwórz panel','Wybierz „Powiadomienia” z bocznego menu. Panel pokazuje aktywne rekordy z dowolnych tabel, które spełniają zapisane reguły. Kolor i ikona odpowiadają konfiguracji danego powiadomienia.','Menu → Powiadomienia'],
    ['Wybierz kolejność','Administrator wybiera „Według terminu i wartości”, „Według pilności” albo „Bez dodatkowego sortowania”. Pierwszy tryb porządkuje najbliższe terminy i niższe wartości; drugi zaczyna od najwyższej pilności reguły (1).','Ustawienia → Powiadomienia → Sortowanie',{admin:true, view:'notification-settings'}],
    ['Dobierz ikonę','Administrator może przypisać regule ikonę z katalogu, np. zegar, licencję, komputer lub ostrzeżenie. Ikona jest wyświetlana pośrodku kolorowego znacznika powiadomienia.','Reguła → Ikona',{admin:true, view:'notification-settings'}],
    ['Otwórz wskazany rekord','Kliknij „Otwórz rekord”. Tabela pokaże tylko ten wpis. Wybierz „Pokaż całą tabelę”, aby wrócić do pozostałych rekordów.','Powiadomienie → Otwórz rekord',{module:'browse', needsTable:true}],
  ]},
  { title:'Dodawanie rekordów', module:'browse', needsTable:true, features:['records.create'], steps:[
    ['Utwórz rekord','Otwórz tabelę i wybierz „Nowy rekord”. Wypełnij dostępne pola i zapisz. Numer identyfikacyjny zostanie nadany automatycznie.','Tabela → Nowy rekord → Zapisz rekord']
  ]},
  { title:'Zmiana struktury tabeli', module:'browse', needsTable:true, features:['tables.structure'], steps:[
    ['Otwórz strukturę','W tabeli, do której masz przydzielony dostęp, wybierz zakładkę „Struktura”.','Przeglądaj tabele → Struktura'],
    ['Zmień kolumny','Dodaj kolumnę albo zmień nazwę, rodzaj danych, właściwości lub kolejność istniejącej. Wybierz operację z poziomu zakładki Struktura.','Struktura → Dodaj kolumnę / Właściwości'],
    ['Zapisz i sprawdź','Po zapisaniu aplikacja odświeży tabelę. Sprawdź, czy po odświeżeniu widzisz oczekiwane kolumny.','Zapisz zmianę → Odśwież tabelę']
  ]},
  { title:'Wyszukiwanie i eksport CSV', module:'reports', needsTable:true, features:['export.csv'], steps:[
    ['Znajdź fragment tekstu','Wpisz szukaną frazę w pasku nad rekordami i naciśnij Enter.','Szukaj w całej tabeli → Enter'],
    ['Połącz warunki','Rozwiń „Wyszukiwanie zaawansowane” i kliknij „Dodaj warunek”. Wybierz kolumnę, porównanie i wartość. Dla przedziału dat dodaj dwa warunki i wybierz „Wszystkie”.','Data ≥ początek + Data ≤ koniec'],
    ['Pobierz wyniki','Kliknij „Zastosuj filtry”, otwórz „Eksport danych” w menu i kliknij „Pobierz CSV”. Plik obejmie pasujące rekordy ze wszystkich stron.','Eksport danych → Pobierz CSV']
  ]},
  { title:'Raport PDF krok po kroku', module:'reports', needsTable:true, features:['export.pdf'], steps:[
    ['Wybierz źródło','Otwórz Eksport danych pod listą tabel. Przy wyborze tabeli możesz skorzystać z listy ostatnio używanych albo wyszukać nazwę. Kreator PDF ma własne wyszukiwanie rekordów, obejmujące również wpisy archiwalne.','Eksport danych → Wybierz tabelę'],
    ['Określ zawartość','Nadaj dokumentowi tytuł. Wpisz fragment wartości, np. nazwę hosta, aby ograniczyć wynik. Puste wyszukiwanie obejmuje wszystkie rekordy tabeli głównej.','Tabela główna → Tytuł → Wyszukaj'],
    ['Zbuduj filtry','Rozwiń Filtrowanie zaawansowane i dodaj warunki. Wybierz, czy wszystkie warunki mają być spełnione, czy wystarczy jeden. Daty i liczby obsługują porównania zakresowe, tekst obsługuje wyszukiwanie fragmentu.','Warunki → Wszystkie / Dowolny'],
    ['Ułóż kolumny','Zaznacz potrzebne pola w kolejności od lewej do prawej. Możesz wybrać do 50 pól. Gdy nie mieszczą się na jednej stronie, raport dzieli je na sąsiednie zestawy i powtarza w każdym kolumnę identyfikującą rekord.','Pola raportu → Zestawy kolumn'],
    ['Zapisz widok eksportu','Po ustawieniu filtrów, pól i sortowania otwórz „Zapisane widoki”. Wybierz „Zapisz ten widok”, podaj nazwę i zapisz. Widok należy do Twojego konta i tej tabeli w bieżącej przeglądarce.','Eksport danych → Zapisane widoki → Zapisz ten widok'],
    ['Ustaw stronę i nagłówki','W sekcji Układ dokumentu wybierz orientację pionową lub poziomą, format A4 albo A3 oraz zdecyduj, czy pokazywać nagłówki kolumn. Większy format i orientacja pozioma mieszczą więcej pól na stronie.','Układ dokumentu → A4/A3 → Orientacja'],
    ['Dołącz certyfikaty i zasoby','Zaznacz „Dołącz pliki i zasoby”, aby dodać do końca PDF pliki PDF, JPG i PNG oraz strony z bezpiecznymi linkami HTTPS powiązanymi z wybranymi rekordami. Bez zaznaczenia raport zawiera wyłącznie dane tabeli.','Układ dokumentu → Dołącz pliki i zasoby'],
    ['Ustaw datę raportu','Wskaż datę i godzinę drukowaną w raporcie. Możesz wybrać wcześniejszy termin. Ta data nie zmienia rzeczywistej daty zapisania pliku w archiwum.','Data raportu → data wcześniejsza'],
    ['Obejrzyj i pobierz dokument','Kliknij „Zapisz i pobierz PDF”. Raport zostanie zapisany w archiwum i otworzy się podgląd. W podglądzie możesz go spokojnie sprawdzić, a następnie pobrać. Dokument zawiera sygnaturę, strony, czas lokalny i UTC oraz dane użytkownika przypisanego do sesji.','Zapisz PDF → Podgląd → Pobierz'],
  ]},
  { title:'Łączenie tabel w raporcie', module:'reports', needsTable:true, features:['export.expert'], steps:[
    ['Włącz tryb ekspercki','Wskaż pole z tabeli głównej, np. UUID użytkownika. Następnie wybierz tabelę z danymi uzupełniającymi i jej klucz. Lista pokazuje pola tego samego typu oznaczone jako unikalne lub główne.','Licencje.użytkownik_uuid → Użytkownicy.uuid'],
    ['Wybierz dane dodatkowe','Zaznacz kolumny do dołączenia, np. dział. Brak dopasowania pozostawia wiersz licencji w raporcie z kreską w kolumnie działu. Jeśli nie ma klucza do wyboru, sprawdź typ i unikalność pola.','Dołączane kolumny → dział']
  ]},
  { title:'Archiwum dokumentów', module:'archive', anyFeature:true, features:['archive.documents.preview','archive.documents.download','archive.documents'], steps:[
    ['Znajdź raport','Otwórz Archiwum → Dokumenty. Raporty są pogrupowane według tabel źródłowych. Kliknij „Podgląd” przy wybranym raporcie.','Archiwum → Dokumenty → Podgląd'],
    ['Pobierz raport','Kliknij „Pobierz PDF” przy dokumencie, aby zapisać go na komputerze.','Archiwum → Dokumenty → Pobierz PDF',{features:['archive.documents.download']}]
  ]},
  { title:'Archiwum tabel', module:'archive', admin:true, steps:[
    ['Otwórz archiwum tabel','Wybierz „Zarządzanie → Archiwum”. Kafelek „Tabele” jest pod pozostałymi. Otwórz go, aby zobaczyć aktywne i zarchiwizowane tabele.','Zarządzanie → Archiwum → Tabele'],
    ['Odłóż tabelę','W sekcji „Aktywne tabele” wybierz „Archiwizuj” i potwierdź. Tabela zniknie z przeglądania i eksportu. Jej rekordy, struktura i przydziały zostaną zachowane.','Aktywne tabele → Archiwizuj'],
    ['Przywróć tabelę','W sekcji „Zarchiwizowane tabele” wybierz „Przywróć”. Tabela wróci do obszaru pracy z istniejącymi przydziałami.','Zarchiwizowane tabele → Przywróć']
  ]},
  { title:'Eksport dziennika zdarzeń', module:'reports', features:['archive.logs'], steps:[
    ['Wybierz sposób pracy','Otwórz Eksport danych → Dziennik zdarzeń. Wybierz pełny CSV, zakres dat albo „Sprawdź aktywność”, aby zobaczyć kto, kiedy i co zrobił.','Eksport danych → Dziennik zdarzeń'],
    ['Sprawdź wykonawcę','W podglądzie zobaczysz imię i nazwisko, dział, UUID, czynność i szczegóły operacji. Użyj filtrów, aby zawęzić listę.','Sprawdź aktywność → Filtry']
  ]},
  { title:'Ustawienia ogólne', admin:true, steps:[
    ['Wybierz miejscowość','Otwórz Ustawienia → Ogólne, wpisz dowolną nazwę miejscowości wyświetlaną w raporcie i osobno wybierz strefę czasową używaną przez firmę. Ustawienie wpływa na czas wydrukowany w nowych raportach PDF.','Ustawienia → Ogólne → Miejscowość i strefa czasowa'],
    ['Ustaw okresy przechowywania','W Ustawieniach → Dane i przechowywanie → Retencja danych wybierz liczbę dni albo przechowywanie bezterminowe dla raportów i dziennika. W tej samej sekcji ustaw osobne reguły dokumentów dla poszczególnych tabel.','Ustawienia → Dane i przechowywanie → Retencja',{module:'archive'}],
    ['Zapisz ustawienie','Kliknij Zapisz. Raporty pokażą czas lokalny tej strefy oraz czas UTC. Zmiana strefy nie przelicza wstecz już utworzonych dokumentów.','Zapisz ustawienia → nowe raporty']
  ]},
  { title:'Tworzenie tabel i kolumn', admin:true, steps:[
    ['Nazwij tabelę','W „Zarządzaj tabelami” wybierz „Utwórz tabelę”. Podaj nazwę i opis przeznaczenia tabeli.','Zarządzaj tabelami → Utwórz tabelę'],
    ['Zaprojektuj kolumny','Dodaj potrzebne pola i wybierz dla każdego rodzaj danych. Dla daty ważności wybierz „Data”, a dla pola aktywności „Tak / Nie”. Przy polach daty możesz włączyć bieżącą datę, godzinę lub obie jako wartość domyślną.','Dodaj kolumnę → Rodzaj danych → Link do zasobu'],
    ['Zaplanuj identyfikator','Archiwizacja wymaga klucza głównego z automatyczną numeracją. Wybierz dla niego liczbę całkowitą. Kliknij „Utwórz tabelę”.','id → Klucz główny + Numeruj automatycznie']
  ]},
  { title:'Zmiana struktury i usuwanie', admin:true, steps:[
    ['Wybierz zakres zmiany','W „Zarządzaj tabelami” użyj „Nazwa i opis” albo „Edytuj strukturę”. Uchwyt przy kolumnie pozwala zmienić jej kolejność.','Tabela → Edytuj strukturę'],
    ['Zmień kolumnę','Możesz dodać kolumnę lub zmienić nazwę, rodzaj i właściwości istniejącej. Przy zmianie rodzaju przeczytaj ostrzeżenie o wartościach, które mogą zostać wyczyszczone.','Kolumna → Rodzaj → Potwierdzenie'],
    ['Przydziel prawa do struktury','W Użytkownicy → Edytuj użytkownika rozwiń „Struktura tabel”. Włącz osobno dodawanie, usuwanie, zmianę kolejności, nazw, typów i właściwości kolumn. Użytkownik wykona je tylko w tabelach, do których ma przydział.','Użytkownicy → Dostęp do funkcji → Struktura tabel'],
    ['Sprawdź przed usunięciem','„Usuń” przy kolumnie kasuje jej wartości we wszystkich wierszach. „Usuń” przy tabeli obejmuje całą tabelę. Sprawdź nazwę w potwierdzeniu.','Usuń → Sprawdź nazwę']
  ]},
  { title:'Dodawanie i edycja rekordów', module:'browse', needsTable:true, features:['records.create','records.edit'], steps:[
    ['Dodaj wiersz','Otwórz tabelę i wybierz „Nowy rekord”. Uzupełnij wymagane pola. Pole numerowane automatycznie dostanie wartość przy zapisie.','Nowy rekord → Zapisz rekord'],
    ['Dołącz plik lub link do zasobu','Po pierwszym zapisie formularz pozostanie otwarty. Dodaj z komputera PDF, JPG lub PNG do 15 MB albo zapisz link HTTPS do pliku w SharePoint, OneDrive, Dysku Google, iCloud lub innym repozytorium. Pliki przechowuje aplikacja; linki otwierają oryginalny zasób w nowej karcie.','Pliki powiązane z rekordem → Plik z komputera / Link do zasobu'],
    ['Popraw lub usuń rekord','Przy wybranym wierszu kliknij „Edytuj” i zapisz poprawki. Edycja wymaga klucza głównego.','Wiersz → Edytuj → Zapisz rekord']
  ]},
  { title:'Pola archiwum i automatyzacja', admin:true, steps:[
    ['Wybierz tabelę','Otwórz „Zarządzaj tabelami”, przejdź do „Zarządzaj archiwum” i kliknij tabelę. Jej konfiguracja obowiązuje kolejne archiwizacje.','Zarządzaj archiwum → Tabela'],
    ['Wybierz ręcznie edytowane pola','W sekcji „Pola” możesz osobno włączyć „Edytuj stary” i „Edytuj nowy”. Domyślnie formularz udostępnia tylko skonfigurowane pola, więc użytkownik zmienia jedynie to, co wymaga decyzji.','Pola → Edytuj stary / Edytuj nowy'],
    ['Zbuduj regułę dla starego rekordu','W Zarządzaj tabelami → Zarządzaj archiwum rozwiń szczegóły pola, włącz automat i ustaw jego wartość. Przykładowo dla „czy_aktualne” wybierz „Nie”. Reguła zadziała nawet wtedy, gdy pole pozostanie ukryte do ręcznej edycji.','Stary rekord → czy_aktualne → Nie'],
    ['Ustaw wartość nowego rekordu','W szczegółach pola włącz automat dla nowego rekordu. Wybierz „Skopiuj z innego pola” i wskaż np. „licencja_bazowa”. Wartość sprzed archiwizacji trafi do nowego pola „archiwum_licencji”. Możesz też ustawić stałą wartość, np. „Czy aktualne = Tak”.','archiwum_licencji ← licencja_bazowa'],
    ['Zapisz konfigurację','Sprawdź oba etapy i kliknij „Zapisz konfigurację”. Reguły wypełnią formularz po użyciu „Archiwizuj”. Zapis konfiguracji sam w sobie nie zmienia rekordów.','Zapisz konfigurację → Archiwizuj']
  ]},
  { title:'Archiwizacja i zatwierdzanie paczki', module:'browse', needsTable:true, admin:true, steps:[
    ['Sprawdź stary rekord','Wybierz „Archiwizuj” przy wierszu. Stary rekord zachowa ID. Sprawdź podpowiedziane wartości i w razie potrzeby popraw udostępnione pola.','Archiwizuj → Stary rekord'],
    ['Przygotuj następcę','Kliknij „Dalej”. Nowy rekord powstaje na bazie starego po edycji. Reguła kopiowania zawsze bierze wartość sprzed archiwizacji. Pole daty dodania dostaje czas utworzenia nowej wersji. Popraw pola unikalne, jeśli kopia spowodowałaby duplikat.','Dalej → Nowy rekord → Dodaj parę do paczki'],
    ['Przejrzyj różnice','W podsumowaniu fiolet wyróżnia różnice. Możesz poprawić obie wersje, usunąć parę lub dodać kolejną z tej samej tabeli.','Podsumowanie → Edytuj stary / Edytuj nowy'],
    ['Zatwierdź paczkę','Dopiero „Zatwierdź i zapisz paczkę” zapisuje wszystkie pary. Nowe rekordy otrzymują własne ID. „Anuluj paczkę” odrzuca oczekujące pary.','Zatwierdź i zapisz paczkę → Nowe ID']
  ]},
  { title:'Widok, aktywne rekordy i historia', admin:true, steps:[
    ['Ustaw kolumny domyślne','Wejdź w „Ustawienia · Wyświetlanie”, wybierz tabelę i zaznacz kolumny pokazywane na początku. Przy przeglądaniu możesz też rozwinąć „Widoczne kolumny” i zmienić je tylko dla bieżącego widoku.','Ustawienia · Wyświetlanie → Kolumny'],
    ['Wybierz aktywne rekordy','Wskaż kolumnę typu Tak/Nie, która oznacza aktualny wpis, i włącz pokazywanie tylko aktywnych rekordów. To ustawienie działa też przy eksporcie CSV.','Kolumna aktywności → Pokazuj tylko aktywne'],
    ['Połącz historię','Wybierz pole z bieżącej tabeli, tabelę do przeszukania i pole, które ma mieć tę samą wartość. Nazwy pól mogą być różne, np. „nazwa_hosta” i „komputer”. Podgląd pokaże, czy dane rzeczywiście się łączą. Po zapisaniu przy rekordzie pojawi się przycisk historii.','nazwa_hosta = komputer → Sprawdź dopasowania'],
    ['Wyczyść bieżące wyszukiwanie','Przycisk „Wyczyść filtry i kolumny” usuwa frazę i warunki wyszukiwania oraz przywraca domyślne kolumny. Domyślny filtr aktywnych wpisów pozostaje włączony.','Wyczyść filtry i kolumny',{module:'browse',view:'browse'}]
  ]},
  { title:'Użytkownicy i dostępy', admin:true, steps:[
    ['Dodaj użytkownika','W katalogu wybierz „Dodaj użytkownika”. Uzupełnij imię, nazwisko, dział, stanowisko i opis. Przycisk „Dalej” przeprowadzi Cię przez wybór tabel, kolumn i uprawnień. Na końcu sprawdź podsumowanie i zapisz konto.','Użytkownicy → Zarządzaj użytkownikami → Dodaj użytkownika'],
    ['Sprawdź zmiany przed zapisem','W katalogu wybierz „Otwórz użytkownika” i przejdź do podsumowania. Porównaj wartości w kolumnach „Przed” i „Po”. Przepisz kod widoczny pod tabelą i wybierz „Potwierdź i zapisz”.','Otwórz użytkownika → Podsumowanie → Potwierdź i zapisz'],
    ['Zarządzaj logowaniem','W katalogu wybierz „Dane logowania”. Tutaj zresetujesz hasło, sprawdzisz stan 2FA i odnowisz kody odzyskiwania. Przy resecie przekaż użytkownikowi wygenerowane dane bezpiecznym kanałem.','Zarządzaj użytkownikami → Dane logowania'],
    ['Obsłuż prośbę o reset','Wejdź w „Zarządzaj prośbami”. Z zakładki „Aktywne prośby” możesz otworzyć konto lub zapisać decyzję z powodem. Zakładka „Historia decyzji” pokazuje wynik, powód i osobę obsługującą prośbę.','Użytkownicy → Zarządzaj prośbami → Historia decyzji',{module:'password-reset'}],
    ['Zarchiwizuj konto','Pomarańczowa akcja przenosi konto do archiwum i blokuje logowanie. Przywrócisz je w „Zarządzanie → Archiwum → Użytkownicy”.','Zarządzaj użytkownikami → Archiwizuj',{module:'employee-archive'}],
    ['Usuń konto','Wybierz „Usuń użytkownika” i sprawdź nazwę w potwierdzeniu. Usunięcie konta i jego powiązanych danych jest trwałe.','Zarządzaj użytkownikami → Usuń użytkownika']
  ]},
  { title:'Grupy pracownicze', admin:true, steps:[
    ['Utwórz grupę','W „Zarządzanie → Ustawienia → Grupy pracownicze” wybierz „Dodaj grupę”. Podaj nazwę, na przykład L1 albo Serwis.','Ustawienia → Grupy pracownicze'],
    ['Ustaw widoczne moduły','Użyj przełączników obok nazw modułów. Kontakt z administratorem ma własny przełącznik na tej samej liście.','Widoczność modułów → Zapisz grupę'],
    ['Ustaw szablon uprawnień','Rozwiń „Zaawansowane” i włącz szablon. Wybierz domyślne tabele oraz dozwolone czynności. Zapisz grupę.','Zaawansowane → Szablon uprawnień'],
    ['Użyj szablonu','Podczas dodawania użytkownika wybierz grupę w profilu. W kroku „Tabele” zaznaczone pozycje z grupy mają etykietę „W szablonie grupy”. Możesz je odznaczyć lub dodać własne. W edycji konta przycisk „Dodaj brakujące tabele z grupy” uzupełnia formularz bez zmiany dotychczasowych kolumn. Ostateczny dostęp sprawdzisz w podsumowaniu.','Użytkownicy → Grupa pracownicza',{view:'employee-directory'}]
  ]},
  { title:'Eksport członków grupy', module:'reports', admin:true, steps:[
    ['Wybierz grupę','W „Eksport danych” wybierz „Członkowie grupy”, a następnie wskaż grupę na liście. Podgląd pokazuje aktywne konta.','Eksport danych → Członkowie grupy'],
    ['Skonfiguruj i pobierz listę','Rozwiń „Ustawienia zaawansowane”, aby wybrać kolumny lub ukryć podgląd. Przycisk „Pobierz CSV” zapisuje listę w wybranym układzie.','Ustawienia zaawansowane → Pobierz CSV']
  ]},
  { title:'Moduły i komunikacja', admin:true, steps:[
    ['Ustaw widoczność modułu','W panelu „Moduły i komunikacja” użyj przełącznika po prawej stronie danego wiersza. Wyłączony moduł znika z obszaru pracy. Zmiana widoczności nie modyfikuje uprawnień kont.','Ustawienia → Moduły i komunikacja'],
    ['Sprawdź opis i konfigurację','Najedź na ikonę „i” przy nazwie albo przejdź do niej klawiszem Tab. Jeśli włączony moduł ma dodatkowe opcje, rozwiń jego konfigurację.','Informacje → Konfiguracja'],
    ['Ustaw zasady kontaktu','Po włączeniu kontaktu rozwiń „Konfiguracja kontaktu”. Ustaw tematy rozmów i okres przechowywania archiwum. Limit aktywnych kont jest w osobnej pozycji na liście.','Kontakt z administratorem → Konfiguracja kontaktu',{module:'support'}]
  ]},
  { title:'Kontakt z administratorem', module:'support', nonAdmin:true, steps:[
    ['Wyślij zgłoszenie','Wybierz „Nowe zgłoszenie”, wskaż temat, podaj tytuł i napisz wiadomość. Rozmowa jest zapisywana w aplikacji.','Kontakt z administratorem → Nowe zgłoszenie'],
    ['Odczytaj odpowiedź','Otwórz rozmowę na liście, aby zobaczyć odpowiedzi i aktualny status. W otwartym wątku możesz dopisać wiadomość.','Wiadomości → Rozmowa → Odpowiedź']
  ]},
  { title:'Obsługa rozmów', module:'support', admin:true, steps:[
    ['Otwórz zgłoszenie','Otwórz rozmowę z listy. Możesz filtrować rozmowy według statusu lub tematu i oflagować te, do których chcesz wrócić.','Kontakt z administratorem → Rozmowa'],
    ['Zapisz decyzję','Wybierz akcję, na przykład „Oznacz jako zrobione” lub „Odrzuć”. Podaj powód w osobnym oknie i potwierdź zmianę statusu.','Rozmowa → Zmiana statusu → Powód decyzji'],
    ['Przejdź do archiwum','Użyj „Archiwizuj” i podaj powód. Zarchiwizowane rozmowy można otworzyć i przywrócić w „Zarządzanie → Archiwum → Rozmowy”.','Archiwum → Rozmowy → Przywróć',{module:'archive'}]
  ]},
  { title:'Czytanie dziennika zdarzeń', module:'archive', admin:true, steps:[
    ['Znajdź wykonawcę','Otwórz „Dziennik zdarzeń”. Wybierz dzień i rozwiń użytkownika. Wyszukiwarka pomaga znaleźć osobę, tabelę lub czynność.','Dzień → Użytkownik'],
    ['Sprawdź czynność','Rozwiń przedział czasu i wybierz „Szczegóły” przy zdarzeniu. Przerwa ponad 30 minut rozdziela sesje. Wpisy bez przypisanej osoby mają oznaczenie „Administrator”.','Sesja → Czynność → Szczegóły']
  ]},
  { title:'Konto i wygląd', module:'account', steps:[
    ['Ustaw alias','Wybierz „Konto” i otwórz „Profil”. Alias zapisuje się na koncie i pojawia się w nagłówku oraz powitaniu na pulpicie. Aby wrócić do nazwy konta, usuń alias i zapisz.','Konto → Profil → Zapisz alias'],
    ['Dostosuj wyświetlanie','W sekcji „Wyświetlanie” wybierz motyw i format wartości Tak / Nie. W sekcji „Przyciski akcji” wybierz tekst albo ikony. Zmiany działają od razu i zapisują się dla Twojego konta w tej przeglądarce.','Konto → Wyświetlanie'],
    ['Skonfiguruj 2FA','Otwórz „Weryfikacja dwuskładnikowa”. Po potwierdzeniu hasła zeskanuj kod QR lub wprowadź klucz ręcznie w aplikacji uwierzytelniającej. Na końcu podaj kod z tej aplikacji.','Konto → Weryfikacja dwuskładnikowa']
  ]}
];

@Component({
  selector: 'zl-tutorial', standalone: true, imports:[CommonModule],
  templateUrl:'./tutorial.component.html', styleUrls:['./tutorial.component.css']
})
export class TutorialComponent {
  @Input() isAdmin = false;
  @Input() permissions: string[] = [];
  @Input() hiddenModules: string[] = [];
  @Input() supportEnabled = false;
  @Input() passwordResetRequestsEnabled = false;
  @Input() employeeArchiveEnabled = false;
  @Input() hasTables = false;
  @Input() accessReady = false;
  selected = lessons[0];
  index = 0;
  topicQuery = '';
  demoIndex = 0;
  @ViewChild('practiceFrame') private practiceFrame?: ElementRef<HTMLIFrameElement>;
  private readonly sanitizer = inject(DomSanitizer);
  private previewRevision = 0;
  private previewParameters = '';
  private previewSource?: SafeResourceUrl;
  practiceExpanded = false;

  private has(feature:string){
    return this.isAdmin||this.permissions.includes(feature)
      ||(feature==='archive.documents.download'&&this.permissions.includes('archive.documents'));
  }

  private moduleVisible(module:LessonModule|undefined){
    if(module==='support')return this.supportEnabled;
    if(module==='password-reset')return this.passwordResetRequestsEnabled;
    if(module==='employee-archive')return this.employeeArchiveEnabled&&!this.hiddenModules.includes('archive');
    return !module||!this.hiddenModules.includes(module);
  }

  // Filtr dotyczy również kroków. Wspólny temat może zawierać akcje tylko dla administratora.
  private visibleSteps(lesson:Lesson){
    return lesson.steps.filter(([, , , access])=>this.moduleVisible(access?.module)
      &&(!access?.admin||this.isAdmin)&&(!access?.needsTable||this.hasTables)
      &&(!access?.features||access.features.every(feature=>this.has(feature))));
  }

  get topics(){
    if(!this.accessReady)return [];
    return lessons.filter(lesson=>(this.isAdmin?!lesson.nonAdmin:!lesson.admin)
      &&this.moduleVisible(lesson.module)&&(!lesson.needsTable||this.hasTables)
      &&(!lesson.features||(lesson.anyFeature?lesson.features.some(feature=>this.has(feature)):lesson.features.every(feature=>this.has(feature))))
      &&this.visibleSteps(lesson).length>0);
  }

  get topicGroups() {
    const query = this.topicQuery.trim().toLocaleLowerCase('pl');
    const groups = new Map<string, Lesson[]>();
    for (const topic of this.topics) {
      if (![topic.title, ...this.visibleSteps(topic).map(([title]) => title)].some(title => title.toLocaleLowerCase('pl').includes(query))) continue;
      const name = this.topicGroup(topic);
      const items = groups.get(name) ?? [];
      items.push(topic);
      groups.set(name, items);
    }
    return [...groups].map(([name, items]) => ({name, items}));
  }

  private topicGroup(lesson: Lesson) {
    if (['Przeglądanie i kopiowanie','Edycja rekordów','Archiwizacja rekordów','Powiadomienia','Widok, aktywne rekordy i historia','Konto i wygląd','Kontakt z administratorem'].includes(lesson.title))
      return 'Codzienna praca';
    if (['Wyszukiwanie i eksport CSV','Raport PDF krok po kroku','Eksport członków grupy','Łączenie tabel w raporcie','Archiwum dokumentów','Eksport dziennika zdarzeń'].includes(lesson.title))
      return 'Raporty i dokumenty';
    return 'Administracja i konfiguracja';
  }

  get lesson() {
    const topics=this.topics;
    return topics.includes(this.selected)?this.selected:topics[0]??null;
  }
  get steps(){const lesson=this.lesson;return lesson?this.visibleSteps(lesson):[];}
  get step(){return this.steps[this.currentIndex];}
  get demoTargets(): { id: string; label: string }[] {
    if (this.lesson!==lessons[0]) return [];
    if(this.currentIndex===0&&this.hiddenModules.includes('dashboard'))return [{id:'pick-table',label:'Rejestr licencji'}];
    return [
      [{id:'browse-menu',label:'Przeglądaj tabele'},{id:'pick-table',label:'Rejestr licencji'}],
      [{id:'sort-date',label:'Nagłówek wazna_do'},{id:'page-size',label:'Wierszy na stronę'}],
      [{id:'visible-columns',label:'Widoczne kolumny'},{id:'toggle-column',label:'Dowolna kolumna'}],
      [{id:'saved-views',label:'Zapisane widoki'},{id:'save-view',label:'Zapisz ten widok'}],
      [{id:'copy-number',label:'Komórka LIC-014'}]
    ][this.currentIndex];
  }

  get demoComplete() { return !!this.demoTargets.length&&this.demoIndex>=this.demoTargets.length; }

  private get previewView() {
    const lesson=this.lesson;
    if(!lesson)return 'unavailable';
    if(this.step?.[3]?.view)return this.step[3].view;
    const topic=lesson.title;
    if (topic==='Przeglądanie i kopiowanie'&&this.currentIndex===0&&!this.hiddenModules.includes('dashboard')) return 'dashboard';
    if (topic==='Konto i wygląd') return this.currentIndex===1?'account-display':'account';
    if (topic==='Grupy pracownicze') return 'workgroups';
    if (topic==='Eksport członków grupy') return 'group-export';
    if (topic==='Moduły i komunikacja') return 'modules';
    if (topic==='Kontakt z administratorem'||topic==='Obsługa rozmów') return 'support';
    if (topic==='Użytkownicy i dostępy') return 'employees';
    if (topic==='Powiadomienia') return 'notifications';
    if (topic==='Archiwum dokumentów') return 'archive';
    if (topic==='Archiwum tabel') return 'table-archive';
    if (topic==='Czytanie dziennika zdarzeń') return 'audit';
    if (this.topicGroup(lesson)==='Raporty i dokumenty') return 'reports';
    if (topic==='Ustawienia ogólne'||topic==='Widok, aktywne rekordy i historia') return 'settings';
    if (topic==='Pola archiwum i automatyzacja') return 'manage-archive';
    if (topic==='Tworzenie tabel i kolumn'||topic==='Zmiana struktury i usuwanie') return 'manage';
    return topic==='Edycja rekordów'||topic==='Dodawanie i edycja rekordów'?'edit':'browse';
  }

  // Adres ramki zależy od ekranu ćwiczenia. Zmiana numeru rewizji wymusza nowy podgląd.
  get practiceSource() {
    const params=new URLSearchParams({
      view:this.previewView, role:this.isAdmin?'admin':'user',
      theme:document.documentElement.getAttribute('data-bs-theme')||'light',
      revision:String(this.previewRevision),
      tables:this.hasTables?'1':'0', support:this.supportEnabled?'1':'0',
      resets:this.passwordResetRequestsEnabled?'1':'0', employeeArchive:this.employeeArchiveEnabled?'1':'0'
    });
    for (const module of this.hiddenModules) params.append('hidden',module);
    for (const permission of this.permissions) params.append('permission',permission);
    const query=params.toString();
    if (this.previewParameters!==query||!this.previewSource) {
      this.previewParameters=query;
      this.previewSource=this.sanitizer.bypassSecurityTrustResourceUrl(tutorialPreviewPath+'?'+query);
    }
    return this.previewSource;
  }

  get currentIndex() { return Math.max(0,Math.min(this.index, this.steps.length - 1)); }
  get verticalProgress() { return this.steps.length>1 ? this.currentIndex/(this.steps.length-1)*100 : 0; }

  select(topic: Lesson) { this.selected = topic; this.goToStep(0); }
  goToStep(index: number) {
    this.index = Math.max(0, Math.min(index, this.steps.length - 1));
    this.replayDemo();
  }

  replayDemo() {
    this.demoIndex = 0;
    this.previewRevision++;
  }

  highlightPracticeControl() {
    const root=this.practiceFrame?.nativeElement.contentDocument?.documentElement;
    if (!root) return;
    const id=this.demoTargets[this.demoIndex]?.id;
    root.dataset['tutorialFocus']=id||'';
    if (!id) return;

    // Keep the target visible when a sticky action column covers part of the table.
    const target=root.querySelector(`[data-tutorial-target="${id}"]`);
    const table=target?.closest<HTMLElement>('.table-wrap');
    if (!target||!table) return;
    const targetBounds=target.getBoundingClientRect();
    const tableBounds=table.getBoundingClientRect();
    const actions=table.querySelector('.actions-head')?.getBoundingClientRect();
    const right=actions ? Math.min(tableBounds.right,actions.left) : tableBounds.right;
    if (targetBounds.left<tableBounds.left||targetBounds.right>right) {
      table.scrollLeft+=targetBounds.left-tableBounds.left-8;
    }
  }

  @HostListener('window:message',['$event'])
  onPracticeAction(event: MessageEvent) {
    if (event.origin!==window.location.origin||event.source!==this.practiceFrame?.nativeElement.contentWindow) return;
    if (event.data?.type!=='zl-tutorial-action'||event.data.revision!==String(this.previewRevision)) return;
    if (event.data.action!==this.demoTargets[this.demoIndex]?.id) return;
    this.demoIndex++;
    this.highlightPracticeControl();
  }
}
