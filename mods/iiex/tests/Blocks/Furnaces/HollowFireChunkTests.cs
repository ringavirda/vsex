using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire as the chunk tesselator draws it with stock laid in the hollow, on the shipped assets.</summary>
[Collection(ItemViewsCollection.Name)]
public class HollowFireChunkTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static (TestWorld World, BlockEntityHollowFire Fire) Standing() {
    var world = new TestWorld { ClientTesselates = true };
    try {
      world.LoadAsGame([RepoPaths.Mod("iiex")]);
    } finally {
      ItemViewsCollection.Reseed();
    }
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:furnace-hollowfire-n")
    );
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(Origin.X + 0.5, Origin.Y + 0.5, Origin.Z + 4.5);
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
    var fire = (BlockEntityHollowFire)world.GetBlockEntity(Origin)!;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          fire.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage = DefinitionStages.Last(
      BlockHollowFire.Definitions
    );
    return (world, fire);
  }

  // Fails when the laid stock is meshed on the item atlas (mutant: BlockEntityHollowFire.RefreshStock calls
  // ItemStockPiece.MeshFor), which no chunk pool takes, so the chunk is requeued and never drawn.
  [Fact]
  public void A_laid_bloom_is_drawn_into_the_chunk() {
    var (world, fire) = Standing();
    using (world) {
      int bare = DrawnCell.Of(world, Origin).Vertices;
      fire.ToggleWest();
      fire.ToggleEast();
      Item item = world.World.GetItem(new AssetLocation("iiex:stock-bloom"))!;
      var bloom = new ItemStack(item);
      WorkPiece.Fresh(Stock.Bloom).ToStack(bloom);
      Assert.Equal(
        HollowFireLayout.Refusal.None,
        fire.TryLay(new ItemSlotSurvival(null) { Itemstack = bloom }, 0f, 10f)
      );

      DrawnCell cell = DrawnCell.Of(ClientTwin.Stand(world, fire)[0]);

      Assert.Null(cell.Threw);
      Assert.True(cell.Vertices > bare, $"{cell.Vertices} over {bare}");
    }
  }

  // The atlas lookups by location the chunk tesselation made of a bloom laid at the given temperature.
  private static int PlainTextureLookups(float tempC) {
    var (world, fire) = Standing();
    using (world) {
      fire.ToggleWest();
      fire.ToggleEast();
      Item item = world.World.GetItem(new AssetLocation("iiex:stock-bloom"))!;
      var bloom = new ItemStack(item);
      WorkPiece.Fresh(Stock.Bloom).ToStack(bloom);
      item.SetTemperature(world.World, bloom, tempC);
      Assert.Equal(
        HollowFireLayout.Refusal.None,
        fire.TryLay(new ItemSlotSurvival(null) { Itemstack = bloom }, 0f, 10f)
      );
      DrawnCell cell = DrawnCell.Of(ClientTwin.Stand(world, fire)[0]);
      Assert.Null(cell.Threw);
      return world
        .ClientApi.BlockTextureAtlas.ReceivedCalls()
        .Count(call =>
          call.GetMethodInfo().Name == "get_Item"
          && call.GetArguments()[0] is AssetLocation
        );
    }
  }

  // Fails when the laid piece is meshed cold (mutant: BlockEntityHollowFire.RefreshStock drops the heat from
  // ChunkMeshFor): a bloom at 1300 C is tesselated against the plain block-atlas source like one at 20 C.
  [Fact]
  public void A_hot_laid_bloom_is_not_drawn_against_the_plain_textures() {
    Assert.True(PlainTextureLookups(20f) > 0);
    Assert.Equal(0, PlainTextureLookups(1300f));
  }
}
