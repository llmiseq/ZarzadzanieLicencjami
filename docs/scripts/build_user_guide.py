"""Build the illustrated Polish user guide from editable source text and diagrams."""

from pathlib import Path
from textwrap import wrap

from docx import Document
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.shared import Inches, Pt, RGBColor
from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs"
TMP = Path("/private/tmp/licensemanager-guide")
TMP.mkdir(parents=True, exist_ok=True)

NAVY = "#244F77"
INK = "#202B39"
MUTED = "#607086"
BLUE = "#EAF2FA"
GREEN = "#E9F5F0"
PURPLE = "#F1ECF8"
ORANGE = "#FBF1E5"
LINE = "#D7E0E9"

FONT = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial.ttf", 25)
FONT_BOLD = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Bold.ttf", 27)
FONT_SMALL = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial.ttf", 20)


def make_flow(path: Path, title: str, stages: list[tuple[str, str]], accent: str = NAVY):
    """Draw an illustrative flow, not a screenshot of the running product UI."""
    image = Image.new("RGB", (1500, 520), "#F4F7FA")
    draw = ImageDraw.Draw(image)
    draw.text((54, 34), title, fill=INK, font=FONT_BOLD)
    width = 318
    gap = 48
    start = 54
    top = 125
    colors = [BLUE, GREEN, PURPLE, ORANGE]
    for i, (heading, description) in enumerate(stages):
        x = start + i * (width + gap)
        draw.rounded_rectangle((x, top, x + width, top + 290), radius=22,
                               fill=colors[i % len(colors)], outline=LINE, width=3)
        draw.ellipse((x + 22, top + 20, x + 78, top + 76), fill=accent)
        draw.text((x + 39, top + 29), str(i + 1), fill="white", font=FONT_BOLD)
        draw.text((x + 24, top + 103), heading, fill=INK, font=FONT_BOLD)
        lines = wrap(description, width=30)
        for line_no, line in enumerate(lines[:4]):
            draw.text((x + 24, top + 155 + line_no * 34), line, fill=MUTED, font=FONT_SMALL)
        if i < len(stages) - 1:
            ax = x + width + 8
            draw.line((ax, top + 145, ax + gap - 14, top + 145), fill=accent, width=5)
            draw.polygon([(ax + gap - 15, top + 136), (ax + gap - 2, top + 145), (ax + gap - 15, top + 154)], fill=accent)
    image.save(path)


pages = [
    {
        "title": "Przeglądanie danych",
        "intro": "Po zalogowaniu wybierz tabelę z menu lub z pulpitu. Widok pokazuje tylko tabele i kolumny przydzielone bieżącemu użytkownikowi.",
        "figure": ("Od tabeli do rekordu", [("Wybierz tabelę", "Menu Przeglądaj tabele albo skrót pulpitu"), ("Znajdź dane", "Fraza, filtry i sortowanie"), ("Otwórz rekord", "Szczegóły, edycja lub historia")], NAVY),
        "steps": ["Użyj pola wyszukiwania, aby znaleźć fragment tekstu w dostępnych danych.", "Rozwiń wyszukiwanie zaawansowane, dodaj warunki i ustaw, czy mają być spełnione wszystkie warunki, czy dowolny.", "Kliknij nagłówek kolumny, aby sortować. Paginacja na dole pozwala przejść do dalszych rekordów.", "W sekcji Widoczne kolumny wybierz pola potrzebne w bieżącej pracy. Twój osobisty wybór ma pierwszeństwo przed widokiem domyślnym administratora, ale nie rozszerza przyznanych uprawnień.", "Zapisz filtry, kolumny i sortowanie jako własny widok, jeśli będziesz z niego korzystać ponownie."],
    },
    {
        "title": "Dodawanie i edycja rekordów",
        "intro": "Formularz udostępnia tylko pola z wybranej tabeli. Wymagane wartości i ograniczenia pól sprawdza aplikacja przed zapisem.",
        "figure": ("Praca z rekordem", [("Dodaj", "Nowy rekord i wprowadzenie wartości"), ("Sprawdź", "Popraw pola oraz daty"), ("Zapisz", "Rekord i klucz identyfikacyjny")], "#3B9C78"),
        "steps": ["Kliknij Nowy rekord i wypełnij dostępne pola. Pola numerowane automatycznie wypełnią się przy zapisie.", "Po pierwszym zapisie formularz może pozostać otwarty, aby dodać plik lub link do rekordu.", "Przy istniejącym wpisie kliknij Edytuj, zmień wartości i zapisz.", "Usuwanie wymaga odpowiedniego uprawnienia. Aplikacja prosi o potwierdzenie przed trwałym usunięciem."],
    },
    {
        "title": "Pliki i zasoby przy rekordzie",
        "intro": "Rekord może mieć kilka załączników. Użytkownik decyduje, czy pliki lub zasoby mają być dołączone do konkretnego eksportu.",
        "figure": ("Dodanie zasobu", [("Zapisz rekord", "Najpierw nadaj mu identyfikator"), ("Dodaj zasób", "Plik z komputera lub link HTTPS"), ("Podejrzyj", "Otwórz powiązany zasób")], "#557DB2"),
        "steps": ["Po zapisie rekordu wybierz Plik z komputera i wskaż obsługiwany dokument lub obraz, albo wybierz Link do zasobu.", "Dla linku podaj adres HTTPS do repozytorium, w którym przechowujesz plik. Aplikacja zapisuje adres, nie loguje użytkownika do zewnętrznego dysku.", "Użyj przycisku Wyświetl, aby rozwinąć listę załączników. Wybranie pliku otworzy jego podgląd w nowej karcie, jeśli przeglądarka obsługuje format.", "Przy eksporcie włącz Dołącz pliki i zasoby tylko wtedy, gdy odbiorca raportu powinien je otrzymać."],
    },
    {
        "title": "Powiadomienia i reguły",
        "intro": "Powiadomienia są ogólne. Administrator może tworzyć osobne reguły dla dowolnych tabel i pól, które warto monitorować.",
        "figure": ("Od warunków do listy", [("Zbuduj regułę", "Tabela, daty i dodatkowe warunki"), ("Ustaw wygląd", "Nazwa, kolor, ikona i pilność"), ("Sprawdź", "Lista dopasowanych rekordów")], "#D58A31"),
        "steps": ["W Ustawieniach powiadomień dodaj regułę i wybierz tabelę oraz opcjonalne pole daty.", "Otwórz Edytuj, aby ustawić warunki, wiele dodatkowych warunków, nazwę, ikonę, kolory i priorytet.", "Wybierz sortowanie według obliczonej pilności, ręcznych priorytetów lub bez dodatkowej kolejności.", "Na liście powiadomień rozwiń Dlaczego widzę to powiadomienie, aby odczytać dopasowane warunki. Otwórz rekord, aby przejść bezpośrednio do wpisu."],
    },
    {
        "title": "Archiwizacja i historia zmian",
        "intro": "Archiwizacja tworzy następną wersję rekordu. Zachowuje dotychczasowy wpis, a zmianę zapisuje jako spójną paczkę.",
        "figure": ("Przygotuj następną wersję", [("Archiwizuj", "Wybierz bieżący rekord"), ("Przejrzyj", "Stary i nowy wpis"), ("Zatwierdź", "Zapisz parę lub całą paczkę")], "#7D61A8"),
        "steps": ["Wybierz Archiwizuj przy rekordzie. Reguły tabeli mogą automatycznie wypełnić wybrane pola.", "Sprawdź starą wersję i przygotowany nowy rekord. Pole daty dodania nowej wersji otrzymuje aktualny czas, jeżeli konfiguracja nie narzuca innej wartości.", "Dodaj parę do paczki. Możesz przygotować więcej niż jedną parę przed zatwierdzeniem.", "Przed zapisem sprawdź różnice i wartości unikalne. Zatwierdzenie zapisuje paczkę atomowo.", "Historia rekordu pokazuje powiązane wersje, aktywność i załączniki. Uprawnienia są sprawdzane również dla tabel powiązanych."],
    },
    {
        "title": "Eksport danych i dziennik",
        "intro": "Kreator eksportu pozwala przygotować dane do przekazania lub wydrukowania. Dziennik zdarzeń jest osobnym dokumentem administracyjnym.",
        "figure": ("Od wyboru do dokumentu", [("Wybierz zakres", "Tabela, rekordy aktywne, filtry"), ("Przygotuj", "CSV, PDF lub raport ekspercki"), ("Sprawdź", "Podgląd, archiwum, pobranie")], "#3F719C"),
        "steps": ["W kreatorze wybierz tryb: szybki eksport CSV, PDF albo łączenie danych z dodatkowej tabeli.", "Domyślnie włącz tylko aktualne rekordy. Dopasuj filtry, kolumny i kolejność, a w trybie eksperckim zaznacz rekordy klawiszem Shift lub Control.", "W eksporcie PDF ustaw orientację, format strony i opcjonalnie dołącz zasoby. Zapisany dokument możesz obejrzeć albo pobrać w Archiwum.", "Administrator może wybrać Dziennik zdarzeń, sprawdzić wykonawcę i szczegóły, ustawić zakres lub pobrać log jako osobny plik.", "Przed przekazaniem eksportu sprawdź, czy zakres i załączniki odpowiadają uprawnieniom odbiorców."],
    },
    {
        "title": "Użytkownicy, uprawnienia i ustawienia",
        "intro": "Dostęp składa się z przydziału tabeli i dozwolonych czynności. Użytkownik widzi tylko dostępne sekcje i kolumny.",
        "figure": ("Dostęp użytkownika", [("Wybierz osobę", "Katalog użytkowników"), ("Przydziel", "Tabele, kolumny i funkcje"), ("Sprawdź", "Symulacja i dziennik")], "#3B9C78"),
        "steps": ["Administrator dodaje użytkownika i przydziela mu tabele.", "Rozwiń sekcje funkcji, aby włączyć dodawanie, edycję, archiwizację, eksport, dokumenty lub konkretne zmiany struktury.", "Dla tabeli można ograniczyć listę kolumn dostępnych użytkownikowi.", "W dzienniku użyj Symuluj zdarzenie, aby sprawdzić, jakie dane użytkownik może obecnie odczytać. Symulacja pokazuje stan bieżący, nie historyczny.", "W Ustawieniach ogólnych wybierz strefę czasu, miejscowość i czas przechowywania dokumentów oraz logów."],
    },
]


def add_page(doc: Document, content: dict, page_number: int):
    if page_number > 1:
        doc.add_page_break()
    heading = doc.add_heading(content["title"], level=1)
    heading.paragraph_format.space_after = Pt(8)
    p = doc.add_paragraph(content["intro"])
    p.paragraph_format.space_after = Pt(10)
    title, stages, accent = content["figure"]
    picture_path = TMP / f"flow-{page_number}.png"
    make_flow(picture_path, title, stages, accent)
    pic = doc.add_paragraph()
    pic.alignment = WD_ALIGN_PARAGRAPH.CENTER
    pic.add_run().add_picture(str(picture_path), width=Inches(6.55))
    caption = doc.add_paragraph(f"Rysunek {page_number}. Schemat procesu w aplikacji")
    caption.alignment = WD_ALIGN_PARAGRAPH.CENTER
    caption.runs[0].italic = True
    caption.runs[0].font.color.rgb = RGBColor(96, 112, 134)
    doc.add_heading("Jak wykonać zadanie", level=2)
    for step_no, step in enumerate(content["steps"], start=1):
        item = doc.add_paragraph()
        item.paragraph_format.space_after = Pt(5)
        item.add_run(f"{step_no}. {step}")


doc = Document()
section = doc.sections[0]
section.top_margin = Inches(.62)
section.bottom_margin = Inches(.62)
section.left_margin = Inches(.72)
section.right_margin = Inches(.72)

styles = doc.styles
styles["Normal"].font.name = "Arial"
styles["Normal"].font.size = Pt(10.5)
styles["Normal"].font.color.rgb = RGBColor(32, 43, 57)
styles["Title"].font.name = "Arial"
styles["Title"].font.size = Pt(30)
styles["Title"].font.bold = True
styles["Title"].font.color.rgb = RGBColor(32, 43, 57)
# Word's built-in Title style may contain a decorative blue bottom rule.
title_ppr = styles["Title"]._element.pPr
if title_ppr is not None:
    title_border = title_ppr.find("{http://schemas.openxmlformats.org/wordprocessingml/2006/main}pBdr")
    if title_border is not None:
        title_ppr.remove(title_border)
styles["Heading 1"].font.name = "Arial"
styles["Heading 1"].font.size = Pt(21)
styles["Heading 1"].font.color.rgb = RGBColor(36, 79, 119)
styles["Heading 2"].font.name = "Arial"
styles["Heading 2"].font.size = Pt(13)
styles["Heading 2"].font.color.rgb = RGBColor(36, 79, 119)

title = doc.add_paragraph(style="Title")
title.add_run("Instrukcja obsługi Zarządzanie Licencjami")
subtitle = doc.add_paragraph("Praktyczny przewodnik po pracy z tabelami, rekordami i raportami")
subtitle.runs[0].font.size = Pt(15)
subtitle.runs[0].font.color.rgb = RGBColor(96, 112, 134)
doc.add_paragraph("Wersja aplikacji 1.2.0")
cover_path = TMP / "cover.png"
make_flow(cover_path, "Główna ścieżka pracy", [("Wybierz", "Tabela i rekordy"), ("Zorganizuj", "Reguły i historia"), ("Udostępnij", "Raport lub dziennik")], NAVY)
p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
p.add_run().add_picture(str(cover_path), width=Inches(6.55))
doc.add_heading("Do czego służy aplikacja", level=2)
doc.add_paragraph("Zarządzanie Licencjami porządkuje informacje w tabelach zdefiniowanych dla potrzeb organizacji. Uprawnienia decydują, które tabele, pola i czynności są dostępne danej osobie. Samouczek w aplikacji przeprowadza przez te same kroki i animuje kolejność działań.")
doc.add_heading("Zanim zaczniesz", level=2)
doc.add_paragraph("Zaloguj się kontem zatwierdzonym przez administratora. Jeżeli lista tabel jest pusta albo brakuje przycisku, poproś administratora o odpowiedni przydział. W trybie lokalnym Development widoczne są testowe role, które nie stanowią logowania produkcyjnego.")
doc.add_page_break()

for i, content in enumerate(pages, start=1):
    add_page(doc, content, i)

doc.add_page_break()
doc.add_heading("Najczęstsze pytania", level=1)
for q, a in [
    ("Dlaczego nie widzę tabeli lub kolumny?", "Administrator mógł nie przydzielić tabeli albo ograniczyć dostępne kolumny. Widok osobisty nie może rozszerzyć tych uprawnień."),
    ("Dlaczego link do pliku się nie otwiera?", "Zewnętrzne repozytorium może wymagać własnego logowania lub uprawnień. Aplikacja zapisuje adres HTTPS, ale nie przejmuje dostępu do SharePoint, iCloud ani innego dysku."),
    ("Czy można pobrać każdy raport?", "Pobieranie zależy od osobnego uprawnienia. Podgląd dokumentu może być dozwolony bez prawa zapisania go na komputerze."),
    ("Czy daty są lokalne?", "Widok czasu korzysta ze strefy skonfigurowanej przez organizację. Nowe raporty pokazują czas lokalny oraz UTC."),
    ("Czy system wysyła powiadomienia e-mailem?", "Nie. Obecne reguły wyświetlają powiadomienia wewnątrz aplikacji."),
]:
    doc.add_heading(q, level=2)
    doc.add_paragraph(a)
doc.add_paragraph("Zarządzanie Licencjami · instrukcja dla użytkowników · 1.2.0")

path = OUT / "INSTRUKCJA_UZYTKOWNIKA.docx"
doc.save(path)
print(path)
