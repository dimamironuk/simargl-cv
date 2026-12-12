import json
import shutil
import tempfile
import time
import unittest
from unittest.mock import patch
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

from media_tools.inspect_media import scan
from media_tools.__main__ import open_local
from media_tools.report import report
from media_tools.storage import inside, inventory, restore, snapshot, verify


class MediaTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.src = self.root/"in"
        self.src.mkdir()
        self.out = self.root/"out"
        self.out.mkdir()
        Image.new("RGB", (32, 24), "blue").save(self.src/"синій.png")

    def test_backup(self):
        backup = snapshot(self.root, self.root/"archive", ["in"])
        self.assertEqual(verify(backup), 1)
        restore(backup, self.root/"copy")
        self.assertEqual(inventory(self.src), inventory(self.root/"copy/in"))
        with self.assertRaises(FileExistsError):
            restore(backup, self.src)
        (backup/"files/in/синій.png").write_bytes(b"x")
        with self.assertRaises(ValueError):
            verify(backup)

    def test_open_absolute_windows_path(self):
        with patch("os.startfile", create=True) as launch:
            open_local(self.src)
            launch.assert_called_once_with(str(self.src.resolve()))
            with self.assertRaises(FileNotFoundError):
                open_local(self.src / "missing")
            self.assertEqual(launch.call_count, 1)

    def test_paths(self):
        for path in ("../out", "D:/other", ".", "in/../../out"):
            with self.assertRaises(ValueError):
                inside(self.root, path)
        with self.assertRaises(ValueError):
            snapshot(self.root, self.src/"archive", ["in"])

    def test_corruption_and_reports(self):
        shutil.copyfile(self.src/"синій.png", self.src/"=dup.png")
        (self.src/"bad.png").write_bytes(b"bad")
        (self.src/"empty.bin").touch()
        (self.src/"invalid.json").write_text('{"x":NaN}')
        (self.src/"ok.json").write_text('{"key":true}')
        rows = list(scan(self.src, self.out, 1, 64))
        results = report(rows, self.out, time.perf_counter(), time.process_time())
        self.assertEqual(results["duplicates"], 1)
        self.assertEqual(results["errors"], 3)
        self.assertEqual(len(list(self.out.glob("*.jpg"))), 1)
        self.assertEqual(results, json.loads((self.out/"metrics.json").read_text()))
        self.assertIn("'=dup.png", (self.out/"inventory.csv").read_text("utf-8-sig"))
        self.assertIn("preview-0.jpg", (self.out/"index.html").read_text("utf-8"))

    def test_video(self):
        writer = cv2.VideoWriter(str(self.src/"sample.avi"), cv2.VideoWriter_fourcc(*"MJPG"), 10, (64,48))
        self.assertTrue(writer.isOpened())
        writer.write(np.zeros((48,64,3), dtype=np.uint8))
        writer.release()
        item = next(iter(scan(self.src, self.out, 4, 64)))
        self.assertEqual(item["declared_frames"], 1)
        self.assertEqual(item["height"], 48)

    def test_empty_text(self):
        (self.src/"empty.txt").touch()
        (self.src/"another.txt").touch()
        rows = list(scan(self.src, self.out, 0, 64))
        self.assertEqual(sum("empty" in row for row in rows), 2)
        self.assertFalse(any("error" in row or "duplicate_of" in row for row in rows))

    def test_png_extension_mismatch(self):
        Image.new("RGB", (8, 8)).save(self.src/"other.png", format="JPEG")
        rows = list(scan(self.src, self.out, 0, 64))
        wrong = next(row for row in rows if row["path"] == "other.png")
        self.assertIn("JPEG", wrong["error"])

    def test_incomplete_backup(self):
        with self.assertRaises(FileNotFoundError):
            snapshot(self.root, self.root/"archive", ["in", "missing"])
        with self.assertRaises(ValueError):
            snapshot(self.root, self.root/"archive", ["out"])
        self.assertFalse((self.root/"archive").exists())
