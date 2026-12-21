"""C# source helpers for the code-pattern checks: comment/string stripping, markers and patterns.

These are regex checks over text, not a compiler. Known false negatives: `using static
UnityEngine.Time;`, type aliases other than `= UnityEngine.Random`, and reflection. Known false
positives: `new Random(` also matches Unity.Mathematics.Random, and a user type named `Time` with
a member named `time`. The planned Roslyn analyzer (#24) is the real answer.

C# 11 raw string literals (triple quotes) are not handled; Unity 6 compiles C# 9.
"""
from __future__ import annotations

import bisect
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
    r"|\bRandomNumberGenerator\b"
    r"|(?<![\w.])Random\s*\.\s*(?:Shared|Range|value|seed|state|InitState|insideUnitCircle|insideUnitSphere"
    r"|onUnitSphere|rotation|rotationUniform|ColorHSV)\b"
    r"|\bGuid\s*\.\s*NewGuid\b"
)
# Time.timeScale and Time.fixedDeltaTime are settings, not clocks, so they are allowed.
TIME = re.compile(
    r"(?<![\w.])(?:UnityEngine\s*\.\s*)?Time\s*\.\s*(?:time|timeAsDouble|unscaledTime|unscaledTimeAsDouble"
    r"|deltaTime|unscaledDeltaTime|smoothDeltaTime|fixedTime|fixedTimeAsDouble|fixedUnscaledTime"
    r"|fixedUnscaledTimeAsDouble|realtimeSinceStartup|realtimeSinceStartupAsDouble|timeSinceLevelLoad"
    r"|timeSinceLevelLoadAsDouble|frameCount|renderedFrameCount)\b"
    r"|\bDateTime(?:Offset)?\s*\.\s*(?:Now|UtcNow|Today)\b"
    r"|\bStopwatch\b"
    r"|\bEnvironment\s*\.\s*TickCount(?:64)?\b"
    r"|\bTask\s*\.\s*Delay\b"
    r"|\bThread\s*\.\s*Sleep\b"
    r"|\bAwaitable\s*\.\s*WaitForSecondsAsync\b"
)
# Scheduling on the engine's clock: coroutines and InvokeRepeating (Invoke(name, t) is a delegate call too often to match).
COROUTINE = re.compile(r"\bStartCoroutine\s*\(|(?<![\w.])(?:\w+\s*\.\s*)?InvokeRepeating\s*\(")
DETERMINISM = (("random", RANDOM), ("time", TIME), ("coroutine", COROUTINE))
IVT = re.compile(r'InternalsVisibleTo\s*\(\s*"([^"]*)"')


_STRING_START = re.compile(r'[@$]{0,2}"')


def _skip_char(text: str, i: int) -> int:
    """End of the char literal starting at text[i] == "'"."""
    n = len(text)
    j = i + 1
    while j < n and text[j] != "'" and text[j] != "\n":
        j += 2 if text[j] == "\\" else 1
    return min(j + 1, n)


def _skip_hole(text: str, j: int) -> int:
    """End of an interpolation hole whose `{` was just consumed. Nested strings and braces are skipped."""
    n = len(text)
    depth = 1
    while j < n:
        c = text[j]
        if c == '"' or (c in "@$" and re.match(r'[@$]{1,2}"', text[j:j + 3])):
            j = _skip_string(text, j)
            continue
        if c == "'":
            j = _skip_char(text, j)
            continue
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return j + 1
        j += 1
    return n


def _skip_string(text: str, i: int) -> int:
    """End of the string literal starting at text[i] (its @ and $ prefix included).

    Inside $"..." the `{...}` holes are code, so a quote there starts a nested string
    instead of ending this one.
    """
    n = len(text)
    prefix = _STRING_START.match(text, i).group(0)
    verbatim = "@" in prefix
    interpolated = "$" in prefix
    j = i + len(prefix)
    while j < n:
        c = text[j]
        if interpolated and c == "{":
            if text[j + 1:j + 2] == "{":
                j += 2
            else:
                j = _skip_hole(text, j + 1)
            continue
        if interpolated and c == "}" and text[j + 1:j + 2] == "}":
            j += 2
            continue
        if verbatim:
            if c == '"':
                if text[j + 1:j + 2] == '"':
                    j += 2
                    continue
                return j + 1
        else:
            if c == "\\":
                j += 2
                continue
            if c == '"':
                return j + 1
            if c == "\n":
                return j
        j += 1
    return n


def strip(text: str, keep_strings: bool = False) -> str:
    """Blanks out comments, and string and char literals unless keep_strings.

    The result has the same length as the input and keeps every newline, so offsets and line
    numbers match the raw text. Interpolation holes inside $"..." are blanked with the string,
    including any string literals nested in them.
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
            j = _skip_string(text, i)
            if not keep_strings:
                blank(i, j)
            i = j
        elif c == "'":
            j = _skip_char(text, i)
            if not keep_strings:
                blank(i, j)
            i = j
        else:
            i += 1
    return "".join(out)


def line_of(text: str, offset: int) -> int:
    """1-based line number of a character offset."""
    return text.count("\n", 0, offset) + 1


_SCOPE_TOKEN = re.compile(
    r"\bnamespace\s+(?P<ns>\w+(?:\s*\.\s*\w+)*)\s*(?P<ns_end>[{;])"
    r"|\b(?:record(?:\s+(?:class|struct))?|class|struct|interface|enum)\s+(?P<type>\w+)"
    r"|(?P<brace>[{};])"
)


def scopes(stripped: str) -> list[tuple[int, tuple[str, ...]]]:
    """Where the enclosing namespace and type change in comment- and string-stripped C#.

    Returns (offset, path) pairs in order: from `offset` on, code sits in `path`, the namespace
    segments then the names of the enclosing types. Unnamed blocks (methods, lambdas) add nothing.
    Use `scope_at` to look an offset up."""
    changes = [(0, ())]
    stack: list[tuple[str, ...]] = []  # segments each open brace added
    file_ns: tuple[str, ...] = ()      # a file-scoped `namespace X;`
    pending: tuple[str, ...] | None = None

    def path() -> tuple[str, ...]:
        return file_ns + tuple(s for added in stack for s in added)

    for m in _SCOPE_TOKEN.finditer(stripped):
        if m.group("ns"):
            segments = tuple(re.split(r"\s*\.\s*", m.group("ns")))
            if m.group("ns_end") == "{":
                stack.append(segments)
            else:
                file_ns = segments
            pending = None
            changes.append((m.end(), path()))
        elif m.group("type"):
            if pending is None:  # `where T : class` after the name must not rename the type
                pending = (m.group("type"),)
        elif m.group("brace") == "{":
            stack.append(pending or ())
            pending = None
            changes.append((m.end(), path()))
        elif m.group("brace") == "}":
            if stack:
                stack.pop()
            changes.append((m.end(), path()))
        else:  # `;` ends a bodiless declaration such as `record R(int X);`
            pending = None
    return changes


def scope_at(changes: list[tuple[int, tuple[str, ...]]], offset: int) -> tuple[str, ...]:
    """The path `scopes` reports for a character offset."""
    return changes[bisect.bisect_right(changes, offset, key=lambda c: c[0]) - 1][1]


def has_marker(raw_lines: list[str], line: int, name: str, end_line: int | None = None) -> bool:
    """True if a line from `line` to `end_line` has `// name: reason` (non-empty reason),
    or the line above `line` is only that comment. `end_line` is for expressions that span lines."""
    pattern = re.compile(r"//\s*" + re.escape(name) + r":\s*\S")
    for n in range(max(line, 1), min(end_line or line, len(raw_lines)) + 1):
        if pattern.search(raw_lines[n - 1]):
            return True
    if line >= 2:
        above = raw_lines[line - 2]
        return bool(pattern.search(above)) and above.strip().startswith("//")
    return False


def scan(text: str, patterns, marker: str | None):
    """Yields (line, matched text) for each pattern hit outside comments, strings and marked lines.

    A marker on any line the match spans, or on the comment line above its first line, exempts it."""
    stripped = strip(text)
    raw_lines = text.split("\n")
    for pattern in patterns if isinstance(patterns, (list, tuple)) else (patterns,):
        for m in pattern.finditer(stripped):
            line = line_of(stripped, m.start())
            end_line = line_of(stripped, max(m.end() - 1, m.start()))
            if marker and has_marker(raw_lines, line, marker, end_line):
                continue
            yield line, re.sub(r"\s+", " ", m.group(0))
