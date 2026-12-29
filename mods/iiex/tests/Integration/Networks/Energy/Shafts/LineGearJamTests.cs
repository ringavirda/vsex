using System.Linq;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The run a line gear fit leaves in the layout of the walk: an L21 ring side shaft that takes its L11 after
/// the line beside it has been meshed.</summary>
[Collection(IiexWorldCollection.Name)]
public class LineGearJamTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string ShaftCode = "iiex:mpenergy-shaft-main-ns";

  private readonly TestWorld _world = LoadFitted(shared.World);

  private static TestWorld LoadFitted(TestWorld world) {
    foreach (string wheel in new[] { "16", "21", "11" })
      world
        .World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-linegear{wheel}-ns")
        )
        .OnLoaded(world.Api);
    return world;
  }

  private Block Get(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(_world.Api);
    return block;
  }

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private TestPlayer Survivor(BlockPos cell) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = Stack("game:hammer-iron");
    player.Hotbar[1].Itemstack = Stack("iiex:shaftkey", 30);
    return player;
  }

  private void Granite(BlockPos cell) =>
    _world.Place(
      cell,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );

  private void Run(BlockPos from, int length, params int[] floors) {
    foreach (int dz in floors)
      Granite(from.AddCopy(0, -1, dz));
    for (int dz = 0; dz < length; dz++)
      _world.World.BlockAccessor.SetBlock(
        Get(ShaftCode).BlockId,
        from.AddCopy(0, 0, dz)
      );
  }

  private void Tick(BlockPos pos) {
    for (int i = 0; i < 3; i++)
      ((MpShaftNetwork)_world.NetworkAt(pos)!).OnTick(
        _world.Accessor,
        0.2f,
        _world.Networks
      );
  }

  private bool Lay(BlockPos cell) {
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    maker.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block shaft = Get(ShaftCode);
    string failure = "";
    return shaft.TryPlaceBlock(
      _world.World,
      maker.Player,
      new ItemStack(shaft),
      new BlockSelection {
        Position = cell.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );
  }

  private string? FitWheel(TestPlayer player, BlockPos cell, int wheel) {
    string code = "iiex:linegear-" + wheel + "-main";
    player.Hold(Stack(code));
    var type = typeof(HandAssemblySpec).Assembly;
    object packet = System.Activator.CreateInstance(
      type.GetType("ExpandedLib.Assembling.AssemblyFit")!
    )!;
    foreach (
      (string name, object value) in new (string, object)[]
      {
        ("X", cell.X),
        ("Y", cell.Y),
        ("Z", cell.Z),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5),
        ("Slot", player.ActiveNumber),
        ("ItemCode", code),
      }
    )
      packet.GetType().GetField(name)!.SetValue(packet, value);
    object? result = type.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod("Fit")!
      .Invoke(null, [_world.World, player.Player, packet]);
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  // Lines along z at x 0..2 of the cell on y0: an L11 at z0 on a short shaft of the first, an L16 at z2 on a short shaft of the first and of the third, and L21 L16 L21 at z0, z2, z4 on the second, a line on y1 over the second laid from z1 to z4 with the L11 at z4, then the shaft at z0.
  private (TestPlayer Player, BlockPos Origin) Layout() {
    BlockPos origin = shared.Cell(8).AddCopy(1, 0, 1);
    Run(origin.AddCopy(-1, 0, -1), 2, 0);
    Run(origin.AddCopy(-1, 0, 2), 2, 1);
    Run(origin.AddCopy(0, 0, -1), 7, 0, 2, 4, 6);
    Run(origin.AddCopy(1, 0, 2), 2, 1);
    TestPlayer player = Survivor(origin);
    Assert.Null(FitWheel(player, origin.AddCopy(-1, 0, 0), 11));
    Assert.Null(FitWheel(player, origin.AddCopy(-1, 0, 2), 16));
    Assert.Null(FitWheel(player, origin.AddCopy(1, 0, 2), 16));
    Assert.Null(FitWheel(player, origin.AddCopy(0, 0, 4), 21));
    Assert.Null(FitWheel(player, origin, 21));
    Assert.Null(FitWheel(player, origin.AddCopy(0, 0, 2), 16));
    Tick(origin);
    for (int dz = 1; dz <= 3; dz++)
      Granite(origin.AddCopy(1, 1, dz));
    for (int dz = 1; dz <= 4; dz++)
      Assert.True(Lay(origin.AddCopy(0, 1, dz)));
    Tick(origin);
    Assert.Null(FitWheel(player, origin.AddCopy(0, 1, 4), 11));
    Tick(origin);
    Assert.True(Lay(origin.UpCopy()));
    Tick(origin);
    return (player, origin);
  }

  // Fails when an L11 on the shaft laid in an L21's ring jams the run although both lines turn rigid and the meshes at the other end agree (mutant: MpShaftStore.TryAddEdge refuses every joint between two nodes of one group, its ratio check dropped).
  [Fact]
  public void The_l11_on_the_shaft_in_the_ring_meshes_free_when_the_other_end_already_does() {
    (TestPlayer player, BlockPos origin) = Layout();
    BlockPos side = origin.UpCopy();

    BlockPos[] partners =
    [
      .. LineGearFit.Partners(_world.Accessor, side, 11, "ns"),
    ];
    Assert.NotEmpty(partners);

    string? refusal = FitWheel(player, side, 11);
    Tick(origin);

    Assert.Null(refusal);
    Assert.False(
      ((BlockEntityCastIronShaft)_world.Accessor.GetBlockEntity(side)!).Jammed
    );
    Assert.Equal(
      origin,
      Assert
        .Single(
          _world
            .World.BlockAccessor.GetBlockEntity(side)!
            .GetBehavior<BEBehaviorMpMesh>()!
            .Meshes
        )
        .FarCell
    );
  }
}
