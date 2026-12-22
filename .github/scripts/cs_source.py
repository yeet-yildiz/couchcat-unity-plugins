"""C# source helpers for the code-pattern checks: comment/string stripping, markers and patterns.

These are regex checks over text, not a compiler. Known false negatives: `using static
UnityEngine.Time;`, type aliases other than `= UnityEngine.Random`, reflection, and code in the
holes of an interpolated string. Known false positives: `new Random(` also matches
Unity.Mathematics.Random, and a user type named `Time` with a member named `time`. The planned
Roslyn analyzer (#24) is the real answer.

`Scopes` finds the enclosing namespaces and types for R4. It only vouches for what it can see, so
these make R4 report a name that is really ours: a field or property named `Mirror`; a type that is
inherited from a base class or imported by `using static`; a `using` with a relative name, or whose
target is found through another `using`; an `internal` type or a namespace of another assembly;
anything declared or imported inside #if; and anything after an #if whose branches leave different
blocks open, up to the end of the file.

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
_MODIFIERS = r"(?:(?:static|abstract|sealed|readonly|ref|unsafe|partial)\s+)*"
_SCOPE_TOKEN = re.compile(
    r"^[ \t]*#[ \t]*(?P<directive>\w+)[^\n]*"
    rf"|\bnamespace\s+(?P<namespace>{_NAME})"
    rf"|\busing\s+(?:global\s*::\s*)?(?P<using>{_NAME})\s*;"
    r"|\busing\s+@?(?P<alias>\w+)\s*="
    rf"|(?P<public>\bpublic\s+{_MODIFIERS})?"
    r"\b(?:record(?:\s+(?:class|struct))?|class|struct|interface|enum)\s+@?(?P<type>\w+)\s*(?P<generic><[^<>{;]*>)?"
    r"|(?P<brace>[{};])",
    re.M,
)
_DIRECTIVE = re.compile(r"^[ \t]*#[^\n]*", re.M)
_UNKNOWN = "?"  # stands for all scopes once #if branches have left different blocks open

Names = tuple[str, ...]


class Block(NamedTuple):
    """What one open `{` adds to the scope. A method body or lambda adds nothing."""
    names: Names = ()
    is_type: bool = False
    usings: tuple[Names, ...] = ()
    aliases: Names = ()


class Declaration(NamedTuple):
    """A type, or one segment of a namespace."""
    name: str           # a generic type has its parameter count appended, `Foo`1`: C# never confuses it with `Foo`
    path: Names         # the namespaces and types around it
    offset: int
    is_type: bool
    is_public: bool     # `public` itself; the types around it may not be
    in_type: bool       # nested in another type
    is_certain: bool    # False where #if decides whether, or in what scope, it exists

    @property
    def may_be_global(self) -> bool:
        return all(name == _UNKNOWN for name in self.path)


class Scope(NamedTuple):
    path: Names                  # the namespaces and types, outermost first
    usings: tuple[Names, ...]    # the namespaces imported by the `namespace` blocks around it
    aliases: Names               # the names defined by `using X = ...;`, in those blocks or at the top of the file


class Scopes:
    """The namespaces, types and `using` directives of comment- and string-stripped C#.

    `at(offset)` gives the scope of a position. Attributes: `declarations`, and `file_usings`, the
    namespaces imported at the top of the file. `using static` is not followed, and a `using` inside
    #if is left out."""

    def __init__(self, stripped: str):
        self.declarations: list[Declaration] = []
        file_block = Block()
        stack: tuple[Block, ...] = ()
        self._offsets = [0]
        self._stacks = [stack]
        pending: Block | None = None  # a namespace or type header whose `{` or `;` has not come yet
        branches = []                 # per open #if: the state before it, the state after each branch, seen #else
        is_lost = False               # an #if left different blocks open: which `}` closes what is anyone's guess

        for m in _SCOPE_TOKEN.finditer(stripped):
            path = tuple(name for block in stack for name in block.names)
            is_certain = not branches and not is_lost
            in_type = any(block.is_type for block in stack)
            header = None
            if m["namespace"]:
                header = Block(_split(m["namespace"]))
                for i, name in enumerate(header.names):
                    self.declarations.append(Declaration(name, path + header.names[:i], m.start("namespace"),
                                                         False, True, in_type, is_certain))
            elif m["type"] and pending is None:  # `where T : class` after a name is no new type
                name = m["type"] + (f"`{m['generic'].count(',') + 1}" if m["generic"] else "")
                header = Block((name,), is_type=True)
                self.declarations.append(Declaration(name, path, m.start("type"),
                                                     True, bool(m["public"]), in_type, is_certain))
            if is_lost:
                continue
            if header:
                pending = header
            elif m["directive"]:
                state = self._directive(m["directive"], (stack, pending), branches)
                is_lost = state is None
                stack, pending = state or ((Block((_UNKNOWN,)),), None)
            elif m["using"] or m["alias"]:
                if is_certain:
                    block = stack[-1] if stack else file_block
                    if m["using"]:
                        block = block._replace(usings=block.usings + (_split(m["using"]),))
                    else:
                        block = block._replace(aliases=block.aliases + (m["alias"],))
                    if stack:
                        stack = stack[:-1] + (block,)
                    else:
                        file_block = block
            elif m["brace"] == "{":
                stack += (pending or Block(),)
                pending = None
            elif m["brace"] == "}":
                stack = stack[:-1]
            elif m["brace"] == ";":
                # A file-scoped `namespace X;` stays open to the end of the file. `record R(int X);` has no body.
                if pending and not pending.is_type:
                    stack += (pending,)
                pending = None
            self._offsets.append(m.end())
            self._stacks.append(stack)
        self.file_usings = file_block.usings
        self._file_aliases = file_block.aliases

    @staticmethod
    def _directive(name: str, state: tuple, branches: list) -> tuple | None:
        """The state after a preprocessor line, or None if it depends on the branch that is compiled.
        Every branch starts from the state before the #if."""
        if name == "if":
            if state[1] and not state[1].is_type:  # `namespace A`, and a branch may go on with `.B`
                return None
            branches.append((state, []))
        elif name in ("elif", "else") and branches:
            before, ends = branches[-1]
            if name == "else":  # one of the branches is always compiled, so the state before #if is no outcome
                branches[-1] = (None, ends)
            ends.append(state)
            return before
        elif name == "endif" and branches:
            before, ends = branches.pop()
            if any(end != state for end in ends) or (before is not None and before != state):
                return None
        return state

    def at(self, offset: int) -> Scope:
        stack = self._stacks[bisect.bisect_right(self._offsets, offset) - 1]
        return Scope(tuple(name for block in stack for name in block.names),
                     tuple(using for block in stack for using in block.usings),
                     self._file_aliases + tuple(alias for block in stack for alias in block.aliases))


def blank_directives(stripped: str) -> str:
    """Replaces preprocessor lines with spaces: the text of a #region is not code."""
    return _DIRECTIVE.sub(lambda m: " " * len(m[0]), stripped)


def _split(name: str) -> Names:
    return tuple(part.strip().lstrip("@") for part in name.split("."))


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
