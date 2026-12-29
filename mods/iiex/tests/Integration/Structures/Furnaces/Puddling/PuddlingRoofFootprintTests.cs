using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling roof's five filler cells, placed at each of the four facings, are the cells of its
/// planned layout turned by the side.</summary>
public class PuddlingRoofFootprintTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  // The planned layout's filler offsets facing north: the fire bridge, flue and abutment cells beside the
  // principal, and the throat under the last.
  private static readonly (int X, int Y, int Z)[] Planned =
  [
    (-1, 0, 0),
    (1, 0, 0),
    (2, 0, 0),
    (3, 0, 0),
    (3, -1, 0),
  ];

  private static TestWorld Stand() {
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
        BlockPuddlingRoof.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  // Fails when a filler offset is missing from the definition, or the offsets do not turn with the side.
  [Theory]
  [InlineData("n", 0, 4)]
  [InlineData("e", -4, 0)]
  [InlineData("s", 0, -4)]
  [InlineData("w", 4, 0)]
  public void Placed_fillers_are_the_planned_cells_turned_by_the_side(
    string side,
    int dx,
    int dz
  ) {
    TestWorld world = Stand();
    var block = (BlockPuddlingRoof)
      world.World.GetBlock(new AssetLocation("iiex:furnace-puddlingroof-n"));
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

    var expected = new HashSet<BlockPos>(
      Planned.Select(c => {
        var at = ExOrientation.RotateOffset(
          c.X,
          c.Y,
          c.Z,
          ExOrientation.AngleFromSide(side)
        );
        return Origin.AddCopy(at.X, at.Y, at.Z);
      })
    );
    Assert.Equal(5, expected.Count);
    var found = new HashSet<BlockPos>();
    for (int x = -4; x <= 4; x++)
      for (int y = -1; y <= 3; y++)
        for (int z = -4; z <= 4; z++) {
          BlockPos pos = Origin.AddCopy(x, y, z);
          if (world.Accessor.GetBlock(pos) is BlockStructureFiller)
            found.Add(pos);
        }
    Assert.True(
      expected.SetEquals(found),
      $"{side}: missing {string.Join(",", expected.Except(found))} extra {string.Join(",", found.Except(expected))}"
    );
  }
}
