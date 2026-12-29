using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// No shipped iiex shape points a texture at a file on the author's machine, and every texture an iiex shape, block
/// or item names exists.
/// </summary>
[GuardOf(typeof(ShapeTextures), nameof(ShapeTextures.EditorPaths))]
[GuardOf(typeof(ShapeTextures), nameof(ShapeTextures.Missing))]
[Collection(ItemViewsCollection.Name)]
public class ShippedShapeTextureGuards {
  /// <summary>Fails when any shipped shape's <c>textures</c> map holds an editor path.</summary>
  [Fact]
  public void No_shipped_shape_texture_is_an_editor_path() {
    string shapes = Path.Combine(RepoPaths.Assets("iiex"), "shapes");
    Premise.NotEmpty(
      Directory.GetFiles(shapes, "*.json", SearchOption.AllDirectories),
      "shipped shapes"
    );

    var offenders = ShapeTextures.EditorPaths(shapes);

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  /// <summary>Fails when a shipped shape, block or item names a texture with no png (mutant:
  /// <c>pattern-castrollerblanks.json</c> paints with <c>game:block/wood/planks/{wood}1</c> again).</summary>
  [Fact]
  public void Every_named_texture_exists() {
    using TestWorld world = ItemViewsCollection.LoadIiex();
    CollectibleObject[] collectibles =
    [
      .. world.World.Items.Where(i => i?.Code?.Domain == "iiex"),
      .. world.World.Blocks.Where(b => b?.Code?.Domain == "iiex"),
    ];
    Premise.NotEmpty(collectibles, "iiex collectibles");

    var offenders = ShapeTextures.Missing(
      RepoPaths.Assets("iiex"),
      collectibles
    );

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }
}
