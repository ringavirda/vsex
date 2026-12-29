using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>The metal of the shapes a mold's stations name, typed as a filling's record types it.</summary>
internal static class FillingBoxes {
  /// <summary>A copy of <paramref name="mold"/> whose every station has its shape's boxes as <c>cavity</c>, a list of boxes per piece, and as <c>feeds</c>. A station whose shape has a right twin gets the twin's in <c>right</c>, beside the numbers that stand there.</summary>
  /// <param name="mold">The type's mold spec, left as it is.</param>
  public static JToken Of(JToken mold) {
    JToken typed = mold.DeepClone();
    foreach (JObject station in typed["stations"]!.Cast<JObject>()) {
      string shape = (string)station["shape"]!;
      Type(station, Read(shape, out string? error), error ?? $"{shape}: none");
      if (Read(FillingShapes.RightOf(shape), out error) is { } twin) {
        if (station["right"] is not JObject right)
          station["right"] = right = [];
        Type(right, twin, "");
      } else if (error != null)
        throw new InvalidDataException(error);
    }
    return typed;
  }

  private static FillingShape? Read(string shape, out string? error) =>
    FillingShapes.For(shape, out error);

  private static void Type(JObject entry, FillingShape? drawn, string missing) {
    if (drawn == null)
      throw new InvalidDataException(missing);
    entry["cavity"] = new JArray(drawn.Pieces.Select(Boxes));
    entry["feeds"] = new JArray(
      drawn.Feeds.Select(f => new JObject {
        ["kind"] = f.Kind.ToString().ToLowerInvariant(),
        ["into"] = f.Into,
        ["boxes"] = Boxes(f.Boxes),
      })
    );
  }

  private static JArray Boxes(IEnumerable<Cuboidf> boxes) =>
    new(boxes.Select(b => new JArray(b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2)));
}
