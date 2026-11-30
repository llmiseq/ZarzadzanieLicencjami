"""Create a paginated corporate PDF from a validated report snapshot on stdin."""
import io
import json
import os
import sys
import base64

from reportlab.lib import colors
from reportlab.lib.pagesizes import A3, A4, landscape, portrait
from reportlab.lib.utils import simpleSplit
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen import canvas
from reportlab.lib.utils import ImageReader
from pypdf import PdfReader, PdfWriter


data = json.load(sys.stdin)
font_dir = os.environ.get("REPORT_FONT_DIR", "/usr/share/fonts/truetype/dejavu")
for name, filename in (("Regular", "DejaVuSans.ttf"), ("Bold", "DejaVuSans-Bold.ttf")):
    pdfmetrics.registerFont(TTFont(name, os.path.join(font_dir, filename)))

paper = A3 if data.get("paper") == "A3" else A4
pagesize = landscape(paper) if data.get("orientation") == "landscape" else portrait(paper)
page_width, page_height = pagesize
pdf_buffer = io.BytesIO()
pdf = canvas.Canvas(pdf_buffer, pagesize=pagesize, pageCompression=1)
pdf.setTitle(data["title"])
pdf.setAuthor("SZKL · System Zarządzania Kluczami Licencyjnymi")

INK = colors.HexColor("#1D2A39")
BLUE = colors.HexColor("#244F70")
MUTED = colors.HexColor("#64748B")
LINE = colors.HexColor("#CBD5E1")
PALE = colors.HexColor("#EEF3F7")
WHITE = colors.white
margin = 35
usable_width = page_width - margin * 2


def wrap(value, font, size, available):
    result = []
    for paragraph in str(value).splitlines() or [""]:
        # simpleSplit wraps on spaces only; audit JSON and URLs often contain
        # long unbroken tokens, which otherwise spill into adjacent columns.
        for line in simpleSplit(paragraph, font, size, available) or [""]:
            if pdfmetrics.stringWidth(line, font, size) <= available:
                result.append(line)
                continue
            chunk = ""
            for character in line:
                candidate = chunk + character
                if chunk and pdfmetrics.stringWidth(candidate, font, size) > available:
                    result.append(chunk)
                    chunk = character
                else:
                    chunk = candidate
            if chunk:
                result.append(chunk)
    return result or [""]


headers = data["headers"]
rows = data["rows"]
# Keep the selected fields in the same order on every horizontal page. The first
# selected field is repeated as a row key so a printed tile can be matched back.
if len(headers) > 1:
    key_index = next((i for i, h in enumerate(headers) if h.rsplit(".", 1)[-1].lower() in ("id", "uuid")), 0)
else:
    key_index = 0
if page_width > page_height:
    columns_per_tile = 10 if data.get("paper") == "A3" else 7
else:
    columns_per_tile = 7 if data.get("paper") == "A3" else 5
if len(headers) <= columns_per_tile:
    tiles = [list(range(len(headers)))]
else:
    remaining = [i for i in range(len(headers)) if i != key_index]
    chunk_size = max(1, columns_per_tile - 1)
    tiles = [[key_index] + remaining[i:i + chunk_size] for i in range(0, len(remaining), chunk_size)]


def page_heading(tile_number, tile_count):
    # A restrained bank-style masthead with a compact monogram instead of a large graphic.
    top = page_height - margin
    pdf.setFillColor(BLUE)
    pdf.roundRect(margin, top - 35, 35, 30, 4, fill=1, stroke=0)
    pdf.setFillColor(WHITE)
    pdf.setFont("Bold", 10)
    pdf.drawCentredString(margin + 17.5, top - 24, "LM")
    pdf.setFillColor(INK)
    pdf.setFont("Bold", 12)
    pdf.drawString(margin + 45, top - 17, "SZKL")
    pdf.setFont("Regular", 8)
    pdf.setFillColor(MUTED)
    pdf.drawString(margin + 45, top - 30, "RAPORT DANYCH")
    pdf.setFont("Regular", 8)
    pdf.setFillColor(INK)
    pdf.drawRightString(page_width - margin, top - 12, "Data raportu: " + data.get("localDate", ""))
    pdf.setFillColor(MUTED)
    pdf.drawRightString(page_width - margin, top - 25, "UTC: " + data.get("date", ""))
    pdf.drawRightString(page_width - margin, top - 38, "Sygnatura: " + data["signature"])
    pdf.setStrokeColor(LINE)
    pdf.line(margin, top - 47, page_width - margin, top - 47)
    y = top - 70
    pdf.setFillColor(INK)
    pdf.setFont("Bold", 16)
    for line in wrap(data["title"], "Bold", 16, usable_width):
        pdf.drawString(margin, y, line)
        y -= 20
    pdf.setFont("Regular", 8)
    pdf.setFillColor(MUTED)
    pdf.drawString(margin, y - 1, "Źródło: " + data["source"] + "    ·    Rekordy: " + str(len(rows)))
    y -= 20
    pdf.setFillColor(INK)
    pdf.setFont("Bold", 8)
    pdf.drawString(margin, y, "Wygenerował: " + data.get("employee", "Administrator"))
    department = data.get("department", "")
    if department:
        pdf.setFont("Regular", 8)
        pdf.setFillColor(MUTED)
        pdf.drawString(margin + 150, y, "Dział: " + department)
    if tile_count > 1:
        pdf.setFont("Bold", 8)
        pdf.setFillColor(BLUE)
        pdf.drawRightString(page_width - margin, y, f"Zestaw kolumn {tile_number} z {tile_count}")
    return y - 14


def footer(page_number, total, tile_number, tile_count):
    pdf.setStrokeColor(LINE)
    pdf.line(margin, 30, page_width - margin, 30)
    pdf.setFont("Regular", 7)
    pdf.setFillColor(MUTED)
    pdf.drawString(margin, 18, data["signature"])
    page_label = f"Strona {page_number} z {total}"
    if tile_count > 1:
        page_label += f"  ·  Zestaw kolumn {tile_number}/{tile_count}"
    pdf.drawRightString(page_width - margin, 18, page_label)


def make_cells(row, tile, widths, font="Regular", size=7):
    return [wrap(row[column], font, size, widths[position] - 12) for position, column in enumerate(tile)]


def table_geometry(tile):
    widths = [usable_width / len(tile)] * len(tile)
    # More room for the repeated identity column, without shifting the other fields.
    if len(tile) > 1:
        widths[0] = min(usable_width * .27, widths[0] * 1.7)
        rest = (usable_width - widths[0]) / (len(tile) - 1)
        widths[1:] = [rest] * (len(tile) - 1)
    return widths


all_pages = []
available_height = page_height - 220
max_lines_per_page = max(1, int((available_height - 10) / 9))
current = [[] for _ in tiles]
used = 0


def flush_vertical_page():
    global current, used
    if any(current) or not all_pages:
        for tile_index, tile in enumerate(tiles):
            all_pages.append((tile_index + 1, len(tiles), tile, current[tile_index]))
    current = [[] for _ in tiles]
    used = 0


for row in rows:
    wrapped_tiles = [make_cells(row, tile, table_geometry(tile)) for tile in tiles]
    line_count = max(1, max(len(cell) for group in wrapped_tiles for cell in group))
    row_height = line_count * 9 + 10
    if line_count <= max_lines_per_page:
        if current[0] and used + row_height > available_height:
            flush_vertical_page()
        for tile_index, cells in enumerate(wrapped_tiles):
            current[tile_index].append(cells)
        used += row_height
        continue

    # Split very tall values at the same wrapped-line offsets in each tile.
    if current[0]:
        flush_vertical_page()
    offset = 0
    while offset < line_count:
        take = min(max_lines_per_page, line_count - offset)
        for tile_index, cells in enumerate(wrapped_tiles):
            current[tile_index].append([cell[offset:offset + take] for cell in cells])
        used = take * 9 + 10
        offset += take
        flush_vertical_page()
flush_vertical_page()


def draw_table_row(cells, widths, y, offset, is_header=False, continuation=False):
    line_height = 10 if is_header else 9
    height = max(1, max(map(len, cells))) * line_height + (12 if is_header else 10)
    pdf.setFillColor(PALE if is_header else (WHITE if offset % 2 == 0 else colors.HexColor("#F8FAFC")))
    pdf.rect(margin, y - height, usable_width, height, fill=1, stroke=0)
    pdf.setStrokeColor(LINE)
    pdf.line(margin, y - height, page_width - margin, y - height)
    x = margin
    for idx, lines in enumerate(cells):
        pdf.setFillColor(BLUE if is_header else INK)
        pdf.setFont("Bold" if is_header else "Regular", 8 if is_header else 7)
        for line_idx, line in enumerate(lines):
            label = line
            if continuation and idx == 0 and line_idx == 0:
                label = "↳ " + label
            pdf.drawString(x + 6, y - 9 - line_idx * line_height, label)
        x += widths[idx]
        if idx < len(widths) - 1:
            pdf.setStrokeColor(LINE)
            pdf.line(x, y, x, y - height)
    return y - height


total_pages = len(all_pages)
for page_number, (tile_number, tile_count, tile, page_rows) in enumerate(all_pages, start=1):
    pdf.setPageSize(pagesize)
    y = page_heading(tile_number, tile_count)
    widths = table_geometry(tile)
    if data.get("showHeaders", True):
        header_cells = [wrap(headers[i], "Bold", 8, widths[position] - 12) for position, i in enumerate(tile)]
        y = draw_table_row(header_cells, widths, y, 0, is_header=True)
    row_offset = 0
    for row in page_rows:
        y = draw_table_row(row, widths, y, row_offset)
        row_offset += 1
    footer(page_number, total_pages, tile_number, tile_count)
    pdf.showPage()

pdf.save()
main_pdf = pdf_buffer.getvalue()
resources = data.get("resources", [])
if not resources:
    sys.stdout.buffer.write(main_pdf)
else:
    writer = PdfWriter()
    for page in PdfReader(io.BytesIO(main_pdf)).pages:
        writer.add_page(page)
    for resource in resources:
        raw = base64.b64decode(resource.get("content", "")) if resource.get("content") else b""
        content_type = resource.get("contentType", "")
        if content_type == "application/pdf" and raw:
            for page in PdfReader(io.BytesIO(raw)).pages:
                writer.add_page(page)
            continue
        if content_type in ("image/jpeg", "image/png") and raw:
            page_buffer = io.BytesIO()
            page_pdf = canvas.Canvas(page_buffer, pagesize=pagesize)
            page_pdf.setTitle(resource.get("name", "Załączony zasób"))
            page_pdf.setFillColor(INK)
            page_pdf.setFont("Bold", 14)
            page_pdf.drawString(margin, page_height - margin, "Załącznik: " + resource.get("name", "plik"))
            image = ImageReader(io.BytesIO(raw))
            image_width, image_height = image.getSize()
            max_width, max_height = page_width - 2 * margin, page_height - 2 * margin - 24
            scale = min(max_width / image_width, max_height / image_height)
            draw_width, draw_height = image_width * scale, image_height * scale
            page_pdf.drawImage(image, (page_width-draw_width)/2, (page_height-draw_height)/2-8,
                               width=draw_width, height=draw_height, preserveAspectRatio=True, mask="auto")
            page_pdf.showPage()
            page_pdf.save()
            for page in PdfReader(io.BytesIO(page_buffer.getvalue())).pages:
                writer.add_page(page)
            continue
        page_buffer = io.BytesIO()
        page_pdf = canvas.Canvas(page_buffer, pagesize=pagesize)
        page_pdf.setTitle("Link do zasobu")
        page_pdf.setFillColor(INK)
        page_pdf.setFont("Bold", 15)
        page_pdf.drawString(margin, page_height - margin, "Link do zasobu: " + resource.get("name", "dokument"))
        page_pdf.setFont("Regular", 9)
        page_pdf.setFillColor(BLUE)
        url = resource.get("url", "")
        lines = simpleSplit(url, "Regular", 9, page_width - 2 * margin)
        y = page_height - margin - 28
        for line in lines:
            page_pdf.drawString(margin, y, line)
            y -= 13
        if url:
            page_pdf.linkURL(url, (margin, max(20, y-2), page_width-margin, y+13), relative=0, thickness=0)
        page_pdf.setFillColor(MUTED)
        page_pdf.drawString(margin, y-24, "Otwórz link, aby wyświetlić oryginalny zasób.")
        page_pdf.showPage()
        page_pdf.save()
        for page in PdfReader(io.BytesIO(page_buffer.getvalue())).pages:
            writer.add_page(page)
    output = io.BytesIO()
    writer.write(output)
    sys.stdout.buffer.write(output.getvalue())
