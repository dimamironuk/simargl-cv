import argparse
import json
import math
import random
import shutil
import time
from collections import Counter
from pathlib import Path

from PIL import Image, ImageDraw

DEFAULT_ROOT = Path.home() / "AppData" / "LocalLow" / "DefaultCompany" / "SimarglSim"
MARKER_NAME = ".simargl_generated_perception_dataset"


def print_line(message: str) -> None:
    print(f"[SIMARGL CONVERTER] {message}", flush=True)


def safe_load_json(path: Path):
    with path.open("r", encoding="utf-8-sig") as stream:
        return json.load(stream)


def discover_capture_files(source_root: Path, single_run: Path | None = None) -> list[Path]:
    if single_run is not None:
        files = sorted(single_run.glob("Dataset*/captures_*.json"))
    else:
        files = sorted(source_root.glob("*/Dataset*/captures_*.json"))
    return [path for path in files if path.is_file()]


def group_capture_files(capture_files: list[Path]) -> list[dict]:
    grouped: dict[tuple[Path, Path], dict] = {}
    for capture_file in capture_files:
        dataset_dir = capture_file.parent
        run_dir = dataset_dir.parent
        key = (run_dir.resolve(), dataset_dir.resolve())
        group = grouped.setdefault(
            key,
            {
                "run_dir": run_dir.resolve(),
                "dataset_dir": dataset_dir.resolve(),
                "capture_files": [],
                "captures": [],
            },
        )
        group["capture_files"].append(capture_file)
        payload = safe_load_json(capture_file)
        if isinstance(payload, dict):
            entries = payload.get("captures", [])
        elif isinstance(payload, list):
            entries = payload
        else:
            entries = []
        if isinstance(entries, list):
            group["captures"].extend(entries)

    result = list(grouped.values())
    result.sort(key=lambda item: (str(item["run_dir"]), str(item["dataset_dir"])))
    return result


def resolve_capture_image(capture: dict, run_dir: Path, dataset_dir: Path) -> Path | None:
    raw = capture.get("filename")
    if not raw:
        return None

    raw_text = str(raw).replace("\\", "/")
    relative = Path(raw_text)
    candidates: list[Path] = []

    if relative.is_absolute():
        candidates.append(relative)
    else:
        candidates.append(run_dir / relative)
        candidates.append(dataset_dir / relative)
        candidates.append(run_dir.parent / relative)

    for candidate in candidates:
        try:
            if candidate.is_file():
                return candidate.resolve()
        except OSError:
            pass

    # Fallback for exports where filename contains only a subfolder or basename.
    basename = relative.name
    if basename:
        try:
            matches = list(run_dir.rglob(basename))
            if matches:
                return matches[0].resolve()
        except OSError:
            pass

    return None


def read_boxes(capture: dict, classes: list[str], image_width: int, image_height: int, min_size: float) -> list[tuple[int, float, float, float, float]]:
    class_to_id = {name: index for index, name in enumerate(classes)}
    boxes: list[tuple[int, float, float, float, float]] = []

    for annotation in capture.get("annotations", []) or []:
        values = annotation.get("values") or []
        for value in values:
            label_name = value.get("label_name")
            if label_name not in class_to_id:
                continue

            try:
                x = float(value["x"])
                y = float(value["y"])
                width = float(value["width"])
                height = float(value["height"])
            except (KeyError, TypeError, ValueError):
                continue

            if not all(math.isfinite(number) for number in (x, y, width, height)):
                continue
            if width <= 0 or height <= 0:
                continue

            x1 = max(0.0, min(float(image_width), x))
            y1 = max(0.0, min(float(image_height), y))
            x2 = max(0.0, min(float(image_width), x + width))
            y2 = max(0.0, min(float(image_height), y + height))
            clipped_width = x2 - x1
            clipped_height = y2 - y1

            # Filter individual tiny boxes; keep the rest of the frame's labels.
            if clipped_width < min_size or clipped_height < min_size:
                continue

            boxes.append((class_to_id[label_name], x1, y1, clipped_width, clipped_height))

    return boxes


def to_yolo(box: tuple[int, float, float, float, float], image_width: int, image_height: int) -> str:
    class_id, x, y, width, height = box
    center_x = (x + width / 2.0) / image_width
    center_y = (y + height / 2.0) / image_height
    norm_width = width / image_width
    norm_height = height / image_height
    return f"{class_id} {center_x:.6f} {center_y:.6f} {norm_width:.6f} {norm_height:.6f}"


def save_preview(image_path: Path, boxes: list, target: Path) -> None:
    with Image.open(image_path) as image:
        canvas = image.convert("RGB")
    draw = ImageDraw.Draw(canvas)
    for class_id, x, y, width, height in boxes:
        draw.rectangle((x, y, x + width, y + height), outline=(255, 0, 0), width=3)
        draw.text((x + 2, max(0, y - 14)), str(class_id), fill=(255, 0, 0))
    canvas.save(target)


def prepare_output(output: Path) -> None:
    if output.exists():
        marker = output / MARKER_NAME
        if not marker.is_file():
            raise RuntimeError(
                f"Папка вже існує й не має маркера SIMARGL: {output}. "
                "Скрипт не видалятиме невідомі користувацькі дані. "
                "Вкажіть інший --output або перевірте папку вручну."
            )
        shutil.rmtree(output)

    for split in ("train", "val"):
        (output / "images" / split).mkdir(parents=True, exist_ok=True)
        (output / "labels" / split).mkdir(parents=True, exist_ok=True)
    (output / "preview").mkdir(parents=True, exist_ok=True)
    (output / MARKER_NAME).write_text("Generated by SIMARGL convert_perception_to_yolo.py\n", encoding="utf-8")


def split_groups(groups: list[dict], val_ratio: float, seed: int) -> tuple[list[dict], list[dict], str]:
    rng = random.Random(seed)
    shuffled = groups[:]
    rng.shuffle(shuffled)

    if len(shuffled) >= 2:
        val_count = max(1, round(len(shuffled) * val_ratio))
        val_count = min(val_count, len(shuffled) - 1)
        return shuffled[val_count:], shuffled[:val_count], "розділення цілими SOLO Dataset-групами без змішування сусідніх кадрів"

    only_group = shuffled[0]
    captures = only_group["records"][:]
    rng.shuffle(captures)
    if len(captures) < 2:
        raise RuntimeError("Для train/val потрібно щонайменше два кадри.")
    val_count = max(1, round(len(captures) * val_ratio))
    val_count = min(val_count, len(captures) - 1)
    train_group = dict(only_group)
    val_group = dict(only_group)
    train_group["records"] = captures[val_count:]
    val_group["records"] = captures[:val_count]
    return [train_group], [val_group], "один SOLO Dataset: кадри випадково поділено 80/20"


def convert(args: argparse.Namespace) -> dict:
    source_root = args.source_root.expanduser().resolve()
    single_run = args.source.expanduser().resolve() if args.source else None

    if single_run is None and not source_root.is_dir():
        raise RuntimeError(f"Не знайдено кореневу папку Perception: {source_root}")
    if single_run is not None and not single_run.is_dir():
        raise RuntimeError(f"Не знайдено папку одного запуску: {single_run}")

    capture_files = discover_capture_files(source_root, single_run)
    if not capture_files:
        raise RuntimeError(f"Не знайдено captures_*.json у {single_run or source_root}")

    groups = group_capture_files(capture_files)
    classes = args.classes
    class_counts = Counter()
    image_records_by_group: list[dict] = []
    total_captures = 0
    missing_images = 0
    bad_images = 0
    total_boxes = 0

    for group in groups:
        records = []
        total_captures += len(group["captures"])
        for capture_index, capture in enumerate(group["captures"]):
            image_path = resolve_capture_image(capture, group["run_dir"], group["dataset_dir"])
            if image_path is None:
                missing_images += 1
                continue

            try:
                with Image.open(image_path) as image:
                    image_width, image_height = image.size
                    image.verify()
            except Exception:
                bad_images += 1
                continue

            boxes = read_boxes(capture, classes, image_width, image_height, args.min_size)
            for box in boxes:
                class_counts[classes[box[0]]] += 1
            total_boxes += len(boxes)
            records.append({
                "image_path": image_path,
                "image_size": (image_width, image_height),
                "boxes": boxes,
                "capture_index": capture_index,
                "filename": str(capture.get("filename", image_path.name)),
            })

        image_records_by_group.append({**group, "records": records})

    image_records_by_group = [group for group in image_records_by_group if group["records"]]
    total_images = sum(len(group["records"]) for group in image_records_by_group)

    print_line(f"Корінь SOLO: {single_run or source_root}")
    print_line(f"Знайдено captures-файлів: {len(capture_files)}; SOLO Dataset-груп: {len(groups)}.")
    print_line(f"Кадрів у JSON: {total_captures}; PNG/JPEG знайдено та прочитано: {total_images}.")
    print_line(f"Зображень без знайденого файла: {missing_images}; пошкоджених/нечитабельних: {bad_images}.")
    print_line(f"Bounding boxes після перевірки: {total_boxes}; класи: {dict(class_counts)}.")

    if total_images < 2:
        raise RuntimeError(
            "Знайдено менше двох зображень. Перевірте шлях filename у captures_000.json "
            "та фактичне розташування RGB-папок."
        )
    if total_boxes == 0:
        raise RuntimeError(
            f"Зображення знайдені, але немає bounding boxes для класів {classes}. "
            "Перевірте Label Config та назву label_name."
        )

    train_groups, val_groups, split_note = split_groups(image_records_by_group, args.val, args.seed)
    output = args.output.expanduser()
    if not output.is_absolute():
        output = (Path(__file__).resolve().parent / output).resolve()
    prepare_output(output)

    totals = {
        "train_images": 0,
        "train_labeled_images": 0,
        "train_boxes": 0,
        "val_images": 0,
        "val_labeled_images": 0,
        "val_boxes": 0,
        "empty_images": 0,
        "previews": 0,
    }
    source_manifest = []

    def write_split(selected_groups: list[dict], split_name: str, split_group_offset: int) -> None:
        for group_index, group in enumerate(selected_groups, start=split_group_offset):
            run_token = group["run_dir"].name[:8]
            dataset_token = group["dataset_dir"].name[:8]
            source_manifest.append({
                "run": group["run_dir"].name,
                "dataset": group["dataset_dir"].name,
                "captures": len(group["captures"]),
                "images": len(group["records"]),
            })

            for record in group["records"]:
                image_path = record["image_path"]
                capture_index = record["capture_index"]
                unique_stem = f"{split_name}_g{group_index:03d}_c{capture_index:07d}_{run_token}_{dataset_token}"
                destination_image = output / "images" / split_name / (unique_stem + image_path.suffix.lower())
                destination_label = output / "labels" / split_name / (unique_stem + ".txt")

                shutil.copy2(image_path, destination_image)
                image_width, image_height = record["image_size"]
                label_text = "\n".join(to_yolo(box, image_width, image_height) for box in record["boxes"])
                if label_text:
                    label_text += "\n"
                destination_label.write_text(label_text, encoding="utf-8")

                totals[f"{split_name}_images"] += 1
                totals[f"{split_name}_boxes"] += len(record["boxes"])
                if record["boxes"]:
                    totals[f"{split_name}_labeled_images"] += 1
                    if totals["previews"] < args.preview:
                        preview_name = unique_stem + ".jpg"
                        save_preview(image_path, record["boxes"], output / "preview" / preview_name)
                        totals["previews"] += 1
                else:
                    totals["empty_images"] += 1

    write_split(train_groups, "train", 0)
    write_split(val_groups, "val", 500)

    if totals["train_images"] == 0 or totals["val_images"] == 0:
        raise RuntimeError("Після розділення порожній train або val.")
    if totals["train_boxes"] == 0 or totals["val_boxes"] == 0:
        raise RuntimeError("Train або validation не містить bounding boxes. Перевірте розподіл SOLO Dataset-груп.")

    names_yaml = "\n".join(f"  {index}: {name}" for index, name in enumerate(classes))
    yaml_text = (
        f"path: {output.as_posix()}\n"
        "train: images/train\n"
        "val: images/val\n"
        "names:\n"
        f"{names_yaml}\n"
    )
    (output / "data.yaml").write_text(yaml_text, encoding="utf-8")

    manifest = {
        "source_root": str(single_run or source_root),
        "capture_files": [str(path) for path in capture_files],
        "source_datasets": source_manifest,
        "classes": classes,
        "class_counts": dict(class_counts),
        "split_strategy": split_note,
        "missing_images": missing_images,
        "bad_images": bad_images,
        **totals,
        "created_at": time.strftime("%Y-%m-%d %H:%M:%S"),
    }
    (output / "source_manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )

    print_line(f"Train: {totals['train_images']} зображень, {totals['train_boxes']} boxes.")
    print_line(f"Validation: {totals['val_images']} зображень, {totals['val_boxes']} boxes.")
    print_line(f"Порожніх кадрів без цільової мітки: {totals['empty_images']}.")
    print_line(f"Стратегія поділу: {split_note}.")
    print_line(f"YOLO data.yaml: {output / 'data.yaml'}")
    return manifest


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="SIMARGL: конвертація всіх Unity Perception SOLO Dataset у YOLO format."
    )
    parser.add_argument(
        "--source-root",
        type=Path,
        default=DEFAULT_ROOT,
        help="Коренева папка SimarglSim у LocalLow.",
    )
    parser.add_argument(
        "--source",
        type=Path,
        default=None,
        help="Необов'язково: конкретна папка одного запуску замість пошуку всіх запусків.",
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=Path("datasets/SIMARGL_Perception"),
        help="Папка результату відносно training або абсолютний шлях.",
    )
    parser.add_argument("--classes", nargs="+", default=["shahed136"])
    parser.add_argument("--val", type=float, default=0.2)
    parser.add_argument("--min-size", type=float, default=6.0)
    parser.add_argument("--preview", type=int, default=12)
    parser.add_argument("--seed", type=int, default=42)
    return parser


def main() -> int:
    args = build_parser().parse_args()
    if not 0.05 <= args.val <= 0.5:
        print_line("--val має бути в межах від 0.05 до 0.5.")
        return 2
    try:
        convert(args)
        return 0
    except Exception as exc:
        print_line(f"ПОМИЛКА: {exc}")
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
