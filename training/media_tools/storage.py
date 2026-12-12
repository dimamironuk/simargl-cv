import hashlib
import json
import shutil
import stat
from datetime import datetime, timezone
from pathlib import Path


def stamp():
    return datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def files(path):
    info = path.lstat()
    if path.is_symlink() or path.is_junction():
        raise ValueError(f"Посилання заборонене: {path}")
    if stat.S_ISREG(info.st_mode):
        yield path
    elif stat.S_ISDIR(info.st_mode):
        for child in sorted(path.iterdir()):
            yield from files(child)
    else:
        raise ValueError(f"Невідомий тип: {path}")


def inside(root, name):
    part = Path(name)
    if not part.parts or part.anchor or ".." in part.parts or ":" in str(part):
        raise ValueError(name)
    path = root / part
    for parent in (path, *path.parents):
        if parent == root:
            break
        if parent.is_junction() or parent.is_symlink():
            raise ValueError(parent)
    return path


def inventory(root):
    return {p.relative_to(root).as_posix(): digest(p) for p in files(root)}


def verify(folder):
    expected = json.loads(inside(folder, "manifest.json").read_text("utf-8"))
    actual = inventory(inside(folder, "files"))
    if not actual or actual != expected:
        raise ValueError(f"Вміст не збігається з маніфестом: {folder}")
    return len(actual)


def snapshot(root, archive, sources):
    paths = [inside(root, name) for name in sources]
    if any(p == archive or p in archive.parents or archive in p.parents for p in paths):
        raise ValueError("Перетин архіву з джерелами")
    for path in paths:
        if not path.exists():
            raise FileNotFoundError(path)
    if not any(next(files(path), None) is not None for path in paths):
        raise ValueError("Немає файлів для резервування")
    name = stamp()
    work = archive / (name + ".partial")
    dest = work / "files"
    dest.mkdir(parents=True)
    manifest = {}
    for src in paths:
        for p in files(src):
            key = p.relative_to(root).as_posix()
            target = dest / key
            target.parent.mkdir(parents=True, exist_ok=True)
            manifest[key] = digest(p)
            shutil.copy2(p, target)
    (work / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), "utf-8")
    verify(work)
    final = archive / name
    work.rename(final)
    return final


def restore(folder, destination):
    verify(folder)
    destination.mkdir(parents=True, exist_ok=False)
    shutil.copytree(folder / "files", destination, dirs_exist_ok=True, symlinks=True)
    if inventory(destination) != json.loads((folder / "manifest.json").read_text("utf-8")):
        raise ValueError("Помилка перевірки відновленої копії")

