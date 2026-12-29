using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Assets;

/// <summary>What <see cref="ValueEdit"/> does at a pointer.</summary>
public enum ValueAction {
  /// <summary>Replace the value.</summary>
  Set,

  /// <summary>Add an item before the index, or at the end for <c>-</c>; or a new member of an
  /// object.</summary>
  Insert,

  /// <summary>Take the item or member out.</summary>
  Remove,
}

/// <summary>A changed document and the texts before and after, as the file has them.</summary>
/// <param name="Document">The new document.</param>
/// <param name="Old">The value's text before, null for an inserted one.</param>
/// <param name="New">The value's text after, null for a removed one.</param>
public sealed record ValueChange(
  PositionedJson Document,
  string? Old,
  string? New
);

/// <summary>One change to a value of a JSON file, addressed by RFC 6901 pointer.</summary>
public static class ValueEdit {
  /// <summary>Applies <paramref name="action"/> at <paramref name="pointer"/>.</summary>
  /// <param name="doc">The document.</param>
  /// <param name="pointer">The pointer; for <see cref="ValueAction.Insert"/> its last token is
  /// the new index or key.</param>
  /// <param name="action">What to do.</param>
  /// <param name="value">The new value; unused by <see cref="ValueAction.Remove"/>.</param>
  /// <exception cref="KeyNotFoundException">The pointer, or for an insert its parent, names
  /// nothing.</exception>
  /// <exception cref="ArgumentException">The inserted key is already there.</exception>
  public static ValueChange Apply(
    PositionedJson doc,
    string pointer,
    ValueAction action,
    JToken? value = null
  ) {
    KeyNotFoundException Nothing() => new($"No value at '{pointer}'");
    if (action != ValueAction.Insert) {
      var target = doc.Find(pointer) ?? throw Nothing();
      string old = Text(doc, target);
      if (action == ValueAction.Set) {
        var set = JsonEdit.SetValue(doc, pointer, value!);
        return new(set, old, Text(set, set.Find(pointer)!));
      }
      int cut = pointer.LastIndexOf('/');
      if (cut < 0)
        throw Nothing();
      var removed =
        doc.Find(pointer[..cut])!.Kind == JsonKind.Array
          ? JsonEdit.RemoveItem(doc, pointer)
          : JsonEdit.RemoveMember(doc, pointer);
      return new(removed, old, null);
    }

    int slash = pointer.LastIndexOf('/');
    if (slash < 0)
      throw Nothing();
    string parent = pointer[..slash];
    string last = pointer[(slash + 1)..].Replace("~1", "/").Replace("~0", "~");
    var box = doc.Find(parent) ?? throw Nothing();
    PositionedJson added;
    string at = pointer;
    if (box.Kind == JsonKind.Array) {
      int index =
        last == "-" ? box.Items.Count
        : int.TryParse(last, out int n) && n >= 0 && n <= box.Items.Count ? n
        : throw Nothing();
      added = JsonEdit.InsertItem(doc, parent, index, value!);
      at = parent + "/" + index;
    } else if (box.Kind == JsonKind.Object) {
      added = JsonEdit.InsertMember(doc, parent, last, value!);
    } else {
      throw Nothing();
    }
    return new(added, null, Text(added, added.Find(at)!));
  }

  /// <summary>The names a document of <paramref name="kind"/> gives that other files or code may
  /// use: codes, job ids and aliases, element names and paths, control ids and region
  /// names.</summary>
  public static IReadOnlySet<string> Names(AssetKind kind, PositionedJson doc) {
    PositionedValue root = doc.Root;
    IEnumerable<string?> names = kind switch {
      AssetKind.BlockType
      or AssetKind.ItemType
      or AssetKind.CompactDefinition => [root.Get("code")?.Text],
      AssetKind.Job => new[] { root.Get("id") }
        .Concat(root.Get("aliases")?.Items ?? [])
        .Select(v => v?.Text),
      AssetKind.Shape => ShapeElements
        .Of(doc)
        .SelectMany(e => new[] { e.Name, e.Path }),
      AssetKind.Layout => (root.Get("controls")?.Items ?? []).Select(c =>
        c.Get("id")?.Text
      ),
      AssetKind.Surface => (root.Get("regions")?.Items ?? []).Select(r =>
        r.Get("name")?.Text
      ),
      _ => [],
    };
    return names.OfType<string>().ToHashSet();
  }

  private static string Text(PositionedJson doc, PositionedValue value) =>
    doc.Text[value.Start..value.End];
}
