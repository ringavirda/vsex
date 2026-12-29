using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary>An element named by its full path, or by a bare name that one element has.</summary>
internal static class ElementAddress {
  public static ShapeElement Find(
    PositionedJson shape,
    string name,
    string file
  ) {
    var elements = ShapeElements.Of(shape);
    var found = elements
      .Where(e => (name.Contains('/') ? e.Path : e.Name) == name)
      .ToList();
    if (found.Count == 1)
      return found[0];
    if (found.Count == 0)
      throw new CliUsageException($"{file}: no element {name}");
    string paths = string.Join(", ", found.Select(e => e.Path).Distinct());
    throw new CliUsageException(
      found.Select(e => e.Path).Distinct().Count() < found.Count
        ? $"{file}: {name}: two siblings of one name, use asset set with the pointer "
          + string.Join(", ", found.Select(e => e.Pointer))
        : $"{file}: {name}: names {paths}"
    );
  }
}
