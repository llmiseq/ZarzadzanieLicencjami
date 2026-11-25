// Klucze są zapisywane w ustawieniach serwera. Zmiana etykiety nie wymaga migracji.
export const WORKSPACE_MODULES = [
  { key: 'dashboard', label: 'Pulpit', settings: null,
    description: 'Pokazuje skróty do tabel, powiadomienia i ostatnią aktywność.' },
  { key: 'browse', label: 'Przeglądanie tabel', settings: null,
    description: 'Otwiera przypisane tabele oraz umożliwia wyszukiwanie i filtrowanie rekordów.' },
  { key: 'notifications', label: 'Powiadomienia', settings: 'notification-settings',
    description: 'Pokazuje rekordy i zdarzenia spełniające reguły powiadomień.' },
  { key: 'reports', label: 'Eksport danych', settings: null,
    description: 'Pozwala pobrać dane i przygotować raport z wybranych tabel, rekordów i pól.' },
  { key: 'account', label: 'Ustawienia konta', settings: null,
    description: 'Umożliwia zmianę aliasu, hasła, weryfikacji dwuetapowej i wyglądu aplikacji.' },
  { key: 'buffer', label: 'Bufor danych', settings: 'buffer',
    description: 'Pozwala przywracać usunięte rekordy i cofać zmiany w okresie retencji.' },
  { key: 'archive', label: 'Archiwum', settings: 'retention',
    description: 'Daje dostęp do zapisanych dokumentów, dziennika zdarzeń i dostępnych archiwów kont oraz rozmów.' },
  { key: 'tutorial', label: 'Samouczek', settings: null,
    description: 'Zawiera instrukcje i ćwiczenia na przykładowych danych.' }
] as const;
