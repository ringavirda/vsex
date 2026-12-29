using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling hearth as the anchor of the furnace's layout: the cells it raises are the layout's
/// filler cells no other part claims, at every facing, and the bed it holds outlives a save.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingAnchorTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static ExBlockDef HearthDef() =>
    BlockPuddlingHearth.Definitions("iiex").Single();

  private static TestWorld PlacingWorld() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        HearthDef(),
        BlockPuddlingHearth.Hand("iiex", mirrored: true),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  /// <summary>The filler offsets <paramref name="def"/> declares, turned by <paramref name="angle"/>.</summary>
  private static IEnumerable<Vec3i> FillerOffsetsOf(
    ExBlockDef def,
    int angle
  ) =>
    ((JArray)def.ToJson()["attributes"]!["fillerOffsets"]!).Select(o =>
      ExOrientation.RotateOffset(
        (int)o["x"]!,
        (int)o["y"]!,
        (int)o["z"]!,
        angle
      )
    );

  /// <summary>The layout's filler cells, relative to the hearth and turned by <paramref name="angle"/>, less
  /// those the firebox, roof and top parts raise from the cells the layout gives them.</summary>
  private static HashSet<BlockPos> HearthCellsOfLayout(int angle) {
    Dictionary<Vec3i, string> layout = RotatedLayoutOf(HearthDef(), angle);
    var cells = new HashSet<BlockPos>(
      layout
        .Where(c => c.Value == StructureFillers.FillerCode.ToString())
        .Select(c => Origin.AddCopy(c.Key.X, c.Key.Y, c.Key.Z))
    );
    foreach (
      (string code, ExBlockDef def) in new[]
      {
        (
          "iiex:furnace-puddlingfirebox",
          BlockPuddlingFirebox.Definitions("iiex").Single()
        ),
        (
          "iiex:furnace-puddlingroof",
          BlockPuddlingRoof.Definitions("iiex").Single()
        ),
        (
          "iiex:furnace-puddlingtop",
          BlockPuddlingTop.Definitions("iiex").Single()
        ),
      }
    ) {
      // The top stands over the layout, at (3, 10, -1) of the north frame.
      Vec3i part = code.EndsWith("top")
        ? ExOrientation.RotateOffset(3, 10, -1, angle)
        : layout.Single(c => c.Value.StartsWith(code)).Key;
      foreach (Vec3i offset in FillerOffsetsOf(def, angle))
        cells.Remove(
          Origin.AddCopy(
            part.X + offset.X,
            part.Y + offset.Y,
            part.Z + offset.Z
          )
        );
    }
    return cells;
  }

  // Fails when a filler offset is dropped from, or added to, the hearth's definition: the cells it raises
  // stop being the layout's hearth cells.
  [Theory]
  [InlineData("n", 0, 4)]
  [InlineData("e", -4, 0)]
  [InlineData("s", 0, -4)]
  [InlineData("w", 4, 0)]
  public void PuddlingAnchor_FootprintEqualsLayout(string side, int dx, int dz) {
    TestWorld world = PlacingWorld();
    var block = (BlockPuddlingHearth)
      world.World.GetBlock(new AssetLocation("iiex:furnace-puddlinghearth-n"));
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Origin.X + 0.5 + dx,
      Origin.Y + 0.5,
      Origin.Z + 0.5 + dz
    );
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = Origin.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(side, world.GetBlock(Origin).Variant["side"]);

    HashSet<BlockPos> expected = HearthCellsOfLayout(
      ExOrientation.AngleFromSide(side)
    );
    Assert.Equal(17, expected.Count);
    var found = new HashSet<BlockPos>();
    for (int x = -8; x <= 8; x++)
      for (int y = -2; y <= 8; y++)
        for (int z = -8; z <= 8; z++) {
          BlockPos pos = Origin.AddCopy(x, y, z);
          if (world.Accessor.GetBlock(pos) is BlockStructureFiller)
            found.Add(pos);
        }
    Assert.True(
      expected.SetEquals(found),
      $"{side}: missing {string.Join(",", expected.Except(found))} extra {string.Join(",", found.Except(expected))}"
    );
  }

  // Fails when the furnace's DeclareState leaves out the bed it holds: the stood furnace reloads with a bare bed.
  [Fact]
  public void PuddlingAnchor_HearthStateSurvivesReload() {
    var furnace = new BlockEntityPuddlingFurnace();
    Stand(
      furnace,
      HearthDef(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "east"
    );
    PuddlingHearth bed = furnace.Hearth;
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargeChunk(1));
    Assert.True(bed.TryChargeChunk(1));
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);

    var loaded = new BlockEntityPuddlingFurnace();
    Stand(
      loaded,
      HearthDef(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "east"
    );
    Assert.True(loaded.Hearth.NeedsFettle);
    loaded.FromTreeAttributes(tree, loaded.Api.World);

    Assert.False(loaded.Hearth.NeedsFettle);
    Assert.Equal(2 * ItemPig.ChunkUnits, loaded.Hearth.ChargeUnits);
    Assert.Same(loaded, loaded.Hearth.Furnace);
  }
}
