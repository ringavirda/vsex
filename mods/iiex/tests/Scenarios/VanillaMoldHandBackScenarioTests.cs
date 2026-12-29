using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A vanilla tool mold cast on the canal tap and taken back into the hand, then placed as a
/// block, with iiex alone: the tap writes the cast into the stack's <c>blockEntityAttributes</c>,
/// and vanilla's <see cref="BlockEntityToolMold"/> places without reading them.</summary>
public class VanillaMoldHandBackScenarioTests {
  private const string Copper = "game:ingot-copper";

  private static readonly BlockPos TapPos = new(0, 0, 0);
  private static readonly BlockPos MoldPos = new(4, 0, 0);

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Copper, 1084f);
    world.RegisterClass("ToolMold", typeof(BlockEntityToolMold));
    return world;
  }

  private static Block VanillaMold(TestWorld world) {
    var block = TestBlocks.Configure(
      new BlockToolMold(),
      "game:toolmold-burned-anvil-north",
      900,
      ("materialtype", "fired"),
      ("tooltype", "anvil")
    );
    block.Attributes = new JsonObject(
      JToken.Parse("{ \"moldFit\": \"oversize\" }")
    );
    block.EntityClass = "ToolMold";
    world.Register(block);
    return block;
  }

  private static (Block block, BlockEntityMoltenCanalTap be) Tap(
    TestWorld world
  ) {
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalTap()),
      "iiex:molten-canal-tap-ns",
      4,
      ("type", "tap"),
      ("orientation", "ns")
    );
    var be = new BlockEntityMoltenCanalTap {
      Pos = TapPos.Copy(),
      Block = block,
    };
    world.Attach(be);
    world.Place(TapPos, block, be);
    world.Place(
      TapPos.DownCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 5)
    );
    return (block, be);
  }

  private static void Click(
    TestWorld world,
    Block block,
    TestPlayer player,
    bool sneak
  ) {
    player.Entity.Controls.ShiftKey = sneak;
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = TapPos.Copy() }
    );
  }

  // Asserts today's loss. Flips when the placed vanilla mold adopts the handed-back cast.
  [Fact]
  public void A_vanilla_mold_the_tap_hands_back_filled_is_placed_empty() {
    var world = NewWorld();
    Block mold = VanillaMold(world);
    var (tapBlock, tap) = Tap(world);
    TestPlayer player = world.Player();

    player.Hold(new ItemStack(mold));
    Click(world, tapBlock, player, sneak: false);
    Assert.True(tap.IsMold);

    // Copper at 1090 C stays liquid, so the mold comes back to the hand.
    tap.PushMetal(
      20,
      MoltenMetal.CreateStack(world.World, Copper, 1090f)!,
      world.World
    );
    ReflectionHelpers.Invoke(tap, "OnServerTick", 1f);
    Assert.Equal(20, tap.MoldCurrentUnits);

    Click(world, tapBlock, player, sneak: true);
    ItemStack handedBack = player.ActiveSlot.Itemstack!;
    var (carried, units) = MoltenContents.Read(
      handedBack,
      MoltenContents.MoldUnitsKey,
      world.World
    );
    Assert.Same(mold, handedBack.Block);
    Assert.Equal(20, units);
    Assert.Equal(Copper, carried!.Collectible.Code.ToString());

    world.Place(
      MoldPos.DownCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 5)
    );
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(MoldPos.X + 0.5, MoldPos.Y, MoldPos.Z + 4.5);
    var selection = new BlockSelection {
      Position = MoldPos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    string failure = "";
    Assert.True(
      mold.TryPlaceBlock(
        world.World,
        player.Player,
        handedBack,
        selection,
        ref failure
      ),
      failure
    );

    var placed = Assert.IsAssignableFrom<BlockEntityToolMold>(
      world.GetBlockEntity(MoldPos)
    );
    Assert.Equal(0, placed.FillLevel);
    Assert.Null(placed.MetalContent);
  }
}
