using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sand casting bed's block light: one cell near the middle of the pit glows from the hottest liquid
/// slot, in the canal's steps and with the glow hold.</summary>
public class SandBedGlowTests {
  private const string Pig = BlockEntitySandCastingBed.PigIronCode;

  private sealed record Rig(
    TestWorld World,
    BlockSandCastingBed Block,
    BlockEntitySandCastingBed Bed
  );

  private static Rig Stand() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem(Pig, 1500f);
    world.RegisterItem("game:burnedbrick-black");
    world.RegisterItem("iiex:greensand");
    world.Register(
      TestBlocks.Configure(
        new Block(),
        "game:sand-andesite",
        9091,
        ("rock", "andesite")
      )
    );
    BlockSandCastingBed block = SandBedBoxesTests.PlaceBed(world, 0, 3, 0);
    var bed = (BlockEntitySandCastingBed)
      world.GetBlockEntity(SandBedBoxesTests.Origin)!;
    return new Rig(world, block, bed);
  }

  private static BEBehaviorMoltenCell Home(Rig rig, int row) =>
    rig
      .World.GetBlockEntity(rig.Bed.HomeOf(new BedSlot(row))!)!
      .GetBehavior<BEBehaviorMoltenCell>()!;

  private static void Fill(Rig rig, int row, float temperature) {
    BEBehaviorMoltenCell cell = Home(rig, row);
    cell.ClearContents();
    cell.PushMetalRaw(100, Pig, temperature, rig.World.World);
  }

  private static void Tick(Rig rig) =>
    ReflectionHelpers.Invoke(rig.Bed, "OnServerTick", 1f);

  private static byte LightAt(Rig rig, BlockPos pos) =>
    rig.World.GetBlock(pos).GetLightHsv(rig.World.Accessor, pos)[2];

  // Fails when the light reads a fixed 0, or is given to a cell other than the one named near the pit's middle.
  [Fact]
  public void A_bed_with_one_liquid_row_lights_one_cell_in_the_hottest_step() {
    Rig rig = Stand();
    BlockPos lit = rig.Block.LightCell(SandBedBoxesTests.Origin);
    Fill(rig, 2, 1600f);
    Fill(rig, 4, 1250f);

    Tick(rig);

    byte want = HeatGlow.Light(1600f);
    Assert.True(want > 0);
    Assert.Equal(want, rig.Bed.LitGlow);
    Assert.Equal(want, LightAt(rig, lit));
    foreach (BedSlot slot in SandBedLayout.Slots)
      Assert.Equal(0, LightAt(rig, rig.Bed.HomeOf(slot)!));
    Assert.Equal(0, LightAt(rig, SandBedBoxesTests.Origin));
  }

  // Fails when the hold is gone and the bed goes dark at once, or when a set slot keeps the light past the hold.
  [Fact]
  public void A_fully_set_bed_goes_dark_after_the_hold() {
    Rig rig = Stand();
    BlockPos lit = rig.Block.LightCell(SandBedBoxesTests.Origin);
    Fill(rig, 2, 1600f);
    Tick(rig);
    byte glow = rig.Bed.LitGlow;
    Assert.True(glow > 0);

    BEBehaviorMoltenCell cell = Home(rig, 2);
    cell.ClearContents();
    cell.PushMetalRaw(100, Pig, 900f, rig.World.World);
    cell.UpdateThermal(rig.World.World);
    Assert.True(cell.Solidified);

    Tick(rig);
    rig.World.AdvanceHours(GlowHold.Hours / 2);
    Tick(rig);
    Assert.Equal(glow, rig.Bed.LitGlow);
    Assert.Equal(glow, LightAt(rig, lit));

    rig.World.AdvanceHours(GlowHold.Hours);
    Tick(rig);
    Assert.Equal(0, rig.Bed.LitGlow);
    Assert.Equal(0, LightAt(rig, lit));
  }

  // Fails when the client's bed takes the glow from its tree without lighting its cell (mutant: the Follow call of
  // BlockEntitySandCastingBed.FromTreeAttributes removed).
  [Fact]
  public void A_glow_from_the_tree_lights_the_clients_cell() {
    Rig rig = Stand();
    BlockPos lit = rig.Block.LightCell(SandBedBoxesTests.Origin);
    var tree = new TreeAttribute();
    rig.Bed.ToTreeAttributes(tree);
    tree.SetInt("glow", 16);
    rig.Bed.Api = rig.World.ClientApi;
    IBlockAccessor client = rig.World.ClientApi.World.BlockAccessor;
    int id = client.GetBlock(lit).BlockId;
    client.ClearReceivedCalls();

    rig.Bed.FromTreeAttributes(tree, rig.World.ClientApi.World);

    client.Received(1).ExchangeBlock(id, lit);
  }

  // Fails when a broken bed leaves its light (mutant: the GlowRelight.Clear call of
  // BlockEntitySandCastingBed.OnBlockRemoved removed) or takes it from the principal's cell and not the lit one.
  [Fact]
  public void A_broken_bed_takes_its_light_out_of_the_lit_cell() {
    Rig rig = Stand();
    BlockPos lit = rig.Block.LightCell(SandBedBoxesTests.Origin);
    Fill(rig, 2, 1600f);
    Tick(rig);
    byte glow = rig.Bed.LitGlow;
    Assert.True(glow > 0);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Bed.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(rig.World.Accessor, glow, lit);
    Assert.Equal(0, rig.Bed.LitGlow);
  }
}
