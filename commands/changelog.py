"""Turn the `## [Unreleased]` section of a changelog into the section of the version being released."""
from __future__ import annotations

import re
from datetime import datetime, timezone
from typing import Optional

UNRELEASED_RE = re.compile(r"^## \[Unreleased\][ \t]*\r?\n", re.MULTILINE)


def today() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%d")


def release(text: str, version: str, date: str, when_empty: Optional[str] = None) -> str:
    """`text` with the entries of `## [Unreleased]` under `## [version] - date`, and an empty
    `## [Unreleased]` above it. Without entries the section says `when_empty`, or is not added when
    that is None. A changelog that already has a section for `version` comes back unchanged. Line
    endings are kept. Raises ValueError when there is no `## [Unreleased]` heading."""
    if re.search(r"^## \[" + re.escape(version) + r"\]", text, re.MULTILINE):
        return text
    heading = UNRELEASED_RE.search(text)
    if heading is None:
        raise ValueError("no `## [Unreleased]` heading")
    newline = "\r\n" if heading.group().endswith("\r\n") else "\n"
    rest = text[heading.end():]
    following = re.search(r"^## ", rest, re.MULTILINE)
    end = following.start() if following else len(rest)
    entries = rest[:end].strip() or when_empty
    if entries is None:
        return text
    section = f"{newline}## [{version}] - {date}{newline}{newline}{entries}{newline}"
    return text[:heading.end()] + section + (newline + rest[end:] if following else "")
