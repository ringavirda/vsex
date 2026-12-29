using System.Collections.Generic;

namespace ExpandedLib.Assets;

/// <summary>One named element of a shape.</summary>
/// <param name="Path">The names from the root down, joined by <c>/</c>.</param>
/// <param name="Name">The element's own name.</param>
/// <param name="Pointer">JSON pointer to the element.</param>
/// <param name="Value">The element's value.</param>
public sealed record ShapeElement(
  string Path,
  string Name,
  string Pointer,
  PositionedValue Value
);

/// <summary>The elements of a shape document.</summary>
public static class ShapeElements {
  /// <summary>Every named element, nested ones included, in file order. An unnamed element is left
  /// out and adds nothing to its children's paths.</summary>
  public static IReadOnlyList<ShapeElement> Of(PositionedJson shape) {
    var found = new List<ShapeElement>();
    Collect(shape.Root.Get("elements"), "/elements", "", found);
    return found;
  }

  private static void Collect(
    PositionedValue? list,
    string pointer,
    string parent,
    List<ShapeElement> found
  ) {
    if (list is not { Kind: JsonKind.Array })
      return;
    for (int i = 0; i < list.Items.Count; i++) {
      PositionedValue element = list.Items[i];
      string at = pointer + "/" + i;
      string path = parent;
      if (element.Get("name")?.Text is { } name) {
        path = parent.Length == 0 ? name : parent + "/" + name;
        found.Add(new(path, name, at, element));
      }
      Collect(element.Get("children"), at + "/children", path, found);
    }
  }
}
