"""Regression tests for community script import naming."""

from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import import_community_script as importer


class SlugifyTests(unittest.TestCase):
    def test_chinese_name_is_preserved(self):
        self.assertEqual(
            "多回路直流电能表精度测试",
            importer.slugify("多回路直流电能表精度测试", "script-1"),
        )

    def test_ascii_spaces_become_hyphens(self):
        self.assertEqual(
            "Modbus-CRC16",
            importer.slugify("Modbus CRC16", "script-1"),
        )

    def test_invalid_path_characters_are_replaced(self):
        stem = importer.slugify('a/b:c*?"<>|', "script-1")
        self.assertEqual("a-b-c", stem)

    def test_empty_or_punctuation_only_uses_fallback(self):
        self.assertEqual("script-7", importer.slugify("  ...  ", "script-7"))

    def test_long_names_are_limited_by_utf8_bytes(self):
        stem = importer.slugify("长" * 100, "script-1")
        self.assertLessEqual(len(stem.encode("utf-8")), 80)
        self.assertTrue(stem)


class FileNameTests(unittest.TestCase):
    def test_collision_gets_numeric_suffix(self):
        self.assertEqual(
            "多回路直流电能表精度测试-2.lua",
            importer.choose_file_name(
                "多回路直流电能表精度测试",
                {"多回路直流电能表精度测试.lua"},
            ),
        )

    def test_unused_name_is_used_as_is(self):
        self.assertEqual(
            "多回路直流电能表精度测试.lua",
            importer.choose_file_name("多回路直流电能表精度测试", set()),
        )


if __name__ == "__main__":
    unittest.main()