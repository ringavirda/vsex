"""Lenient reader for the game's JSON5-ish files: bare object keys, `//` line comments, trailing
commas before `}` or `]`, single-quoted strings. Vanilla blocktypes are written this way and fail
plain `json.load`; shape files (read by `shape.py` with plain `json.load`) do not need it.
"""
from __future__ import annotations

import json
import re
from pathlib import Path

_STRING_RE = re.compile(r'"(?:\\.|[^"\\])*"')


def _convert_single_quotes(text: str) -> str:
    """JSON5 allows single-quoted strings; rewrites each to an equivalent double-quoted one
    (unescaping `\\'`, escaping any literal `"`) before anything else runs, so every later step
    only ever has to reason about double quotes."""
    out = []
    i, n = 0, len(text)
    while i < n:
        ch = text[i]
        if ch == '"':
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"':
                    j += 1
                    break
                j += 1
            out.append(text[i:j])
            i = j
        elif ch == "'":
            j = i + 1
            body = []
            while j < n and text[j] != "'":
                if text[j] == "\\" and j + 1 < n and text[j + 1] == "'":
                    body.append("'")
                    j += 2
                    continue
                if text[j] == '"':
                    body.append('\\"')
                    j += 1
                    continue
                body.append(text[j])
                j += 1
            j += 1  # the closing quote
            out.append('"' + "".join(body) + '"')
            i = j
        else:
            out.append(ch)
            i += 1
    return "".join(out)


def _mask_strings(text: str) -> str:
    """`text` with every double-quoted string's interior replaced by 'x': same length and quote
    positions, so a span found in the mask can be sliced straight out of the original."""
    return _STRING_RE.sub(lambda m: '"' + "x" * (len(m.group(0)) - 2) + '"', text)


def _strip_comments(text: str) -> str:
    """Drops `//` line comments and `/* ... */` block comments (vanilla uses both, sometimes to
    comment out a list entry mid-array)."""
    masked = _mask_strings(text)
    out = []
    i, n = 0, len(text)
    while i < n:
        if masked[i] == "/" and i + 1 < n and masked[i + 1] == "/":
            j = text.find("\n", i)
            i = n if j == -1 else j
            continue
        if masked[i] == "/" and i + 1 < n and masked[i + 1] == "*":
            j = text.find("*/", i + 2)
            i = n if j == -1 else j + 2
            continue
        out.append(text[i])
        i += 1
    return "".join(out)


_KEY_RE = re.compile(r'([{,]\s*)([A-Za-z_$][A-Za-z0-9_$]*)(\s*:)')


def _quote_bare_keys(text: str) -> str:
    masked = _mask_strings(text)
    out = []
    last = 0
    for m in _KEY_RE.finditer(masked):
        out.append(text[last:m.start()])
        out.append(text[m.start(1):m.end(1)])
        out.append('"' + text[m.start(2):m.end(2)] + '"')
        out.append(text[m.start(3):m.end(3)])
        last = m.end()
    out.append(text[last:])
    return "".join(out)


_TRAILING_COMMA_RE = re.compile(r",(\s*)([}\]])")


def _strip_trailing_commas(text: str) -> str:
    masked = _mask_strings(text)
    out = []
    last = 0
    for m in _TRAILING_COMMA_RE.finditer(masked):
        out.append(text[last:m.start()])
        out.append(text[m.start(1):m.end(1)])
        out.append(text[m.start(2):m.end(2)])
        last = m.end()
    out.append(text[last:])
    return "".join(out)


_LEADING_DOT_RE = re.compile(r"([:,\[]\s*-?)\.(\d)")


def _fix_leading_dot_numbers(text: str) -> str:
    """JSON5 allows a number with no digit before its decimal point (`.25`); the standard library
    does not, so a leading dot straight after `:`, `,` or `[` gets its zero back."""
    masked = _mask_strings(text)
    out = []
    last = 0
    for m in _LEADING_DOT_RE.finditer(masked):
        out.append(text[last:m.start()])
        out.append(text[m.start(1):m.end(1)])
        out.append("0.")
        out.append(text[m.start(2):m.end(2)])
        last = m.end()
    out.append(text[last:])
    return "".join(out)


def read_json5(path) -> dict:
    """Reads a JSON5-ish file: converts single-quoted strings, strips `//` and `/* */` comments,
    quotes bare object keys, drops a trailing comma before `}` or `]`, restores the zero of a
    leading-dot number, then parses with the standard library. Raises `json.JSONDecodeError` on
    anything else malformed."""
    text = Path(path).read_text(encoding="utf-8")
    # Comments come off first: a comment's own prose apostrophes ("There's no real reason...")
    # would otherwise be mistaken for the start of a JSON5 single-quoted string.
    text = _strip_comments(text)
    text = _convert_single_quotes(text)
    text = _quote_bare_keys(text)
    text = _strip_trailing_commas(text)
    text = _fix_leading_dot_numbers(text)
    return json.loads(text)
