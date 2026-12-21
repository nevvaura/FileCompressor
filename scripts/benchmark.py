"""Measure end-to-end FileCompressor CLI jobs on a local corpus. Requires psutil and pypdf."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import time
import zipfile

import psutil


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def measure(command):
    # Sample process trees, not whole-machine totals. Short-lived children can be missed.
    start = time.perf_counter()
    proc = subprocess.Popen(command, creationflags=subprocess.CREATE_NO_WINDOW)
    app = psutil.Process(proc.pid)
    seen = {}
    peak = 0
    while proc.poll() is None:
        memory = 0
        try:
            processes = [app, *app.children(recursive=True)]
        except psutil.NoSuchProcess:
            break
        for p in processes:
            try:
                with p.oneshot():
                    memory += p.memory_info().rss
                    if p.pid not in seen:
                        args = p.cmdline()
                        stage = p.name()
                        if stage.lower() == "ffmpeg.exe":
                            stage = "detect" if "lavfi" in args else "verify" if "null" in args else "encode"
                        seen[p.pid] = {"stage": stage, "start": time.perf_counter() - start}
                    cpu = p.cpu_times()
                    io = p.io_counters()
                    seen[p.pid].update(cpu=cpu.user + cpu.system, end=time.perf_counter() - start,
                                       read=io.read_bytes, write=io.write_bytes)
            except (psutil.NoSuchProcess, psutil.AccessDenied):
                pass
        peak = max(peak, memory)
        try:
            proc.wait(timeout=.040)
        except subprocess.TimeoutExpired:
            pass
    rc = proc.wait()
    return dict(seconds=time.perf_counter() - start, peakMiB=peak / 2**20, exit=rc,
                cpu=sum(p.get("cpu", 0) for p in seen.values()),
                processes=list(seen.values()))


def ssim(ffmpeg, a, b):
    result = subprocess.run([ffmpeg, "-nostdin", "-hide_banner", "-nostats", "-xerror", "-i", a, "-i", b,
                             "-lavfi", "[0:v][1:v]ssim=shortest=1", "-an", "-f", "null", "-"],
                            capture_output=True, check=True, text=True, errors="replace")
    return float(re.findall(r"All:([0-9.]+)", result.stderr)[-1])


def check_document(src, dst):
    # Independent checks for the generated benchmark fixtures, outside the timed interval.
    if src.name in ("report.docx", "logs.zip"):
        with zipfile.ZipFile(src) as a, zipfile.ZipFile(dst) as b:
            if sorted(a.namelist()) != sorted(b.namelist()) or len(set(a.namelist())) != len(a.namelist()):
                raise ValueError("Missing, extra or duplicate archive entries")
            for name in a.namelist():
                with a.open(name) as x, b.open(name) as y:
                    if hashlib.file_digest(x, "sha256").digest() != hashlib.file_digest(y, "sha256").digest():
                        raise ValueError(f"Changed archive entry: {name}")
            return {"matchedEntries": len(a.namelist())}
    if src.name == "report.pdf":
        from pypdf import PdfReader
        a, b = PdfReader(src), PdfReader(dst)
        if len(a.pages) != len(b.pages) or any(x.extract_text() != y.extract_text()
                                               for x, y in zip(a.pages, b.pages)):
            raise ValueError("Changed PDF page count or text")
        return {"matchedPages": len(a.pages)}
    return {}


def run(app, corpus, out, names, encoder, profile):
    out.mkdir(parents=True)
    inputs = [Path(shutil.copy2(corpus / name, out)) for name in names]
    hashes = {p.name: sha(p) for p in inputs}
    report = out / "report.json"
    command = [app, "--cli", "--percent", "50", "--encoder", encoder, "--report", report]
    if profile:
        command.extend(["--profile", profile])
    for path in inputs:
        command.extend(["--input", path])
    metrics = measure(command)
    metrics.update(inputs=hashes, encoder=encoder, profile=profile, binary=sha(app))
    (out / "metrics.json").write_text(json.dumps(metrics, indent=2))
    print(out.name, "%.3fs, %.3f CPU s, %.1f MiB" %
          (metrics["seconds"], metrics["cpu"], metrics["peakMiB"]), flush=True)
    if any(hashes[p.name] != sha(p) for p in inputs):
        raise ValueError("Changed original!")
    if metrics["exit"]:
        raise ValueError(report.read_text() if report.exists() else "CLI failed")
    if not report.is_file() or report.stat().st_size == 0:
        raise ValueError("CLI exited without a complete report. Check for interrupted jobs.")
    rows = json.loads(report.read_text(encoding="utf-8-sig"))
    if not isinstance(rows, list):
        rows = [rows]
    if [Path(r["Input"]) for r in rows] != inputs:
        raise ValueError("Results do not match the input selection and order")
    results = {}
    for row in rows:
        src = Path(row["Input"])
        if not row["Output"]:
            raise ValueError(row)
        dst = Path(row["Output"])
        if dst.stat().st_size != row["ActualBytes"] or row["OriginalBytes"] != src.stat().st_size:
            raise ValueError("Output or input size mismatch")
        target = max(1, row["OriginalBytes"] // 2)
        if row["TargetBytes"] != target or row["TargetMet"] != (row["ActualBytes"] <= target):
            raise ValueError("Unexpected target or inaccurate target status")
        summary = {k: row[k] for k in ("TargetBytes", "ActualBytes", "Status", "Detail")}
        summary["sha256"] = sha(dst)
        if src.suffix in (".mp4", ".jpg"):
            summary["ssim"] = ssim(app.parent / "tools/ffmpeg/ffmpeg.exe", src, dst)
        summary.update(check_document(src, dst))
        print(src.name, summary, flush=True)
        results[src.name] = summary
    metrics.update(results=results, MiBps=sum(p.stat().st_size for p in inputs) / metrics["seconds"] / 2**20)
    (out / "metrics.json").write_text(json.dumps(metrics, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    parser.add_argument("corpus", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("names", nargs="+")
    parser.add_argument("--encoder", default="software")
    parser.add_argument("--profile")
    parser.add_argument("--batch", action="store_true")
    a = parser.parse_args()
    if any(Path(name).name != name or name in (".", "..") for name in a.names):
        parser.error("Pass plain filenames relative to the corpus folder.")
    groups = [a.names] if a.batch else [[name] for name in a.names]
    for group in groups:
        run(a.executable.resolve(), a.corpus.resolve(), a.output.resolve() / ("mixed" if a.batch else group[0]),
            group, a.encoder, a.profile)
