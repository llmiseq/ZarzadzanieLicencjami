export const WORKSPACE_MODULES = [
  { key: 'dashboard', label: 'Pulpit', settings: null },
  { key: 'browse', label: 'Przeglądanie tabel', settings: null },
  { key: 'notifications', label: 'Powiadomienia', settings: 'notification-settings' },
  { key: 'reports', label: 'Eksport danych', settings: null },
  { key: 'account', label: 'Ustawienia konta', settings: null },
  { key: 'buffer', label: 'Bufor danych', settings: 'buffer' },
  { key: 'archive', label: 'Archiwum', settings: 'retention' },
  { key: 'tutorial', label: 'Samouczek', settings: null }
] as const satisfies ReadonlyArray<{ key:string; label:string; settings:string|null }>;
