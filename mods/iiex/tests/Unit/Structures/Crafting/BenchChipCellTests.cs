using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The chip heaps lie on the top clear of the places, the product's cell and the vice's parts.</summary>
public class BenchChipCellTests {
  private readonly record struct Rect(float X0, float Z0, float X1, float Z1);

  private static Rect Of(BenchDrawing.Cell cell) =>
    new(
      cell.X - (cell.Size / 2f),
      cell.Z - (cell.Size / 2f),
      cell.X + (cell.Size / 2f),
      cell.Z + (cell.Size / 2f)
    );

  private static bool Overlap(Rect a, Rect b) =>
    a.X0 < b.X1 && b.X0 < a.X1 && a.Z0 < b.Z1 && b.Z0 < a.Z1;

  private static List<Rect> ViceParts() {
    string path = Path.Combine(
      RepoPaths.Root,
      "mods/iiex/assets/iiex/shapes/crafting/workbench.json"
    );
    var found = new List<Rect>();
    foreach (JToken root in JObject.Parse(File.ReadAllText(path))["elements"]!)
      if (Holds((string)root["name"]!))
        Collect(root, [0f, 0f, 0f], found);
    return found;
  }

  private static bool Holds(string name) =>
    name.StartsWith("Vice")
    || name.StartsWith("WorkBlank")
    || name.StartsWith("WorkShaped");

  private static void Collect(JToken element, float[] origin, List<Rect> into) {
    float[] from = [.. element["from"]!.Select((v, i) => (float)v + origin[i])];
    float[] to = [.. element["to"]!.Select((v, i) => (float)v + origin[i])];
    if (to[0] > from[0] && to[2] > from[2])
      into.Add(
        new Rect(from[0] / 16f, from[2] / 16f, to[0] / 16f, to[2] / 16f)
      );
    foreach (JToken child in element["children"] ?? new JArray())
      Collect(child, from, into);
  }

  // Fails when a chip heap's footprint enters a place, the product's cell or a part of the vice or the work it
  // holds, as the cell did at x 11..14 and z 9..12.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_chip_heap_clears_the_places_the_product_and_the_vice(bool onTop) {
    Rect heap = Of(onTop ? BenchDrawing.TopChipCell : BenchDrawing.ChipCell);

    Assert.All(
      BenchDrawing.Places,
      place => Assert.False(Overlap(heap, Of(place)))
    );
    Assert.False(Overlap(heap, Of(BenchDrawing.ProductCell)));
    List<Rect> vice = ViceParts();
    Assert.NotEmpty(vice);
    Assert.All(vice, part => Assert.False(Overlap(heap, part)));
  }
}
