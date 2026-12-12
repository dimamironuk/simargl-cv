import argparse
import json
import logging
import os
import sys
import time
import tomllib
from pathlib import Path

from .inspect_media import scan
from .report import report
from .storage import inside, restore, snapshot, stamp, verify


def open_local(path):
    target = path.resolve(strict=True)
    try:
        os.startfile(str(target))
    except (AttributeError, OSError) as exc:
        logging.warning("Відкрийте вручну %s (%s)", target, exc)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=("init", "scan", "backup", "backup-inbox", "verify", "restore"))
    parser.add_argument("name", nargs="?")
    parser.add_argument("--open", action="store_true", help="Відкрити папку зображень або готовий HTML у Windows")
    args = parser.parse_args()
    if args.open and args.command not in ("init", "scan"):
        parser.error("--open доступно для init і scan")
    root = Path(__file__).resolve().parents[1]
    config = tomllib.loads((root/"media.toml").read_text("utf-8"))
    storage = config["storage"]
    inbox, reports, archive = (inside(root, storage[k]) for k in ("inbox", "reports", "archive"))
    for folder in (inbox, reports, archive):
        folder.mkdir(parents=True, exist_ok=True)
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s",
                        handlers=[logging.StreamHandler(), logging.FileHandler(reports/"media.log", encoding="utf-8")])
    if args.command == "init":
        for sub in ("images", "video", "metadata"):
            inside(inbox, sub).mkdir(exist_ok=True)
        logging.info("Сховище %s", inbox)
        print(inbox / "images")
        if args.open:
            open_local(inbox / "images")
    elif args.command == "backup":
        logging.info("Архів %s", snapshot(root, archive, storage["sources"]))
    elif args.command == "backup-inbox":
        logging.info("Архів %s", snapshot(root, archive, [storage["inbox"]]))
    elif args.command in ("verify", "restore"):
        if not args.name or not args.name.endswith("Z"):
            parser.error("Потрібна назва завершеного архіву")
        folder = inside(archive, args.name)
        if args.command == "verify":
            logging.info("Перевірено %s файлів", verify(folder))
        else:
            target = inside(root, "storage/restored") / stamp()
            restore(folder, target)
            logging.info("Відновлено у %s", target)
    else:
        source = inside(root, args.name) if args.name else inbox
        if not source.is_dir() or source == reports or source in reports.parents:
            raise ValueError(source)
        start, cpu = time.perf_counter(), time.process_time()
        out = reports / stamp()
        out.mkdir()
        rows = list(scan(source, out, **config["preview"]))
        summary = report(rows, out, start, cpu)
        logging.info("%s %s", out/"index.html", json.dumps(summary))
        print(out/"index.html")
        if args.open:
            open_local(out / "index.html")
        return int(bool(summary["errors"]))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        logging.exception("Не вдалося завершити операцію")
        sys.exit(2)
