"""C# source helpers for the code-pattern checks: comment/string stripping, markers and patterns.

These are regex checks over text, not a compiler. Known false negatives: `using static
UnityEngine.Time;`, type aliases other than `= UnityEngine.Random`, and reflection. Known false
positives: `new Random(` also matches Unity.Mathematics.Random, and a user type named `Time` with
a member named `time`. The planned Roslyn analyzer (#24) is the real answer.

`Scopes` finds the enclosing namespaces and types for R4. It only vouches for what it can see, so
these make R4 report a type that is really ours: one inherited from a base class or imported by
`using static`, one declared or imported inside #if, a `using` with a relative name, and an
`internal` type or a namespace of another assembly.

C# 11 raw string literals (triple quotes) are not handled; Unity 6 compiles C# 9.
"""
from __future__ import annotations

import bisect
import re
from typing import NamedTuple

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


_NAME = r"@?\w+(?:\s*\.\s*@?\w+)*"
_SCOPE_TOKEN = re.compile(
    r"^[ \t]*#[ \t]*(?P<directive>\w+)[^\n]*"
    rf"|\bnamespace\s+(?P<namespace>{_NAME})\s*(?P<opens>[{{;])"
    rf"|\busing\s+(?:global\s*::\s*)?(?P<using>{_NAME})\s*;"
    r"|(?P<public>\bpublic\s+(?:(?:new|static|abstract|sealed|readonly|ref|unsafe|partial)\s+)*)?"
    r"\b(?:record(?:\s+(?:class|struct))?|class|struct|interface|enum)\s+@?(?P<type>\w+)\s*(?P<generic><[^<>{;]*>)?"
    r"|(?P<brace>[{};])",
    re.M,
)
_UNKNOWN = "?"  # a scope that depends on which #if branch is compiled; never equal to a real name

Names = tuple[str, ...]


class Block(NamedTuple):
    """What one open `{` adds to the scope. A method body or lambda adds nothing."""
    names: Names = ()
    is_type: bool = False
    usings: tuple[Names, ...] = ()


class Declaration(NamedTuple):
    """A type, or one segment of a namespace."""
    name: str           # a generic type has its parameter count appended, `Foo`1`: C# never confuses it with `Foo`
    path: Names          # the namespaces and types around it
    offset: int
    is_type: bool
    is_public: bool     # `public` itself; the types around it may not be
    in_type: bool       # nested in another type
    is_certain: bool    # False inside #if: some builds don't have it


class Scopes:
    """The namespaces, types and `using` directives of comment- and string-stripped C#.

    `at(offset)` gives the scope of a position. Attributes: `declarations`, and `file_usings`, the
    namespaces imported at the top of the file. `using static` and aliases are not followed, and a
    `using` inside #if is left out."""

    def __init__(self, stripped: str):
        self.declarations: list[Declaration] = []
        self.file_usings: list[Names] = []
        self._offsets = [0]
        self._stacks: list[tuple[Block, ...]] = [()]
        stack: tuple[Block, ...] = ()
        pending: Block | None = None  # a type header whose `{` has not come yet
        branches = []                 # per open #if: [stack before it, stack after each branch, seen #else]

        for m in _SCOPE_TOKEN.finditer(stripped):
            path = _path(stack)
            certain = not branches and _UNKNOWN not in path
            in_type = any(block.is_type for block in stack)
            if m["directive"]:
                stack = self._directive(m["directive"], stack, branches)
            elif m["namespace"]:
                names = _split(m["namespace"])
                for i, name in enumerate(names):
                    self.declarations.append(Declaration(name, path + names[:i], m.start("namespace"),
                                                         False, True, in_type, certain))
                # A file-scoped `namespace X;` stays open to the end of the file.
                stack += (Block(names),)
            elif m["using"]:
                if certain and not stack:
                    self.file_usings.append(_split(m["using"]))
                elif certain:
                    top = stack[-1]
                    stack = stack[:-1] + (top._replace(usings=top.usings + (_split(m["using"]),)),)
            elif m["type"]:
                if pending is None:  # `where T : class` after the name must not rename the type
                    name = m["type"] + (f"`{m['generic'].count(',') + 1}" if m["generic"] else "")
                    self.declarations.append(Declaration(name, path, m.start("type"),
                                                         True, bool(m["public"]), in_type, certain))
                    pending = Block((name,), is_type=True)
            elif m["brace"] == "{":
                stack += (pending or Block(),)
                pending = None
            elif m["brace"] == "}":
                stack = stack[:-1]
            else:  # `;` ends a bodiless declaration such as `record R(int X);`
                pending = None
            self._offsets.append(m.end())
            self._stacks.append(stack)

    @staticmethod
    def _directive(name: str, stack: tuple[Block, ...], branches: list) -> tuple[Block, ...]:
        """The open blocks after a preprocessor line. Every branch starts from the blocks before the #if."""
        if name == "if":
            branches.append([stack, [], False])
        elif name in ("elif", "else") and branches:
            before, ends, _ = branches[-1]
            ends.append(stack)
            branches[-1][2] = name == "else"
            return before
        elif name == "endif" and branches:
            before, ends, has_else = branches.pop()
            ends.append(stack)
            if not has_else:
                ends.append(before)
            # Go on with the first branch's depth, but only trust the blocks that all branches agree on.
            same = 0
            while all(len(end) > same and end[same] == ends[0][same] for end in ends):
                same += 1
            return ends[0][:same] + (Block((_UNKNOWN,)),) * (len(ends[0]) - same)
        return stack

    def at(self, offset: int) -> tuple[Names, list[Names]]:
        """The names of the namespaces and types around an offset, and the namespaces that `using`
        directives inside those `namespace` blocks import."""
        stack = self._stacks[bisect.bisect_right(self._offsets, offset) - 1]
        return _path(stack), [using for block in stack for using in block.usings]


def _split(name: str) -> Names:
    return tuple(part.strip().lstrip("@") for part in name.split("."))


def _path(stack: tuple[Block, ...]) -> Names:
    return tuple(name for block in stack for name in block.names)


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
