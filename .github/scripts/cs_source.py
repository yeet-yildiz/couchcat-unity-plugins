"""C# source helpers for the code-pattern checks: comment/string stripping, markers and patterns.

These are regex checks over text, not a compiler. Known false negatives: `using static
UnityEngine.Time;`, type aliases other than `= UnityEngine.Random`, and reflection. Known false
positives: `new Random(` also matches Unity.Mathematics.Random, and a user type named `Time` with
a member named `time`. The planned Roslyn analyzer (#24) is the real answer.

C# 11 raw string literals (triple quotes) are not handled; Unity 6 compiles C# 9.
"""
from __future__ import annotations

import re

# Unity's scene lookups. `transform.Find`, `List.Find`, `AssetDatabase.FindAssets` and our own
# `FindProblems` are not flagged.
FIND = re.compile(
    r"\b(?:FindObjectOfType|FindObjectsOfType|FindFirstObjectByType|FindAnyObjectByType|FindObjectsByType"
    r"|FindObjectsOfTypeAll|FindGameObjectWithTag|FindGameObjectsWithTag|FindWithTag)\b"
    r"|\bGameObject\s*\.\s*Find\s*\("
)
UNGUARDED_INVOKE = re.compile(r"\?\s*\.\s*Invoke\s*\(")

RANDOM = re.compile(
    r"\bSystem\s*\.\s*Random\b"
    r"|\bUnityEngine\s*\.\s*Random\b"
    r"|\bnew\s+Random\s*\("
    r"|(?<![\w.])Random\s*\.\s*(?:Range|value|seed|state|InitState|insideUnitCircle|insideUnitSphere"
    r"|onUnitSphere|rotation|rotationUniform|ColorHSV)\b"
    r"|\bGuid\s*\.\s*NewGuid\b"
)
# Time.timeScale and Time.fixedDeltaTime are settings, not clocks, so they are allowed.
TIME = re.compile(
    r"(?<![\w.])(?:UnityEngine\s*\.\s*)?Time\s*\.\s*(?:time|timeAsDouble|unscaledTime|unscaledTimeAsDouble"
    r"|deltaTime|unscaledDeltaTime|smoothDeltaTime|fixedTime|fixedTimeAsDouble|fixedUnscaledTime"
    r"|fixedUnscaledTimeAsDouble|realtimeSinceStartup|realtimeSinceStartupAsDouble|timeSinceLevelLoad"
    r"|timeSinceLevelLoadAsDouble|frameCount)\b"
    r"|\bDateTime(?:Offset)?\s*\.\s*(?:Now|UtcNow|Today)\b"
    r"|\bStopwatch\b"
    r"|\bEnvironment\s*\.\s*TickCount(?:64)?\b"
)
COROUTINE = re.compile(r"\bStartCoroutine\s*\(")
DETERMINISM = (("random", RANDOM), ("time", TIME), ("coroutine", COROUTINE))
IVT = re.compile(r'InternalsVisibleTo\s*\(\s*"([^"]*)"')


def strip(text: str, keep_strings: bool = False) -> str:
    """Blanks out comments, and string and char literals unless keep_strings.

    The result has the same length as the input and keeps every newline, so offsets and line
    numbers match the raw text. Interpolation holes inside $"..." are blanked with the string.
    """
    out = list(text)
    n = len(text)
    i = 0

    def blank(a: int, b: int) -> None:
        for k in range(a, min(b, n)):
            if out[k] not in "\r\n":
                out[k] = " "

    while i < n:
        c = text[i]
        two = text[i:i + 2]
        if two == "//":
            j = text.find("\n", i)
            j = n if j < 0 else j
            blank(i, j)
            i = j
        elif two == "/*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            blank(i, j)
            i = j
        elif c == '"' or (c in "@$" and re.match(r'[@$]{1,2}"', text[i:i + 3])):
            m = re.match(r'[@$]{0,2}"', text[i:])
            verbatim = "@" in m.group(0)
            j = i + len(m.group(0))
            while j < n:
                if verbatim:
                    if text[j] == '"':
                        if text[j + 1:j + 2] == '"':
                            j += 2
                            continue
                        j += 1
                        break
                else:
                    if text[j] == "\\":
                        j += 2
                        continue
                    if text[j] == '"':
                        j += 1
                        break
                    if text[j] == "\n":
                        break
                j += 1
            if not keep_strings:
                blank(i, j)
            i = j
        elif c == "'":
            j = i + 1
            while j < n and text[j] != "'" and text[j] != "\n":
                j += 2 if text[j] == "\\" else 1
            j = min(j + 1, n)
            if not keep_strings:
                blank(i, j)
            i = j
        else:
            i += 1
    return "".join(out)


def line_of(text: str, offset: int) -> int:
    """1-based line number of a character offset."""
    return text.count("\n", 0, offset) + 1


def has_marker(raw_lines: list[str], line: int, name: str) -> bool:
    """True if the line has `// name: reason` (non-empty reason), or the line above is only that comment."""
    pattern = re.compile(r"//\s*" + re.escape(name) + r":\s*\S")
    if 1 <= line <= len(raw_lines) and pattern.search(raw_lines[line - 1]):
        return True
    if line >= 2:
        above = raw_lines[line - 2]
        return bool(pattern.search(above)) and above.strip().startswith("//")
    return False


def scan(text: str, patterns, marker: str | None):
    """Yields (line, matched text) for each pattern hit outside comments, strings and marked lines."""
    stripped = strip(text)
    raw_lines = text.split("\n")
    for pattern in patterns if isinstance(patterns, (list, tuple)) else (patterns,):
        for m in pattern.finditer(stripped):
            line = line_of(stripped, m.start())
            if marker and has_marker(raw_lines, line, marker):
                continue
            yield line, re.sub(r"\s+", " ", m.group(0))
