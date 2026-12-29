using System.Linq;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The relight a glowing block entity runs when its glow changes.</summary>
public class GlowRelightTests {
  private static readonly BlockPos Cell = new(3, 4, 5);

  /// <summary>Asserts that the accessor was told to take the light [8, 7, <paramref name="glow"/>] out of
  /// <paramref name="pos"/>.</summary>
  internal static void ReceivedRemoval(
    IBlockAccessor accessor,
    byte glow,
    BlockPos pos
  ) =>
    accessor
      .Received(1)
      .RemoveBlockLight(
        Arg.Is<byte[]>(h => h.SequenceEqual(new byte[] { 8, 7, glow })),
        pos
      );

  private static IBlockAccessor Accessor() {
    var accessor = Substitute.For<IBlockAccessor>();
    accessor.GetBlock(Cell).Returns(new Block { BlockId = 77 });
    return accessor;
  }

  private static Block Open() => new() { BlockId = 0 };

  // Fails when a glow that goes out keeps its exchange (mutant: the exchange after the removal restored): the client
  // relights the cell at the glow it still holds.
  [Fact]
  public void A_glow_that_goes_out_removes_its_old_light_and_sends_no_exchange() {
    IBlockAccessor accessor = Accessor();

    bool relit = GlowRelight.Apply(accessor, 24, 0, Cell);

    Assert.True(relit);
    ReceivedRemoval(accessor, 24, Cell);
    accessor.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when a cell that was dark is sent a removal.
  [Fact]
  public void A_dark_cell_that_lights_is_exchanged_with_nothing_removed() {
    IBlockAccessor accessor = Accessor();

    Assert.True(GlowRelight.Apply(accessor, 0, 12, Cell));

    accessor
      .DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    accessor.Received(1).ExchangeBlock(77, Cell);
  }

  // Fails when a rising glow removes its old light first (mutant: the removal before the exchange restored for a
  // rise): the cell reads dark until the exchange relights it.
  [Fact]
  public void A_rising_glow_is_exchanged_with_nothing_removed() {
    IBlockAccessor accessor = Accessor();

    Assert.True(GlowRelight.Apply(accessor, 4, 8, Cell));

    accessor
      .DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    accessor.Received(1).ExchangeBlock(77, Cell);
  }

  // Fails when a hue change at the same brightness removes the old light first (mutant: the rise test reads
  // brightness above, not at or above, the old).
  [Fact]
  public void A_hue_change_at_the_same_brightness_is_exchanged_with_nothing_removed() {
    IBlockAccessor accessor = Accessor();

    Assert.True(GlowRelight.Apply(accessor, [8, 7, 16], [4, 7, 16], Cell));

    accessor
      .DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    accessor.Received(1).ExchangeBlock(77, Cell);
  }

  // Fails when a glow that falls but stays lit takes its light out of its own cell (mutant: the open-neighbour branch
  // removed), or removes at the old brightness and leaves the old light's last level standing (mutant: no + 1).
  [Fact]
  public void A_lit_fall_takes_the_old_light_out_of_an_open_neighbour_a_level_brighter() {
    IBlockAccessor accessor = Accessor();
    BlockPos up = Cell.UpCopy();
    accessor.GetBlock(up).Returns(Open());

    Assert.True(GlowRelight.Apply(accessor, 12, 8, Cell));

    ReceivedRemoval(accessor, 13, up);
    accessor.DidNotReceive().RemoveBlockLight(Arg.Any<byte[]>(), Cell);
    accessor.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when a neighbour that absorbs light is taken as open (mutant: the absorption test removed): the darkness
  // stops short in it.
  [Fact]
  public void A_lit_fall_passes_over_a_neighbour_that_absorbs_light() {
    IBlockAccessor accessor = Accessor();
    BlockPos north = Cell.NorthCopy();
    BlockPos up = Cell.UpCopy();
    accessor
      .GetBlock(north)
      .Returns(new Block { BlockId = 5, LightAbsorption = 1 });
    accessor.GetBlock(up).Returns(Open());

    GlowRelight.Apply(accessor, 12, 8, Cell);

    ReceivedRemoval(accessor, 13, up);
    accessor.DidNotReceive().RemoveBlockLight(Arg.Any<byte[]>(), north);
  }

  // Fails when a neighbour that gives light is taken as open (mutant: the light test removed): its own light would be
  // taken out with the cell's.
  [Fact]
  public void A_lit_fall_passes_over_a_neighbour_that_gives_light() {
    IBlockAccessor accessor = Accessor();
    BlockPos north = Cell.NorthCopy();
    BlockPos up = Cell.UpCopy();
    accessor
      .GetBlock(north)
      .Returns(new Block { BlockId = 6, LightHsv = new byte[] { 8, 7, 4 } });
    accessor.GetBlock(up).Returns(Open());

    GlowRelight.Apply(accessor, 12, 8, Cell);

    ReceivedRemoval(accessor, 13, up);
    accessor.DidNotReceive().RemoveBlockLight(Arg.Any<byte[]>(), north);
  }

  // Fails when an enclosed cell's lit fall is not exchanged after its removal (mutant: the exchange after the
  // cell's own removal dropped): the cell stays dark.
  [Fact]
  public void An_enclosed_lit_fall_removes_its_old_light_and_exchanges_the_cell() {
    IBlockAccessor accessor = Accessor();

    Assert.True(GlowRelight.Apply(accessor, 12, 8, Cell));

    ReceivedRemoval(accessor, 12, Cell);
    accessor.Received(1).ExchangeBlock(77, Cell);
  }

  // Fails when the unchanged guard is dropped: the cell is relit every call.
  [Fact]
  public void An_unchanged_glow_sends_nothing() {
    IBlockAccessor accessor = Accessor();

    Assert.False(GlowRelight.Apply(accessor, 12, 12, Cell));

    Assert.Empty(accessor.ReceivedCalls());
  }

  // Fails when only the first cell is relit.
  [Fact]
  public void Every_cell_given_is_relit() {
    IBlockAccessor accessor = Accessor();
    var other = new BlockPos(3, 5, 5);
    accessor.GetBlock(other).Returns(new Block { BlockId = 78 });

    GlowRelight.Apply(accessor, 8, 12, Cell, other);

    accessor.Received(1).ExchangeBlock(77, Cell);
    accessor.Received(1).ExchangeBlock(78, other);
  }

  private sealed class Bare : BlockEntity;

  private static (Bare Be, TestWorld World) Stand(bool server) {
    var world = new TestWorld();
    return (
      new Bare { Pos = Cell, Api = server ? world.Api : world.ClientApi },
      world
    );
  }

  // Fails when Follow relights on the server too (mutant: its side test removed): the server has relit by Apply.
  [Fact]
  public void Follow_leaves_a_server_block_alone() {
    var (be, world) = Stand(true);

    GlowRelight.Follow(be, 0, 12, Cell);

    world
      .Api.World.BlockAccessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when a stale answer to an earlier packet is left standing (mutant: Follow never removes): the cell the
  // client lit again at the old glow stays lit.
  [Theory]
  [InlineData(16, 1)]
  [InlineData(15, 0)]
  public void Follow_takes_a_dark_cells_light_out_only_while_the_map_still_holds_it(
    int held,
    int removals
  ) {
    var (be, world) = Stand(false);
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    client.GetLightLevel(Cell, EnumLightLevelType.OnlyBlockLight).Returns(held);

    GlowRelight.Follow(be, 16, 0, Cell);

    client.Received(removals).RemoveBlockLight(Arg.Any<byte[]>(), Cell);
  }

  // Fails under "BlockEntityMoltenCanal.FromTreeAttributes without Follow": the client reads the server's exchange
  // before the tree arrives, with the glow it still holds.
  [Fact]
  public void A_canal_that_fills_lights_the_clients_map_after_the_servers_early_packet() {
    var world = new TestWorld();
    var pos = new BlockPos(48, 48, 48);
    var block = new Block {
      BlockId = 1,
      Code = new AssetLocation("iiex:molten-canal"),
    };
    BlockEntityMoltenCanal twin = new() {
      Pos = pos,
      Block = block,
      Api = world.ClientApi,
    };
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    var lit = new TwinLit(twin) { BlockId = 1 };
    client.GetBlock(pos).Returns(lit);
    var rig = new LightRig(client, [new Block { BlockId = 0 }, lit]);
    rig.SetBlock(pos, 1);
    client
      .When(a => a.ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>()))
      .Do(ci => rig.SameBlockExchange(ci.Arg<BlockPos>(), ci.Arg<int>()));
    var tree = new TreeAttribute();
    twin.ToTreeAttributes(tree);
    tree.SetInt("glow", 24);

    rig.SameBlockExchange(pos, 1);
    Assert.Equal(0, rig.Light(pos));
    twin.FromTreeAttributes(tree, world.ClientApi.World);

    Assert.Equal(24, rig.Light(pos));
  }

  private sealed class TwinLit(BlockEntityMoltenCanal twin) : Block {
    public override byte[] GetLightHsv(
      IBlockAccessor blockAccessor,
      BlockPos pos,
      ItemStack? stack = null
    ) => [8, 7, twin.LitGlow];
  }

  // Fails when Clear removes the light from fewer cells than were lit (mutant: Clear takes it from the first cell only).
  [Fact]
  public void Clear_takes_the_light_out_of_every_cell_and_zeroes_the_level() {
    var (be, world) = Stand(true);
    BlockPos other = new(3, 5, 5);
    byte lit = 16;

    GlowRelight.Clear(be, new GlowHold(), ref lit, Cell, other);

    ReceivedRemoval(world.Api.World.BlockAccessor, 16, Cell);
    ReceivedRemoval(world.Api.World.BlockAccessor, 16, other);
    Assert.Equal(0, lit);
  }

  // Fails when Clear removes a light that was never lit (mutant: the lit > 0 test removed).
  [Fact]
  public void Clear_sends_nothing_for_a_dark_block() {
    var (be, world) = Stand(true);
    byte lit = 0;

    GlowRelight.Clear(be, new GlowHold(), ref lit, Cell);

    world
      .Api.World.BlockAccessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
  }

  // Fails when Clear acts on the client (mutant: the server test removed): the server's removal reaches the client in
  // its own packet.
  [Fact]
  public void Clear_leaves_a_client_block_alone() {
    var (be, world) = Stand(false);
    byte lit = 16;

    GlowRelight.Clear(be, new GlowHold(), ref lit, Cell);

    world
      .ClientApi.World.BlockAccessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    Assert.Equal(16, lit);
  }

  // Fails when Clear leaves a pending fall's re-check running (mutant: the hold.End call removed).
  [Fact]
  public void Clear_ends_the_pending_fall_of_the_hold() {
    var (be, world) = Stand(true);
    var hold = new GlowHold();
    int rechecks = 0;
    byte lit = 16;
    Assert.Equal(16, hold.Held(be, 0, lit, () => rechecks++));
    world.FireBlockEntityTicks();
    Assert.Equal(1, rechecks);

    GlowRelight.Clear(be, hold, ref lit, Cell);
    world.FireBlockEntityTicks();

    Assert.Equal(1, rechecks);
  }
}
