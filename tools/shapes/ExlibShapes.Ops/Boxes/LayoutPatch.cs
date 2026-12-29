using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Assets;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>Carries a changed JSON value into a file's text: only the values that differ are replaced, so the order of
/// the file, its comments and the form of every number it keeps stay as they are.</summary>
public static class LayoutPatch {
  private const int Width = 80;

  /// <summary>The text with <paramref name="updated"/> put in for what it holds.</summary>
  /// <remarks>An object that lost a key, and an array that is shorter, is replaced whole, written as the layout
  /// files are: two spaces, a value on one line while it fits in 80 columns. An array that grew takes the new items
  /// after the last one, and an object that gained keys takes them after its last member; a number that is equal as a
  /// number is left as written.</remarks>
  /// <param name="current">The file as read.</param>
  /// <param name="updated">What the file's value should be.</param>
  public static string Apply(PositionedJson current, JToken updated) {
    PositionedJson doc = current;
    Walk(ref doc, "", updated);
    return doc.Text;
  }

  private static void Walk(ref PositionedJson doc, string pointer, JToken now) {
    PositionedValue was = doc.Find(pointer)!;
    if (was.Kind == JsonKind.Object && now is JObject o) {
      HashSet<string> had = [.. was.Members.Select(m => m.Key)];
      if (
        was.Members.Count == 0
        || had.Count != was.Members.Count
        || !had.IsSubsetOf(o.Properties().Select(p => p.Name))
      ) {
        Replace(ref doc, was, now);
        return;
      }
      foreach (JsonMember m in was.Members)
        Walk(ref doc, JsonEdit.Pointer(pointer, m.Key), o[m.Key]!);
      foreach (JProperty p in o.Properties().Where(p => !had.Contains(p.Name)))
        doc = JsonEdit.InsertMember(
          doc,
          pointer,
          p.Name,
          p.Value,
          write: Format
        );
    } else if (was.Kind == JsonKind.Array && now is JArray a) {
      int count = was.Items.Count;
      if (a.Count < count || count == 0 && a.Count > 0) {
        Replace(ref doc, was, now);
        return;
      }
      for (int i = 0; i < count; i++)
        Walk(ref doc, pointer + "/" + i, a[i]);
      for (int i = count; i < a.Count; i++)
        doc = JsonEdit.InsertItem(doc, pointer, i, a[i], Format);
    } else if (!Same(was, now))
      Replace(ref doc, was, now);
  }

  private static bool Same(PositionedValue was, JToken now) =>
    (was.Kind, now.Type) switch {
      (JsonKind.Number, JTokenType.Integer or JTokenType.Float) => double.Parse(
        was.Text!,
        CultureInfo.InvariantCulture
      ) == (double)now,
      (JsonKind.String, JTokenType.String) => was.Text == (string?)now,
      (JsonKind.Bool, JTokenType.Boolean) => was.Text
        == ((bool)now ? "true" : "false"),
      (JsonKind.Null, JTokenType.Null) => true,
      _ => false,
    };

  private static void Replace(
    ref PositionedJson doc,
    PositionedValue was,
    JToken now
  ) {
    string text = doc.Text;
    int line = text.LastIndexOf('\n', Math.Max(was.Start - 1, 0)) + 1;
    int end = line;
    while (end < text.Length && text[end] is ' ' or '\t')
      end++;
    doc = PositionedJson.Parse(
      string.Concat(
        text.AsSpan(0, was.Start),
        Format(now, text[line..end]),
        text.AsSpan(was.End)
      )
    );
  }

  private static string Flat(JToken t) =>
    t switch {
      JObject o => "{"
        + string.Join(
          ", ",
          o.Properties().Select(p => Quote(p.Name) + ": " + Flat(p.Value))
        )
        + "}",
      JArray a => "[" + string.Join(", ", a.Select(Flat)) + "]",
      JValue { Type: JTokenType.Integer or JTokenType.Float } v => Number(
        (double)v
      ),
      _ => t.ToString(Newtonsoft.Json.Formatting.None),
    };

  private static string Quote(string s) =>
    Newtonsoft.Json.JsonConvert.ToString(s);

  private static string Number(double v) =>
    v == Math.Round(v)
      ? ((long)v).ToString(CultureInfo.InvariantCulture)
      : v.ToString("R", CultureInfo.InvariantCulture);

  internal static string Format(JToken t, string pad) {
    string flat = Flat(t);
    if (
      pad.Length + flat.Length <= Width
      || t is not (JObject or JArray)
      || !t.HasValues
    )
      return flat;
    string inner = pad + "  ";
    return t is JObject o
      ? "{\n"
        + string.Join(
          ",\n",
          o.Properties()
            .Select(p => inner + Quote(p.Name) + ": " + Format(p.Value, inner))
        )
        + "\n"
        + pad
        + "}"
      : "[\n"
        + string.Join(",\n", ((JArray)t).Select(v => inner + Format(v, inner)))
        + "\n"
        + pad
        + "]";
  }
}
