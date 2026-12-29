using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Measures the element subtree each <c>BrokenHiddenElements</c> name reaches in the
/// shape, not merely that the name resolves.</summary>
public class EngineBrokenElementsTests {
  private static Shape LoadShape(string relativePath) {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      relativePath
    );
    return JsonConvert.DeserializeObject<Shape>(File.ReadAllText(path))!;
  }

  // Element count of the subtree rooted at the first element named `name`, or null if none matches.
  private static int? SubtreeSize(Shape shape, string name) {
    ShapeElement? root = Find(shape.Elements, name);
    return root == null ? null : CountElements(root);
  }

  private static ShapeElement? Find(ShapeElement[]? elements, string name) {
    foreach (ShapeElement el in elements ?? []) {
      if (el.Name == name)
        return el;
      ShapeElement? found = Find(el.Children, name);
      if (found != null)
        return found;
    }
    return null;
  }

  private static int CountElements(ShapeElement el) =>
    1 + (el.Children ?? []).Sum(CountElements);

  [Fact]
  public void Watt_engine_hides_the_cover_and_the_piston() {
    var engine = new BlockEntityEngineWatt();
    var hidden = (string[])
      ReflectionHelpers.GetProperty(engine, "BrokenHiddenElements")!;

    Shape shape = LoadShape("engine/watt.json");
    var sizes = new Dictionary<string, int>();
    foreach (string name in hidden) {
      int? size = SubtreeSize(shape, name);
      Assert.True(
        size != null,
        $"'{name}' resolves in no element of watt.json."
      );
      sizes[name] = size!.Value;
    }

    // Cube2 and Piston are known subtree sizes in watt.json.
    Assert.Equal(39, sizes["Cube2"]);
    Assert.Equal(238, sizes["Piston"]);
  }
}
