# Pakiet materiałów klienta · Zarządzanie Licencjami 1.3.0

Stan materiałów: 23 listopada 2026 r. Dokumenty opracowano na podstawie bieżącego kodu źródłowego i konfiguracji repozytorium.

## Zawartość

- **DOKUMENTACJA_TECHNICZNA.docx** · architektura, technologie i klasy, REST API, model danych, uprawnienia, konfiguracja, procedura wdrożenia, migracje, backup/rollback, sieć i bezpieczeństwo, utrzymanie, runbooki, protokół odbioru i rejestr decyzji.
- **INSTRUKCJA_OBSLUGI.docx** · tekstowy samouczek krok po kroku dla użytkownika i administratora, przykładowe scenariusze, raportowanie i zasady bezpiecznej pracy.
- **PREZENTACJA_KLIENTA.pptx** · 17 slajdów do rozmowy z klientem: kontekst problemu, sposób pracy, funkcje, granice bieżącego zakresu, przykładowe widoki i proponowany pilotaż.
- **illustracje/** · obrazy makiet wykorzystane w dokumentach; są edytowalne jako osobne pliki PNG.

## Ważne informacje dla wdrożenia

Wersja aplikacji potwierdzona w manifestach projektu to **1.3.0**. Repozytorium nie zawiera produkcyjnej integracji z dostawcą tożsamości. Przed użyciem produkcyjnym trzeba zintegrować firmowy IAM/SSO, HTTPS, sekrety, backup i odtwarzanie, monitoring oraz polityki retencji. Pliki nie są szyfrowane end-to-end przez aplikację. Powiadomienia w bieżącym zakresie są wyświetlane wewnątrz aplikacji. Reguły datowe obsługują do 12 poziomów z własnymi nazwami działań, progami i kolorami; reguły bez daty mają własną etykietę i kolor dla stanu spełnionych warunków.

Ilustracje interfejsu w dokumentach i prezentacji to wyraźnie opisane makiety z danymi syntetycznymi · nie są zrzutami środowiska klienta. Po uruchomieniu UAT można zastąpić je zatwierdzonymi, zanonimizowanymi zrzutami.

Szczegóły i kryteria odbioru należy dopasować do docelowej infrastruktury i zatwierdzić z właścicielem procesu, administratorem, zespołem IAM, platformą oraz bezpieczeństwem klienta.
