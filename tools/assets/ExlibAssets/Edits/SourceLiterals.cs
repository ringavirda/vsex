using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ExpandedLib.Assets;

/// <summary>A quoted literal of a C# file, or the stretch of an interpolated one between its
/// holes.</summary>
/// <param name="File">The file's full path.</param>
/// <param name="Line">The 1-based line the literal starts on.</param>
/// <param name="Value">The text between the quotes, escapes resolved.</param>
/// <param name="Source">That line, trimmed.</param>
public sealed record SourceLiteral(
  string File,
  int Line,
  string Value,
  string Source
);

/// <summary>The quoted literals of a mod's C#. Comments, char literals and
/// preprocessor lines hold none.</summary>
public static class SourceLiterals {
  /// <summary>Every literal under the <c>src/</c> and <c>tests/</c> folders of
  /// <paramref name="modFolder"/>, build output left out, in path and line order.</summary>
  public static IEnumerable<SourceLiteral> Read(string modFolder) =>
    new[] { "src", "tests" }
      .Select(f => Path.Combine(modFolder, f))
      .Where(Directory.Exists)
      .SelectMany(f =>
        Directory
          .EnumerateFiles(f, "*.cs", SearchOption.AllDirectories)
          .Where(p =>
            !Path.GetRelativePath(f, p)
              .Split(Path.DirectorySeparatorChar)
              .Any(part => part is "bin" or "obj")
          )
          .Order(StringComparer.Ordinal)
      )
      .SelectMany(p => In(p, File.ReadAllText(p)));

  /// <summary>The literals of the C# text <paramref name="code"/> of the file
  /// <paramref name="file"/>.</summary>
  public static IReadOnlyList<SourceLiteral> In(string file, string code) {
    var found = new List<SourceLiteral>();
    string[] lines = code.Split('\n');
    int line = 1,
      counted = 0,
      i = 0;

    int LineOf(int at) {
      for (; counted < at; counted++)
        if (code[counted] == '\n')
          line++;
      return line;
    }

    void Add(int at, StringBuilder value) {
      int n = LineOf(at);
      found.Add(new(file, n, value.ToString(), lines[n - 1].Trim()));
    }

    while (i < code.Length) {
      char c = code[i];
      char next = i + 1 < code.Length ? code[i + 1] : '\0';
      if (c == '/' && next == '/' || c == '#' && Directive(i)) {
        while (i < code.Length && code[i] != '\n')
          i++;
      } else if (c == '/' && next == '*') {
        int close = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
        i = close < 0 ? code.Length : close + 2;
      } else if (c == '\'') {
        for (i++; i < code.Length && code[i] != '\''; i++)
          if (code[i] == '\\')
            i++;
        i++;
      } else if (c == '"') {
        Literal();
      } else {
        i++;
      }
    }
    return found;

    bool Directive(int at) {
      while (--at >= 0 && code[at] is ' ' or '\t') { }
      return at < 0 || code[at] == '\n';
    }

    void Literal() {
      int start = i;
      bool verbatim = false,
        interpolated = false;
      for (int b = i - 1; b >= 0 && code[b] is '@' or '$'; b--) {
        verbatim |= code[b] == '@';
        interpolated |= code[b] == '$';
      }
      int quotes = 0;
      while (i < code.Length && code[i] == '"') {
        quotes++;
        i++;
      }
      var value = new StringBuilder();
      if (quotes >= 3) {
        int close = code.IndexOf(
          new string('"', quotes),
          i,
          StringComparison.Ordinal
        );
        close = close < 0 ? code.Length : close;
        value.Append(code, i, close - i);
        i = Math.Min(close + quotes, code.Length);
        Add(start, value);
        return;
      }
      i = start + 1;
      while (i < code.Length) {
        char c = code[i];
        if (c == '"') {
          if (verbatim && i + 1 < code.Length && code[i + 1] == '"') {
            value.Append('"');
            i += 2;
            continue;
          }
          i++;
          break;
        }
        if (c == '\\' && !verbatim && i + 1 < code.Length) {
          value.Append(
            code[i + 1] switch {
              'n' => '\n',
              't' => '\t',
              'r' => '\r',
              char other => other,
            }
          );
          i += 2;
        } else if (interpolated && c is '{' or '}') {
          if (i + 1 < code.Length && code[i + 1] == c) {
            value.Append(c);
            i += 2;
          } else {
            if (c == '{') {
              Add(start, value);
              value.Clear();
              Hole();
              start = i;
            } else {
              i++;
            }
          }
        } else {
          value.Append(c);
          i++;
        }
      }
      Add(start, value);
    }

    void Hole() {
      int depth = 0;
      while (i < code.Length) {
        if (code[i] == '"') {
          Literal();
          continue;
        }
        if (code[i] == '{') {
          depth++;
        } else if (code[i] == '}' && --depth == 0) {
          i++;
          return;
        }
        i++;
      }
    }
  }
}
