# Instrukcja obsługi Zarządzania Licencjami

## Konto

1. Zaloguj się loginem i hasłem. Przy pierwszym logowaniu ustaw własne hasło i zapisz kody odzyskiwania.
2. W menu **Konto** możesz zmienić alias, hasło i sposób wyświetlania wartości logicznych. W panelu weryfikacji dwuskładnikowej dodasz TOTP przez kod QR lub ręcznie wpisany klucz.
3. Polecenie wylogowania znajdziesz w menu użytkownika w prawym górnym rogu. Dłuższa bezczynność kończy sesję.

## Codzienna praca

- **Przeglądaj tabele** otwiera dane dostępne na Twoim koncie. Użyj wyszukiwania, filtrów i sortowania. Własny układ możesz zachować jako zapisany widok.
- Tryby **Przegląd** i **Edycja** pozwalają oglądać i modyfikować dane. Dostępne akcje zależą od uprawnień do tabeli, kolumn i funkcji.
- **Historia zmian**, **Aktywność rekordu** i **Zasoby** pokazują dostępne powiązania, zdarzenia i pliki dla rekordu.
- **Powiadomienia** pokazują rekordy i zdarzenia spełniające skonfigurowane reguły. **Eksport danych** udostępnia CSV oraz raporty PDF, w tym raport łączący tabele.
- **Samouczek** zawiera instrukcje krok po kroku i ćwiczenia na przykładowych danych.

## Administracja

- **Zarządzanie → Zarządzaj tabelami** pozwala tworzyć i kopiować tabele, edytować strukturę i zarządzać kopiami pojedynczych tabel.
- **Zarządzanie → Użytkownicy** otwiera katalog użytkowników. Kreator prowadzi przez profil, tabele, uprawnienia i podsumowanie. Dane logowania obsługujesz osobną akcją przy użytkowniku.
- **Zarządzanie → Archiwum** udostępnia zapisane dokumenty oraz dziennik zdarzeń. W dzienniku można filtrować wyniki, zmieniać kolejność i eksportować dane.
- W **Ustawieniach** znajdują się panele przechowywania, wyświetlania, powiadomień i bezpieczeństwa sesji. Dostęp do paneli zależy od roli i przydzielonych uprawnień.
- **Bufor danych** pozwala przywrócić rekord lub cofnąć operację w okresie retencji. Wybierz tabelę i typ operacji, otwórz szczegóły i potwierdź akcję po sprawdzeniu wartości.
- **Kopie zapasowe** udostępniają listę kopii, podgląd tabel, porównanie i odtwarzanie. Na wybranych akcjach aplikacja wymaga ręcznego wpisania kodu potwierdzenia.

## Pola archiwizacji

Administrator wybiera **Ustawienia → Praca i automatyzacja → Pola archiwizacji**, a następnie tabelę. Ten sam panel jest dostępny w zarządzaniu tabelami.

- **Pokaż w starym rekordzie** udostępnia pole do edycji w pierwszym kroku archiwizacji.
- **Pokaż w nowym rekordzie** udostępnia pole do edycji w drugim kroku.
- Niezaznaczone pole nie znika z danych. Jego wartość jest kopiowana lub ustawiana przez skonfigurowaną automatykę.
- Rozwinięcie nazwy pola pokazuje reguły automatycznego ustawiania wartości i kopiowania z innych pól.

Na końcu wybierz **Zapisz konfigurację**. Powiązania historii w panelu wyświetlania służą do wyszukiwania powiązanych rekordów, a nie do wybierania pól formularza archiwizacji.


## Widoki eksportu

W eksporcie danych panel **Widoki** pozwala zapisać i ponownie zastosować nazwany układ dla wybranej tabeli. Widok zachowuje filtry, logikę ich łączenia, wybrane pola, sortowanie i ustawienie bieżących rekordów. Zapis jest lokalny w przeglądarce, oddzielny dla zalogowanego użytkownika i tabeli, tak samo jak widoki w przeglądaniu tabel. Wybierz widok z listy, aby zastosować jego ustawienia; wybrany widok można też usunąć.
