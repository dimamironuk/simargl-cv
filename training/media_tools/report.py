import csv
import json
import time
from html import escape

import psutil


def report(rows, out, start, cpu):
    memory = psutil.Process().memory_info()
    summary = dict(files=len(rows), bytes=sum(r["bytes"] for r in rows),
                   empty_files=sum("empty" in r for r in rows),
                   errors=sum("error" in r for r in rows),
                   duplicates=sum("duplicate_of" in r for r in rows),
                   elapsed_s=round(time.perf_counter()-start, 4),
                   cpu_s=round(time.process_time()-cpu, 4),
                   rss_bytes=memory.rss, peak_bytes=getattr(memory, "peak_wset", None))
    (out/"metrics.json").write_text(json.dumps(summary, indent=2), "utf-8")
    (out/"inventory.json").write_text(json.dumps(rows, ensure_ascii=False, indent=2), "utf-8")
    for name, data in [("metrics", [summary]), ("inventory", rows)]:
        with (out/f"{name}.csv").open("w", encoding="utf-8-sig", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=sorted({k for row in data for k in row}))
            writer.writeheader()
            for row in data:
                writer.writerow({k: "'" + v if isinstance(v,str) and v.lstrip().startswith(("=","+","-","@")) else v
                                 for k,v in row.items()})
    html = ['<!doctype html><html lang="uk"><meta charset="utf-8"><title>Медіатека</title>',
            '<style>body{font:16px system-ui;background:#12202b;color:#def;margin:4%}article{display:inline-grid;width:210px;vertical-align:top;margin:6px;overflow-wrap:anywhere}img{max-width:100%}meter{width:200px}li{margin:8px}</style>',
            '<h1>Перевірка медіатеки</h1>',
            f'<p>Файлів {len(rows)} · Час {summary["elapsed_s"]} с · Пам’ять {memory.rss/1048576:.1f} МіБ</p>']
    for label, key in [("Помилки","errors"),("Порожні файли","empty_files"),("Точні дублікати","duplicates")]:
        html.append(f'<p>{label} <meter max="{max(1,len(rows))}" value="{summary[key]}"></meter> {summary[key]}</p>')
    html.append("<ul>")
    for r in rows:
        if "error" in r:
            html.append(f'<li>{escape(r["path"])} — {escape(r["error"])}</li>')
    html.append('</ul><h2>Мініатюри</h2>')
    for r in rows:
        if "preview" in r:
            html.append(f'<article><img src="{r["preview"]}" alt="">{escape(r["path"])}<br>{r["width"]} × {r["height"]}</article>')
    (out/"index.html").write_text("\n".join(html)+"</html>", "utf-8")
    return summary
