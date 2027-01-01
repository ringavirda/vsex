using ExpandedLib.Testing;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Sneak clicks on a canal tap and a mold pedestal: a mold or barrel in hand goes in from any side, and the
/// client passes every click that is not for the block, so what is held is built against it.
/// </summary>
public class MoltenSinkClickTests {
  // Red without PlacedPriorityInteract on the tap: the mold is built against the side.
  [Theory]
  [InlineData("pedestal", "plate")]
  [InlineData("tap", "anvil")]
  public void A_mold_held_at_the_side_goes_in(string cell, string mold) {
    var line = Line(cell);
    TestWorld world = line.Scene.World;
    BlockPos at = line[1].Pos;

    world.Place(at.EastCopy().Down(), Rock());
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;

    Assert.True(
      player.Interact(
        at,
        Held(world, mold),
        sneak: true,
        face: BlockFacing.EAST
      )
    );

    Assert.True(Parked(line));
    Assert.Equal(0, world.GetBlock(at.EastCopy()).Id);
  }

  // Red with the client taking every sneak click: a canal piece is no longer laid against the block.
  [Theory]
  [InlineData("pedestal", "canal", false, false)]
  [InlineData("pedestal", "canal", true, false)]
  [InlineData("pedestal", "barrel", false, false)]
  [InlineData("pedestal", "plate", false, true)]
  [InlineData("pedestal", "anvil", false, true)]
  [InlineData("pedestal", "stick", false, false)]
  [InlineData("pedestal", "stick", true, true)]
  [InlineData("pedestal", null, false, false)]
  [InlineData("pedestal", null, true, true)]
  [InlineData("tap", "canal", false, false)]
  [InlineData("tap", "canal", true, false)]
  [InlineData("tap", "barrel", false, true)]
  [InlineData("tap", "plate", false, true)]
  [InlineData("tap", "anvil", false, true)]
  [InlineData("tap", "stick", false, false)]
  [InlineData("tap", null, false, false)]
  [InlineData("tap", null, true, true)]
  public void The_client_takes_a_sneak_click_only_for_a_vessel(
    string cell,
    string? held,
    bool parked,
    bool taken
  ) {
    var line = Line(cell);
    if (parked)
      Park(line);

    Assert.Equal(taken, ClientTakes(line, held));
  }

  // Red with CanPark dropped from the tap's test: the click dies where no barrel can stand.
  [Theory]
  [InlineData("barrel", false)]
  [InlineData("anvil", false)]
  [InlineData(null, true)]
  public void A_tap_over_no_floor_passes_a_sneak_click(
    string? held,
    bool parked
  ) {
    var line = Line("tap", floor: false);
    if (parked)
      Park(line);

    Assert.False(ClientTakes(line, held));
  }

  private static CanalLine Line(string cell, bool floor = true) {
    var line = new CanalLine("start", cell);
    if (floor)
      line.Scene.World.Place(line[1].Pos.DownCopy(), Rock());
    return line;
  }

  private static Block Rock() {
    var rock = TestBlocks.Configure(new Block(), "game:rock-granite", 70);
    rock.SideSolid = new SmallBoolArray(SmallBoolArray.OnAllSides);
    return rock;
  }

  private static void Park(CanalLine line) {
    ItemStack mold = Held(line.Scene.World, "plate")!;
    if (line[1] is BlockEntityMoltenCanalTap tap)
      tap.AddMold(mold);
    else
      line.Pedestal.AddMold(mold);
  }

  private static bool Parked(CanalLine line) =>
    line[1] is BlockEntityMoltenCanalTap tap
      ? tap.HasContent
      : line.Pedestal.IsMold;

  private static bool ClientTakes(CanalLine line, string? held) {
    TestWorld world = line.Scene.World;
    BlockPos at = line[1].Pos;
    TestPlayer player = world.Player();
    player.ActiveSlot.Itemstack = Held(world, held);
    player.Player.Entity.Controls.ShiftKey = true;
    Assert.Single(ClientTwin.Stand(world, line[1]));

    return world
      .GetBlock(at)
      .OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        new BlockSelection {
          Position = at,
          Face = BlockFacing.EAST,
          HitPosition = new Vec3d(1, 0.5, 0.5),
        }
      );
  }

  private static ItemStack? Held(TestWorld world, string? what) {
    if (what == null)
      return null;
    if (what == "stick")
      return new ItemStack(world.RegisterItem("game:stick"));
    Block block = what switch {
      "canal" => MoltenClock.Cell("straight", 60).block,
      "barrel" => TestBlocks.Configure(
        new BlockMoltenBarrel(),
        "smex:moltenbarrel",
        61
      ),
      _ => TestBlocks.Configure(
        new BlockToolMold(),
        $"game:toolmold-fire-fired-{what}",
        62,
        ("tooltype", what)
      ),
    };
    world.Register(block);
    return new ItemStack(block);
  }
}
