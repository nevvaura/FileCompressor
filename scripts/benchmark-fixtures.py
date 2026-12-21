"""Prepare local fixtures for benchmark.py. Requires python-docx, reportlab and Windows sample media."""
import argparse
import io
import os
from pathlib import Path
import shutil
import subprocess
import zipfile

from docx import Document
from reportlab.pdfgen.canvas import Canvas


def documents(folder):
    # Office and PDF deliberately use uncompressed storage to exercise lossless repacking.
    doc = Document()
    pdf = Canvas(str(folder / "report.pdf"), invariant=1, pageCompression=0)
    for page in range(100):
        heading = f"Production report, day {page + 1}"
        doc.add_heading(heading)
        pdf.drawString(40, 800, heading)
        for line in range(30):
            row = f"Unit {line + 1:02} finished {(page * 9907 + line * 7169) % 6000} orders in the previous 24 hours."
            doc.add_paragraph(row)
            pdf.drawString(40, 780 - line * 20, row)
        doc.add_page_break()
        pdf.showPage()
    pdf.save()
    buf = io.BytesIO()
    doc.save(buf)
    with zipfile.ZipFile(buf) as src, zipfile.ZipFile(folder / "report.docx", "x") as dst:
        for entry in src.namelist():
            dst.writestr(zipfile.ZipInfo(entry), src.read(entry))
    with zipfile.ZipFile(folder / "logs.zip", "x") as archive:
        for day in range(20):
            lines = [f"2026-05-{day + 1:02} {i // 3600:02}:{i // 60 % 60:02}:{i % 60:02} unit={i % 30} event={i} count={(i * 9907 + day) % 6000}\n"
                     for i in range(48000)]
            archive.writestr(zipfile.ZipInfo(f"local/{day + 1}.txt"), "".join(lines))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ffmpeg", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True)
    windows = Path(os.environ["SystemRoot"])
    docs = args.output
    documents(docs)
    shutil.copyfile(windows / "Web/Wallpaper/ThemeC/img29.jpg", docs / "photo.jpg")
    subprocess.run([args.ffmpeg, "-nostdin", "-v", "error", "-n", "-stream_loop", "-1",
                    "-i", windows / "Media/Ring05.wav", "-t", "120", "-c:a", "libmp3lame",
                    "-b:a", "320k", docs / "ring.mp3"], check=True)
