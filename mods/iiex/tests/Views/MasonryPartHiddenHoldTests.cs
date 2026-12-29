using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The trowel-laid furnace and bedding floor items and the slope runner are held hidden: the shape of each is many blocks long.</summary>
[Collection(SharedIiex.Name)]
public class MasonryPartHiddenHoldTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Parts =
  [
    "iiex:furnace-puddlinghearth-n",
    "iiex:furnace-puddlingfirebox-n",
    "iiex:furnace-puddlingroof-n",
    "iiex:furnace-puddlingtop-n",
    "iiex:furnace-coldblasthearth-n",
    "iiex:furnace-coldblasttop-n",
    "iiex:furnace-cupolahearth-n",
    "iiex:furnace-cupolatop-n",
    "iiex:furnace-hollowfire-n",
    "iiex:ore-beddingfloor-cream-n",
    "iiex:ore-beddingfloor-oak-n",
    "iiex:molten-canal-slope-fire-n",
  ];

  // Fails when a masonry part's item view is not the hidden hold with a zero-scale third-person hand.
  [Fact]
  public void Each_masonry_part_is_held_hidden() {
    foreach (string code in Parts) {
      Block block = _world.World.GetBlock(new AssetLocation(code));
      Assert.True(block.Id != 0, $"{code} is not defined");
      ItemViewSet? views = ItemViews.Compute(_world.Api, block);
      Assert.True(views != null, $"{code} computed no views");
      Assert.True(views!.Hidden, $"{code} is not held hidden");
      Assert.Equal(0f, views.TpHand.ScaleXYZ.X);
      Assert.Equal(0f, views.TpHand.ScaleXYZ.Y);
      Assert.Equal(0f, views.TpHand.ScaleXYZ.Z);
    }
  }

  // Fails when a block source of the furnaces or the ore handling lays courses with the trowel and does not hide the
  // hold.
  [Fact]
  public void Every_trowel_laid_block_source_hides_its_hold() {
    string[] laid =
    [
      .. new[] { "Furnaces", "OreProcessing" }
        .Select(area =>
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "src",
            "BlockStructures",
            area,
            "Blocks"
          )
        )
        .SelectMany(dir => Directory.GetFiles(dir, "*.cs"))
        .Where(f => File.ReadAllText(f).Contains("StageTools.Trowel")),
    ];
    Premise.NotEmpty(laid, "trowel-laid block source");
    Assert.Contains(laid, f => Path.GetFileName(f) == "BlockBeddingFloor.cs");
    string[] bare = laid.Where(f =>
        !File.ReadAllText(f).Contains(".HiddenInHand()")
      )
      .Select(Path.GetFileName)
      .ToArray()!;
    Assert.True(
      bare.Length == 0,
      $"no .HiddenInHand() in: {string.Join(", ", bare)}"
    );
  }
}
