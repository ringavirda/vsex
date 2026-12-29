using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The molten bath's glow at the door's opening and the bed while a door stands open, and the relight that
/// takes it out when the door shuts.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingGlowDoorTests {
  private static readonly BlockPos Origin = new(48, 48, 48);
  private static readonly byte[] Lit = [8, 7, 24];
  private const int FillerId = 3;

  private sealed class Bath {
    public TestWorld World { get; } = new();
    public BlockEntityPuddlingFurnace Server { get; }
    public ClientTwin Client { get; }
    public BlockPuddlingHearth Principal { get; }
    public BlockPos[] Cells { get; }
    public BlockPos Door => Cell(0, 1, 0);

    public Bath(string side = "north") {
      World.World.Side.Returns(EnumAppSide.Server);
      World.World.ElapsedMilliseconds.Returns(60_000L);
      Principal = new BlockPuddlingHearth();
      Server = new BlockEntityPuddlingFurnace {
        Pos = Origin.Copy(),
        Block = TestBlocks.Configure(
          Principal,
          $"iiex:furnace-puddlinghearth-{side[0]}",
          1,
          ("type", "puddlinghearth"),
          ("side", side)
        ),
      };
      World.Place(Server.Pos, Server.Block, Server);
      World.Attach(Server);
      Assert.True(Server.Hearth.TryFettle());
      for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
        for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
          Assert.True(Server.Hearth.TryChargePig(row));
      Assert.True(Server.Hearth.MeltDown(1f));
      ReflectionHelpers.SetProperty(Server, "_internalTemp", 1400f);
      Client = ClientTwin.Stand(World, Server)[0];
      Client.Sync();
      var filler = new Block { BlockId = FillerId };
      Cells = PuddlingHearthLayout
        .GlowCells()
        .Select(l => Cell(l.X, l.Y, l.Z))
        .ToArray();
      foreach (BlockPos cell in Cells) {
        Accessor.GetBlock(cell).Returns(filler);
        ClientAccessor.GetBlock(cell).Returns(filler);
      }
      ClientAccessor
        .GetLightLevel(Arg.Any<BlockPos>(), EnumLightLevelType.OnlyBlockLight)
        .Returns(_ => ClientLight);
    }

    /// <summary>The block light the client's map holds at every cell: full until the server's removal packet has
    /// been answered.</summary>
    public int ClientLight { get; set; } = 24;

    public IBlockAccessor Accessor => World.Api.World.BlockAccessor;

    public IBlockAccessor ClientAccessor => World.ClientApi.World.BlockAccessor;

    public BlockPos Cell(int x, int y, int z) =>
      ExOrientation.GlobalPos(Origin, x, y, z, Principal.StructureAngle);

    public void Expire() {
      World.AdvanceHours(GlowHold.Hours + 0.01);
      Server.RelightGlow();
      Client.Sync();
    }

    public byte Light(BlockPos cell) =>
      Principal.GetFillerLightHsv(Accessor, Origin, cell, null)[2];
  }

  private static void ReceivedRemoval(IBlockAccessor accessor, BlockPos cell) =>
    accessor
      .Received(1)
      .RemoveBlockLight(Arg.Is<byte[]>(h => h.SequenceEqual(Lit)), cell);

  private static void ReceivedNoExchange(IBlockAccessor accessor) =>
    accessor.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());

  // Fails when the server's relight drops the removal of the last lit light: a shut door stays lit.
  [Fact]
  public void Shutting_a_door_on_a_molten_bath_puts_the_light_out_at_the_door_cell() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    Assert.Equal(24, bath.Server.GlowLightLevel);
    bath.Accessor.ClearReceivedCalls();

    bath.Server.ToggleMain();
    bath.Expire();

    Assert.Equal(0, bath.Server.GlowLightLevel);
    ReceivedRemoval(bath.Accessor, bath.Door);
    ReceivedNoExchange(bath.Accessor);
  }

  // Fails when a door that opens again leaves its cell dark, or relights it more than once or by a removal.
  [Fact]
  public void Opening_a_shut_door_lights_the_door_cell_once_on_both_sides() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    bath.Client.Sync();
    bath.Server.ToggleMain();
    bath.Expire();
    bath.Accessor.ClearReceivedCalls();
    bath.ClientAccessor.ClearReceivedCalls();

    bath.Server.ToggleMain();
    bath.Client.Sync();

    Assert.Equal(24, bath.Light(bath.Door));
    foreach (
      IBlockAccessor accessor in new[] { bath.Accessor, bath.ClientAccessor }
    ) {
      accessor.Received(1).ExchangeBlock(FillerId, bath.Door);
      accessor
        .DidNotReceive()
        .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    }
  }

  // Fails when the client's cell lookup reads the north layout before it has loaded its structure: an east hearth
  // relights the bed cells of a north one.
  [Fact]
  public void The_client_twin_of_an_east_hearth_relights_the_east_bed_cells() {
    var bath = new Bath("east");
    BlockPos[] northBed = new Bath().Cells;
    Assert.NotEqual(northBed[1], bath.Cells[1]);
    bath.Server.ToggleMain();
    bath.Client.Sync();
    bath.ClientAccessor.ClearReceivedCalls();

    bath.Server.ToggleMain();
    bath.Expire();

    foreach (BlockPos cell in bath.Cells)
      ReceivedRemoval(bath.ClientAccessor, cell);
    ReceivedNoExchange(bath.ClientAccessor);
  }

  // Fails when the client's FromTreeAttributes drops its own relight: the client keeps the light after a shut.
  [Fact]
  public void The_client_twin_relights_on_its_own_glow_change() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    bath.Client.Sync();
    var twin = (BlockEntityPuddlingFurnace)bath.Client.Twin;
    Assert.Equal(24, twin.GlowLightLevel);
    bath.ClientAccessor.ClearReceivedCalls();

    bath.Server.ToggleMain();
    bath.Expire();

    Assert.Equal(0, twin.GlowLightLevel);
    ReceivedRemoval(bath.ClientAccessor, bath.Door);
    ReceivedNoExchange(bath.ClientAccessor);
  }

  // Fails when the client takes the light out again after the server's removal packet has (mutant: the light level
  // test of GlowRelight.Follow dropped).
  [Fact]
  public void The_client_twin_removes_nothing_the_servers_packet_has_taken_out() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    bath.Client.Sync();
    bath.ClientAccessor.ClearReceivedCalls();
    bath.ClientLight = 0;

    bath.Server.ToggleMain();
    bath.Expire();

    Assert.Equal(
      0,
      ((BlockEntityPuddlingFurnace)bath.Client.Twin).GlowLightLevel
    );
    bath.ClientAccessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    ReceivedNoExchange(bath.ClientAccessor);
  }

  // Fails when the relight runs without a glow change: a second sync or a second open door relights every cell.
  [Fact]
  public void No_relight_without_a_change() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    bath.Client.Sync();
    bath.Accessor.ClearReceivedCalls();
    bath.ClientAccessor.ClearReceivedCalls();

    bath.Client.Sync();
    bath.Server.ToggleSmall();

    foreach (
      IBlockAccessor accessor in new[] { bath.Accessor, bath.ClientAccessor }
    ) {
      accessor
        .DidNotReceive()
        .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
      accessor
        .DidNotReceive()
        .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
    }
  }

  // Fails when the door cell lights without a door open.
  [Fact]
  public void The_door_cell_lights_only_with_a_door_open_on_a_molten_bath() {
    var bath = new Bath();
    Assert.Equal(0, bath.Light(bath.Door));

    bath.Server.ToggleMain();
    Assert.Equal(
      Lit,
      bath.Principal.GetFillerLightHsv(bath.Accessor, Origin, bath.Door, null)
    );

    bath.Server.ToggleMain();
    bath.Expire();
    Assert.Equal(0, bath.Light(bath.Door));
  }

  // Fails when a bed cell lights without a door open, or does not light with one.
  [Fact]
  public void The_bed_glows_only_with_a_door_open() {
    var bath = new Bath();
    BlockPos[] bed =
    [
      new(48, 48, 47),
      new(49, 48, 47),
      new(48, 49, 47),
      new(49, 49, 47),
    ];
    Assert.Contains(bed, c => c.Equals(bath.Server.BedCell));
    Assert.Equal(
      bed.Append(bath.Door).OrderBy(c => c.ToString()),
      bath.Cells.OrderBy(c => c.ToString())
    );
    Assert.All(bed, c => Assert.Equal(0, bath.Light(c)));

    bath.Server.ToggleSmall();
    Assert.All(bed, c => Assert.Equal(24, bath.Light(c)));

    bath.Server.ToggleSmall();
    bath.Expire();
    Assert.All(bed, c => Assert.Equal(0, bath.Light(c)));
  }

  // Fails when a cell that is no door or bed cell lights.
  [Fact]
  public void A_cell_beside_the_opening_stays_dark_with_a_door_open() {
    var bath = new Bath();
    bath.Server.ToggleMain();

    Assert.Equal(0, bath.Light(bath.Cell(1, 1, 0)));
    Assert.Equal(0, bath.Light(bath.Cell(0, 0, 1)));
  }

  // Fails when the principal's own cell emits again.
  [Fact]
  public void The_principal_no_longer_emits() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    Assert.Equal(24, bath.Server.GlowLightLevel);

    byte[] hsv = bath.Principal.GetLightHsv(bath.Accessor, Origin);

    Assert.Equal(0, hsv[2]);
  }

  // Fails when a broken hearth leaves its door and bed cells lit (mutant: the GlowRelight.Clear call of
  // BlockEntityPuddlingFurnace.OnBlockRemoved removed) or takes the light from fewer cells than it lit.
  [Fact]
  public void A_broken_lit_hearth_takes_its_light_out_of_every_glow_cell() {
    var bath = new Bath();
    bath.Server.ToggleMain();
    Assert.Equal(24, bath.Server.GlowLightLevel);
    bath.Accessor.ClearReceivedCalls();

    bath.Server.OnBlockRemoved();

    foreach (BlockPos cell in bath.Cells)
      ReceivedRemoval(bath.Accessor, cell);
    Assert.Equal(0, bath.Server.LitGlow);
  }
}
