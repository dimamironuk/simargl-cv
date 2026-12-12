import argparse
import json
import os
import random
import shutil
import subprocess
import sys
import time
from pathlib import Path

IMAGE_EXTENSIONS = {".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".webp"}
VIDEO_EXTENSIONS = {".mp4", ".avi", ".mov", ".mkv", ".webm", ".m4v"}


def print_line(message):
    print(f"[SIMARGL ML] {message}", flush=True)


def require_ml_packages():
    try:
        import yaml
        from ultralytics import YOLO
        import torch
        return yaml, YOLO, torch
    except Exception as exc:
        raise RuntimeError(
            "Не вдалося імпортувати ultralytics, PyYAML або torch у training/venv. "
            "Активуйте ваше venv і перевірте встановлення Ultralytics. Деталі: " + str(exc)
        )


def normalise_names(raw_names):
    if isinstance(raw_names, dict):
        pairs = sorted(raw_names.items(), key=lambda item: int(item[0]))
        return [str(value) for _, value in pairs]
    if isinstance(raw_names, (list, tuple)):
        return [str(value) for value in raw_names]
    return []


def resolve_yaml_base(data, yaml_path):
    raw = data.get("path", ".")
    base = Path(str(raw))
    if not base.is_absolute():
        base = (yaml_path.parent / base).resolve()
    return base


def resolve_one_entry(entry, base, yaml_dir):
    raw_path = Path(str(entry))
    candidates = []
    if raw_path.is_absolute():
        candidates.append(raw_path)
    else:
        candidates.append((base / raw_path).resolve())
        candidates.append((yaml_dir / raw_path).resolve())

    for candidate in candidates:
        if candidate.exists():
            return candidate

    return candidates[0] if candidates else None


def images_from_entry(entry, base, yaml_dir):
    result = []
    if entry is None:
        return result

    if isinstance(entry, (list, tuple)):
        for item in entry:
            result.extend(images_from_entry(item, base, yaml_dir))
        return result

    resolved = resolve_one_entry(entry, base, yaml_dir)
    if resolved is None or not resolved.exists():
        return result

    if resolved.is_file() and resolved.suffix.lower() == ".txt":
        try:
            for line in resolved.read_text(encoding="utf-8").splitlines():
                line = line.strip()
                if not line:
                    continue
                image_path = Path(line)
                if not image_path.is_absolute():
                    image_path = (resolved.parent / image_path).resolve()
                    if not image_path.exists():
                        image_path = (base / line).resolve()
                if image_path.exists() and image_path.suffix.lower() in IMAGE_EXTENSIONS:
                    result.append(image_path)
        except Exception as exc:
            print_line(f"Не вдалося прочитати список зображень {resolved}: {exc}")
        return result

    if resolved.is_file() and resolved.suffix.lower() in IMAGE_EXTENSIONS:
        return [resolved]

    if resolved.is_dir():
        result.extend(
            path for path in resolved.rglob("*")
            if path.is_file() and path.suffix.lower() in IMAGE_EXTENSIONS
        )

    return result


def label_path_for_image(image_path):
    parts = list(image_path.parts)
    image_indices = [i for i, part in enumerate(parts) if part.lower() in {"images", "image", "jpegimages"}]
    for index in reversed(image_indices):
        label_parts = parts[:]
        label_parts[index] = "labels"
        label_parts[-1] = image_path.stem + ".txt"
        candidate = Path(*label_parts)
        if candidate.exists():
            return candidate

    parent = image_path.parent
    candidates = [
        parent.parent / "labels" / parent.name / (image_path.stem + ".txt"),
        parent.parent / "labels" / (image_path.stem + ".txt"),
        parent / "labels" / (image_path.stem + ".txt"),
    ]
    for candidate in candidates:
        if candidate.exists():
            return candidate

    return None


def load_dataset_config(yaml_path, yaml_module):
    data = yaml_module.safe_load(yaml_path.read_text(encoding="utf-8")) or {}
    names = normalise_names(data.get("names"))
    if not names:
        raise RuntimeError(f"У файлі {yaml_path} немає поля names із назвами класів.")

    base = resolve_yaml_base(data, yaml_path)
    train_images = images_from_entry(data.get("train"), base, yaml_path.parent)
    val_images = images_from_entry(data.get("val"), base, yaml_path.parent)
    test_images = images_from_entry(data.get("test"), base, yaml_path.parent)

    all_images = []
    seen = set()
    for image in train_images + val_images + test_images:
        key = str(image.resolve())
        if key not in seen:
            seen.add(key)
            all_images.append(image)

    if not all_images:
        fallback_dirs = [
            base / "images",
            base / "images" / "train",
            yaml_path.parent / "images",
        ]
        for folder in fallback_dirs:
            if folder.exists():
                all_images.extend(
                    path for path in folder.rglob("*")
                    if path.is_file() and path.suffix.lower() in IMAGE_EXTENSIONS
                )
                if all_images:
                    break

    return {
        "yaml": yaml_path.resolve(),
        "root": base,
        "names": names,
        "train": train_images,
        "val": val_images,
        "all": all_images,
    }


def remap_label_text(label_text, local_names, global_names):
    name_to_global = {name: index for index, name in enumerate(global_names)}
    output = []
    valid_objects = 0

    for raw_line in label_text.splitlines():
        line = raw_line.strip()
        if not line:
            continue

        parts = line.split()
        if len(parts) < 5:
            continue

        try:
            local_id = int(float(parts[0]))
        except ValueError:
            continue

        if local_id < 0 or local_id >= len(local_names):
            continue

        class_name = local_names[local_id]
        global_id = name_to_global[class_name]
        output.append(" ".join([str(global_id)] + parts[1:]))
        valid_objects += 1

    return "\n".join(output) + ("\n" if output else ""), valid_objects


def copy_group_images(group, split_name, output_root, global_names, run_token, source_index):
    image_dir = output_root / "images" / split_name
    label_dir = output_root / "labels" / split_name
    image_dir.mkdir(parents=True, exist_ok=True)
    label_dir.mkdir(parents=True, exist_ok=True)

    copied = 0
    labeled = 0
    object_count = 0

    for image_index, image_path in enumerate(group["images"]):
        label_path = label_path_for_image(image_path)
        label_text = ""
        if label_path is not None:
            try:
                label_text = label_path.read_text(encoding="utf-8-sig")
            except Exception:
                label_text = ""

        converted_text, objects = remap_label_text(
            label_text,
            group["names"],
            global_names
        )

        unique_name = f"src{source_index:03d}_{image_index:07d}_{image_path.stem}_{run_token}"
        destination_image = image_dir / (unique_name + image_path.suffix.lower())
        destination_label = label_dir / (unique_name + ".txt")

        try:
            shutil.copy2(image_path, destination_image)
            destination_label.write_text(converted_text, encoding="utf-8")
        except Exception as exc:
            print_line(f"Пропущено {image_path}: {exc}")
            continue

        copied += 1
        if objects > 0:
            labeled += 1
            object_count += objects

    return copied, labeled, object_count


def prepare_combined_dataset(datasets_root, output_parent, max_sources, include_other_datasets=False):
    yaml_module, _, _ = require_ml_packages()

    configs = sorted(datasets_root.rglob("data.yaml"))
    if not configs:
        configs = sorted(datasets_root.rglob("dataset.yaml"))

    if not configs:
        raise RuntimeError(
            "У папці datasets не знайдено data.yaml або dataset.yaml. "
            "Спочатку запустіть convert_perception_to_yolo.py."
        )

    preferred_perception = (datasets_root / "SIMARGL_Perception" / "data.yaml").resolve()
    preferred = next((path for path in configs if path.resolve() == preferred_perception), None)

    if preferred is not None and not include_other_datasets:
        selected_configs = [preferred]
        ignored = [path for path in configs if path.resolve() != preferred_perception]
        if ignored:
            print_line(
                f"Знайдено {len(ignored)} інших data.yaml (можливо, старі тестові набори); "
                "за замовчуванням їх пропущено, щоб не перемішувати Train і Validation."
            )
    elif preferred is None and len(configs) > 1 and not include_other_datasets:
        latest = max(configs, key=lambda path: path.stat().st_mtime)
        selected_configs = [latest]
        print_line(
            f"Знайдено {len(configs)} data.yaml. Для безпечного тесту використовується лише найновіший: {latest}. "
            "Для об'єднання інших наборів використайте --include-other-datasets."
        )
    else:
        rng_select = random.SystemRandom()
        selected_configs = configs[:]
        if len(selected_configs) > max(1, max_sources):
            if preferred is not None:
                remaining = [path for path in selected_configs if path.resolve() != preferred_perception]
                slots = max(0, max_sources - 1)
                selected_configs = [preferred] + rng_select.sample(remaining, min(slots, len(remaining)))
            else:
                selected_configs = rng_select.sample(selected_configs, max(1, max_sources))

    groups = []
    all_class_names = []

    for config_path in selected_configs:
        try:
            config = load_dataset_config(config_path, yaml_module)
        except Exception as exc:
            print_line(f"Конфіг пропущено {config_path}: {exc}")
            continue

        if not config["all"]:
            print_line(f"У конфігу немає зображень: {config_path}")
            continue

        groups.append(config)
        for name in config["names"]:
            if name not in all_class_names:
                all_class_names.append(name)

    if not groups:
        raise RuntimeError("Не знайдено жодного YOLO-датасету із доступними зображеннями.")

    run_token = f"{int(time.time())}_{random.SystemRandom().randrange(100000, 999999)}"
    output_root = output_parent / f"combined_{run_token}"
    output_root.mkdir(parents=True, exist_ok=True)

    print_line(f"Знайдено придатних YOLO-джерел: {len(groups)}.")

    train_groups = []
    val_groups = []
    split_notes = []

    for source_index, source_group in enumerate(groups):
        source_train = list(source_group["train"])
        source_val = list(source_group["val"])

        if source_train and source_val:
            train_images = source_train
            val_images = source_val
            split_notes.append(f"{source_group['yaml']}: збережено наявний train/val split")
        else:
            all_images = list(source_group["all"])
            rng_split = random.Random(time.time_ns() + source_index)
            rng_split.shuffle(all_images)
            if len(all_images) < 2:
                print_line(f"Джерело пропущено: замало зображень для train/val: {source_group['yaml']}")
                continue
            val_count = max(1, round(len(all_images) * 0.2))
            val_count = min(val_count, len(all_images) - 1)
            val_images = all_images[:val_count]
            train_images = all_images[val_count:]
            split_notes.append(f"{source_group['yaml']}: створено внутрішній поділ 80/20")

        if train_images:
            train_groups.append({
                "images": train_images,
                "names": source_group["names"],
                "yaml": source_group["yaml"],
            })
        if val_images:
            val_groups.append({
                "images": val_images,
                "names": source_group["names"],
                "yaml": source_group["yaml"],
            })

    totals = {"train_images": 0, "train_labeled": 0, "train_objects": 0,
              "val_images": 0, "val_labeled": 0, "val_objects": 0}

    for index, group in enumerate(train_groups):
        copied, labeled, objects = copy_group_images(
            group, "train", output_root, all_class_names, run_token, index
        )
        totals["train_images"] += copied
        totals["train_labeled"] += labeled
        totals["train_objects"] += objects

    for index, group in enumerate(val_groups):
        copied, labeled, objects = copy_group_images(
            group, "val", output_root, all_class_names, run_token, index + 500
        )
        totals["val_images"] += copied
        totals["val_labeled"] += labeled
        totals["val_objects"] += objects

    if totals["train_images"] == 0 or totals["val_images"] == 0:
        raise RuntimeError("Після об'єднання порожній train або val. Перевірте структуру images/labels.")

    if totals["train_objects"] == 0:
        raise RuntimeError("У train немає жодної розпізнаної мітки YOLO. Перевірте labels/*.txt.")

    if totals["val_images"] >= totals["train_images"]:
        print_line(
            "ПОПЕРЕДЖЕННЯ: Validation не менший за Train. Перевірте джерела й поділ перед запуском навчання."
        )

    data_yaml = {
        "path": str(output_root.resolve()),
        "train": "images/train",
        "val": "images/val",
        "names": {index: name for index, name in enumerate(all_class_names)},
    }
    yaml_path = output_root / "data.yaml"
    yaml_path.write_text(yaml_module.safe_dump(data_yaml, allow_unicode=True, sort_keys=False), encoding="utf-8")

    manifest = {
        "selected_sources": [str(group["yaml"]) for group in groups],
        "class_names": all_class_names,
        "split": split_notes,
        **totals,
    }
    (output_root / "source_manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2),
        encoding="utf-8"
    )

    print_line(f"Обрано джерел: {len(groups)} із {len(configs)} доступних.")
    print_line(f"Класи: {', '.join(all_class_names)}.")
    print_line(f"Train: {totals['train_images']} зображень, з мітками: {totals['train_labeled']}, об'єктів: {totals['train_objects']}.")
    print_line(f"Validation: {totals['val_images']} зображень, з мітками: {totals['val_labeled']}, об'єктів: {totals['val_objects']}.")
    print_line("Розділення: " + "; ".join(split_notes) + ".")
    print_line(f"Підготовлений dataset: {yaml_path}")

    return yaml_path, manifest, run_token


def find_latest_best(training_root):
    candidates = []
    direct = training_root / "best.pt"
    if direct.exists():
        candidates.append(direct)

    runs = training_root / "runs"
    if runs.exists():
        candidates.extend(runs.rglob("weights/best.pt"))

    candidates = [path for path in candidates if path.exists()]
    if not candidates:
        return None
    return max(candidates, key=lambda path: path.stat().st_mtime)


def run_perception_conversion(training_root, datasets_root, perception_root, classes):
    converter = training_root / "convert_perception_to_yolo.py"
    if not converter.is_file():
        raise RuntimeError(
            f"Не знайдено конвертер SOLO → YOLO: {converter}. "
            "Покладіть convert_perception_to_yolo.py поруч із simargl_ml.py."
        )

    if perception_root is None:
        perception_root = Path.home() / "AppData" / "LocalLow" / "DefaultCompany" / "SimarglSim"
    perception_root = Path(perception_root).expanduser().resolve()
    output_root = datasets_root / "SIMARGL_Perception"

    temporary_root = training_root / "pip-temp"
    cache_root = training_root / "pip-cache"
    temporary_root.mkdir(parents=True, exist_ok=True)
    cache_root.mkdir(parents=True, exist_ok=True)

    command = [
        sys.executable,
        str(converter),
        "--source-root", str(perception_root),
        "--output", str(output_root),
        "--classes", *classes,
    ]
    environment = dict(os.environ)
    environment["TMP"] = str(temporary_root)
    environment["TEMP"] = str(temporary_root)
    environment["TMPDIR"] = str(temporary_root)
    print_line("Крок 1/2: конвертація всіх Unity Perception SOLO наборів у YOLO.")
    print_line(f"SOLO source: {perception_root}")
    subprocess.run(command, cwd=str(training_root), env=environment, check=True)


def run_train(args):
    yaml_module, YOLO, torch = require_ml_packages()
    datasets_root = Path(args.datasets).resolve()
    training_root = Path(args.training_root).resolve()
    if not datasets_root.exists():
        raise RuntimeError(f"Папка датасетів не існує: {datasets_root}")

    output_parent = training_root / "prepared_datasets"
    output_parent.mkdir(parents=True, exist_ok=True)

    if not args.skip_perception_conversion:
        run_perception_conversion(
            training_root,
            datasets_root,
            args.perception_root,
            args.classes,
        )

    data_yaml, manifest, run_token = prepare_combined_dataset(
        datasets_root,
        output_parent,
        max(1, args.sources),
        include_other_datasets=args.include_other_datasets,
    )

    if args.prepare_only:
        print_line("ПІДГОТОВКУ ЗАВЕРШЕНО. Навчання не запускалося.")
        print_line(f"Перевірте розподіл Train/Validation у: {data_yaml}")
        return

    base_weights = Path(args.weights).resolve()
    previous_best = find_latest_best(training_root) if args.resume_best else None
    selected_weights = previous_best if previous_best is not None else base_weights

    if not selected_weights.exists():
        raise RuntimeError(f"Не знайдено ваги моделі: {selected_weights}")

    device = 0 if torch.cuda.is_available() else "cpu"
    run_name = f"simargl_train_{run_token}"
    print_line(f"Старт навчання з ваг: {selected_weights}")
    print_line(f"Device: {device}; epochs: {args.epochs}; imgsz: {args.imgsz}; batch: {args.batch}")

    model = YOLO(str(selected_weights))
    result = model.train(
        data=str(data_yaml),
        epochs=max(1, args.epochs),
        imgsz=max(128, args.imgsz),
        batch=max(1, args.batch),
        project=str(training_root / "runs" / "train"),
        name=run_name,
        exist_ok=False,
        patience=20,
        workers=0,
        device=device,
        seed=random.SystemRandom().randint(1, 2_000_000_000),
        deterministic=False,
        plots=True,
        save=True,
        verbose=True,
    )

    save_dir = Path(getattr(result, "save_dir", training_root / "runs" / "train" / run_name))
    best_path = save_dir / "weights" / "best.pt"
    if not best_path.exists():
        raise RuntimeError(f"Навчання завершилося, але best.pt не знайдено: {best_path}")

    destination = training_root / "best.pt"
    shutil.copy2(best_path, destination)
    info = {
        "best_weights": str(destination),
        "source_manifest": manifest,
        "run": run_name,
        "saved_at": time.strftime("%Y-%m-%d %H:%M:%S"),
    }
    (training_root / "last_training.json").write_text(
        json.dumps(info, ensure_ascii=False, indent=2),
        encoding="utf-8"
    )

    print_line(f"НАВЧАННЯ ЗАВЕРШЕНО. Найкраща модель: {destination}")


def run_test(args):
    _, YOLO, _ = require_ml_packages()
    practice_root = Path(args.practice).resolve()
    training_root = Path(args.training_root).resolve()
    practice_root.mkdir(parents=True, exist_ok=True)

    videos = sorted(
        path for path in practice_root.rglob("*")
        if path.is_file() and path.suffix.lower() in VIDEO_EXTENSIONS
    )

    if not videos:
        raise RuntimeError(
            f"У {practice_root} немає практичних відео. "
            "Додайте туди два або більше MP4/AVI/MOV файлів. "
            "Кожне натискання кнопки вибиратиме інше випадкове відео."
        )

    state_path = training_root / ".last_practice_video"
    previous = None
    if state_path.exists():
        previous = state_path.read_text(encoding="utf-8").strip()

    choices = [path for path in videos if str(path.resolve()) != previous]
    if not choices:
        choices = videos

    video_path = random.SystemRandom().choice(choices).resolve()
    state_path.write_text(str(video_path), encoding="utf-8")

    weights_path = find_latest_best(training_root)
    if weights_path is None:
        weights_path = Path(args.weights).resolve()

    if not weights_path.exists():
        raise RuntimeError(f"Не знайдено ані best.pt, ані базові ваги {weights_path}.")

    timestamp = time.strftime("%Y%m%d_%H%M%S")
    run_name = f"practice_{video_path.stem}_{timestamp}"
    print_line(f"Випадкове практичне відео: {video_path}")
    print_line(f"Модель: {weights_path}")

    model = YOLO(str(weights_path))
    results = model.predict(
        source=str(video_path),
        conf=max(0.01, min(0.99, args.conf)),
        save=True,
        show=False,
        project=str(training_root / "runs" / "practice"),
        name=run_name,
        exist_ok=False,
        verbose=True,
    )

    summary = []
    for frame_index, result in enumerate(results):
        boxes = getattr(result, "boxes", None)
        if boxes is None:
            continue
        for box in boxes:
            class_id = int(box.cls.item()) if box.cls is not None else -1
            confidence = float(box.conf.item()) if box.conf is not None else 0.0
            xyxy = [float(value) for value in box.xyxy[0].tolist()]
            model_names = model.names
            if isinstance(model_names, dict):
                class_name = model_names.get(class_id, str(class_id))
            elif isinstance(model_names, (list, tuple)) and 0 <= class_id < len(model_names):
                class_name = str(model_names[class_id])
            else:
                class_name = str(class_id)

            summary.append({
                "frame": frame_index,
                "class_id": class_id,
                "class_name": class_name,
                "confidence": confidence,
                "xyxy": xyxy,
            })

    output_root = training_root / "runs" / "practice" / run_name
    output_root.mkdir(parents=True, exist_ok=True)
    (output_root / "detections.json").write_text(
        json.dumps({
            "video": str(video_path),
            "weights": str(weights_path),
            "detections": summary,
        }, ensure_ascii=False, indent=2),
        encoding="utf-8"
    )

    print_line(f"ПЕРЕВІРКУ ЗАВЕРШЕНО. Кадрів із детекціями/об'єктів у JSON: {len(summary)}.")
    print_line(f"Відео з накладеними рамками та detections.json збережено в: {output_root}")
    if len(videos) == 1:
        print_line("У practice_videos є лише одне відео. Додайте ще файли, щоб наступні натискання могли вибирати інші відео.")


def build_parser():
    parser = argparse.ArgumentParser(
        description="SIMARGL: навчання YOLO на кількох джерелах і перевірка на випадковому відео."
    )
    subparsers = parser.add_subparsers(dest="command", required=True)

    train = subparsers.add_parser("train")
    train.add_argument("--datasets", required=True)
    train.add_argument("--weights", required=True)
    train.add_argument("--epochs", type=int, default=50)
    train.add_argument("--imgsz", type=int, default=640)
    train.add_argument("--batch", type=int, default=4)
    train.add_argument("--sources", type=int, default=8)
    train.add_argument(
        "--perception-root",
        default=None,
        help="Корінь Unity Perception SOLO; за замовчуванням LocalLow/DefaultCompany/SimarglSim.",
    )
    train.add_argument(
        "--classes",
        nargs="+",
        default=["shahed136"],
        help="Назви label_name, які потрібно конвертувати в YOLO.",
    )
    train.add_argument(
        "--skip-perception-conversion",
        action="store_true",
        help="Не запускати SOLO-конвертер; використовувати наявні YOLO data.yaml.",
    )
    train.add_argument(
        "--include-other-datasets",
        action="store_true",
        help="Додатково включити інші data.yaml з datasets; за замовчуванням використовується SIMARGL_Perception.",
    )
    train.add_argument(
        "--resume-best",
        action="store_true",
        help="Продовжити навчання з найновішого best.pt замість базового --weights.",
    )
    train.add_argument(
        "--prepare-only",
        action="store_true",
        help="Підготувати об'єднаний датасет і завершити без запуску навчання.",
    )

    test = subparsers.add_parser("test")
    test.add_argument("--practice", required=True)
    test.add_argument("--weights", required=True)
    test.add_argument("--conf", type=float, default=0.25)

    return parser


def main():
    parser = build_parser()
    args = parser.parse_args()
    args.training_root = Path(__file__).resolve().parent

    try:
        if args.command == "train":
            run_train(args)
        elif args.command == "test":
            run_test(args)
        return 0
    except Exception as exc:
        print_line("ПОМИЛКА: " + str(exc))
        return 1


if __name__ == "__main__":
    sys.exit(main())
