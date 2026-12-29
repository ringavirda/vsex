using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Boiler.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The Cornish boiler's firing front, placed by a player standing on each side.</summary>
public class BoilerFacingTests {
  private static TestWorld StandPlaced() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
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
        BlockBoilerCornish.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  // Fails when a +180 is put back on the boiler's body spin: the firing door then lands on the side away from
  // the player who placed the boiler, and the barrel runs out toward him.
  [Theory]
  [InlineData("north", 0, -3)]
  [InlineData("east", 3, 0)]
  [InlineData("south", 0, 3)]
  [InlineData("west", -3, 0)]
  public void The_firing_front_lands_toward_the_player_who_placed_it(
    string stand,
    int dx,
    int dz
  ) {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(pos.X + 0.5 + dx, pos.Y + 0.5, pos.Z + 0.5 + dz);
    var block = (BlockBoilerCornish)
      world.World.GetBlock(new AssetLocation("iiex:boilercornish-n"));
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );

    var placed = (BlockBoilerCornish)world.GetBlock(pos);
    BlockFacing front = ExOrientation.RotateFacing(
      BlockFacing.SOUTH,
      placed.StructureAngle
    );
    Assert.Equal(stand, front.Code);
    Assert.Equal(
      ((placed.StructureAngle % 360) + 360) % 360,
      (((int)System.Math.Round(placed.Shape.rotateY) % 360) + 360) % 360
    );
  }
}
