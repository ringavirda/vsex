using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Assets;

/// <summary>
/// Changes to a <see cref="PositionedJson"/> that leave every character outside the change as it
/// was. A new member or item takes the indent of the one before it, copied as text, and that one's
/// form, on its own line or inline; a removed one takes its own comma and its own line. Every
/// method returns a new document and takes pointers as RFC 6901 writes them.
/// </summary>
/// <remarks>
/// The <c>write</c> argument of a method, when given, replaces the built-in rendering of the value:
/// it takes the value and the indent text of the line it starts on. The built-in rendering writes a
/// container over several lines when the value beside it spans several, and an integral number
/// with <c>.0</c> when the values beside it have decimal points.
/// </remarks>
public static class JsonEdit {
  /// <summary>The pointer of member <paramref name="key"/> of the object at
  /// <paramref name="parent"/>.</summary>
  public static string Pointer(string parent, string key) =>
    parent + "/" + key.Replace("~", "~0").Replace("/", "~1");

  /// <summary>Replaces the value at <paramref name="pointer"/>.</summary>
  /// <exception cref="KeyNotFoundException">The pointer resolves to nothing.</exception>
  public static PositionedJson SetValue(
    PositionedJson doc,
    string pointer,
    JToken value,
    Func<JToken, string, string>? write = null
  ) {
    PositionedValue target = At(doc, pointer);
    bool decimals = Decimal(target);
    if (pointer.Length > 0) {
      PositionedValue parent = At(doc, Split(pointer).Parent);
      if (parent.Kind == JsonKind.Array)
        decimals |= parent.Items.Any(Decimal);
    }
    string pad = LineIndent(doc.Text, target.Start);
    string text =
      write?.Invoke(value, pad)
      ?? Write(doc.Text, value, pad, Spans(doc.Text, target), decimals);
    return Splice(doc, target.Start, target.End, text);
  }

  /// <summary>Adds a member to the object at <paramref name="pointer"/>: after the member
  /// <paramref name="afterKey"/>, or last when it is null.</summary>
  /// <exception cref="KeyNotFoundException">The pointer is not an object, or has no member
  /// <paramref name="afterKey"/>.</exception>
  /// <exception cref="ArgumentException">The object already has <paramref name="key"/>.</exception>
  public static PositionedJson InsertMember(
    PositionedJson doc,
    string pointer,
    string key,
    JToken value,
    string? afterKey = null,
    Func<JToken, string, string>? write = null
  ) {
    PositionedValue box = At(doc, pointer, JsonKind.Object);
    if (box.Get(key) != null)
      throw new ArgumentException($"'{key}' is already a member", nameof(key));
    int index =
      afterKey == null ? box.Members.Count : IndexOf(box, afterKey) + 1;
    return Insert(
      doc,
      box,
      index,
      (pad, beside) =>
        Quote(key)
        + ": "
        + (
          write?.Invoke(value, pad)
          ?? Write(
            doc.Text,
            value,
            pad,
            beside != null && Spans(doc.Text, beside),
            beside != null && value is JContainer && Decimal(beside)
          )
        )
    );
  }

  /// <summary>Adds <paramref name="value"/> to the array at <paramref name="pointer"/> so that it
  /// is item <paramref name="index"/>; the item count appends.</summary>
  /// <exception cref="KeyNotFoundException">The pointer is not an array.</exception>
  /// <exception cref="ArgumentOutOfRangeException">The index is below 0 or past the item
  /// count.</exception>
  public static PositionedJson InsertItem(
    PositionedJson doc,
    string pointer,
    int index,
    JToken value,
    Func<JToken, string, string>? write = null
  ) {
    PositionedValue box = At(doc, pointer, JsonKind.Array);
    ArgumentOutOfRangeException.ThrowIfNegative(index);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(index, box.Items.Count);
    bool decimals = box.Items.Any(Decimal);
    return Insert(
      doc,
      box,
      index,
      (pad, beside) =>
        write?.Invoke(value, pad)
        ?? Write(
          doc.Text,
          value,
          pad,
          beside != null && Spans(doc.Text, beside),
          decimals
        )
    );
  }

  /// <summary>Removes the member at <paramref name="pointer"/>; when the key repeats, the last
  /// one.</summary>
  /// <exception cref="KeyNotFoundException">There is no such member.</exception>
  public static PositionedJson RemoveMember(PositionedJson doc, string pointer) {
    var (parent, key) = Split(pointer);
    PositionedValue box = At(doc, parent, JsonKind.Object);
    return Remove(doc, box, IndexOf(box, key));
  }

  /// <summary>Removes item <paramref name="pointer"/> of an array.</summary>
  /// <exception cref="KeyNotFoundException">There is no such item.</exception>
  public static PositionedJson RemoveItem(PositionedJson doc, string pointer) {
    var (parent, token) = Split(pointer);
    PositionedValue box = At(doc, parent, JsonKind.Array);
    return
      int.TryParse(
        token,
        NumberStyles.None,
        CultureInfo.InvariantCulture,
        out int index
      )
      && index < box.Items.Count
      ? Remove(doc, box, index)
      : throw new KeyNotFoundException($"No value at '{pointer}'");
  }

  /// <summary>Gives the member at <paramref name="pointer"/> the key <paramref name="key"/>,
  /// where it stands.</summary>
  /// <exception cref="KeyNotFoundException">There is no such member.</exception>
  /// <exception cref="ArgumentException">The object already has <paramref name="key"/>.</exception>
  public static PositionedJson RenameKey(
    PositionedJson doc,
    string pointer,
    string key
  ) {
    var (parent, old) = Split(pointer);
    PositionedValue box = At(doc, parent, JsonKind.Object);
    JsonMember member = box.Members[IndexOf(box, old)];
    if (box.Get(key) != null)
      throw new ArgumentException($"'{key}' is already a member", nameof(key));
    return Splice(doc, member.KeyStart, member.KeyEnd, Quote(key));
  }

  private static PositionedJson Insert(
    PositionedJson doc,
    PositionedValue box,
    int index,
    Func<string, PositionedValue?, string> entry
  ) {
    string text = doc.Text;
    string eol = text.Contains("\r\n") ? "\r\n" : "\n";
    var entries = Entries(box);
    if (entries.Count == 0) {
      int open = box.Start + 1,
        close = box.End - 1;
      if (text.AsSpan(open, close - open).IndexOf('\n') < 0)
        return Splice(
          doc,
          open,
          open,
          entry(LineIndent(text, box.Start), null)
        );
      string deeper = LineIndent(text, box.Start) + Unit(text);
      int end = LineEnd(text, open);
      int to = end < 0 ? open : end;
      return Splice(doc, to, to, eol + deeper + entry(deeper, null));
    }

    var (start, value) = entries[Math.Max(index - 1, 0)];
    bool lines = OwnLine(text, start);
    string pad = LineIndent(text, start);
    string added = entry(pad, value);
    if (index == 0) {
      int first = lines ? LineEnd(text, box.Start + 1) : -1;
      return first < 0
        ? Splice(doc, start, start, added + ", ")
        : Splice(doc, first, first, eol + pad + added + ",");
    }
    int after = value.End;
    int comma = CommaAfter(text, after);
    int at = lines ? LineEnd(text, comma < 0 ? after : comma + 1) : -1;
    if (at < 0)
      return comma < 0
        ? Splice(doc, after, after, ", " + added)
        : Splice(doc, comma + 1, comma + 1, " " + added + ",");
    return comma < 0
      ? Splice(doc, after, at, "," + text[after..at] + eol + pad + added)
      : Splice(doc, at, at, eol + pad + added + ",");
  }

  private static PositionedJson Remove(
    PositionedJson doc,
    PositionedValue box,
    int index
  ) {
    string text = doc.Text;
    var entries = Entries(box);
    var (start, value) = entries[index];
    bool last = index == entries.Count - 1;
    int comma = CommaAfter(text, value.End);
    int tail = comma < 0 ? value.End : comma + 1;
    int end = LineEnd(text, tail);
    if (OwnLine(text, start) && end >= 0) {
      int from = LineStart(text, start);
      int to = end;
      if (to < text.Length && text[to] == '\r')
        to++;
      if (to < text.Length && text[to] == '\n')
        to++;
      PositionedJson cut = Splice(doc, from, to, "");
      if (!last || comma >= 0 || index == 0)
        return cut;
      int before = CommaAfter(text, entries[index - 1].Value.End);
      return Splice(cut, before, before + 1, "");
    }
    if (!last) {
      if (index > 0 && end >= 0) {
        int previous = CommaAfter(text, entries[index - 1].Value.End);
        return Splice(doc, previous + 1, tail, "");
      }
      return Splice(doc, start, entries[index + 1].Start, "");
    }
    if (index > 0)
      return Splice(doc, entries[index - 1].Value.End, value.End, "");
    bool bare =
      text.AsSpan(box.Start + 1, start - box.Start - 1).IsWhiteSpace()
      && text.AsSpan(tail, box.End - 1 - tail).IsWhiteSpace()
      && text.AsSpan(box.Start, box.End - box.Start).IndexOf('\n') < 0;
    return bare
      ? Splice(doc, box.Start + 1, box.End - 1, "")
      : Splice(doc, start, tail, "");
  }

  private static List<(int Start, PositionedValue Value)> Entries(
    PositionedValue box
  ) =>
    box.Kind == JsonKind.Object
      ? [.. box.Members.Select(m => (m.KeyStart, m.Value))]
      : [.. box.Items.Select(i => (i.Start, i))];

  private static PositionedJson Splice(
    PositionedJson doc,
    int start,
    int end,
    string text
  ) =>
    PositionedJson.Parse(
      string.Concat(doc.Text.AsSpan(0, start), text, doc.Text.AsSpan(end))
    );

  private static PositionedValue At(PositionedJson doc, string pointer) =>
    doc.Find(pointer)
    ?? throw new KeyNotFoundException($"No value at '{pointer}'");

  private static PositionedValue At(
    PositionedJson doc,
    string pointer,
    JsonKind kind
  ) {
    PositionedValue value = At(doc, pointer);
    return value.Kind == kind
      ? value
      : throw new KeyNotFoundException($"No {kind} at '{pointer}'");
  }

  private static int IndexOf(PositionedValue box, string key) {
    for (int i = box.Members.Count - 1; i >= 0; i--)
      if (box.Members[i].Key == key)
        return i;
    throw new KeyNotFoundException($"No member '{key}'");
  }

  private static (string Parent, string Token) Split(string pointer) {
    int slash = pointer.LastIndexOf('/');
    if (slash < 0)
      throw new KeyNotFoundException($"No value at '{pointer}'");
    return (
      pointer[..slash],
      pointer[(slash + 1)..].Replace("~1", "/").Replace("~0", "~")
    );
  }

  private static int LineStart(string text, int at) =>
    at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;

  internal static string LineIndent(string text, int at) {
    int line = LineStart(text, at);
    int end = line;
    while (end < text.Length && text[end] is ' ' or '\t')
      end++;
    return text[line..end];
  }

  private static bool OwnLine(string text, int at) =>
    LineStart(text, at) + LineIndent(text, at).Length == at;

  // The offset of the line break (or the end) after `at` when only blanks and comments stand
  // between them, else -1.
  private static int LineEnd(string text, int at) {
    while (at < text.Length) {
      if (text[at] is '\r' or '\n')
        return at;
      if (text[at] is ' ' or '\t') {
        at++;
      } else if (Starts(text, at, "//")) {
        while (at < text.Length && text[at] is not ('\r' or '\n'))
          at++;
      } else if (Starts(text, at, "/*")) {
        int close = text.IndexOf("*/", at + 2, StringComparison.Ordinal);
        if (close < 0 || text.AsSpan(at, close - at).IndexOf('\n') >= 0)
          return -1;
        at = close + 2;
      } else {
        return -1;
      }
    }
    return at;
  }

  // The offset of the comma that follows `at` past blanks and comments, else -1.
  private static int CommaAfter(string text, int at) {
    while (at < text.Length) {
      if (char.IsWhiteSpace(text[at])) {
        at++;
      } else if (Starts(text, at, "//")) {
        while (at < text.Length && text[at] != '\n')
          at++;
      } else if (Starts(text, at, "/*")) {
        at = text.IndexOf("*/", at + 2, StringComparison.Ordinal) + 2;
      } else {
        return text[at] == ',' ? at : -1;
      }
    }
    return -1;
  }

  private static bool Starts(string text, int at, string what) =>
    string.CompareOrdinal(text, at, what, 0, what.Length) == 0;

  internal static string Unit(string text) {
    foreach (string line in text.Split('\n')) {
      int n = 0;
      while (n < line.Length && line[n] is ' ' or '\t')
        n++;
      if (n > 0 && n < line.Length && line[n] != '\r')
        return line[..n];
    }
    return "  ";
  }

  private static bool Spans(string text, PositionedValue value) =>
    text.AsSpan(value.Start, value.End - value.Start).IndexOf('\n') >= 0;

  private static bool Decimal(PositionedValue value) =>
    value.Kind == JsonKind.Number && value.Text!.Contains('.')
    || value.Items.Any(Decimal)
    || value.Members.Any(m => Decimal(m.Value));

  private static string Quote(string s) =>
    Newtonsoft.Json.JsonConvert.ToString(s);

  private static string Write(
    string text,
    JToken value,
    string pad,
    bool lines,
    bool decimals
  ) {
    string eol = text.Contains("\r\n") ? "\r\n" : "\n";
    string unit = Unit(text);
    return Render(value, pad);

    string Render(JToken t, string indent) {
      if (t is JValue { Type: JTokenType.Integer or JTokenType.Float } number) {
        double d = (double)number;
        string s = d.ToString("R", CultureInfo.InvariantCulture);
        return decimals && d == Math.Round(d) && !s.Contains('E')
          ? s + ".0"
          : s;
      }
      if (t is not (JObject or JArray))
        return t.ToString(Newtonsoft.Json.Formatting.None);
      bool isObject = t is JObject;
      string inner = indent + unit;
      List<string> parts = isObject
        ?
        [
          .. ((JObject)t)
            .Properties()
            .Select(p => Quote(p.Name) + ": " + Render(p.Value, inner)),
        ]
        : [.. ((JArray)t).Select(v => Render(v, inner))];
      string open = isObject ? "{" : "[",
        close = isObject ? "}" : "]";
      return lines && parts.Count > 0
        ? open
          + eol
          + inner
          + string.Join("," + eol + inner, parts)
          + eol
          + indent
          + close
        : open + string.Join(", ", parts) + close;
    }
  }
}
