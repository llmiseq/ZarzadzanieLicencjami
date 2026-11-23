import fs from "node:fs/promises";
import path from "node:path";
import { pathToFileURL } from "node:url";
import { Presentation, PresentationFile } from "@oai/artifact-tool";

const ROOT = path.resolve(path.dirname(new URL(import.meta.url).pathname), "../..");
const SKILL_DIR = "/Users/jakubmichalik/.codex/plugins/cache/openai-primary-runtime/presentations/26.1119.11507/skills/presentations";
const RUNTIME_PYTHON = "/Users/jakubmichalik/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/bin/python3";
process.env.RUNTIME_NODE_MODULES = "/Users/jakubmichalik/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules";
const BUILD = path.join(ROOT, ".codex-presentation-build");
const OUT = path.join(ROOT, "docs/PREZENTACJA_KLIENTA.pptx");
await fs.mkdir(BUILD, { recursive: true });
await fs.mkdir(path.dirname(OUT), { recursive: true });

const C = {
  ink: "#202B39", navy: "#244F77", blue: "#2C5E8A", body: "#52657A",
  muted: "#607086", green: "#3B9C78", purple: "#8968B7", orange: "#D58A31",
  red: "#D64550", pale: "#F4F7FA", line: "#D7E0E9", white: "#FFFFFF",
  paleBlue: "#EAF2FA", paleGreen: "#E9F5F0", palePurple: "#F1ECF8", paleOrange: "#FBF1E5", paleRed: "#FCEBED",
};
const W = 1280, H = 720;
const deck = Presentation.create({ slideSize: { width: W, height: H } });

function shape(slide, geometry, x, y, w, h, fill="none", lineFill="none", lineWidth=0) {
  return slide.shapes.add({ geometry, position:{left:x,top:y,width:w,height:h}, fill,
    line:{style:"solid",fill:lineFill,width:lineWidth} });
}
function text(slide, x, y, w, h, value, size=18, color=C.body, bold=false, align="left") {
  const s=shape(slide,"textbox",x,y,w,h);
  s.text=value;
  s.text.style={fontSize:`${size}pt`,color,bold,typeface:"Arial",alignment:align};
  return s;
}
function rule(slide,x,y,w,color=C.line,h=2){shape(slide,"rect",x,y,w,h,color,"none",0);}
function pageBase(section,title,lead,num) {
  const s=deck.slides.add(); s.background.fill=C.pale;
  shape(s,"rect",0,0,14,H,C.blue); shape(s,"rect",14,0,6,H,C.green);
  text(s,72,35,1100,24,section.toLocaleUpperCase("pl-PL"),11,C.blue,true);
  text(s,72,75,1135,70,title,32,C.ink,true);
  if(lead) text(s,74,150,1120,58,lead,18,C.body,false);
  rule(s,72,665,1136,C.line,1);
  text(s,74,678,900,20,"LICENSE MANAGER  |  WERSJA 1.3.0",9,C.muted,false);
  text(s,1150,678,55,20,String(num).padStart(2,"0"),9,C.muted,true,"right");
  return s;
}
function node(slide,x,y,w,h,num,heading,copy,color=C.blue,fill=C.paleBlue) {
  shape(slide,"roundRect",x,y,w,h,fill,C.line,1);
  shape(slide,"ellipse",x+18,y+18,38,38,color,"none",0);
  text(slide,x+18,y+22,38,26,String(num),13,C.white,true,"center");
  text(slide,x+18,y+72,w-36,34,heading,18,C.ink,true);
  text(slide,x+18,y+112,w-36,h-126,copy,15,C.body,false);
}
function addCenteredLabel(slide,x,y,w,value,color=C.body,size=15,bold=false){text(slide,x,y,w,26,value,size,color,bold,"center");}
async function addMockScreen(slide, filename, x=72, y=225, w=740, h=416) {
  const bytes = new Uint8Array(await fs.readFile(path.join(ROOT,"docs/illustracje",filename)));
  slide.images.add({blob:bytes,contentType:"image/png",alt:"Makieta ilustracyjna License Manager z syntetycznymi danymi",fit:"contain",position:{left:x,top:y,width:w,height:h},geometry:"roundRect",borderRadius:"rounded-md"});
}

// 1. Cover: clear promise and product category, without invented performance claims.
{
  const s=deck.slides.add(); s.background.fill=C.navy;
  shape(s,"rect",0,0,20,H,C.green);
  text(s,82,78,1100,28,"LICENSE MANAGER  /  PREZENTACJA DLA KLIENTA",12,"#B9D2E5",true);
  text(s,82,180,1050,145,"Rejestr informacji\ndopasowany do pracy zespołu",38,C.white,true);
  text(s,86,370,900,82,"Dane, uprawnienia, powiadomienia i historia w jednym systemie.",22,"#E3ECF4",false);
  rule(s,84,510,1080,"#6D8CAA",2);
  text(s,86,542,1080,40,"Od konfiguracji własnych tabel po kontrolowany eksport dokumentów.",16,"#C6D6E4",false);
  text(s,86,630,400,28,"Wersja aplikacji 1.3.0  ·  23.11.2026",11,"#B9D2E5",false);
}

// 2. The client problem, stated in familiar operational language.
{
  const s=pageBase("Potrzeba","Dane są rozproszone między narzędziami","Informacje o zasobach, terminach i zmianach bywają w arkuszach, wiadomościach i plikach.",2);
  const items=[
    ["Różne miejsca","Trudniej znaleźć aktualny wpis i jego załączniki.",C.blue],
    ["Niejasne prawa","Użytkownicy widzą zbyt dużo albo czekają na każdą zmianę.",C.green],
    ["Brak kontekstu","Trzeba ustalać, kto wykonał czynność i dlaczego wpis się zmienił.",C.purple],
  ];
  items.forEach((it,i)=>{const y=246+i*122;shape(s,"rect",88,y,7,82,it[2]);text(s,118,y,330,35,it[0],21,C.ink,true);text(s,430,y,715,60,it[1],18,C.body,false);if(i<2)rule(s,118,y+95,1025,C.line,1);});
  text(s,88,625,1080,28,"System porządkuje proces i pozostawia decyzje o dostępie administratorowi.",15,C.blue,true);
}

// 3. Overall user journey.
{
  const s=pageBase("Przepływ pracy","Od rejestru do kontrolowanego raportu","Jedna ścieżka łączy codzienną pracę z historią i przygotowaniem dokumentów.",3);
  const data=[
    ["Zdefiniuj","Administrator tworzy tabelę i opisuje pola.",C.blue,C.paleBlue],
    ["Przydziel","Użytkownik dostaje wybrane tabele, kolumny i czynności.",C.green,C.paleGreen],
    ["Pracuj","Zespół przegląda, zmienia i archiwizuje wpisy.",C.purple,C.palePurple],
    ["Sprawdź","Reguły, dziennik i raport pokazują kontekst działania.",C.orange,C.paleOrange],
  ];
  data.forEach((d,i)=>node(s,78+i*292,270,258,300,i+1,d[0],d[1],d[2],d[3]));
  text(s,85,605,1100,30,"Dane pozostają w tabelach organizacji; eksporty są świadomie wybieranym widokiem danych.",14,C.muted,false);
}

// 4. Flexible schema.
{
  const s=pageBase("Ewidencja","Struktura tabel dopasowuje się do procesu","Można opisywać licencje i inne zasoby, bez narzucania jednego sztywnego formularza.",4);
  const y=275;
  const parts=[
    ["Metadane","Nazwa rejestru\nOpis procesu\nKolejność pól",C.blue,C.paleBlue],
    ["Kolumny","Tekst, liczby, data\nTak/Nie, UUID\nLink do zasobu",C.green,C.paleGreen],
    ["Rekordy","Wartości i klucz\nWyszukiwanie\nWidok osobisty",C.purple,C.palePurple],
  ];
  parts.forEach((p,i)=>node(s,95+i*382,y,335,270,i+1,p[0],p[1],p[2],p[3]));
  text(s,94,586,1065,32,"Administrator może zmienić nazwę, typ i kolejność pól. Usunięcie tabeli lub kolumny usuwa dane.",15,C.body,true);
}

// 5. Permissions.
{
  const s=pageBase("Dostęp","Uprawnienia mają kilka poziomów","Administrator łączy dostęp do danych z tym, co użytkownik może z nimi zrobić.",5);
  const rows=[
    ["Funkcja","Dodawanie, edycja, usuwanie, archiwizacja i eksport.",C.blue],
    ["Tabela","Użytkownik dostaje tylko rejestry potrzebne do obowiązków.",C.green],
    ["Kolumny","Grant może ograniczyć pola w obrębie przydzielonej tabeli.",C.purple],
    ["Struktura","Osobne prawa do dodania, usunięcia, przesunięcia i zmiany kolumn.",C.orange],
  ];
  rows.forEach((r,i)=>{const y=235+i*93;shape(s,"ellipse",92,y+6,42,42,r[2]);text(s,92,y+14,42,22,String(i+1),12,C.white,true,"center");text(s,155,y,245,34,r[0],20,C.ink,true);text(s,402,y,735,56,r[1],17,C.body,false);if(i<3)rule(s,155,y+66,980,C.line,1);});
  text(s,92,625,1090,26,"Ustawienia widoku nie zwiększają grantu. API ponownie sprawdza dostęp przy każdym żądaniu.",14,C.blue,true);
}

// 6. Notification rules are generic, not license-only.
{
  const s=pageBase("Powiadomienia","Własne poziomy dla różnych działań","Każda reguła dotyczy wybranej tabeli, a poziomy mają własne nazwy, progi i kolory.",6);
  const xs=[88,370,652,934];
  const values=[
    ["Zakres","Tabela i opcjonalne pole daty",C.blue],
    ["Warunki","Operator, pole i wartość; można dodać kolejne warunki",C.green],
    ["Poziomy","Do 12 własnych nazw działań, progów i kolorów",C.purple],
    ["Kolejność","Algorytm, priorytety albo brak sortowania",C.orange],
  ];
  values.forEach((v,i)=>{text(s,xs[i],260,245,35,`0${i+1}`,15,v[2],true);rule(s,xs[i],302,220,v[2],3);text(s,xs[i],332,246,35,v[0],19,C.ink,true);text(s,xs[i],378,246,160,v[1],15,C.body,false);});
  rule(s,90,535,1075,C.line,1);
  text(s,92,560,1080,48,"Użytkownik może zobaczyć dopasowanie, przeczytać „dlaczego” i otworzyć wskazany rekord.",17,C.blue,true);
  text(s,92,615,1080,24,"Powiadomienia działają w aplikacji; obecna wersja nie wysyła e-maili ani push.",12,C.muted,false);
}

// 7. Archive and traceability.
{
  const s=pageBase("Archiwizacja","Nowa wersja zachowuje kontekst poprzedniej","Operacja zapisuje pary starych i nowych rekordów razem, w jednej transakcji.",7);
  node(s,100,285,305,260,1,"Stary wpis","Zachowuje swój klucz. Reguły mogą ustawić status i edytowalne pola.",C.blue,C.paleBlue);
  node(s,487,285,305,260,2,"Przygotowanie","Skopiuj lub ustaw wartości, popraw pola wymagane i unikalne.",C.orange,C.paleOrange);
  node(s,874,285,305,260,3,"Nowy wpis","Dostaje nowe ID. Data dodania odświeża się przy tworzeniu wersji.",C.green,C.paleGreen);
  text(s,102,590,1060,36,"Można dodać do paczki kilka par; niepełna lub błędna paczka nie zapisuje części zmian.",15,C.body,true);
}

// 8. Files and linked resources.
{
  const s=pageBase("Pliki i zasoby","Dokumenty są opcjonalnie powiązane z rekordem","Jeden rekord może mieć kilka plików albo odnośników do zewnętrznego repozytorium.",8);
  text(s,88,248,480,32,"PLIK Z KOMPUTERA",12,C.blue,true);
  text(s,88,291,480,110,"Plik trafia do przechowywania aplikacji i jest pobierany przez kontrolowane API.",20,C.ink,false);
  rule(s,618,245,2,C.line,230);
  text(s,675,248,495,32,"LINK DO ZASOBU",12,C.green,true);
  text(s,675,291,495,110,"Adres HTTPS prowadzi do SharePoint, Dysku, iCloud lub innego repozytorium.",20,C.ink,false);
  rule(s,88,492,1085,C.line,1);
  text(s,90,520,1060,37,"Eksport PDF dołącza pliki i odnośniki tylko po zaznaczeniu tej opcji.",17,C.purple,true);
  text(s,90,565,1060,58,"Dostęp do pliku zależy od grantu rekordu. Aplikacja nie zapewnia szyfrowania end-to-end ani uprawnień do zewnętrznego dysku.",14,C.muted,false);
}

// 9. Exports.
{
  const s=pageBase("Eksport","Jeden kreator obsługuje kilka celów","Użytkownik wybiera zakres, format i dodatkowe zasoby przed przygotowaniem pliku.",9);
  const columns=[
    ["CSV","Szybka tabela do dalszej analizy.",C.blue],
    ["PDF","Raport do czytania i archiwizacji.",C.green],
    ["Ekspercki","Połączenie dwóch tabel przez klucz.",C.purple],
  ];
  columns.forEach((c,i)=>{const x=94+i*382;text(s,x,274,315,36,c[0],24,c[2],true);rule(s,x,323,300,c[2],4);text(s,x,349,315,88,c[1],18,C.body,false);});
  text(s,95,485,1050,28,"Wartości domyślne ułatwiają bezpieczny zakres",14,C.orange,true);
  text(s,95,527,1060,65,"Opcja „Tylko aktualne” jest domyślnie włączona. PDF pozwala dodatkowo dołączyć zasoby. W trybie zaawansowanym można wybierać rekordy klawiszami Control/Command i Shift.",16,C.ink,false);
}

// 10. Audit logs.
{
  const s=pageBase("Dziennik","Widać kto wykonał operację","Podgląd, filtry i eksport pozwalają przeanalizować aktywność w osobnym przepływie.",10);
  const steps=[
    ["Wpis","Czas, aktor, dział, tabela i czynność.",C.blue],
    ["Szczegóły","Nazwy pól i kontekst operacji.",C.green],
    ["Eksport","CSV lub PDF z wybranym zakresem.",C.purple],
  ];
  steps.forEach((a,i)=>{const x=110+i*385;shape(s,"ellipse",x,272,64,64,a[2]);text(s,x,290,64,28,String(i+1),15,C.white,true,"center");if(i<2)text(s,x+130,284,210,35,"→",28,C.muted,true,"center");text(s,x-28,371,260,35,a[0],21,C.ink,true);text(s,x-28,418,285,72,a[1],16,C.body,false);});
  rule(s,91,540,1080,C.line,1);
  text(s,93,565,1070,56,"Symulacja dostępu pokazuje stan obecny. Dziennik nie zapisuje wartości zmienionych pól i nie zastępuje logów infrastruktury.",14,C.muted,false);
}

// 11. Technical model, for implementation discussions.
{
  const s=pageBase("Model techniczny","Trzy warstwy i kontrolowane przepływy","System webowy wykorzystuje popularne komponenty i przechowuje dane w PostgreSQL.",11);
  const layers=[
    ["PRZEGLĄDARKA","Angular 20\nFormularze i widoki",C.blue,C.paleBlue],
    ["API","ASP.NET Core\n.NET 10 · reguły dostępu",C.green,C.paleGreen],
    ["BAZA","PostgreSQL 17\nMetadane i rejestry",C.purple,C.palePurple],
  ];
  layers.forEach((a,i)=>{const x=92+i*386;shape(s,"rect",x,282,315,192,a[3],C.line,1);text(s,x+22,305,275,27,a[0],12,a[2],true);text(s,x+22,352,275,34,a[1].split("\n")[0],18,C.ink,true);text(s,x+22,397,275,52,a[1].split("\n")[1],15,C.body,false);});
  text(s,94,514,1050,32,"PDF: ReportsController przekazuje dane do generatora Python/ReportLab.",16,C.body,true);
  text(s,94,559,1060,45,"API wykonuje kontrolę uprawnień i parametryzuje wartości; frontend nie łączy się bezpośrednio z bazą.",14,C.muted,false);
}

// 12. Adoption path, stated as an implementation proposal rather than a feature claim.
{
  const s=pageBase("Wdrożenie","Konfigurację warto zacząć od małego zakresu","Proponowany przebieg pilotażu ogranicza ryzyko pomyłek i ujawnia brakujące pola.",12);
  const stages=[
    ["Model danych","Wybierz jeden proces i zaprojektuj jego tabelę.",C.blue],
    ["Role","Przydziel użytkownikom tylko potrzebne funkcje i pola.",C.green],
    ["Pilot","Sprawdź dodawanie, archiwizację i raport na danych próbnych.",C.orange],
    ["Przegląd","Zbierz uwagi, popraw konfigurację i przygotuj rollout.",C.purple],
  ];
  stages.forEach((st,i)=>{const x=92+i*292;text(s,x,270,240,34,`0${i+1}`,15,st[2],true);rule(s,x,311,218,st[2],3);text(s,x,339,245,40,st[0],19,C.ink,true);text(s,x,389,235,102,st[1],15,C.body,false);});
  text(s,94,550,1070,45,"Etap produkcyjny wymaga skonfigurowania logowania, HTTPS, kopii zapasowych, retencji i monitoringu.",14,C.muted,false);
}

// 13. Scope and limitations, transparent to clients.
{
  const s=pageBase("Zakres wersji 1.3.0","Co system robi, a co wymaga wdrożenia","Rozdzielenie funkcji aplikacji od konfiguracji infrastruktury ułatwia odpowiedzialne planowanie.",13);
  text(s,90,244,495,35,"W APLIKACJI",12,C.green,true);
  const yes=["Tabele dynamiczne i formularze rekordów","Granty funkcji, tabel i kolumn","Reguły powiadomień wewnątrz aplikacji","Historia, dziennik, eksport i dokumenty"];
  yes.forEach((v,i)=>{text(s,92,294+i*55,30,28,"✓",17,C.green,true);text(s,130,294+i*55,448,34,v,15,C.ink,false);});
  rule(s,632,240,2,C.line,300);
  text(s,677,244,495,35,"DO UZGODNIENIA W ŚRODOWISKU",12,C.orange,true);
  const todo=["Produkcyjny dostawca tożsamości","TLS, sekrety, backup i monitoring","Szyfrowanie plików na infrastrukturze","Dostępy do zewnętrznych repozytoriów"];
  todo.forEach((v,i)=>{text(s,679,294+i*55,30,28,"•",17,C.orange,true);text(s,717,294+i*55,450,38,v,15,C.ink,false);});
  text(s,93,604,1080,30,"W Development działają nagłówkowe role testowe. Nie są to produkcyjne konta użytkowników.",13,C.muted,false);
}

// 14–16. Product walkthrough screens are explicitly illustrative.
{
  const s=pageBase("Przegląd produktu","Jeden rejestr, dopasowany do procesu","Administrator konfiguruje pola, a użytkownik pracuje na przydzielonym widoku.",14);
  await addMockScreen(s,"mock-table.png");
  text(s,850,265,340,35,"WIDOK REJESTRU",12,C.blue,true);
  text(s,850,310,340,110,"Znajdź wpis, zastosuj filtry i przejdź do rekordu bez szukania w wielu plikach.",19,C.ink,false);
  text(s,850,445,340,110,"Kolumny i uprawnienia są dopasowane do tabeli oraz roli użytkownika.",16,C.body,false);
  text(s,850,575,340,50,"Makieta z danymi syntetycznymi",12,C.muted,false);
}
{
  const s=pageBase("Przegląd produktu","Reguły wspierają różne rodzaje pracy","Każdy poziom powiadomienia można nazwać zgodnie z działaniem użytkownika i przypisać mu próg oraz kolor.",15);
  await addMockScreen(s,"mock-notifications.png");
  text(s,850,265,340,35,"WŁASNE WARUNKI",12,C.orange,true);
  text(s,850,310,340,125,"Reguła może sprawdzać termin lub inne wartości w rekordzie. Użytkownik widzi dopasowanie z tabel, do których ma dostęp.",19,C.ink,false);
  text(s,850,465,340,100,"Przy rekordzie można sprawdzić, dlaczego pojawił się na liście.",16,C.body,false);
  text(s,850,575,340,50,"Makieta z danymi syntetycznymi",12,C.muted,false);
}
{
  const s=pageBase("Przegląd produktu","Raport powstaje z wybranego zakresu","Podgląd pozwala sprawdzić zawartość przed pobraniem i przekazaniem dalej.",16);
  await addMockScreen(s,"mock-export.png");
  text(s,850,265,340,35,"KONTROLOWANY EKSPORT",12,C.purple,true);
  text(s,850,310,340,125,"Użytkownik wybiera tabelę, kolumny, filtry i format. Opcjonalne zasoby są dołączane dopiero po świadomym zaznaczeniu.",19,C.ink,false);
  text(s,850,465,340,100,"Raporty i dzienniki można przeglądać w archiwum, zgodnie z uprawnieniami.",16,C.body,false);
  text(s,850,575,340,50,"Makieta z danymi syntetycznymi",12,C.muted,false);
}

// 17. Close on concrete outcomes without unsupported metrics.
{
  const s=deck.slides.add(); s.background.fill=C.navy;
  shape(s,"rect",0,0,20,H,C.orange);
  text(s,82,78,1120,30,"LICENSE MANAGER  /  PODSUMOWANIE",12,"#B9D2E5",true);
  text(s,82,175,1080,68,"Wspólne miejsce pracy z danymi",34,C.white,true);
  text(s,86,275,1040,100,"Organizacja opisuje własne rejestry. Administrator ustala dostęp. Użytkownicy mogą pracować na danych, sprawdzać historię i przygotować raport w kontrolowanym zakresie.",20,"#E3ECF4",false);
  rule(s,86,438,1050,"#6D8CAA",2);
  text(s,88,480,1060,70,"Kolejny krok: wskazać proces pilotażowy, właściciela danych i wymagania środowiska.",17,"#C6D6E4",false);
  text(s,88,620,700,25,"Pytania i omówienie dopasowania do procesu",12,"#B9D2E5",true);
}

// Render every slide and export a draft PowerPoint before running the validator.
const renderDir = path.join(BUILD, "rendered");
await fs.mkdir(renderDir, { recursive: true });
async function writeBlob(file, blob) { await fs.writeFile(file, new Uint8Array(await blob.arrayBuffer())); }
for (const [i, slide] of deck.slides.items.entries()) {
  const file = path.join(renderDir, `slide-${String(i+1).padStart(2,"0")}.png`);
  await writeBlob(file, await deck.export({ slide, format:"png", scale:1 }));
}
const draft = path.join(BUILD, "client-deck-draft.pptx");
await (await PresentationFile.exportPptx(deck)).save(draft);

const { finalizePresentation } = await import(pathToFileURL(path.join(SKILL_DIR,"container_tools/artifact_tool_utils.mjs")).href);
const receipt = path.join(BUILD,"validation.json");
const result = await finalizePresentation({
  workspaceDir:ROOT,
  candidatePath:draft,
  finalPath:OUT,
  pythonExecutable:RUNTIME_PYTHON,
  integrityValidatorPath:path.join(SKILL_DIR,"container_tools/inspect_presentation_package_integrity.py"),
  layoutValidatorPath:path.join(SKILL_DIR,"container_tools/inspect_presentation_layout_geometry.py"),
  layoutArgs:["--expected-slide-size-emu","12192000,6858000","--validate-bullet-geometry","--validate-heading-fit"],
  requirements:{explicitTotalSlideCount:17,requiredNativeTableOwnerSlides:[],requiredNativeChartOwnerSlides:[]},
  fontPolicy:{basis:"design",families:["Arial"]},
  verifyArtifactToolImport:true,
  receiptPath:receipt,
});
console.log(JSON.stringify({out:OUT,slideCount:deck.slides.items.length,receipt,result},null,2));
