"""Create detailed, versioned Word documentation from the Zarządzanie Licencjami source tree."""
from pathlib import Path
from docx import Document
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_CELL_VERTICAL_ALIGNMENT
from docx.shared import Inches, Pt, RGBColor
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.enum.section import WD_SECTION
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs"
NAVY = "244F77"
BLUE = "EAF2FA"
PALE = "F4F7FA"
GREEN = "E9F5F0"
ORANGE = "FBF1E5"
PURPLE = "F1ECF8"
INK = "202B39"
MUTED = "607086"
LINE = "D7E0E9"
FIG_DIR = OUT / "illustracje"
FIG_DIR.mkdir(parents=True, exist_ok=True)


def make_ui_mockup(filename, title, mode="table"):
    """Create a clearly illustrative application screen using synthetic values."""
    w, h = 1600, 900
    im = Image.new("RGB", (w, h), "#F3F6F9")
    d = ImageDraw.Draw(im)
    regular = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial.ttf", 20)
    small = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial.ttf", 16)
    bold = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Bold.ttf", 25)
    tiny = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Bold.ttf", 14)
    d.rectangle((0, 0, w, 66), fill="#FFFFFF")
    d.rectangle((0, 66, 265, h), fill="#FFFFFF")
    d.line((265, 66, 265, h), fill="#D7E0E9", width=2)
    d.rounded_rectangle((28, 16, 70, 56), radius=8, fill="#244F77")
    d.text((38, 25), "LM", fill="white", font=tiny)
    d.text((86, 20), "Zarządzanie Licencjami", fill="#202B39", font=bold)
    d.text((36, 103), "PRZESTRZEŃ ROBOCZA", fill="#738197", font=tiny)
    for i, item in enumerate(["Pulpit", "Przeglądaj tabele", "Powiadomienia", "Eksport danych", "Archiwum", "Użytkownicy", "Samouczek"]):
        y = 148 + 55 * i
        if (mode == "table" and i == 1) or (mode == "notify" and i == 2) or (mode == "export" and i == 3):
            d.rounded_rectangle((20, y-7, 246, y+36), radius=8, fill="#EAF2FA")
        d.text((38, y), item, fill="#52657A", font=regular)
    d.text((310, 105), "BAZA LICENCJI", fill="#738197", font=tiny)
    d.text((310, 132), title, fill="#202B39", font=ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Bold.ttf", 38))
    d.text((310, 185), "Widok roboczy  ·  dane przykładowe", fill="#607086", font=regular)
    if mode == "table":
        d.rounded_rectangle((306, 237, 1560, 830), radius=12, fill="white", outline="#D7E0E9", width=2)
        d.text((340, 267), "Szukaj w tabeli…", fill="#738197", font=small)
        d.rounded_rectangle((330, 302, 1535, 357), radius=8, fill="#F4F7FA")
        cols = ["ID", "NAZWA ZASOBU", "WŁAŚCICIEL", "STATUS", "TERMIN"]
        xs = [350, 475, 820, 1090, 1305]
        for x, v in zip(xs, cols): d.text((x, 319), v, fill="#52657A", font=tiny)
        rows = [("104", "Pakiet projektowy", "A. Nowak", "Aktywny", "15.12.2026"), ("105", "Środowisko testowe", "M. Kowalski", "W przeglądzie", "08.01.2027"), ("106", "Certyfikat urządzenia", "P. Zieliński", "Aktywny", "19.04.2027"), ("107", "Konto analityczne", "A. Nowak", "Archiwum", "–")]
        for i, row in enumerate(rows):
            y = 367 + i*82
            d.line((330, y, 1535, y), fill="#E1E7ED", width=1)
            for x, v in zip(xs, row): d.text((x, y+25), v, fill="#202B39", font=small)
        d.rounded_rectangle((330, 735, 1515, 788), radius=8, fill="#EAF2FA")
        d.text((350, 750), "Filtry · kolumny · zapisany widok", fill="#244F77", font=small)
    elif mode == "notify":
        for i, (name, detail, color, fill) in enumerate([
            ("Uruchomić działanie teraz", "Zasoby · termin krótszy niż 7 dni", "#D64550", "#FCEBED"),
            ("Ustalić termin przeglądu", "Umowy · termin krótszy niż 30 dni", "#D58A31", "#FBF1E5"),
            ("Przygotować plan", "Certyfikaty · termin krótszy niż 90 dni", "#3B9C78", "#E9F5F0"),
            ("Sprawdzić przy okazji", "Sprzęt · termin krótszy niż 180 dni", "#7952B3", "#F1ECF8"),
        ]):
            y=230+i*145
            d.rounded_rectangle((310,y,1545,y+125),radius=12,fill=fill,outline=color,width=2)
            d.ellipse((340,y+37,394,y+91),fill=color)
            d.text((425,y+27),name,fill="#202B39",font=bold)
            d.text((425,y+69),detail,fill="#52657A",font=regular)
            d.rounded_rectangle((1330,y+39,1500,y+86),radius=8,fill="white",outline="#738197",width=1)
            d.text((1350,y+51),"Otwórz rekord",fill="#52657A",font=small)
    else:
        d.rounded_rectangle((306, 237, 1560, 830), radius=12, fill="white", outline="#D7E0E9", width=2)
        for i, (step, subtitle) in enumerate([("1 · Zakres", "Wybierz tabelę i zakres dat"), ("2 · Dane", "Kolumny, filtry i tylko aktualne"), ("3 · Format", "CSV, PDF albo tryb ekspercki")]):
            x=340+i*390
            d.rounded_rectangle((x,280,x+350,400),radius=12,fill=["#EAF2FA","#E9F5F0","#F1ECF8"][i],outline="#D7E0E9",width=1)
            d.text((x+20,300),step,fill="#202B39",font=bold)
            d.text((x+20,348),subtitle,fill="#52657A",font=small)
        d.text((350,455),"Podsumowanie przed wygenerowaniem",fill="#202B39",font=bold)
        for i, line in enumerate(["✓  Tabela: L100", "✓  Tylko aktualne rekordy", "✓  3 kolumny · 24 rekordy", "□  Dołącz zasoby do dokumentu"]):
            d.text((365,510+i*52),line,fill="#52657A",font=regular)
        d.rounded_rectangle((1285,735,1515,790),radius=10,fill="#244F77")
        d.text((1325,750),"Generuj raport",fill="white",font=small)
    d.rectangle((0,h-38,w,h),fill="#244F77")
    d.text((28,h-30),"MAKIETA ILUSTRACYJNA  ·  DANE SYNTETYCZNE  ·  NIE JEST ZRZUTEM ŚRODOWISKA KLIENTA",fill="white",font=tiny)
    path=FIG_DIR/filename
    im.save(path)
    return path


def add_ui_mockup(doc, filename, caption):
    low=caption.lower()
    mode="notify" if "powiadom" in low else "export" if ("eksport" in low or "raport" in low) else "table"
    path=make_ui_mockup(filename, caption, mode)
    p=doc.add_paragraph()
    p.alignment=WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before=Pt(5)
    p.paragraph_format.space_after=Pt(2)
    p.add_run().add_picture(str(path),width=Inches(6.45))
    cp=doc.add_paragraph(caption + " · makieta poglądowa, nazwy i rekordy przykładowe.")
    cp.alignment=WD_ALIGN_PARAGRAPH.CENTER
    for r in cp.runs:
        r.italic=True; r.font.size=Pt(8); r.font.color.rgb=RGBColor.from_string(MUTED)


def set_cell_shading(cell, color):
    tc_pr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:fill"), color)
    tc_pr.append(shd)


def set_cell_margins(cell, top=100, start=110, bottom=100, end=110):
    tc = cell._tc
    tc_pr = tc.get_or_add_tcPr()
    margins = tc_pr.first_child_found_in("w:tcMar")
    if margins is None:
        margins = OxmlElement("w:tcMar")
        tc_pr.append(margins)
    for edge, value in (("top", top), ("start", start), ("bottom", bottom), ("end", end)):
        node = margins.find(qn("w:" + edge))
        if node is None:
            node = OxmlElement("w:" + edge)
            margins.append(node)
        node.set(qn("w:w"), str(value))
        node.set(qn("w:type"), "dxa")


def repeat_header(row):
    tr_pr = row._tr.get_or_add_trPr()
    repeat = OxmlElement("w:tblHeader")
    repeat.set(qn("w:val"), "true")
    tr_pr.append(repeat)


def set_cell_border(cell, color=LINE, size="6"):
    tc_pr = cell._tc.get_or_add_tcPr()
    borders = tc_pr.first_child_found_in("w:tcBorders")
    if borders is None:
        borders = OxmlElement("w:tcBorders")
        tc_pr.append(borders)
    for edge in ("top", "left", "bottom", "right", "insideH", "insideV"):
        tag = "w:" + edge
        element = borders.find(qn(tag))
        if element is None:
            element = OxmlElement(tag)
            borders.append(element)
        element.set(qn("w:val"), "single")
        element.set(qn("w:sz"), size)
        element.set(qn("w:color"), color)


def add_page_number(paragraph):
    run = paragraph.add_run()
    begin = OxmlElement("w:fldChar")
    begin.set(qn("w:fldCharType"), "begin")
    instr = OxmlElement("w:instrText")
    instr.set(qn("xml:space"), "preserve")
    instr.text = " PAGE "
    end = OxmlElement("w:fldChar")
    end.set(qn("w:fldCharType"), "end")
    run._r.append(begin)
    run._r.append(instr)
    run._r.append(end)


def make_doc(title, subtitle, audience):
    doc = Document()
    sec = doc.sections[0]
    sec.page_width = Inches(8.5)
    sec.page_height = Inches(11)
    sec.top_margin = Inches(.78)
    sec.bottom_margin = Inches(.72)
    sec.left_margin = Inches(.82)
    sec.right_margin = Inches(.82)
    styles = doc.styles
    normal = styles["Normal"]
    normal.font.name = "Arial"
    normal.font.size = Pt(10.5)
    normal.font.color.rgb = RGBColor.from_string(INK)
    normal.paragraph_format.space_after = Pt(6)
    normal.paragraph_format.line_spacing = 1.12
    for style_name, size in (("Title", 30), ("Heading 1", 20), ("Heading 2", 14), ("Heading 3", 11.5)):
        st = styles[style_name]
        st.font.name = "Arial"
        st.font.size = Pt(size)
        st.font.bold = style_name != "Title" or True
        st.font.color.rgb = RGBColor.from_string(INK if style_name == "Title" else NAVY)
        st.paragraph_format.keep_with_next = True
        if style_name == "Heading 1":
            st.paragraph_format.page_break_before = False
            st.paragraph_format.space_before = Pt(17)
            st.paragraph_format.space_after = Pt(7)
        elif style_name == "Heading 2":
            st.paragraph_format.space_before = Pt(10)
            st.paragraph_format.space_after = Pt(4)
    # Remove Word's decorative Title rule so the cover stays quiet and clean.
    ppr = styles["Title"]._element.pPr
    if ppr is not None:
        border = ppr.find(qn("w:pBdr"))
        if border is not None:
            ppr.remove(border)
    header = sec.header.paragraphs[0]
    header.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    rr = header.add_run("LICENSE MANAGER     •     WERSJA 1.3.0")
    rr.bold = True
    rr.font.size = Pt(8)
    rr.font.color.rgb = RGBColor.from_string(MUTED)
    footer = sec.footer.paragraphs[0]
    footer.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    fr = footer.add_run("Zarządzanie Licencjami  |  ")
    fr.font.size = Pt(8)
    fr.font.color.rgb = RGBColor.from_string(MUTED)
    add_page_number(footer)
    p = doc.add_paragraph(style="Title")
    p.paragraph_format.space_before = Pt(80)
    p.paragraph_format.space_after = Pt(12)
    p.add_run(title)
    sp = doc.add_paragraph()
    sp.paragraph_format.space_after = Pt(16)
    sr = sp.add_run(subtitle)
    sr.font.size = Pt(16)
    sr.font.color.rgb = RGBColor.from_string(MUTED)
    meta = doc.add_paragraph()
    meta.paragraph_format.space_after = Pt(28)
    mr = meta.add_run(f"Wydanie aplikacji 1.3.0  |  Dokumentacja dla: {audience}  |  Stan na 23 listopada 2026 r.")
    mr.font.size = Pt(9)
    mr.font.color.rgb = RGBColor.from_string(MUTED)
    doc.add_paragraph("Zakres i ograniczenia", style="Heading 2")
    doc.add_paragraph("Dokument opisuje stan kodu źródłowego projektu. Wymienia funkcje, konfigurację, przepływy danych oraz zależności, które da się potwierdzić w repozytorium. Konfiguracja konkretnego środowiska, dostawcy tożsamości, kopii zapasowych i polityk organizacji wymaga osobnego uzgodnienia.")
    doc.add_page_break()
    return doc


def add_paragraphs(doc, text):
    for paragraph in text.strip().split("\n\n"):
        doc.add_paragraph(paragraph.strip())


def add_bullets(doc, entries, numbered=False):
    # Explicit numbering keeps independent procedural lists from continuing
    # one another when Word reuses the same List Number definition.
    for index, item in enumerate(entries, start=1):
        if numbered:
            p = doc.add_paragraph()
            p.paragraph_format.left_indent = Inches(0.28)
            p.paragraph_format.first_line_indent = Inches(-0.28)
            p.add_run(f"{index}.\t{item}")
        else:
            doc.add_paragraph(item, style="List Bullet")


def add_table(doc, headers, rows, widths=None, font_size=8.8):
    table = doc.add_table(rows=1, cols=len(headers))
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = False
    header = table.rows[0]
    repeat_header(header)
    for i, label in enumerate(headers):
        cell = header.cells[i]
        cell.text = label
        set_cell_shading(cell, NAVY)
        set_cell_margins(cell)
        set_cell_border(cell)
        cell.vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
        for p in cell.paragraphs:
            p.paragraph_format.space_after = Pt(0)
            for run in p.runs:
                run.font.name = "Arial"
                run.font.size = Pt(font_size)
                run.font.bold = True
                run.font.color.rgb = RGBColor(255, 255, 255)
    for ri, row in enumerate(rows):
        cells = table.add_row().cells
        for ci, value in enumerate(row):
            cells[ci].text = str(value)
            cells[ci].vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
            set_cell_margins(cells[ci])
            set_cell_border(cells[ci])
            if ri % 2:
                set_cell_shading(cells[ci], PALE)
            for p in cells[ci].paragraphs:
                p.paragraph_format.space_after = Pt(0)
                p.paragraph_format.line_spacing = 1.0
                for run in p.runs:
                    run.font.name = "Arial"
                    run.font.size = Pt(font_size)
                    run.font.color.rgb = RGBColor.from_string(INK)
    if widths:
        for row in table.rows:
            for idx, width in enumerate(widths):
                row.cells[idx].width = Inches(width)
    doc.add_paragraph().paragraph_format.space_after = Pt(2)
    return table


def section(doc, title, body=None, level=1):
    doc.add_heading(title, level=level)
    if body:
        add_paragraphs(doc, body)


def add_flow_figure(doc, title, stages, filename, accent=NAVY):
    """Insert a simple explanatory diagram; it is a process drawing, not a UI screenshot."""
    width, height = 1800, 445
    img = Image.new("RGB", (width, height), "#F4F7FA")
    draw = ImageDraw.Draw(img)
    regular_path = "/System/Library/Fonts/Supplemental/Arial.ttf"
    bold_path = "/System/Library/Fonts/Supplemental/Arial Bold.ttf"
    title_font = ImageFont.truetype(bold_path, 36)
    head_font = ImageFont.truetype(bold_path, 25)
    body_font = ImageFont.truetype(regular_path, 19)
    draw.text((36, 24), title, fill="#202B39", font=title_font)
    n = len(stages)
    margin = 35
    gap = 38
    box_width = (width - margin * 2 - gap * (n - 1)) // n
    top, bottom = 110, 402
    fills = ["#EAF2FA", "#E9F5F0", "#F1ECF8", "#FBF1E5"]
    for i, (heading, description) in enumerate(stages):
        x = margin + i * (box_width + gap)
        draw.rounded_rectangle((x, top, x + box_width, bottom), radius=18,
                               fill=fills[i % len(fills)], outline=f"#{LINE}", width=3)
        draw.ellipse((x + 22, top + 20, x + 76, top + 74), fill=f"#{accent.lstrip('#')}")
        number = str(i + 1)
        bounds = draw.textbbox((0, 0), number, font=head_font)
        draw.text((x + 49 - (bounds[2]-bounds[0])/2, top + 31), number, fill="white", font=head_font)
        draw.text((x + 24, top + 98), heading, fill="#202B39", font=head_font)
        words = description.split()
        lines, line = [], ""
        for word in words:
            test = (line + " " + word).strip()
            if draw.textlength(test, font=body_font) > box_width - 48 and line:
                lines.append(line)
                line = word
            else:
                line = test
        if line:
            lines.append(line)
        for j, text in enumerate(lines[:5]):
            draw.text((x + 24, top + 146 + j * 31), text, fill="#607086", font=body_font)
        if i < n - 1:
            ax = x + box_width + 7
            ay = top + 164
            draw.line((ax, ay, ax + gap - 13, ay), fill=f"#{accent.lstrip('#')}", width=5)
            draw.polygon([(ax + gap - 16, ay - 9), (ax + gap - 3, ay), (ax + gap - 16, ay + 9)], fill=f"#{accent.lstrip('#')}")
    path = FIG_DIR / filename
    img.save(path)
    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(4)
    p.paragraph_format.space_after = Pt(2)
    p.add_run().add_picture(str(path), width=Inches(6.5))
    caption = doc.add_paragraph(f"Schemat: {title.lower()}")
    caption.alignment = WD_ALIGN_PARAGRAPH.CENTER
    caption.paragraph_format.space_after = Pt(8)
    for r in caption.runs:
        r.italic = True
        r.font.size = Pt(8)
        r.font.color.rgb = RGBColor.from_string(MUTED)


def technical_doc():
    doc = make_doc("Dokumentacja techniczna Zarządzanie Licencjami", "Architektura, API, model danych i utrzymanie", "administratorów technicznych, programistów i zespołów utrzymania")
    doc.add_heading("Jak korzystać z dokumentacji", level=1)
    add_paragraphs(doc, "To dokument dla osób rozwijających, wdrażających i diagnozujących Zarządzanie Licencjami. Najpierw opisuje system jako całość, potem rozkłada go na frontend, API i bazę danych. Kolejne rozdziały dokumentują uprawnienia, przepływy użytkowe, bezpieczeństwo, uruchomienie i znane ograniczenia.\n\nBieżący numer produktu to 1.3.0, potwierdzony w `frontend/package.json` i pliku projektu API. Repozytorium nie zawiera kompletnej historii wydań dla wcześniejszych numerów. Dlatego historyczne wpisy poniżej rozróżniają wersje od kolejności migracji EF Core.")
    add_table(doc, ["Temat", "Rozdziały"], [
        ("Utrzymanie aplikacji", "Architektura, komponenty, API, model danych"),
        ("Bezpieczeństwo", "Tożsamość, uprawnienia, walidacja dynamicznego SQL, pliki"),
        ("Operacje", "Konfiguracja, Docker Compose, migracje, retencja i diagnostyka"),
        ("Historia", "Wydanie 1.3.0 i udokumentowane etapy migracji")], [1.8, 4.8])
    doc.add_heading("Spis treści", level=1)
    toc_left = [
        "1. Zakres produktu", "2. Architektura uruchomieniowa", "3. Technologie i biblioteki",
        "4. Układ repozytorium", "5. Frontend", "6. Backend i klasy", "7. Model danych",
        "8. Model uprawnień", "9. REST API", "10. Rekordy i daty", "11. Załączniki",
        "12. Archiwizacja", "13. Powiadomienia", "14. Eksport i raporty",
    ]
    toc_right = [
        "15. Dziennik audytowy", "16. Konfiguracja i wdrożenie", "17. Diagnostyka",
        "18. Bezpieczeństwo", "19. Wersje i historia zmian", "20. Lista przed wydaniem",
        "21. Plan implementacyjno-wdrożeniowy", "22. Instalacja i konfiguracja",
        "23. Migracje i rollback", "24. Sieć i zabezpieczenia", "25. Utrzymanie i runbooki",
        "26. Odbiór i testy akceptacyjne", "27. Rejestr decyzji", "28. Ilustracje interfejsu",
    ]
    add_table(doc, ["Rozdział", "Rozdział"], [
        (toc_left[i], toc_right[i]) for i in range(14)
    ], [3.3, 3.3], 8.0)
    doc.add_page_break()

    section(doc, "1. Zakres produktu", "Zarządzanie Licencjami jest aplikacją webową do prowadzenia rejestrów w tabelach konfigurowanych przez administratora. Nazwa produktu historycznie odnosi się do rejestru licencji, ale model danych pozwala opisywać również inne zasoby i procesy. Użytkownicy pracują na tabelach, do których zostali przydzieleni, a administrator może sterować dostępem do funkcji i kolumn.\n\nWersja 1.3.0 obejmuje dynamiczny schemat tabel, operacje na rekordach, historię powiązań, archiwizację, dołączanie plików i linków, reguły powiadomień, eksporty, archiwum dokumentów, dziennik zdarzeń, pulpit, ustawienia lokalizacji i kurs samouczka. Nie należy opisywać produktu jako gotowego do produkcyjnego SSO: repozytorium zawiera nagłówkowy mechanizm Development, a nie skonfigurowanego dostawcę tożsamości produkcyjnej.")
    section(doc, "2. Architektura uruchomieniowa", "System uruchamia się jako trzy usługi. Przeglądarka pobiera aplikację Angular z Nginx. Frontend wysyła żądania HTTP do ASP.NET Core API. API używa PostgreSQL zarówno do tabel systemowych EF Core, jak i do kontrolowanych tabel biznesowych tworzonych na żądanie administratora. Raport PDF generuje Python i ReportLab.\n\nWszystkie odczyty i zmiany tabel biznesowych przechodzą przez API. Frontend nie łączy się z PostgreSQL bezpośrednio i nie buduje SQL. Kontroler ustala aktora oraz wymagane uprawnienie, a serwis sprawdza grant do tabeli i kolumn. Dane systemowe przechowują metadane opisujące fizyczne tabele.")
    add_table(doc, ["Usługa", "Technologia", "Odpowiedzialność", "Port / granica"], [
        ("frontend", "Angular 20, TypeScript, RxJS, Bootstrap 5.3, Nginx", "Widoki, formularze, walidacja interfejsu, sterowanie przepływem pracy.", "Port 4200 w konfiguracji Compose"),
        ("backend", "ASP.NET Core, .NET 10, EF Core 10, Npgsql", "REST API, autoryzacja operacji, reguły biznesowe, PDF/CSV.", "Port 8080; baza przez wewnętrzną sieć Compose"),
        ("db", "PostgreSQL 17", "Metadane, rejestry dynamiczne, załączniki, logi i gotowe dokumenty.", "Brak publikowanego portu hosta w Compose")], [1.0, 1.7, 2.65, 1.25], 8.2)
    section(doc, "2.1 Diagram przepływu", "Przeglądarka → Nginx zbudowanym frontendem → API ASP.NET Core → PostgreSQL. API łączy logikę funkcjonalną z serwisem dostępu i serwisem dynamicznych tabel. Zdarzenia operacyjne zapisuje AuditService. Eksport raportu PDF kieruje wybrane, już autoryzowane dane do renderera ReportLab i zapisuje gotowy dokument w tabeli raportów.")
    section(doc, "2.2 Granice komponentów", "Frontend może ukrywać sekcje, do których użytkownik nie ma dostępu, ale to tylko wygoda interfejsu. Ostateczną kontrolę musi wykonać API. Zmiana DOM lub ręczne wywołanie endpointu nie może przyznać dostępu. Dynamiczne nazwy tabel i kolumn nie są parametrami SQL, więc serwis waliduje je według allow-listy, a następnie cytuje. Wartości rekordów przekazuje przez parametry Npgsql.")

    section(doc, "3. Technologie i biblioteki", "Wersje zależności należy potwierdzać w manifestach projektu przed aktualizacją. Tabela pokazuje technologię i rolę na podstawie bieżącego źródła.")
    add_table(doc, ["Technologia", "Miejsce", "Rola w aplikacji", "Uwagi utrzymaniowe"], [
        ("Angular 20", "frontend/package.json", "Komponenty standalone i aplikacja SPA.", "Budowanie przez Angular CLI; TypeScript około 5.9."),
        ("RxJS", "frontend/src/app", "Asynchroniczne żądania API i subskrypcje stanu.", "Połączenia powinny obsługiwać błędy i kończyć się."),
        ("Bootstrap 5.3", "frontend/src/styles.css", "Siatka i podstawowe kontrolki.", "Style aplikacji nadpisują wzorce dla motywów i formularzy."),
        ("ASP.NET Core / .NET 10", "backend/LicenseManager.Api", "REST, DI, pipeline middleware, kontrolery.", "Wersja docelowa net10.0."),
        ("EF Core 10", "Data/AppDbContext.cs", "Migracje i tabele metadanych.", "Nie tworzy dynamicznego schematu biznesowego przez encje."),
        ("Npgsql", "serwisy API", "Parametryzowane zapytania i połączenie z PostgreSQL.", "Nazwy dynamiczne wymagają osobnej walidacji."),
        ("PostgreSQL 17", "docker-compose.yml", "Trwała baza danych.", "Port bazy nie jest wystawiony na hosta przez Compose."),
        ("Python / ReportLab", "Reports/render.py", "Składanie PDF i fonty tekstu raportu.", "Zależności dostarczane w obrazie backendu."),
        ("Docker Compose", "docker-compose.yml", "Lokalne spięcie frontend/API/DB.", "Uruchamiać z katalogu zawierającego plik Compose."),
    ], [1.3, 1.45, 2.2, 1.65], 8.0)

    section(doc, "4. Układ repozytorium i punkty wejścia")
    add_table(doc, ["Ścieżka", "Rola i elementy", "Zmiany typowe dla"], [
        ("frontend/src/app/app.component.ts", "Powłoka aplikacji, pulpit, wybór tabel, rekordy, filtry, historia, zasoby, użytkownicy i dialogi.", "Przepływów wspólnych i stanu ekranu."),
        ("frontend/src/app/app.component.html", "Główna nawigacja, panele, tabela, formularze i okna dialogowe.", "Struktury widoków i tekstów UI."),
        ("frontend/src/app/notifications.component.*", "Konfiguracja reguł i lista dopasowań powiadomień.", "Warunków, kolorów, ikon oraz sortowania."),
        ("frontend/src/app/reports.component.*", "Kreator danych, CSV/PDF i tryb ekspercki.", "Kroków eksportu i wyboru rekordów."),
        ("frontend/src/app/tutorial.component.*", "Lekcje grupowane w zwijane działy; sekwencja kroków i animowany diagram.", "Samouczka i objaśnień operacji."),
        ("backend/LicenseManager.Api/Program.cs", "Konfiguracja DI, middleware, limity, nagłówki i migracje.", "Konfiguracji serwera."),
        ("Controllers/*.cs", "REST endpoints i granice uprawnień.", "Kontraktu API."),
        ("Services/DynamicTableService.cs", "Operacje dynamicznych tabel i rekordów.", "Walidacji danych, zapytań, archiwizacji i DDL."),
        ("Models/SystemModels.cs", "Encje metadanych i danych systemowych.", "Modelu systemowego i migracji."),
        ("Data/Migrations", "Kolejne zmiany schematu systemowego.", "Wersjonowania modelu EF Core."),
        ("backend/LicenseManager.Api/Reports/render.py", "Generator raportu PDF.", "Składu dokumentu, fontów i tabel raportu."),
        ("database/", "Pliki inicjalizacyjne i opis bazy.", "Uruchomienia i konfiguracji DB."),
    ], [1.9, 3.1, 1.6], 7.9)

    section(doc, "5. Frontend i odpowiedzialność komponentów", "AppComponent jest centralnym koordynatorem, a komponenty wyspecjalizowane rozdzielają funkcje rozbudowane. W przyszłych zmianach warto przenosić samodzielne procesy do komponentu, jeżeli mają własny stan i kontrakt API. Zachowuje to czytelność i ogranicza ryzyko rozbijania podstawowej nawigacji.")
    add_table(doc, ["Komponent / plik", "Odpowiedzialność", "Stan lub usługi"], [
        ("AppComponent", "Pulpit, tabela, formularze rekordów, załączniki, archiwizacja, historia, audyt i dostęp.", "ApiService, modele, localStorage, preferencje tabeli."),
        ("ReportsComponent", "Wybór tabel, filtrów, kolumn, zakresu, trybu CSV/PDF/eksperckiego oraz zasobów.", "ApiService, filtr aktywnych rekordów, zaznaczenie Shift/Control."),
        ("NotificationsComponent", "Wiele reguł per tabela, edytor warunków, kolory, ikony, priorytet i sortowanie.", "ApiService i modele reguł."),
        ("AdminArchiveComponent", "Lista dokumentów i dzienników, podgląd i pobranie zgodne z grantem.", "ApiService i metadane raportu."),
        ("GeneralSettingsComponent", "Strefa czasowa, lokalizacja i retencja.", "Ustawienia ogólne API."),
        ("TutorialComponent", "Lekcje filtrowane rolą i uprawnieniami, nawigacja oraz animowany schemat.", "Tablica lessons; flowNodes z sekwencją do diagramu."),
        ("ApiService", "Wspólny kontrakt HTTP do wszystkich obszarów API.", "HttpClient i AuthInterceptor."),
        ("AuthInterceptor", "Nagłówki identyfikacji lokalnej w Development.", "Nie jest produkcyjnym mechanizmem uwierzytelnienia."),
        ("archive-actions.ts", "Czyste funkcje wyliczania pól do archiwizacji.", "Reguły pól i wartości z rekordów."),
        ("helpers.ts", "Formatowanie kolumn, paginacja i wejścia formularza.", "Funkcje bez zależności od UI."),
    ], [1.55, 3.45, 1.6], 7.9)
    section(doc, "5.1 Stan pulpitu i tabel", "Stan aktywnego panelu, wybranej tabeli, filtrów, strony, zaznaczonych kolumn i modalu znajduje się w AppComponent lub właściwym komponencie. Pulpit pokazuje skróty do tabel, powiadomienia i ostatnią aktywność zależnie od ustawień użytkownika. Preferencje kart pulpitu są zapisywane lokalnie. Stan danych w tabeli pochodzi z API, nie z cache przeglądarki.")
    section(doc, "5.2 Zapisane widoki", "Widok tabeli obejmuje frazę, sortowanie, kierunek, filtry, logikę AND/OR, listę kolumn, filtr aktywnych rekordów i rozmiar strony. Widoki zapisane przez użytkownika trafiają do localStorage tej przeglądarki. Nie są centralnie synchronizowane między urządzeniami i nie stanowią uprawnienia. Po wybraniu widoku frontend wczytuje zapisane ustawienia i żąda danych ponownie z API.")
    section(doc, "5.3 Pierwszeństwo widoczności kolumn", "Grant kolumn wyznacza maksymalny zakres. Jeśli użytkownik ma osobiste ustawienie widoczności, zastępuje ono domyślny widok administratora, ale lista jest przecięta z przydzielonymi kolumnami. Ustawienie użytkownika nie może odsłonić pola, którego grant nie przydziela. Dla administratora widok domyślny jest zarządzany oddzielnie.")
    section(doc, "5.4 Responsywność i dostępność", "Style bazowe znajdują się w frontend/src/styles.css, komponenty mają własne arkusze. Samouczek respektuje prefers-reduced-motion. Interaktywne przyciski powinny mieć etykiety, a operacje nie mogą przekazywać znaczenia wyłącznie przez kolor. Wprowadzając zmiany w tabelach, należy zachować klawiaturowe operacje zaznaczania rekordów oraz czytelne przewijanie małych ekranów.")

    section(doc, "6. Backend: klasy i zakres odpowiedzialności")
    add_table(doc, ["Klasa", "Odpowiedzialność", "Zasady utrzymania"], [
        ("Program", "Składa aplikację: konfiguracja, DI, nagłówki bezpieczeństwa, CORS, limity, obsługa wyjątków, migracje.", "Nie umieszczać danych uwierzytelniających w kodzie; ograniczać CORS."),
        ("AccessController", "Zwraca bieżący kontekst /api/access/me.", "Dane identity muszą pochodzić od zaufanego middleware."),
        ("TablesController", "Tabele, rekordy, historia, widoki, załączniki, eksport CSV, archiwizacja i struktura.", "Sprawdzać grant funkcjonalny i grant tabeli/kolumny po stronie serwera."),
        ("AdminController", "Użytkownicy, audyt, symulacja, dzienniki i dokumenty archiwalne.", "Admin-only endpointy wymagają autoryzacji; preview logów dopuszcza grant archive.logs."),
        ("NotificationsController", "Zapis reguł, ustawień sortowania oraz dopasowania dostępne bieżącemu aktorowi.", "Walidować kolumny/operator i filtrować tabele według grantów."),
        ("ReportsController", "Przygotowuje eksport, PDF, archiwum i podgląd dokumentu.", "Autoryzować wszystkie źródłowe tabele oraz zasoby dołączane do raportu."),
        ("GeneralSettingsController", "Odczyt i zapis lokalizacji, strefy czasu i retencji.", "Walidować identyfikator strefy czasu i zakres dni retencji."),
        ("DynamicTableService", "Waliduje metadane i wykonuje SQL dla dynamicznych tabel.", "Identifier allow-list; wartości parametrów; kontrola grantów; transakcje."),
        ("EmployeeAccessService", "Rozstrzyga uprawnienia funkcjonalne na podstawie roli lub PermissionsJson.", "Admin ma override; zwykły aktor wymaga wiarygodnego employee_id."),
        ("AuditService", "Zapisuje aktora, operację, tabelę i zredagowane szczegóły.", "Nie zapisywać wartości pól ani sekretów w details."),
        ("AuditRetentionService", "Usuwa przekroczone wpisy audytu zgodnie z retencją.", "Działa jako HostedService; monitorować błędy zadania."),
        ("AppDbContext", "Konfiguracja tabel EF Core i relacji encji systemowych.", "Każda zmiana schematu systemowego wymaga migracji."),
        ("AppDbContextFactory", "Kontekst projektowy dla narzędzi EF Core.", "Nie zastępuje konfiguracji runtime."),
        ("render.py", "Buduje gotowy PDF z danych przekazanych przez API.", "Nie pobiera samodzielnie danych z PostgreSQL."),
    ], [1.35, 3.15, 2.1], 7.7)

    section(doc, "7. Model danych systemowego schematu")
    add_paragraphs(doc, "Tabele z prefiksem `_lm_` przechowują konfigurację produktu i relacje. Tabele biznesowe powstają na podstawie ManagedTable i ManagedColumn i mają własny schemat danych. Klucze obce w modelu systemowym wiążą konfigurację z użytkownikiem lub tabelą. Fizyczny DDL dynamiczny wykonuje serwis.")
    add_table(doc, ["Encja", "Najważniejsze pola", "Znaczenie"], [
        ("ManagedTable", "Id, Name, Description, CreatedAt", "Opis tabeli fizycznej i kolekcja definicji kolumn."),
        ("ManagedColumn", "ManagedTableId, Name, DataType, IsPrimaryKey, IsAutoIncrement, IsNullable, IsUnique, DefaultValue, Position", "Metadane pojedynczego pola i jego kolejność."),
        ("Employee", "Id, FirstName, LastName, Department, Position, PermissionsJson, ExtraFields", "Katalog użytkowników w aplikacji; nie jest źródłem uwierzytelnienia."),
        ("TableGrant", "EmployeeId, ManagedTableId, ColumnsJson", "Przydział tabeli i opcjonalne ograniczenie kolumn."),
        ("ArchiveFieldRule", "ManagedTableId, ColumnName, IsEditable, IsNewEditable, IsAutomated, SourceColumnId, NewRecordActionJson", "Reguły automatyzacji i pól pokazywanych przy archiwizacji."),
        ("TableViewSetting", "ManagedTableId, ActiveColumnName, ActiveOnlyByDefault, VisibleColumnsJson, HistoryRelationsJson", "Domyślny widok i relacje historii dla tabeli."),
        ("EmployeeTableViewSetting", "EmployeeId, ManagedTableId, VisibleColumnsJson", "Osobisty widok kolumn, przycięty grantem."),
        ("NotificationRule", "TableId, DateColumnName, ConditionsJson, LevelsJson, Priority, Enabled", "Warunki i maksymalnie 12 poziomów z własną nazwą działania, kolorem i progiem."),
        ("RecordAttachment", "TableId, RecordKey, FileName, ContentType, ResourceUrl, Length, Content, UploadedBy", "Bajty pliku albo URL; jeden rekord może mieć wiele zasobów."),
        ("AuditEvent", "Actor, Operation, TableName, Details, CreatedAt", "Dziennik działań. Identyfikacja osoby jest mapowana przez zaufane claimy."),
        ("ApplicationSetting", "LocationName, TimeZoneId, retencja, NotificationSortMode", "Globalne ustawienia używane przez nowe raporty i sortowanie."),
        ("DocumentRetentionSetting", "ManagedTableId, RetentionDays", "Nadpisanie retencji dokumentów dla danej tabeli."),
        ("Report", "Metadane i gotowe bytes PDF/CSV", "Przechowuje dokumenty wygenerowane w aplikacji."),
    ], [1.5, 2.55, 2.55], 7.65)
    section(doc, "7.1 Typy dynamicznych kolumn", "Mapa typów w DynamicTableService obejmuje VARCHAR(500), TEXT, RESOURCE (varchar 2048), INTEGER, BIGINT, DECIMAL/NUMERIC (numeric 18,4), DOUBLE PRECISION, BOOLEAN, DATE, TIME, TIMESTAMP (timestamp with time zone) oraz UUID. Auto-increment działa tylko dla typów całkowitych. Nazwy tabel i kolumn muszą pasować do wzorca ASCII `[A-Za-z][A-Za-z0-9_]{0,62}`; prefiks `_lm_` pozostaje zastrzeżony. Istniejące dane mogą ograniczać zmianę typu, klucza głównego, UNIQUE i NOT NULL.")

    section(doc, "8. Model uprawnień")
    add_paragraphs(doc, "Kontrola dostępu składa się z tożsamości, roli, uprawnienia funkcjonalnego i grantu do tabeli/kolumn. Konfiguracja UI może ukryć sekcję, lecz API zawsze powinno zweryfikować operację. Administrator omija funkcjonalne ograniczenia z EmployeeAccessService, ale błędy konfiguracji tożsamości i źródła danych nadal wymagają obsłużenia.")
    add_table(doc, ["Wymiar", "Przykłady", "Egzekwowanie"], [
        ("Rola", "Admin; User", "ClaimsPrincipal z middleware; w lokalnym Development istnieje identity testowe."),
        ("Funkcja", "records.create, records.edit, records.delete, records.archive", "EmployeeAccessService oraz warunki w kontrolerze."),
        ("Tabela", "ManagedTableId przypisane do użytkownika", "DynamicTableService.EnsureAccess."),
        ("Kolumny", "ColumnsJson w TableGrant", "Odczyt i zapis filtrują pola na podstawie grantu."),
        ("Archiwum dokumentów", "archive.documents.preview / download", "Endpointy podglądu i pobierania rozdzielają dostęp."),
        ("Dziennik", "archive.logs", "Podgląd i eksport logów osobno sprawdzają dostęp."),
        ("Struktura", "tables.columns.add / delete / reorder / rename / type / properties", "Szczegółowe prawa na operację, tabela nadal musi być przydzielona."),
    ], [1.5, 2.6, 2.5], 8.0)
    section(doc, "8.1 Lista kluczowych grantów funkcjonalnych", "Zestaw obejmuje przegląd tabel i rekordów, tworzenie (`records.create`), edycję (`records.edit`), usuwanie (`records.delete`), archiwizację (`records.archive`), eksport CSV/PDF/ekspercki, podgląd i pobieranie dokumentów, powiadomienia (`notifications.view`), dostęp do logów (`archive.logs`) oraz sześć zmian struktury. Dokładny zestaw jest zdefiniowany w grupach uprawnień frontendu i powtarzany w sprawdzeniach backendu. Zmiana tylko jednego z tych miejsc powoduje niespójność UI i API.")
    section(doc, "8.2 Symulacja dostępu", "Symulacja administratora odczytuje bieżące funkcje, tabele, kolumny, filtr aktywności i próbkę rekordów. Nie odtwarza historycznego stanu uprawnień, bo granty nie są wersjonowane. Nie należy przedstawiać jej jako rekonstrukcji uprawnień z chwili wcześniejszego zdarzenia.")

    section(doc, "9. Przegląd REST API")
    add_paragraphs(doc, "API używa prefiksu `/api`. Z wyjątkiem health check endpointy wymagają uwierzytelnienia albo grantu. Poniższa tabela opisuje główne trasy; konkretne DTO, nazwy pól i statusy należy weryfikować bezpośrednio w kontrolerze oraz docs/API.md przed zmianą integracji.")
    add_table(doc, ["Obszar", "Metoda / trasa", "Zakres"], [
        ("Health", "GET /api/health", "Gotowość API."),
        ("Aktor", "GET /api/access/me", "Rola i kontekst bieżącego użytkownika."),
        ("Tabele", "GET/POST /api/tables; PATCH/DELETE /api/tables/{id}", "Lista, tworzenie, metadane i usunięcie tabeli."),
        ("Wiersze", "GET/POST /api/tables/{id}/rows; GET /record/{key}; PUT/DELETE /rows/{key}", "Stronicowanie, filtrowanie, odczyt, insert, update i delete."),
        ("Widoki", "GET/PUT /view-settings; PUT/DELETE /personal-columns", "Konfiguracja administratora i kolumn użytkownika."),
        ("Historia", "GET /rows/{key}/history; GET /rows/{key}/activity", "Powiązane wersje oraz działania dotyczące rekordu."),
        ("Załączniki", "GET/POST /rows/{key}/attachments; POST /attachments/link; GET /attachments/{id}; DELETE /rows/{key}/attachments/{id}", "Lista, zapis, link, podgląd/pobranie i usuwanie zasobów."),
        ("Struktura", "POST /columns; PATCH /columns/order; PATCH /columns/{name}/rename|type|properties; DELETE /columns/{name}", "Zmiany pól, osobno chronione grantami struktury."),
        ("Archiwizacja", "GET/PUT /archive-config; POST /rows/archive-batch", "Konfiguracja i atomowe zatwierdzenie do 100 par rekordów."),
        ("Eksport", "GET /tables/{id}/export", "CSV w bieżącym zakresie danych."),
        ("Użytkownicy", "GET/POST/PUT/DELETE /api/admin/employees", "Katalog oraz granty administratora."),
        ("Audyt", "GET /admin/audit, /audit/preview, /audit/export, /audit/export/pdf, /audit/simulate/{employeeId}", "Odczyt, filtry, export oraz symulacja dostępu."),
        ("Powiadomienia", "GET/PUT /api/notifications/rules; GET/PUT /settings; GET /api/notifications", "Reguły, tryb sortowania i dopasowania dostępne użytkownikowi."),
        ("Raporty", "POST /api/reports; GET /api/reports; GET /{id}; GET /{id}/preview", "Generowanie, archiwum i podgląd PDF."),
        ("Ustawienia", "GET/PUT /api/settings", "Strefa czasu, lokalizacja i retencja."),
        ("Dokumenty", "GET/DELETE /api/admin/documents; GET/PUT /documents/retention", "Katalog i retencja dokumentów."),
    ], [1.2, 3.2, 2.2], 7.5)
    section(doc, "9.1 Filtry i paginacja", "Lista wierszy przyjmuje stronę, rozmiar (1–200), wyszukiwanie, sort, descending, filtry, logikę AND/OR oraz includeInactive. Tekst frazy jest łączony z warunkami filtrów przez AND. Operatory obejmują eq, neq, contains, startsWith, endsWith, gt, gte, lt, lte, isEmpty i isNotEmpty. Operator tekstowy jest walidowany względem typu kolumny. Backend ogranicza kolumny dostępne z grantu i parametryzuje wartości.")
    section(doc, "9.2 Błędy i statusy", "Kontrolery zwracają odpowiedzi 400 dla błędnych danych/reguł, 403 dla braku uprawnienia, 404 dla nieznanych zasobów i 500 dla nieobsłużonych błędów. Warstwa wspólnej obsługi wyjątków może mapować treść na JSON z polem `message`. Klient powinien wyświetlać komunikat serwera i zachować formularz, aby można było poprawić dane.")

    section(doc, "10. Przepływ dodania i edycji rekordu", "Frontend buduje formularz z metadanych ManagedColumn. Backend sprawdza przyjmowane nazwy, typy, wartości obowiązkowe oraz granty kolumn. Serwis tworzy INSERT albo UPDATE z parametrami, a kontroler zapisuje w audycie nazwę operacji, tabelę i listę nazw pól bez wartości pól. Dla widocznych tabel rekord wymaga klucza głównego. Klucz auto-increment jest wyliczany przez PostgreSQL.")
    add_bullets(doc, [
        "Nowy wiersz: POST /tables/{id}/rows; API zwraca klucz utworzonego wpisu.",
        "Odczyt pojedynczego wpisu: GET /tables/{id}/record/{key}.",
        "Edycja: PUT /tables/{id}/rows/{key}; wymaga records.edit i tabeli.",
        "Usunięcie: DELETE /tables/{id}/rows/{key}; wymaga records.delete; powiązane załączniki są usuwane razem.",
        "Dane załączników są przechowywane osobno i powiązane z kluczem rekordowym.",
    ])
    section(doc, "10.1 Daty, strefa czasu i archiwizacja", "TIMESTAMP mapuje się na `timestamp with time zone`. API oczekuje wartości zgodnych z UTC dla kolumn PostgreSQL tego typu. Frontend konwertuje wartości lokalne w określonych ścieżkach używając strefy skonfigurowanej w ustawieniach. Przy archiwizacji rozpoznawane nazwy daty utworzenia są odświeżane dla nowej wersji, chyba że administrator ustawi jawną wartość. Zmiany strefy czasu należy weryfikować zarówno na wejściu, jak i w formacie widoku.")

    section(doc, "11. Załączniki oraz zewnętrzne zasoby", "Rekord może mieć wiele załączników. Własny plik jest zapisany w kolumnach Content, FileName, ContentType i Length encji RecordAttachment. Link jest zapisany jako ResourceUrl i musi używać HTTPS. API łączy zasób z identyfikatorem tabeli i kluczem rekordu, a w odczycie ponownie sprawdza dostęp do tabeli. Podgląd pliku przechodzi przez endpoint wymagający dostępu.")
    add_paragraphs(doc, "Plików nie szyfruje end-to-end kod aplikacji. Ochrona zależy od TLS, zabezpieczenia bazy, kopii zapasowych, uprawnień systemowych i konfiguracji hosta. Dla linku zewnętrznego aplikacja nie weryfikuje konta użytkownika w repozytorium ani praw do pliku. Zewnętrzny dysk może nadal wymagać oddzielnego logowania.\n\nEksport PDF dołącza pliki/linki tylko po aktywnym zaznaczeniu opcji. Wymaga to przejścia tych samych kontroli dostępu co raport i rekord źródłowy. Wartość domyślna powinna pozostać wyłączona przy zmianach API, jeśli użytkownik nie zaznaczył jawnie załączenia.")

    section(doc, "12. Archiwizacja wersji rekordu")
    add_paragraphs(doc, "Archiwizacja przygotowuje parę: aktualizację poprzedniego wpisu oraz wstawienie nowego wpisu. Administracyjny zestaw reguł może określić które pola da się edytować w starym i nowym wpisie, wartości ustawiane automatycznie oraz kopiowanie z innego pola. Identyfikator starego rekordu nie zmienia się. Nowy rekord dostaje nowe ID. Wymagany jest auto-increment klucza głównego.\n\nUżytkownik może przygotować do 100 par w paczce. `ApplyArchiveBatchAsync` weryfikuje i przygotowuje wartości, rozpoczyna transakcję Npgsql, aktualizuje poprzednie wiersze, wstawia nowe, a w przypadku błędu wycofuje paczkę. Interfejs pozwala zmienić wartości i usunąć parę przed zatwierdzeniem.")
    add_table(doc, ["Etap", "Stary wpis", "Nowy wpis"], [
        ("Wybór", "Czytaj i zatwierdź klucz źródłowy.", "Skopiuj do formularza pola według konfiguracji."),
        ("Automatyzacja", "Wartość stała lub kopia zgodnego pola.", "Domyślne kopiowanie, stała wartość albo kopia źródła."),
        ("Daty", "Pozostają dane poprzedniej wersji, chyba że reguła przewiduje zmianę.", "Data dodania nowego rekordu może być odświeżona do bieżącego czasu w strefie konfiguracji."),
        ("Zapis", "Aktualizacja wykonana w transakcji.", "Wstawienie nowego wpisu w tej samej transakcji."),
    ], [1.1, 2.65, 2.65], 8.3)
    section(doc, "12.1 Ryzyko operacji DDL", "Dodanie kolumny NOT NULL w tabeli z danymi wymaga zgodnej wartości domyślnej. Zmiana typu może wyczyścić niekonwertowalne wartości do NULL i złagodzić ograniczenie NOT NULL. Operacja zgłasza liczbę wyczyszczonych wartości. Usunięcie kolumny i tabeli jest trwałe i wymaga jawnego potwierdzenia. Kopię bazy należy przygotować przed zmianą produkcyjną.")

    section(doc, "13. Powiadomienia: konfiguracja i ewaluacja")
    add_paragraphs(doc, "NotificationRule opisuje jedną regułę przypisaną do tabeli. Może mieć własną etykietę, pole daty, warunki, ikonę, priorytet i flagę Enabled. Reguła datowa przechowuje w LevelsJson do 12 poziomów; każdy poziom ma konfigurowalną nazwę opisującą działanie, kolor oraz próg w dniach. Kolor nie narzuca nazwy ani znaczenia. Reguła bez daty ma jeden poziom opisujący stan spełnienia warunków. Warunki są serializowane w ConditionsJson i łączone jako wszystkie spełnione. Migracja LevelsJson mapuje istniejące progi i barwy, zachowując kompatybilność. Reguła może opierać się na dacie, pozostałej wartości lub innych typowanych warunkach obsługiwanych przez kontroler.\n\nNotificationsController pobiera reguły, sprawdza typy kolumn/operatorów, ogranicza dane do aktywnej reguły oraz tabel dostępnych aktorowi. Każdy wynik zachowuje identyfikator reguły i tabeli, dzięki czemu UI może wyjaśnić dopasowanie. Kolor ma etykietę i ikonę dla dostępności; nie jest jedynym nośnikiem stanu.")
    add_table(doc, ["Sortowanie", "Cel", "Zachowanie"], [
        ("algorithm", "Sortowanie wyliczane", "Kolejność ocenia pozostały czas lub wartość i sygnały krytyczności."),
        ("priority", "Ręczne priorytety", "Najpierw reguły o wyższej pilności według numeru priorytetu."),
        ("none", "Brak dodatkowego sortowania", "Wyniki pozostają w kolejności zwróconej przez ewaluację."),
    ], [1.4, 1.8, 3.2], 8.3)
    section(doc, "13.1 Ograniczenia powiadomień", "Obecna funkcja wyświetla listę wewnątrz aplikacji; nie wysyła maili, SMS ani powiadomień push. Ewaluacja nie zastępuje zadania okresowego ani monitorowania terminów poza aplikacją. Należy monitorować wydajność przy dużej liczbie tabel i reguł. Reguły i wyniki muszą być filtrowane przez bieżące granty tabel.")

    section(doc, "14. Eksporty, raporty i dziennik")
    add_paragraphs(doc, "CSV korzysta z zakresu tabeli, filtrów, sortowania oraz ustawienia rekordów aktualnych. Limity eksportu chronią przed pobraniem nieograniczonej liczby wierszy. Raport PDF jest budowany przez ReportsController i renderer `Reports/render.py`, a gotowe bytes są zapisywane do tabeli raportów. Tryb ekspercki łączy dwie tabele przez wybrane pola klucza. Dokument archiwalny ma endpointy listy, podglądu i pobrania z oddzielnymi kontrolami dostępu.\n\nEksport dziennika zdarzeń ma osobny preview, CSV i PDF. Logi mogą być przechowywane jako dokument osobno od raportów tabelarycznych. Zakres obejmuje filtrowanie według wykonawcy, czasu i frazy. Zrzut może zawierać identyfikator osoby, dział, operację, tabelę i szczegóły, o ile dostępne są zaufane powiązania.")
    add_table(doc, ["Obszar", "Plik / dane", "Kontrola"], [
        ("CSV tabeli", "Tabele i wybrane pola.", "Dostęp do tabeli, grant kolumn, zakres wierszy i filtr aktywnych."),
        ("PDF", "Czytelny raport z metadanymi i stronami.", "Dostęp do źródeł, uprawnienie export.pdf i opcjonalne zasoby."),
        ("PDF ekspercki", "Raport z joinem po kluczu.", "Uprawnienie export.expert i granti do obu tabel."),
        ("Dziennik CSV/PDF", "Kto/co/kiedy oraz szczegóły.", "archive.logs, filtry, retencja logów."),
        ("Załączniki", "Plik źródłowy lub adres linku.", "Dostęp do rekordu i jawne dołączenie do dokumentu."),
    ], [1.3, 2.35, 2.75], 8.0)
    section(doc, "14.1 Retencja", "ApplicationSetting przechowuje domyślne dni dla raportów i audytu, a DocumentRetentionSetting może nadpisać retencję dla tabeli. `AuditRetentionService` okresowo czyści stare wpisy audytu. Czas życia załączników wymaga przeglądu po usunięciu rekordu i polityki backupu; dokumentacja nie potwierdza kryptograficznego wymazywania z kopii zapasowych.")

    section(doc, "15. Dziennik audytowy")
    add_paragraphs(doc, "AuditService zapisuje aktora w oparciu o zaufany claim employee_id, a w jego braku claim sub. Aplikacja nie ufa dowolnej nazwie wyświetlanej jako tożsamości. Operation jest krótkim kodem, na przykład ROW_CREATE, ROW_UPDATE, ROW_DELETE, SCHEMA_CHANGE_TYPE. Details zawiera selektywne metadane, np. klucz rekordu i nazwy pól, ale nie ich wartości.\n\nNie każdy odczyt musi generować osobny wpis o każdym rekordzie: część operacji odczytu jest agregowana lub zapisywana z parametrami zapytania. Przy audycie należy rozróżnić log aplikacji, dziennik biznesowy w bazie oraz logi hosta/contenera. Dziennik zdarzeń aplikacji nie jest pełnym systemem SIEM.")

    section(doc, "16. Konfiguracja środowiska i wdrożenie")
    add_paragraphs(doc, "Plik `.env.example` dokumentuje zmienne wymagane do lokalnego Compose. Skopiuj go do `.env`, wypełnij silnymi lokalnymi sekretami i nie dodawaj `.env` do repozytorium. `docker-compose.yml` uruchamia bazę, backend i frontend. API może wykonywać migracje przy starcie. W środowisku wielu replik migracje wymagają koordynacji.")
    add_table(doc, ["Krok", "Polecenie / ustawienie", "Oczekiwany rezultat"], [
        ("Przygotuj zmienne", "cp .env.example .env", "Lokalny plik sekretów poza repozytorium."),
        ("Ustaw Development", "ASPNETCORE_ENVIRONMENT=Development", "Lokalna tożsamość testowa; tylko dev."),
        ("Uruchom usługi", "docker compose up --build -d", "PostgreSQL healthy, API i frontend running."),
        ("Sprawdź API", "curl -i http://localhost:8080/api/health", "HTTP 200 i status ok."),
        ("Otwórz frontend", "http://localhost:4200", "Angular SPA za Nginx."),
        ("Zatrzymaj", "docker compose down", "Kontenery zatrzymane, wolumen zachowuje dane."),
    ], [1.3, 2.75, 2.35], 8.0)
    section(doc, "16.1 Ustawienia operacyjne", "W produkcji należy skonfigurować HTTPS przez reverse proxy, ASPNETCORE_ENVIRONMENT=Production, zaufany provider tożsamości, ograniczony CORS, sekrety poza repozytorium, obserwowalność, rotację logów, backup i test odtwarzania. Port bazy nie powinien być otwierany dla klientów. Ograniczenie rate-limit w Program.cs trzeba dostroić do ruchu i reverse proxy.")
    section(doc, "16.2 Migracje", "Migracje systemowe znajdują się w Data/Migrations. Przy uruchomieniu API wykonuje Database.MigrateAsync(). Wdrożenie z kilkoma instancjami może uruchomić migrację współbieżnie; w produkcji rozważ jednorazowy job migracyjny z dedykowaną rolą. Zmiany dynamicznych tabel przechodzą przez serwis i są kontrolowane oddzielnie od migracji EF.")

    section(doc, "17. Obsługa błędów i diagnostyka")
    add_table(doc, ["Objaw", "Pierwsze sprawdzenie", "Możliwy obszar"], [
        ("Frontend: Błąd żądania (0)", "Sprawdź, czy kontener API działa, port 8080 jest osiągalny, proxy i adres API są zgodne.", "Brak połączenia, CORS, proxy, certyfikat, kontener."),
        ("/api/health nie odpowiada", "docker compose ps; docker compose logs backend db", "Compose uruchomiono z niewłaściwego katalogu, baza, port, backend."),
        ("Brak tabel", "GET /api/tables, bieżąca tożsamość, grant użytkownika.", "Tożsamość, grant tabeli, błąd metadanych."),
        ("Odczyt tabeli wolny", "Zapytanie/filtry, plan SQL, liczba kolumn, liczba wierszy, zasoby hosta.", "Nieoptymalny search/regex, skan dynamicznej tabeli."),
        ("Zapis DateTimeOffset odrzucony", "Sprawdź offset wejściowej daty i strefę API/PostgreSQL.", "Kolumna timestamp with time zone i parametr bez UTC."),
        ("PDF jest pusty", "Sprawdź odpowiedź create, log render.py, Content-Length i blob preview.", "Błąd bytes/base64, nagłówki, ścieżka zasobu."),
        ("Załącznik znika", "Wpis RecordAttachment, klucz rekordu i odpowiedź endpointu attachments.", "Błędny klucz, uprawnienie, relacja lub rozmiar."),
        ("Reguła nie zwraca wyniku", "Enabled, nazwy kolumn, operator, ConditionsJson, dostęp do tabeli.", "Warunki AND, typ wartości, filtr aktywnych danych."),
        ("Wysokie CPU", "Sprawdź pętlę odświeżania, endpointy GET, limity, logi i profil zapytań.", "Polling, re-render, iteracja całej tabeli, zbyt szerokie zapytanie."),
    ], [1.65, 2.75, 2.0], 7.8)
    section(doc, "17.1 Błąd żądania (0)", "Status 0 oznacza, że przeglądarka nie otrzymała poprawnej odpowiedzi HTTP. Frontend nie może sam stwierdzić, czy winny jest backend, sieć, port, proxy, CORS, DNS czy przerwanie żądania. Najpierw sprawdź kontenery, potem health endpoint, a następnie żądanie w zakładce Network i log backendu. Build frontendu może przechodzić mimo niedziałającego API w runtime.")
    section(doc, "17.2 Wysokie zużycie CPU", "Jeśli CPU gwałtownie rośnie, porównaj jeden wywołany widok ze świeżą sesją: logi API, liczbę GET na minutę, backend query duration i proces Node/Nginx. Zwróć uwagę na odpytywanie w setInterval, subskrypcje niezwalniane przy zmianie komponentu, duże filtrowanie w przeglądarce i render całej kolekcji. Nie należy usuwać paginacji ani historii dla samego zmniejszenia obciążenia; należy ograniczyć zakres zapytania i ponownie mierzyć.")

    section(doc, "18. Bezpieczeństwo: fakty i prace wdrożeniowe")
    add_bullets(doc, [
        "Mechanizm X-Dev-* działa wyłącznie w Development i nie uwierzytelnia produkcyjnie.",
        "Należy podłączyć zatwierdzony provider tożsamości i wiarygodnie mapować claim pracownika.",
        "TLS, sekrety, CORS, dostęp do bazy, backup i monitoring wymagają konfiguracji środowiska.",
        "Dynamiczne identyfikatory SQL są walidowane, a wartości muszą być przekazywane parametrami.",
        "Pliki w rekordach są przechowywane jako bajty w bazie. Kod nie deklaruje szyfrowania end-to-end.",
        "Zewnętrzny adres HTTPS nie potwierdza, że odbiorca raportu ma dostęp do repozytorium.",
        "Dziennik nie zapisuje wartości zmienionych pól i nie zastępuje SIEM.",
        "Symulacja dostępu pokazuje granty obecne, a nie odtworzony historyczny snapshot.",
    ])

    section(doc, "19. Historia zmian i wersje")
    add_paragraphs(doc, "Numer 1.3.0 jest potwierdzony w package.json i csproj. Zrzuty wcześniejszych interfejsów zawierały numer 1.1.1, ale repozytorium nie zachowuje kompletnych release notes tej wersji. W wydaniu 1.3.0 dodano do 12 konfigurowalnych poziomów powiadomień z nazwą działania, kolorem i progiem oraz migrację LevelsJson zachowującą starsze reguły.")
    add_table(doc, ["Wersja / etap", "Potwierdzone źródło", "Zakres"], [
        ("1.1.1", "Wcześniejszy interfejs; brak release notes w repo.", "Szczegóły zmian nie są wiarygodnie przypisane do wersji."),
        ("1.2.0", "Poprzednie metadane wydania.", "Dynamiczne tabele, dostępy, widoki, historia, powiadomienia, archiwizacja, załączniki, raporty i audyt."),
        ("1.3.0", "frontend/package.json, API csproj i migracja NotificationLevels.", "Do 12 nazwanych poziomów powiadomień, każdy z własnym progiem i kolorem; migracja zachowuje wcześniejsze reguły."),
        ("19.11.2026 migracje", "Nazwy migracji EF Core.", "Reguły archiwizacji i pierwsze ustawienia widoku."),
        ("20.11.2026 migracje", "Nazwy migracji EF Core.", "Raporty, reguły/opcje powiadomień, granty użytkowników i kolumn, załączniki."),
        ("22.11.2026 migracja", "AttachmentResourceLinks.", "Linki zasobów przy rekordach."),
    ], [1.35, 2.35, 2.7], 7.9)
    section(doc, "19.1 Zasada kolejnych wydań", "Przy każdej zmianie wydania aktualizuj semver w package.json i csproj razem z CHANGELOG.md. Opis wydania powinien podać datę, funkcje, wpływ migracji i wymagane kroki administratora. Numer migracji nie jest sam w sobie numerem release.")

    section(doc, "20. Lista kontrolna przed wydaniem")
    add_bullets(doc, [
        "Czy zmieniono DTO i równocześnie ApiService oraz modele TypeScript?",
        "Czy kontroler weryfikuje rolę, grant funkcji, tabeli i kolumn?",
        "Czy dynamiczne nazwy SQL są walidowane, a dane wartości parametryzowane?",
        "Czy zmiana modelu EF ma migrację i obsługę istniejącej bazy?",
        "Czy transakcja obejmuje wszystkie zapisy jednej archiwizowanej paczki?",
        "Czy eksport obejmuje tylko aktywne rekordy domyślnie i respektuje załączniki wybrane przez użytkownika?",
        "Czy audit details nie zawiera treści poufnej lub wartości pól?",
        "Czy instrukcja i CHANGELOG pasują do implementacji i numeru wersji?",
        "Czy build frontend/backend przeszedł w środowisku z wymaganymi SDK?",
    ], numbered=True)

    # Client hand-off additions: separates confirmed product behavior from
    # environment-specific implementation and operational decisions.
    doc.add_page_break()
    section(doc, "21. Pakiet implementacyjno-wdrożeniowy", "Ten rozdział jest podstawą do warsztatu technicznego i przygotowania pilotażu. Wskazuje wymagania, odpowiedzialności, kolejność prac oraz dowody odbioru. Jest punktem startowym dla konkretnego środowiska klienta; nie zastępuje zatwierdzonej architektury, DPIA, procedury zmian ani planu ciągłości działania.")
    add_table(doc, ["Etap", "Prace", "Wynik / bramka"], [
        ("0 · Discovery", "Właściciel procesu, źródła danych, klasyfikacja informacji, liczba ról, wolumen, integracje, wymagania dostępności.", "Uzgodniony zakres pilotażu i kryteria sukcesu."),
        ("1 · Projekt", "Model tabel, nazwy i typy pól, reguły archiwizacji, powiadomienia, retencja, role i ścieżki eksportu.", "Zatwierdzony słownik danych i macierz uprawnień."),
        ("2 · Środowisko", "DNS/TLS, hosty/kontenery, PostgreSQL, sekrety, dostawca tożsamości, sieć, backup i monitoring.", "Środowisko testowe z udokumentowaną konfiguracją."),
        ("3 · Konfiguracja", "Tabele, uprawnienia, ustawienia czasu, reguły i retencja.", "Konfiguracja odtworzona z listy kontrolnej."),
        ("4 · Weryfikacja", "Testy funkcjonalne, negatywne testy dostępu, wydajność, kopia i odtworzenie.", "Protokół odbioru podpisany przez właściciela i IT."),
        ("5 · Uruchomienie", "Okno zmian, migracja, weryfikacja health, użytkownicy pilotażu, kanał wsparcia.", "Decyzja go/no-go, plan wycofania i właściciel dyżuru."),
        ("6 · Przekazanie", "Instrukcja administratora, runbook, rejestr decyzji, szkolenie i lista znanych ograniczeń.", "Pakiet operacyjny przekazany zespołowi klienta."),
    ], [1.05, 3.25, 2.3], 8.0)
    section(doc, "21.1 Wymagane strony i odpowiedzialności", "Klient wyznacza właściciela danych, właściciela biznesowego procesu, administratora aplikacji, operatora platformy, właściciela tożsamości oraz osobę zatwierdzającą eksporty i retencję. Dostawca aplikacji odpowiada za poprawne zbudowanie i udokumentowanie artefaktu, ale nie może samodzielnie zatwierdzić polityk bezpieczeństwa organizacji. Przed implementacją trzeba przypisać odpowiedzialność za każdą decyzję i eskalację.")
    add_table(doc, ["Rola", "Odpowiedzialność przy wdrożeniu"], [
        ("Właściciel procesu", "Słownik pojęć, cykl życia rekordu, wyjątki, kryteria odbioru."),
        ("Właściciel danych", "Klasyfikacja, źródło prawdy, poprawność, minimalizacja i retencja."),
        ("Administrator aplikacji", "Tabele, uprawnienia, powiadomienia, widoki i dokumenty."),
        ("Zespół IAM", "OIDC/OAuth lub zatwierdzony mechanizm, mapowanie claimów i wylogowanie."),
        ("Zespół platformy", "Sieć, TLS, kontenery, baza, sekrety, obserwowalność, kopie i odtworzenie."),
        ("Bezpieczeństwo / DPO", "Ocena ryzyka danych, logowanie, retencja, dostępy i wymagane zgody."),
    ], [1.55, 5.05], 8.4)

    section(doc, "22. Szczegółowa procedura instalacji i konfiguracji")
    add_bullets(doc, [
        "Utwórz repozytorium wdrożeniowe klienta i przypnij zatwierdzony tag/commit; zarchiwizuj obrazy kontenerów wraz z digestami.",
        "Przygotuj osobne środowiska testowe i produkcyjne oraz oddzielne bazy, sekrety, domeny i tożsamości serwisowe.",
        "Wygeneruj unikalne losowe hasła administratora bazy i aplikacji. Umieść je w firmowym sejfie sekretów i wstrzyknij do procesu uruchomienia; nie wpisuj ich do pliku w repozytorium.",
        "Ustaw ASPNETCORE_ENVIRONMENT=Production, publiczny adres API, CORS wyłącznie dla domeny aplikacji i parametry connection string z rolą aplikacyjną.",
        "Podłącz zaufanego dostawcę tożsamości i mapowanie trwałego identyfikatora pracownika. Nie używaj X-Dev-* ani testowego selektora roli.",
        "Wystaw frontend i API przez HTTPS. Nie publikuj portu PostgreSQL do sieci użytkowników. Ogranicz reguły sieciowe do koniecznych przepływów.",
        "Uruchom migracje w oknie zmian. Dla wielu replik wykonaj je jako kontrolowany, jednorazowy job przed uruchomieniem pozostałych instancji.",
        "Sprawdź /api/health, logi startowe, migrację schematu, połączenie z bazą i poprawne ładowanie tabel przed testem z użytkownikiem.",
        "Skonfiguruj tabelę pilotażową, próbne rekordy, granty funkcji/tabel/kolumn, datę i strefę czasu, reguły oraz retencję.",
        "Przeprowadź testy akceptacyjne z kontem administratora i kontami o ograniczonych grantach; zachowaj raport wyników i zrzuty dowodowe.",
    ], numbered=True)
    add_table(doc, ["Zmienna", "Znaczenie", "Zasada dla środowiska klienta"], [
        ("ASPNETCORE_ENVIRONMENT", "Środowisko ASP.NET Core.", "Production; wartość Development jest wyłącznie dla lokalnej demonstracji."),
        ("ASPNETCORE_URLS", "Adres nasłuchu API w kontenerze.", "Adres wewnętrzny usługi; TLS kończy zatwierdzony reverse proxy."),
        ("ConnectionStrings__Default", "Połączenie Npgsql do PostgreSQL.", "Sekret wstrzykiwany z sejfu; dedykowana rola; TLS DB zgodnie z polityką."),
        ("CORS_ORIGINS", "Dozwolone źródła przeglądarkowe.", "Jawna lista HTTPS domen klienta; bez wildcard."),
        ("ANGULAR_API_URL", "Adres API osadzany w frontendzie przy budowaniu.", "Musi wskazywać publiczną trasę API, a nie localhost."),
        ("POSTGRES_*", "Baza oraz role tworzone przez usługę Postgres Compose.", "Użyj wyłącznie dla wdrożenia Compose; nie używaj przykładów .env jako sekretów."),
    ], [1.75, 2.0, 2.85], 8.0)
    section(doc, "22.1 Istotne ograniczenie uwierzytelnienia", "Obecny kod rejestruje DevelopmentIdentityHandler i w tym środowisku czyta nagłówki X-Dev-*. Nie znaleziono gotowej konfiguracji OIDC, SAML ani innego produkcyjnego providera w repozytorium. W środowisku Production chronione API wymaga zatem implementacji i integracji zatwierdzonego mechanizmu tożsamości przed udostępnieniem go użytkownikom. Zakres integracji obejmuje walidację podpisu i issuer/audience, mapowanie trwałego subject na employee_id, cykl życia sesji/tokenów, obsługę wylogowania, MFA zgodnie z polityką klienta oraz testy odmowy dostępu.")

    section(doc, "23. Migracje, kopie zapasowe i wycofanie wersji")
    add_paragraphs(doc, "Schemat systemowy ewoluuje przez migracje EF Core z `backend/LicenseManager.Api/Data/Migrations`. Schemat biznesowy powstaje dynamicznie w PostgreSQL i zmienia go API. Migracja EF oraz zmiana tabeli biznesowej to dwie różne klasy zmian i muszą być zapisane w protokole wdrożenia. Ponieważ usunięcie tabeli lub kolumny jest destrukcyjne, nie wykonuj takich operacji jako nieplanowanej czynności produkcyjnej.")
    add_bullets(doc, [
        "Przed zmianą zatwierdź opis wpływu, wymagane okno serwisowe i osoby uprawnione.",
        "Utwórz kopię zgodnie z polityką organizacji; szyfruj i przechowuj ją poza wolumenem produkcyjnym.",
        "Zapisz identyfikator wersji aplikacji, digesty obrazów i numer migracji EF przed aktualizacją.",
        "Wdroż najpierw na kopii testowej danych lub reprezentatywnym środowisku UAT; sprawdź rekordy, załączniki, raporty i granty.",
        "W produkcji wykonaj migrację w oknie zmian, zweryfikuj stan aplikacji i zapisz wynik health check oraz smoke testów.",
        "Przy niepowodzeniu zatrzymaj rollout. Wycofanie może wymagać przywrócenia kopii; cofnięcie binariów nie odwraca automatycznie zmian danych.",
        "Po wdrożeniu przetestuj odtworzenie kopii na odrębnym środowisku i udokumentuj czas odtworzenia.",
    ], numbered=True)
    add_table(doc, ["Decyzja operacyjna", "Wartość do uzgodnienia przed produkcją"], [
        ("RPO", "Maksymalna akceptowana utrata danych; właściciel biznesowy zatwierdza."),
        ("RTO", "Maksymalny czas przywrócenia usługi; platforma potwierdza testem."),
        ("Tryb backupu", "Pełny/inkrementalny i ewentualny point-in-time recovery."),
        ("Szyfrowanie kopii", "Algorytm, zarządzanie kluczami, rotacja i dostęp do odzyskania."),
        ("Test odtworzenia", "Częstotliwość, osoba wykonująca i dowód poprawnego restore."),
        ("Rollback", "Wersja obrazu, sposób przywrócenia DB, decyzja go/no-go i właściciel."),
    ], [1.8, 4.8], 8.3)

    section(doc, "24. Sieć i zabezpieczenie usługi")
    add_flow_figure(doc, "Przepływy sieciowe wdrożenia", [
        ("Użytkownik", "Przeglądarka łączy się z domeną przez HTTPS."),
        ("Reverse proxy", "Kończy TLS i przekazuje wyłącznie ruch aplikacyjny."),
        ("API", "Sprawdza tożsamość i granty; łączy się z bazą prywatnie."),
        ("PostgreSQL", "Nie jest dostępny z sieci użytkownika."),
    ], "deployment-network.png", "#244F77")
    add_table(doc, ["Warstwa", "Minimalne wymagania wdrożeniowe"], [
        ("Przeglądarka → proxy", "TLS 1.2+ lub zgodny standard klienta, HSTS po weryfikacji domen, poprawne nagłówki proxy."),
        ("Proxy → frontend/API", "Tylko wymagane trasy i metody; maksymalny rozmiar żądania zgodny z limitami aplikacji."),
        ("API → DB", "Prywatna sieć, szyfrowanie transportu według polityki, osobne poświadczenia, brak publicznego listenera."),
        ("Administracja", "Dostęp uprzywilejowany przez zatwierdzony kanał, MFA i logowanie zmian infrastrukturalnych."),
        ("Kontenery", "Obrazy przypięte do wersji, aktualizacje zależności, ograniczone uprawnienia procesu i skanowanie obrazu."),
        ("Dzienniki", "Dostęp ograniczony; redakcja sekretów; retencja aplikacyjna i infrastrukturalna uzgadniana oddzielnie."),
    ], [1.55, 5.05], 8.1)
    section(doc, "24.1 Limity i pojemność", "Potwierdzone limity w kodzie to: 120 żądań API na minutę na limiter, treść żądania Kestrel do 1 MiB, 15 MB na pojedynczy plik, strona tabeli do 200 rekordów, eksport CSV do 100 000 wierszy, raport PDF do 1000 rekordów / 50 kolumn / 30 filtrów / 250 000 znaków wartości oraz paczka archiwizacji do 100 par. Limity reverse proxy mogą być niższe i muszą być spójne z API. Pojemność CPU/RAM, współbieżność i opóźnienia wymagają pomiaru z danymi i profilem użycia klienta; repozytorium nie określa SLA ani sizingu produkcyjnego.")

    section(doc, "25. Operacje i utrzymanie")
    add_table(doc, ["Sygnał", "Co mierzyć", "Reakcja operacyjna"], [
        ("Dostępność", "Health API, gotowość DB, błędy 5xx i błędy proxy.", "Zidentyfikuj pierwszą niedostępną warstwę; eskaluj do jej właściciela."),
        ("Wydajność", "CPU/RAM kontenerów, czas API/SQL, liczba żądań, rozmiar eksportów.", "Porównaj z profilem bazowym; ogranicz zakres i profiluj wąskie gardło."),
        ("Pojemność", "Wolumen DB, raportów, załączników, wolumenu i kopii.", "Ustal progi alarmowe z platformą; zwiększ zasoby przed brakiem miejsca."),
        ("Bezpieczeństwo", "Nieudane logowania, odmowy 403, zmiany grantów i schematu.", "Sprawdź kontekst audytowy i uruchom procedurę incydentową klienta."),
        ("Retencja", "Ostatnie wykonanie zadania, liczba i wiek dokumentów/logów.", "Sprawdź `AuditRetentionService`, ustawienia i błędy DB."),
    ], [1.2, 2.8, 2.6], 8.1)
    section(doc, "25.1 Runbook: aplikacja nie pobiera tabel", "1) Potwierdź URL API z konfiguracji frontendowej. 2) Wykonaj żądanie `/api/health` z tej samej sieci, z której korzysta przeglądarka. 3) Sprawdź status kontenerów i logi backendu/bazy. 4) W narzędziach przeglądarki sprawdź konkretny request, status, preflight CORS i treść odpowiedzi. 5) Zaloguj się z potwierdzoną tożsamością; sprawdź `GET /api/access/me` i granty tabeli. 6) Nie używaj udanego builda jako dowodu łączności runtime. 7) Dołącz timestamp, request path i identyfikator korelacji do zgłoszenia; usuń tokeny i dane poufne.")
    section(doc, "25.2 Runbook: nadmierne CPU", "Zarejestruj kontener i proces, okres pomiaru oraz liczbę requestów. Sprawdź, czy rośnie liczba odczytów w pętli, czas zapytań dynamicznych, paginacja lub generowanie raportu. Porównaj to z okresem bezczynności. Ogranicz tylko zidentyfikowane źródło, a następnie powtórz pomiar o tym samym profilu. Nie wyciągaj wniosku z chwilowego wykresu bez metryk ruchu i logów.")

    section(doc, "26. Protokół odbioru i scenariusze akceptacyjne")
    add_table(doc, ["ID", "Scenariusz", "Oczekiwany dowód"], [
        ("ACC-01", "Użytkownik bez grantu próbuje odczytać tabelę przez UI i API.", "Tabela nie jest widoczna; API odmawia bez ujawnienia danych."),
        ("ACC-02", "Grant tabeli z ograniczeniem kolumn.", "UI i API zwracają tylko przydzielone kolumny."),
        ("ACC-03", "Użytkownik zmienia osobistą widoczność kolumn.", "Ustawienie działa w zakresie własnego grantu i nie zwiększa dostępu."),
        ("ACC-04", "Utworzenie, edycja, usunięcie i błędne dane rekordu.", "Prawa są sprawdzane, walidacja czytelna, audyt nie ujawnia wartości."),
        ("ACC-05", "Archiwizacja kilku rekordów z jednym błędnym elementem.", "Transakcja wycofuje całą paczkę; brak częściowych zmian."),
        ("ACC-06", "Załącznik PDF/obraz, link HTTPS i próba linku HTTP.", "Dozwolone pliki są powiązane z rekordem; niedozwolony schemat odrzucony."),
        ("ACC-07", "Powiadomienie z datą oraz złożonym warunkiem.", "Wynik i powód odpowiadają regule oraz grantowi bieżącego użytkownika."),
        ("ACC-08", "CSV/PDF, rekordy wybrane i filtr tylko aktualne.", "Wynik odpowiada zakresowi, kolumnom i ustawieniu zasobów."),
        ("ACC-09", "Podgląd i eksport logu z wykonawcą i zakresem dat.", "Dokument zawiera wybrany zakres; odmowa dla nieuprawnionego użytkownika."),
        ("ACC-10", "Wygaśnięcie retencji i test przywrócenia backupu.", "Zadanie retencji zgodne z ustawieniem; odtworzona baza przechodzi smoke test."),
        ("ACC-11", "Zmiana schematu na tabeli zawierającej dane.", "Kopia, potwierdzenie skutków, prawidłowy audyt i wynik testu danych."),
        ("ACC-12", "Dostępność małego ekranu, klawiatury i ograniczenia animacji.", "Podstawowe przepływy dostępne z klawiatury; reduced motion respektowane."),
    ], [.65, 3.4, 2.55], 7.8)
    section(doc, "26.1 Kryteria go/no-go", "Go wymaga potwierdzenia tożsamości produkcyjnej, zamkniętych krytycznych błędów bezpieczeństwa, sprawdzonego backup/restore, poprawnej konfiguracji TLS/CORS, przejścia scenariuszy krytycznych i wskazanego właściciela operacyjnego. No-go następuje przy nieznanym źródle tożsamości, otwartym publicznie PostgreSQL, braku odtwarzalnej kopii, błędzie kontroli grantów lub niezaakceptowanym ryzyku utraty danych.")

    section(doc, "27. Rejestr decyzji, założeń i otwartych kwestii")
    add_table(doc, ["Temat", "Stan potwierdzony", "Decyzja klienta / następny krok"], [
        ("SSO / IAM", "Brak wdrożonego produkcyjnego providera w repozytorium.", "Wybrać IdP i zrealizować integrację przed produkcją."),
        ("Szyfrowanie plików", "Pliki przechowywane jako bajty w DB; E2E nie jest zapewnione.", "Ustalić szyfrowanie storage/backup oraz wymagania KMS."),
        ("Zewnętrzne zasoby", "Link HTTPS; autoryzacja należy do źródłowego repozytorium.", "Ustalić dostęp odbiorcy i zasady udostępniania linków."),
        ("Powiadomienia", "Reguły wewnątrz aplikacji.", "E-mail/push nie są częścią potwierdzonego zakresu."),
        ("Widoki tabel", "Zapisane widoki przechowywane lokalnie w przeglądarce.", "Wymagania synchronizacji między urządzeniami do osobnego zakresu."),
        ("Audyt", "Aplikacyjny dziennik operacji; nie jest SIEM.", "Ustalić eksport do SIEM, korelację i politykę infrastrukturalną."),
        ("SLA / sizing", "Nie zdefiniowano SLA ani sizingu produkcyjnego.", "Wykonać testy obciążeniowe na próbkach klienta."),
        ("Migracja", "Migracje EF przy starcie w bieżącym Compose; wieloreplikowość wymaga koordynacji.", "Zatwierdzić osobny job migracji i role DB."),
    ], [1.35, 2.65, 2.6], 7.8)

    section(doc, "28. Ilustracje interfejsu · zakres demonstracyjny")
    add_paragraphs(doc, "Poniższe ekrany są makietami przygotowanymi do omówienia przepływu. Wartości są syntetyczne, a zrzuty nie pochodzą ze środowiska klienta. Po wdrożeniu klient może zatwierdzić ich zastąpienie zrzutami z własnego UAT, po anonimizacji danych.")
    add_ui_mockup(doc, "mock-table.png", "Przegląd rejestru")
    add_ui_mockup(doc, "mock-notifications.png", "Reguły i dopasowania powiadomień")
    add_ui_mockup(doc, "mock-export.png", "Kreator eksportu")

    path = OUT / "DOKUMENTACJA_TECHNICZNA.docx"
    doc.save(path)
    return path


def manual_doc():
    doc = make_doc("Instrukcja obsługi Zarządzanie Licencjami", "Przewodnik użytkownika i administratora", "użytkowników końcowych, administratorów i osób przygotowujących raporty")
    doc.add_heading("Jedno miejsce do pracy z rejestrami", level=1)
    add_paragraphs(doc, "Zarządzanie Licencjami porządkuje informacje, które zespoły zwykle prowadzą w kilku arkuszach i folderach. Administrator dopasowuje rejestr do procesu, przydziela użytkownikom potrzebne tabele i kolumny, a zespół pracuje na wspólnym widoku danych. Historia zmian, reguły przypomnień i eksporty pomagają przejść od pojedynczego wpisu do czytelnego podsumowania.")
    add_table(doc, ["W codziennej pracy", "Korzyść dla zespołu"], [
        ("Elastyczny rejestr", "Pola opisują licencje, umowy, certyfikaty lub inne uzgodnione zasoby."),
        ("Przydzielone uprawnienia", "Użytkownik widzi tylko dostępne mu tabele, czynności i kolumny."),
        ("Historia i audyt", "Zespół może sprawdzić kontekst rekordu i zapisane operacje."),
        ("Eksport na żądanie", "Raport przygotowuje się dla wybranego zakresu i odbiorcy."),
    ], [1.75, 4.85], 8.5)
    add_paragraphs(doc, "Najlepszy pierwszy krok to jeden konkretny proces i ograniczona grupa pilotażowa. Zacznij od informacji, które zespół musi odnaleźć, uzupełnić i okresowo podsumować. Dopiero po sprawdzeniu modelu na rzeczywistej pracy rozszerzaj rejestr na kolejne obszary.")
    doc.add_heading("Najkrótsza ścieżka pracy", level=1)
    add_table(doc, ["Krok", "Co robisz", "Gdzie"], [
        ("1", "Wybierasz tabelę i znajdujesz rekord.", "Pulpit lub Przeglądaj tabele"),
        ("2", "Dodajesz albo edytujesz wpis, opcjonalnie dołączasz zasoby.", "Nowy rekord / Edytuj"),
        ("3", "Wykonujesz archiwizację, sprawdzasz regułę lub historię.", "Akcje rekordu / Powiadomienia"),
        ("4", "Przygotowujesz eksport i sprawdzasz go przed pobraniem.", "Eksport danych / Archiwum"),
    ], [.55, 3.5, 2.35], 9)
    add_paragraphs(doc, "Instrukcja podaje nazwy widoków i przycisków w polskiej wersji aplikacji. Nie zakłada, że każdy użytkownik widzi wszystkie sekcje. Lista menu zależy od przydzielonych tabel i uprawnień. Jeśli brakuje czynności, poproś administratora o konkretny grant.")
    add_flow_figure(doc, "Codzienny przepływ pracy", [
        ("Znajdź", "Otwórz tabelę i zawęź listę do potrzebnych rekordów."),
        ("Zmień", "Dodaj wpis, edytuj dostępne pola lub przygotuj następną wersję."),
        ("Sprawdź", "Zweryfikuj warunki reguł, historię i wykonawcę operacji."),
        ("Przekaż", "Zbuduj raport i sprawdź go przed pobraniem."),
    ], "flow-work.png")

    section(doc, "1. Pierwsze uruchomienie", "Po zalogowaniu zobaczysz pulpit albo ostatnio otwarty obszar pracy. Nazwa środowiska i rolę testową widać tylko w Development. W normalnym użyciu tożsamość i dostęp wynikają z konfiguracji organizacji. Wybierz tabelę z pulpitu lub menu Przeglądaj tabele. Gdy nie ma żadnej pozycji, poproś administratora o przydział tabeli.")
    section(doc, "1.1 Pulpit", "Pulpit zbiera skróty do tabel, powiadomienia i ostatnią aktywność. Każdą sekcję można pokazać lub ukryć w personalizacji pulpitu. Kliknięcie kafla tabeli przechodzi do tabeli, a przycisk Wszystkie tabele pokazuje pozostałe dostępne rejestry. Pulpit nie zmienia uprawnień. Jeśli aktywność lub powiadomienia są puste, sprawdź dostępność źródłowych funkcji i odśwież widok.")
    section(doc, "1.2 Nawigacja i mały ekran", "Menu boczne można zwijać, żeby uzyskać miejsce dla szerokich tabel. Lista tabel może zostać ograniczona wyszukiwaniem, gdy rejestrów jest dużo. W małym oknie przeglądarki formularze przechodzą do jednej kolumny. Długie tabele przewijaj poziomo, a nie zmniejszaj zoom do poziomu utrudniającego czytanie.")

    section(doc, "2. Przeglądanie tabel i rekordów")
    add_ui_mockup(doc, "guide-table.png", "Przykładowy widok tabeli")
    add_bullets(doc, [
        "Wybierz Przeglądaj tabele, a następnie właściwą tabelę.",
        "W polu wyszukiwania wpisz fragment tekstu. Szukanie obejmuje dostępne pola tabeli.",
        "Rozwiń Wyszukiwanie zaawansowane, dodaj warunki i wybierz Wszystkie albo Dowolny.",
        "Kliknij nagłówek kolumny, aby sortować. Drugie kliknięcie zmienia kierunek.",
        "Na dole ustaw liczbę rekordów na stronę i przechodź do następnej strony.",
        "Sekcja Widoczne kolumny pozwala dopasować układ wyświetlania.",
    ], numbered=True)
    section(doc, "2.1 Filtry", "Filtry działają na danych po stronie API. Możesz łączyć warunki tekstowe, sprawdzać pustą wartość oraz porównywać daty i liczby. Wybór Wszystkie oznacza koniunkcję, a Dowolny oznacza alternatywę. Fraza wyszukiwania pozostaje dodatkowym warunkiem. Jeśli nie ma wyników, usuń część filtrów albo użyj Wyczyść filtry i kolumny.")
    add_table(doc, ["Typ", "Przykład", "Operator"], [
        ("Tekst", "Nazwa zawiera fragment", "zawiera, zaczyna się, kończy się, równa się"),
        ("Liczba", "Wartość większa od 5", "równa się, różne, >, ≥, <, ≤"),
        ("Data", "Termin po 1 stycznia", "równa się, zakres i porównania"),
        ("Dowolny", "Czy pole ma wartość", "jest puste / nie jest puste"),
        ("Złożony", "Od 1 do 31 marca", "Data ≥ początek ORAZ Data ≤ koniec"),
    ], [1.0, 2.55, 2.85], 8.4)
    section(doc, "2.2 Osobiste kolumny i zapisane widoki", "Administrator ustawia domyślne kolumny. Jeżeli masz grant do pola, możesz dopasować własną widoczność; Twój wybór ma pierwszeństwo, ale nie wykracza poza przydzielone kolumny. Przygotuj filtry, sortowanie, widoczne kolumny, filtr aktywnych rekordów i rozmiar strony. Otwórz Zapisane widoki, wybierz Zapisz ten widok i podaj nazwę. Później otwórz go z tej samej listy lub usuń.\n\nWidoki są przechowywane w localStorage tej przeglądarki. Nie synchronizują się między komputerami i usunięcie danych przeglądarki może je skasować. Nie przechowują pełnej kopii danych, tylko ustawienia wyszukiwania i prezentacji.")
    add_flow_figure(doc, "Co zapamiętuje własny widok", [
        ("Filtry", "Fraza, warunki i sposób ich łączenia."),
        ("Układ", "Widoczne kolumny i sortowanie."),
        ("Zakres", "Aktywne wpisy i rozmiar strony."),
    ], "flow-saved-view.png", "#3B9C78")

    section(doc, "3. Dodawanie i edycja rekordów")
    section(doc, "3.1 Nowy rekord", "W tabeli wybierz Nowy rekord. Formularz pokaże pola dostępne dla Twojego grantu. Wypełnij wymagane wartości i użyj Zapisz rekord. Pole identyfikatora może być wyliczane przez bazę. Po zapisie rekord ma już klucz, więc możesz dołączyć do niego pliki lub linki. Jeżeli przycisk jest niewidoczny, potrzebujesz records.create.", level=2)
    section(doc, "3.2 Edycja", "Kliknij Edytuj przy wybranym rekordzie. Zmienić można tylko przydzielone pola. Klucz główny i kolumny numerowane automatycznie są zablokowane. Zapisana zmiana pojawia się w dzienniku jako operacja i lista nazw zmienionych pól; wartości pól nie są kopiowane do audit details.", level=2)
    section(doc, "3.3 Usuwanie", "Kliknij Usuń przy rekordzie i potwierdź. Operacja usuwa wiersz trwale oraz powiązane z nim załączniki. Nie można przywrócić usuniętego wiersza z interfejsu. Przed zatwierdzeniem sprawdź identyfikator i dane rekordu. Operacja wymaga records.delete.", level=2)

    section(doc, "4. Pliki i linki do zasobów", "Do rekordu możesz dołączyć kilka plików z komputera lub bezpiecznych linków HTTPS. Pliki zapisywane są w bazie aplikacji. Link pozostaje adresem do zewnętrznego repozytorium i może wymagać oddzielnego logowania.")
    add_bullets(doc, [
        "Najpierw zapisz rekord, aby aplikacja miała jego identyfikator.",
        "Otwórz zasoby rekordu. Wybierz Plik z komputera albo Link do zasobu.",
        "Dla linku podaj nazwę i HTTPS URL. Dla pliku wybierz obsługiwany PDF albo obraz zgodny z walidacją aplikacji.",
        "Użyj Wyświetl, aby rozwinąć kompaktową listę zasobów. Kliknięcie zasobu otworzy go w nowej karcie, jeżeli przeglądarka obsługuje dany format.",
        "Usuń błędny zasób z listy przed eksportem.",
    ], numbered=True)
    section(doc, "4.1 Dołączanie zasobów do eksportu", "Zasoby nie są domyślnie dokładane do raportu. Zaznacz Dołącz pliki i zasoby dopiero wtedy, gdy raport ma zawierać certyfikaty lub odnośniki. W przypadku linku dokument pokazuje hyperlink, a nie kopię pliku z zewnętrznego repozytorium. Sprawdź odbiorców oraz zakres eksportu przed wysłaniem pliku dalej.")
    section(doc, "4.2 Ochrona i ograniczenia", "Aplikacja nie szyfruje plików end-to-end. Składowanie chroni konfiguracja bazy, dostęp do hosta, TLS, backupy i polityki organizacji. Link HTTPS sam w sobie nie oznacza, że jego odbiorca ma uprawnienie do zasobu. Jeśli plik jest poufny, sprawdź uprawnienia w SharePoint, Dysku lub innym systemie źródłowym.")
    add_flow_figure(doc, "Załącznik plikowy i link do repozytorium", [
        ("Zapisz rekord", "Utworzenie ID pozwala powiązać zasób z wpisem."),
        ("Dodaj zasób", "Wybierz plik lokalny albo nazwany adres HTTPS."),
        ("Podejrzyj", "Otwórz pozycję z listy w osobnej karcie."),
    ], "flow-resource.png", "#557DB2")

    section(doc, "5. Powiadomienia")
    add_ui_mockup(doc, "guide-notifications.png", "Przykładowe powiadomienia · etykiety i dane są przykładowe")
    add_paragraphs(doc, "Powiadomienia są ogólnym systemem reguł dla tabel, a nie tylko listą kończących się licencji. Administrator konfiguruje, jaki zestaw danych wyświetli się użytkownikowi. Użytkownik zobaczy tylko dopasowania z tabel, do których ma dostęp.")
    add_table(doc, ["Element reguły", "Co ustawiasz", "Jak działa"], [
        ("Tabela i pole", "Źródłowy rejestr, opcjonalne pole daty.", "Reguła dotyczy konkretnej tabeli."),
        ("Warunki", "Typ pola, operator i wartość; możesz dodać wiele warunków.", "Wszystkie warunki w regule muszą pasować."),
        ("Poziomy", "Do 12 nazw działań, kolorów i progów dla reguły datowej.", "Każdy próg wybiera własną etykietę działania i barwę; kolory nie mają przypisanego na stałe znaczenia."),
        ("Pilność", "Priorytet reguły.", "Używany przy sortowaniu według priorytetu."),
        ("Sortowanie", "Algorytm, priorytety albo brak.", "Wspólny sposób porządkowania listy."),
    ], [1.2, 2.7, 2.5], 8.1)
    section(doc, "5.1 Dlaczego widzę to powiadomienie", "Rozwiń informację pod kartą, aby sprawdzić wartości i warunki, które spowodowały dopasowanie. Otwórz rekord, żeby przejść do pojedynczego wpisu. W widoku tabeli możesz wrócić do wszystkich wpisów. Powiadomienia są wewnątrz aplikacji i nie wysyłają wiadomości e-mail ani push.")
    add_flow_figure(doc, "Od konfiguracji do dopasowanego powiadomienia", [
        ("Zdefiniuj", "Wybierz tabelę, nazwę i ikonę."),
        ("Ustaw logikę", "Dodaj warunki oraz nazwane poziomy z progami i kolorami."),
        ("Przejrzyj", "Użytkownik sprawdza powód i otwiera rekord."),
    ], "flow-notification.png", "#D58A31")

    section(doc, "6. Archiwizacja i relacje historyczne")
    section(doc, "6.1 Przygotowanie kolejnej wersji", "Archiwizuj rekord, gdy chcesz zachować poprzedni stan i utworzyć nowy. Formularz kolejno pokazuje stary rekord i jego następcę. Reguły tabeli mogą podpowiedzieć wartości, zablokować pole albo ustawić czas utworzenia nowej wersji. Nie edytuj klucza głównego.", level=2)
    add_bullets(doc, [
        "Otwórz Archiwizuj przy wybranym wierszu.",
        "Sprawdź stary rekord. Zmień pola, które administrator udostępnił do korekty.",
        "Przejdź dalej i sprawdź nowy rekord. Dla pola z ograniczeniem UNIQUE wpisz nową wartość.",
        "Dodaj parę do podsumowania. Możesz dodać więcej par z tej samej tabeli.",
        "W podsumowaniu porównaj stare i nowe wartości, popraw parę albo ją usuń.",
        "Zatwierdź paczkę, gdy wszystkie pary są poprawne. Transakcja zapisuje całość albo wycofuje całość.",
    ], numbered=True)
    section(doc, "6.2 Data dodania", "Przy tworzeniu kolejnej wersji system odświeża rozpoznane pole daty dodania nowego rekordu do bieżącego czasu według skonfigurowanej strefy. Jawna wartość ustawiona przez regułę archiwizacji może mieć pierwszeństwo. Daty pozostałych pól mogą być kopiowane zgodnie z konfiguracją.", level=2)
    section(doc, "6.3 Historia i aktywność rekordu", "Ikona historii pokazuje rekordy powiązane regułami administratora. Relacja może łączyć pola o różnych nazwach, ale zgodnych typach. Widok porównawczy pokazuje różnice między wersjami. Zdarzenia przy rekordzie pokazują operacje audytu, a zasoby są osobną listą. API ponownie sprawdza dostęp do każdej tabeli docelowej.", level=2)
    add_flow_figure(doc, "Zatwierdzenie wersji rekordu", [
        ("Poprzedni wpis", "Zachowuje swój klucz i historię."),
        ("Przygotowanie", "Reguły podpowiadają wartości dla obu wpisów."),
        ("Nowa wersja", "Dostaje nowe ID po zatwierdzeniu transakcji."),
    ], "flow-archive.png", "#7D61A8")

    section(doc, "7. Eksport danych i raporty")
    add_ui_mockup(doc, "guide-export.png", "Przykładowy przebieg przygotowania raportu")
    section(doc, "7.1 Szybki eksport CSV", "W Eksport danych wybierz tabelę i szybki eksport. Ustaw filtr aktywnych rekordów, który jest domyślnie zaznaczony, a następnie dopasuj kolumny i warunki. CSV może zawierać wiersze ze wszystkich stron, ale ogranicza go limit systemowy. Upewnij się, że odbiorca może widzieć cały eksportowany zakres.", level=2)
    section(doc, "7.2 Eksport zaawansowany i zaznaczanie", "Tryb zaawansowany pozwala zaznaczyć konkretne rekordy. Kliknij pierwszy wiersz, a następnie użyj Control/Command, aby dodawać pojedyncze pozycje, albo Shift, aby zaznaczyć zakres od poprzedniego wyboru. Na Macu użyj Command. Lista wyraźnie pokazuje liczbę zaznaczonych wierszy. Jeśli wybierzesz wszystkie wyniki filtra, sprawdź filtr przed eksportem.", level=2)
    section(doc, "7.3 Raport PDF", "Wybierz tabelę, tytuł i dane wejściowe. Dodaj filtry, wskaż kolumny oraz ich kolejność. Ustaw format A4/A3, orientację i nagłówki. Jeżeli wybrano dołączenie zasobów, pliki są dodawane na końcu raportu, a linki są pokazywane jako odnośniki. Zapisanie generuje dokument w archiwum, z którego możesz otworzyć podgląd w nowej karcie albo pobrać PDF.", level=2)
    section(doc, "7.4 Tryb ekspercki", "Tryb ekspercki łączy tabelę główną z drugą tabelą przez zgodne klucze. Wybierz kolumnę źródłową i docelową, a potem pola do dołączenia. Sprawdź dopasowanie na przykładzie. Brak dopasowania nie powinien usuwać rekordu bazowego; wynik pozostaje bez danych uzupełniających.", level=2)
    add_flow_figure(doc, "Kontrola przed przekazaniem raportu", [
        ("Zakres", "Tabela, aktywne rekordy, filtry i zaznaczenie."),
        ("Zawartość", "Kolumny, format, relacje i opcjonalne zasoby."),
        ("Podgląd", "Otwórz dokument, sprawdź strony i dopiero pobierz."),
    ], "flow-export.png", "#3F719C")

    section(doc, "8. Dziennik zdarzeń i użytkownicy")
    section(doc, "8.1 Podgląd dziennika", "Wybierz Administracja → Dziennik zdarzeń. Zawęź zakres dat i wyszukaj wykonawcę, tabelę lub czynność. Otwórz szczegóły, aby zobaczyć kto co zrobił, dział, UUID, czas i zapisane szczegóły. Szczegóły operacji nie zawierają wartości zmienionych pól. Gdy nie uda się dopasować wykonawcy do zaufanej tożsamości, aplikacja może oznaczyć go jako Administrator.", level=2)
    section(doc, "8.2 Symulacja dostępu", "Administrator wybiera użytkownika i uruchamia symulację. System pokazuje bieżące przydziały, kolumny i próbkę dostępnych rekordów. To narzędzie do sprawdzenia konfiguracji obecnej, a nie raport historyczny. Zapisane widoki użytkownika nie zwiększają zakresu danych.", level=2)
    section(doc, "8.3 Eksport logów", "Wybierz kreator dziennika, ustaw zakres, osobę i tekst. Użyj podglądu przed eksportem. CSV służy do filtrowania i analizy, PDF do czytelnego przekazania. Dziennik może być zapisany jako osobny dokument i podlega retencji audytowej. Sprawdź, czy odbiorca ma uprawnienie do całego zakresu informacji.", level=2)
    section(doc, "8.4 Zarządzanie użytkownikami", "Administrator może dodawać, przeglądać, edytować i usuwać użytkowników. Nadaje granty do tabel i funkcji oraz ogranicza kolumny. Uprawnienia struktury tabeli włącza się osobno dla dodawania, usuwania, kolejności, nazwy, typu i właściwości. Po zmianie użyj symulacji, aby potwierdzić widok użytkownika.", level=2)

    section(doc, "9. Struktura tabel i ustawienia administratora")
    section(doc, "9.1 Dodawanie tabeli i kolumn", "Nadaj tabeli nazwę techniczną i opis. Nazwy tabel i kolumn są ograniczone do liter ASCII, cyfr i podkreślenia; początek musi być literą, prefiks systemowy `_lm_` jest zastrzeżony. Dodaj kolumny i typy. Do archiwizacji wierszy potrzebujesz klucza głównego z automatyczną numeracją całkowitą.", level=2)
    add_table(doc, ["Typ w UI", "Typ bazy", "Wskazówka"], [
        ("Krótki tekst", "VARCHAR(500)", "Wartości o ograniczonej długości."),
        ("Długi tekst", "TEXT", "Opisy i dłuższe notatki."),
        ("Link do zasobu", "RESOURCE / varchar(2048)", "Adres HTTPS; załączniki plikowe są osobnym typem zasobu."),
        ("Liczby", "INTEGER, BIGINT, NUMERIC(18,4), DOUBLE", "Dobierz zakres i precyzję do pola."),
        ("Tak / Nie", "BOOLEAN", "Statusy i flagi aktywności."),
        ("Data / czas", "DATE, TIME, TIMESTAMP WITH TIME ZONE", "Strefę czasu ustala administrator."),
        ("Identyfikator", "UUID", "Może łączyć dane między rejestrami."),
    ], [1.45, 2.15, 2.75], 8.0)
    section(doc, "9.2 Zmiana struktury", "Edytor struktury pozwala dodać, usunąć, przesunąć, przemianować i zmienić typ kolumny. Możesz także ustawić klucz główny, unikalność, nullable i wartość domyślną. Usunięcie kolumny/tabeli jest trwałe. Zmiana typu może usunąć wartości niezgodne; odczytaj komunikat API i zrób kopię bazy przed zmianą krytycznych danych.", level=2)
    section(doc, "9.3 Reguły archiwizacji", "Dla każdego pola skonfiguruj, czy użytkownik może edytować stary i nowy rekord, oraz czy ma zadziałać automat. Automat może wstawić stałą wartość albo kopię innej kolumny. Wartości są podstawiane do formularza; ich zapis następuje dopiero po zatwierdzeniu paczki.", level=2)
    section(doc, "9.4 Strefa czasu i retencja", "W Ustawieniach ogólnych ustaw nazwę lokalizacji i identyfikator strefy czasu, np. Europe/Warsaw. Ustal okres przechowywania raportów i dziennika, a jeśli tabela wymaga wyjątku, ustaw osobną retencję dokumentów. Nie zmienia to polityki backupów PostgreSQL ani plików kopii.", level=2)

    section(doc, "10. Samouczek i dostępność", "Samouczek dzieli lekcje na zwijane działy. Zawartość zależy od roli oraz dostępnych grantów. Schemat animuje kolejne etapy każdej lekcji; po ustawieniu ograniczenia ruchu animacja zostaje wyłączona. Nie korzystaj z barw jako jedynej wskazówki, bo tekst i ikona opisują status niezależnie.")

    section(doc, "11. Pytania i rozwiązywanie problemów")
    add_table(doc, ["Problem", "Co sprawdzić", "Kiedy zgłosić administratorowi"], [
        ("Nie widzę tabeli", "Czy jesteś zalogowany na właściwym koncie? Odśwież listę.", "Gdy nadal brakuje tabeli, poproś o grant do tabeli."),
        ("Nie widzę przycisku", "Funkcja może być wyłączona dla Twojego użytkownika.", "Poproś o konkretne uprawnienie, np. records.create."),
        ("Nie mogę otworzyć zasobu", "Sprawdź sieć, format, adres HTTPS i logowanie w zewnętrznym dysku.", "Gdy aplikacja zwraca 403/404 lub nie wyświetla załącznika."),
        ("Eksport jest pusty", "Sprawdź filtry, aktywne rekordy, kolumny i zaznaczenie.", "Gdy podgląd nie zgadza się z tabelą."),
        ("Data ma inny czas", "Sprawdź Ustawienia → Ogólne i ustawioną strefę czasu.", "Gdy raport/API zapisuje niezgodny offset."),
        ("Błąd żądania (0)", "Odśwież stronę i sprawdź, czy inne sekcje działają.", "Zgłoś czas, adres widoku i czynność administratorowi."),
    ], [1.3, 2.6, 2.45], 7.9)
    section(doc, "12. Bezpieczna praca z eksportami")
    add_bullets(doc, [
        "Przed eksportem sprawdź zakres filtrów oraz przełącznik aktywnych rekordów.",
        "Nie dołączaj plików, jeśli odbiorca nie potrzebuje załączników.",
        "Sprawdź uprawnienia do zewnętrznych linków przed przekazaniem raportu.",
        "Nie zapisuj haseł, kluczy ani danych nieprzeznaczonych do rejestru w zwykłym polu tekstowym.",
        "Pobieraj dzienniki tylko wtedy, gdy masz uprawnienie i cel biznesowy.",
        "Zgłaszaj administratorowi niezgodność danych lub brakujące uprawnienia, nie obchodź kontroli przez adres URL.",
    ])
    # Start the glossary cleanly so a single trailing row does not spill onto
    # an otherwise empty page after the troubleshooting tables.
    doc.add_page_break()
    section(doc, "13. Słownik pojęć")
    add_table(doc, ["Pojęcie", "Znaczenie"], [
        ("Tabela dynamiczna", "Tabela PostgreSQL utworzona przez administratora na podstawie metadanych aplikacji."),
        ("Grant", "Przydział funkcji, tabeli albo zestawu kolumn dla użytkownika."),
        ("Widok osobisty", "Kolumny i ustawienia prezentacji użytkownika; nie daje nowych praw."),
        ("Reguła powiadomienia", "Konfiguracja dopasowania rekordów, wyglądu i pilności."),
        ("Archiwizacja", "Zapis starego wpisu i utworzenie kolejnej wersji w transakcji."),
        ("Zasób", "Plik przechowywany w bazie lub link HTTPS do zewnętrznego repozytorium."),
        ("Dziennik", "Wpisy o wybranych operacjach aplikacji; nie jest pełnym logiem infrastruktury."),
        ("Retencja", "Czas przechowywania raportów i wpisów audytu."),
        ("Development identity", "Lokalna tożsamość testowa. Nie stanowi produkcyjnego logowania."),
    ], [1.65, 4.7], 8.2)
    path = OUT / "INSTRUKCJA_OBSLUGI.docx"
    doc.save(path)
    return path


if __name__ == "__main__":
    print(technical_doc())
    print(manual_doc())
