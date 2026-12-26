import sys
import unittest
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import changelog

OLDER = "## [1.0.0] - 2026-01-01\n\n- Old.\n"
TEXT = "# Changelog\n\n## [Unreleased]\n\n### Added\n\n- New.\n\n" + OLDER


class ReleaseTests(unittest.TestCase):
    def release(self, text, when_empty=None):
        return changelog.release(text, "1.1.0", "2026-02-02", when_empty)

    def test_entries_move_under_the_new_version(self):
        self.assertEqual(self.release(TEXT), "# Changelog\n\n## [Unreleased]\n\n## [1.1.0] - 2026-02-02\n\n"
                                             "### Added\n\n- New.\n\n" + OLDER)

    def test_the_next_release_keeps_the_previous_section(self):
        text = self.release(TEXT).replace("## [Unreleased]\n", "## [Unreleased]\n\n- Newer.\n")
        self.assertIn("## [Unreleased]\n\n## [1.2.0] - 2026-03-03\n\n- Newer.\n\n## [1.1.0] - 2026-02-02\n",
                      changelog.release(text, "1.2.0", "2026-03-03"))

    def test_without_entries(self):
        empty = "# Changelog\n\n## [Unreleased]\n\n" + OLDER
        self.assertEqual(self.release(empty), empty)
        self.assertIn("## [Unreleased]\n\n## [1.1.0] - 2026-02-02\n\n- Nothing.\n\n" + OLDER,
                      self.release(empty, "- Nothing."))

    def test_a_version_with_a_section_is_left_alone(self):
        once = self.release(TEXT).replace("## [Unreleased]\n", "## [Unreleased]\n\n- Newer.\n")
        self.assertEqual(self.release(once), once)

    def test_the_first_release_and_crlf(self):
        self.assertEqual(self.release("## [Unreleased]\n\n- New."),
                         "## [Unreleased]\n\n## [1.1.0] - 2026-02-02\n\n- New.\n")
        crlf = TEXT.replace("\n", "\r\n")
        self.assertEqual(self.release(crlf), self.release(TEXT).replace("\n", "\r\n"))

    def test_today_is_the_iso_date_in_utc(self):
        before = datetime.now(timezone.utc).date()
        day = datetime.strptime(changelog.today(), "%Y-%m-%d").date()
        self.assertTrue(before <= day <= datetime.now(timezone.utc).date())

    def test_no_unreleased_heading_is_an_error(self):
        with self.assertRaisesRegex(ValueError, "Unreleased"):
            self.release("# Changelog\n\n" + OLDER)


if __name__ == "__main__":
    unittest.main()
