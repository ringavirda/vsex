using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling roof and damper built by a player's click: a placed part takes its first paid stage
/// from the click, the tool held as the stage asks.</summary>
public class PuddlingPartClickTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static TestWorld Stand(ExBlockDef part) {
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
        part,
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  private static (Block Block, ExRightClickConstructable Build) Place(
    TestWorld world,
    string code,
    TestPlayer player
  ) {
    Block block = world.World.GetBlock(new AssetLocation(code));
    player.Entity.LocalEyePos.Returns(new Vec3d());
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
    return (
      block,
      world.GetBlockEntity(Origin)!.GetBehavior<ExRightClickConstructable>()!
    );
  }

  private static TestPlayer Player(TestWorld world) {
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    return player;
  }

  private static ItemStack Stack(TestWorld world, string code, int count) =>
    new(world.RegisterItem(code), count);

  private static void Click(Block block, TestWorld world, TestPlayer player) {
    var selection = new BlockSelection { Position = Origin.Copy() };
    Assert.True(
      block.OnBlockInteractStart(world.World, player.Player, selection)
    );
    block.OnBlockInteractStep(10f, world.World, player.Player, selection);
    block.OnBlockInteractStop(10f, world.World, player.Player, selection);
  }

  // Fails when the chimney top's unbuilt click no longer falls through to the construction (the stage routing
  // to the control and toggle only), or its definition drops the BlockEntityInteract behaviour.
  [Fact]
  public void A_click_on_the_placed_chimney_top_builds_its_first_stage() {
    TestWorld world = Stand(BlockPuddlingTop.Definitions("iiex").Single());
    TestPlayer player = Player(world);
    var (block, build) = Place(world, "iiex:furnace-puddlingtop-n", player);
    Assert.Equal(0, build.CurrentCompletedStage);
    player.Hold(Stack(world, "game:wrench-iron", 1));
    player.Hotbar[1].Itemstack = Stack(world, "iiex:bolt", 1);

    Click(block, world, player);

    Assert.Equal(1, build.CurrentCompletedStage);
    Assert.True(player.Hotbar[1].Empty);
    Assert.False(
      Assert
        .IsType<BlockEntityPuddlingTop>(world.GetBlockEntity(Origin))
        .IsConstructed
    );
  }

  // Fails when the roof's definition drops the BlockEntityInteract behaviour: the click never reaches the
  // construction and the first course stays unpaid.
  [Fact]
  public void A_click_on_the_placed_roof_builds_its_first_stage() {
    TestWorld world = Stand(BlockPuddlingRoof.Definitions("iiex").Single());
    TestPlayer player = Player(world);
    var (block, build) = Place(world, "iiex:furnace-puddlingroof-n", player);
    Assert.Equal(0, build.CurrentCompletedStage);
    player.Hold(Stack(world, "iiex:trowel-iron", 1));
    player.Hotbar[1].Itemstack = Stack(
      world,
      "game:refractorybrick-fired-tier1",
      5
    );
    player.Hotbar[2].Itemstack = Stack(world, "game:mortar", 1);

    Click(block, world, player);

    Assert.Equal(1, build.CurrentCompletedStage);
    Assert.True(player.Hotbar[1].Empty);
    Assert.True(player.Hotbar[2].Empty);
  }
}
