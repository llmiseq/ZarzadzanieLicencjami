export type PermissionGroup={label:string;description:string;keys:[string,string][]};
export const PERMISSION_GROUPS:PermissionGroup[]=[
  {label:'Rekordy',description:'Wybierz dozwolone czynności na rekordach przypisanych tabel.',keys:[['records.create','Dodawanie rekordów'],['records.edit','Edycja rekordów'],['records.archive','Archiwizacja rekordów'],['records.delete','Usuwanie rekordów'],['records.restore','Przywracanie z bufora'],['records.history','Historia zmian rekordu']]},
  {label:'Struktura tabel',description:'Wybierz, które zmiany kolumn może wykonać użytkownik w przypisanych tabelach.',keys:[['tables.columns.add','Dodawanie kolumn'],['tables.columns.delete','Usuwanie kolumn'],['tables.columns.reorder','Zmiana kolejności kolumn'],['tables.columns.rename','Zmiana nazw kolumn'],['tables.columns.type','Zmiana typów danych'],['tables.columns.properties','Zmiana właściwości kolumn']]},
  {label:'Eksport danych',description:'Wybierz dozwolone sposoby pobierania danych.',keys:[['export.csv','Szybki CSV'],['export.pdf','Raport PDF'],['export.expert','Raport łączący tabele']]},
  {label:'Archiwum',description:'Podgląd dokumentu nie daje prawa do pobrania pliku.',keys:[['archive.documents.preview','Podgląd dokumentów'],['archive.documents.download','Podgląd i pobieranie dokumentów'],['archive.logs','Dziennik zdarzeń']]},
  {label:'Kopie zapasowe',description:'Uprawnienia są rozdzielone: podgląd danych, pobieranie i odtwarzanie plików.',keys:[['backups.preview','Podgląd zawartości kopii'],['backups.download','Pobieranie pliku kopii'],['backups.restore.upload','Odtwarzanie z pliku komputera'],['backups.restore.saved','Odtwarzanie zapisanej kopii']]},
  {label:'Powiadomienia',description:'Pokaż rekordy spełniające skonfigurowane reguły dla tabel.',keys:[['notifications.view','Podgląd powiadomień']]}
];
// Punkt wyjścia kreatora dla kont bez szablonu grupy.
export const DEFAULT_EMPLOYEE_PERMISSIONS = ['records.edit', 'records.archive'];
