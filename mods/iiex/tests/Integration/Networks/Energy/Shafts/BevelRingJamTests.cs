using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A ring of four bevel corners, as laid back to a breast wheel, closed by the branch gear of
/// its last corner: the gear fits, the ring stands jammed when its senses cannot agree, and breaking the bevel frees
/// the rest.</summary>
[Collection(IiexWorldCollection.Name)]
public class BevelRingJamTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Block Get(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(_world.Api);
    return block;
  }

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private void Shaft(BlockPos cell, string orientation) {
    _world.Place(
      cell.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.World.BlockAccessor.SetBlock(
      Get("iiex:mpenergy-shaft-main-" + orientation).BlockId,
      cell
    );
  }

  private object NewPacket(
    string type,
    params (string Name, object Value)[] set
  ) {
    object packet = System.Activator.CreateInstance(
      typeof(HandAssemblySpec).Assembly.GetType(
        "ExpandedLib.Assembling." + type
      )!
    )!;
    foreach ((string name, object value) in set)
      packet.GetType().GetField(name)!.SetValue(packet, value);
    return packet;
  }

  // A bevel gear fitted by hand at the face of the cell the hit points to.
  private string? Gear(TestPlayer player, BlockPos cell, BlockFacing face) {
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 2.5);
    object packet = NewPacket(
      "AssemblyFit",
      ("X", cell.X),
      ("Y", cell.Y),
      ("Z", cell.Z),
      ("HitX", 0.5 + 0.45 * face.Normali.X),
      ("HitY", 0.5 + 0.45 * face.Normali.Y),
      ("HitZ", 0.5 + 0.45 * face.Normali.Z),
      ("Slot", player.ActiveNumber),
      ("ItemCode", "iiex:bevelgear")
    );
    object? result = typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod("Fit")!
      .Invoke(null, [_world.World, player.Player, packet]);
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  private void Tick(BlockPos pos) {
    for (int i = 0; i < 3; i++)
      ((MpShaftNetwork)_world.NetworkAt(pos)!).OnTick(
        _world.Accessor,
        0.2f,
        _world.Networks
      );
  }

  private bool Jammed(BlockPos cell) =>
    ((BlockEntityCastIronShaft)_world.Accessor.GetBlockEntity(cell)!).Jammed;

  // Corners at the four ends of a square of side 3 on north-south shafts, branches east-west: NW and NE take their
  // through gear north, SW south, SE at closing; the branch gear at SE is fitted last and closes the ring.
  private (TestPlayer Player, BlockPos Nw, BlockPos Se) Ring(
    BlockFacing closingThrough
  ) {
    BlockPos nw = shared.Cell(6);
    BlockPos ne = nw.AddCopy(3, 0, 0);
    BlockPos sw = nw.AddCopy(0, 0, 3);
    BlockPos se = nw.AddCopy(3, 0, 3);
    foreach (BlockPos corner in new[] { nw, ne, sw, se })
      Shaft(corner, "ns");
    for (int i = 1; i <= 2; i++) {
      Shaft(nw.AddCopy(i, 0, 0), "we");
      Shaft(sw.AddCopy(i, 0, 0), "we");
      Shaft(nw.AddCopy(0, 0, i), "ns");
      Shaft(ne.AddCopy(0, 0, i), "ns");
    }
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.OffHandSlot.Itemstack = Stack("game:hammer-iron");
    player.Hotbar[1].Itemstack = Stack("iiex:shaftkey", 10);
    player.Hold(Stack("iiex:bevelgear", 8));
    Assert.Null(Gear(player, nw, BlockFacing.NORTH));
    Assert.Null(Gear(player, nw, BlockFacing.EAST));
    Assert.Null(Gear(player, ne, BlockFacing.NORTH));
    Assert.Null(Gear(player, ne, BlockFacing.WEST));
    Assert.Null(Gear(player, sw, BlockFacing.SOUTH));
    Assert.Null(Gear(player, sw, BlockFacing.EAST));
    Assert.Null(Gear(player, se, closingThrough));
    Tick(nw);
    Assert.False(Jammed(nw));
    return (player, nw, se);
  }

  // Fails when a bevel ring whose senses cannot agree is left turning, or the closing gear is refused (mutant: MpShaftJoints.Gather gives a crossing joint sign 1).
  [Fact]
  public void A_branch_gear_closing_a_ring_that_cannot_turn_fits_and_the_ring_jams() {
    (TestPlayer player, BlockPos nw, BlockPos se) = Ring(BlockFacing.NORTH);

    Assert.Null(Gear(player, se, BlockFacing.WEST));
    Tick(se);

    Assert.True(Jammed(se));
    Assert.True(Jammed(nw));
  }

  // Fails when a ring whose senses agree jams (mutant: MpShaftStore.TryAddEdge refuses every joint within one group).
  [Fact]
  public void A_branch_gear_closing_a_ring_that_turns_leaves_it_free() {
    (TestPlayer player, BlockPos nw, BlockPos se) = Ring(BlockFacing.SOUTH);

    Assert.Null(Gear(player, se, BlockFacing.WEST));
    Tick(se);

    Assert.False(Jammed(se));
    Assert.False(Jammed(nw));
  }

  // Fails when breaking the closing bevel leaves the rest of the ring jammed (mutant: BlockEntityCastIronShaft.StoreJammed keeps the jam it held).
  [Fact]
  public void Breaking_the_closing_bevel_frees_the_ring() {
    (TestPlayer player, BlockPos nw, BlockPos se) = Ring(BlockFacing.NORTH);
    Assert.Null(Gear(player, se, BlockFacing.WEST));
    Tick(se);
    Assert.True(Jammed(nw));

    _world
      .World.BlockAccessor.GetBlock(se)
      .OnBlockBroken(_world.World, se, player.Player);
    Tick(nw);

    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(se).BlockId);
    Assert.False(Jammed(nw));
  }
}
