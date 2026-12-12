import json
import time
import warnings
from pathlib import Path

from PIL import Image, ImageOps

from .storage import digest, files


def invalid_number(value):
    raise ValueError(value)


def inspect(path, row, thumbnail, size):
    suffix = path.suffix.lower()
    if suffix == ".json":
        data = json.loads(path.read_bytes(), parse_constant=invalid_number)
        row["metadata_type"] = type(data).__name__
        return
    if suffix in {".mp4", ".mov", ".avi", ".mkv", ".webm"}:
        import cv2
        cap = cv2.VideoCapture(str(path))
        try:
            ok, frame = cap.read()
            if not ok:
                raise ValueError("Не вдалося прочитати перший кадр")
            row["declared_frames"] = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
            row["declared_fps"] = cap.get(cv2.CAP_PROP_FPS)
            image = Image.fromarray(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
        except cv2.error as error:
            raise ValueError(str(error)) from error
        finally:
            cap.release()
    elif suffix in {".png", ".jpg", ".jpeg", ".bmp", ".tiff", ".tif", ".webp"}:
        with warnings.catch_warnings():
            warnings.simplefilter("error", Image.DecompressionBombWarning)
            with Image.open(path) as source:
                if suffix == ".png" and source.format != "PNG":
                    raise ValueError(f"Розширення .png, фактичний формат {source.format}")
                source.verify()
            with Image.open(path) as source:
                source.load()
                ImageOps.exif_transpose(source, in_place=True)
                row.update(width=source.width, height=source.height, mode=source.mode)
                if thumbnail:
                    source.thumbnail((size, size))
                    source.convert("RGB").save(thumbnail, "JPEG", quality=85)
                    row["preview"] = thumbnail.name
                return
    else:
        return
    row.update(width=image.width, height=image.height, mode=image.mode)
    if thumbnail:
        image.thumbnail((size, size))
        image.convert("RGB").save(thumbnail, "JPEG", quality=85)
        row["preview"] = thumbnail.name


def scan(folder, output, limit, size):
    seen = {}
    count = 0
    for path in files(folder):
        start = time.perf_counter()
        row = {"path": path.relative_to(folder).as_posix(), "bytes": path.stat().st_size}
        try:
            row["sha256"] = key = digest(path)
            if not row["bytes"]:
                row["empty"] = True
                if path.suffix.lower() != ".txt":
                    raise ValueError("Файл нульової довжини")
            elif key in seen:
                row["duplicate_of"] = seen[key]
            else:
                seen[key] = row["path"]
            thumb = output / f"preview-{count}.jpg" if count < limit else None
            inspect(path, row, thumb, size)
            count += int("preview" in row)
        except (OSError, ValueError, SyntaxError, Image.DecompressionBombError,
                Image.DecompressionBombWarning, RuntimeError) as error:
            row["error"] = str(error)
        row["elapsed_ms"] = round((time.perf_counter() - start) * 1000, 3)
        yield row
