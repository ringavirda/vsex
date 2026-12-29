using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What each sand casting flask draws at each construction stage, measured on the client twin's tesselation.</summary>
public class SandBedDrawTests {
  private static void SetStage(TestWorld world, BlockPos at, int completed) =>
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          world.GetBlockEntity(at)!.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage = completed;

  private static void AssertGrowing(List<int> vertices) {
    Assert.True(vertices[0] > 0, "nothing drawn at stage 0");
    for (int i = 1; i < vertices.Count; i++)
      Assert.True(
        vertices[i] > vertices[i - 1],
        $"stage {i} draws {vertices[i]} vertices after {vertices[i - 1]}"
      );
  }

  private static int BedVertices(
    int stage,
    params (int Slot, BedSlotState State)[] carved
  ) {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    world.ClientTesselates = true;
    SandBedBoxesTests.PlaceBed(world, 0, 3, stage);
    var bed = (BlockEntitySandCastingBed)
      world.GetBlockEntity(SandBedBoxesTests.Origin)!;
    foreach ((int slot, BedSlotState state) in carved)
      Assert.True(bed.Carve(SandBedLayout.Slots[slot], state));
    return DrawnCell.Of(world, SandBedBoxesTests.Origin).Vertices;
  }

  // Fails when the bed's shape selection stops matching the elements the stage adds (a "Base/*" that names
  // an element the shape lacks leaves the bed empty) or the entity stops drawing the built elements.
  [Fact]
  public void The_finished_bed_draws_its_base_and_rows_and_runners() {
    Assert.True(BedVertices(0) > 0, "nothing drawn");
  }

  // Fails when the construction behaviour pools the built stages beside the entity's own mesh.
  [Fact]
  public void The_bed_is_drawn_once() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    world.ClientTesselates = true;
    SandBedBoxesTests.PlaceBed(world, 0, 3, 0);

    Assert.Single(DrawnCell.Of(world, SandBedBoxesTests.Origin).Meshes);
  }

  // Fails when the carve branch of the entity's element list is dropped: a carved slot then draws as
  // sand and the bed's vertex count does not move.
  [Fact]
  public void Each_carved_slot_draws_its_channel_in_place_of_the_sand() {
    int sand = BedVertices(0);
    for (int i = 0; i < SandBedLayout.Slots.Length; i++) {
      BedSlot slot = SandBedLayout.Slots[i];
      BedSlotState state = slot.IsMain
        ? BedSlotState.Runner
        : BedSlotState.Mold;
      Assert.NotEqual(sand, BedVertices(0, (i, state)));
    }
  }

  // Fails when a synced slot change asks for no chunk redraw, or a sync that changes no slot asks for one.
  [Fact]
  public void A_synced_carve_marks_the_bed_for_a_redraw() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    SandBedBoxesTests.PlaceBed(world, 0, 3, 0);
    var bed = (BlockEntitySandCastingBed)
      world.GetBlockEntity(SandBedBoxesTests.Origin)!;
    ClientTwin twin = ClientTwin.Stand(world, bed)[0];
    IBlockAccessor client = twin.Twin.Api.World.BlockAccessor;
    client.ClearReceivedCalls();

    Assert.True(bed.Carve(SandBedLayout.Slots[0], BedSlotState.Runner));
    bed.MarkDirty();
    twin.Sync();
    bed.MarkDirty();
    twin.Sync();

    client.Received(1).MarkBlockDirty(SandBedBoxesTests.Origin);
  }

  // Fails when the floor and pit flasks' element lists stop drawing (a group the shape lacks draws nothing).
  [Theory]
  [InlineData(1)]
  [InlineData(3)]
  public void The_floor_and_pit_flasks_draw_when_placed(int depth) {
    var (world, player) = FlaskPitTests.Stand();
    world.ClientTesselates = true;
    BlockPos at = FlaskPitTests.Place(
      world,
      player,
      FlaskPitTests.FloorDiagram,
      2,
      2,
      depth
    );
    Assert.True(DrawnCell.Of(world, at).Vertices > 0);
  }

  // Fails when the long flask stops handing its built stage to the layer's still body.
  // Stage 6 of 0 to 7 pays the cope castings and shows nothing; stage 7 hangs the cope, its gear in the body.
  [Fact]
  public void The_long_flask_draws_its_bed_and_grows_through_every_stage() {
    var drawn = new List<int>();
    for (int s = 0; s <= 7; s++) {
      TestWorld world = LongFlaskBoxesTests.StandPlaced();
      world.ClientTesselates = true;
      LongFlaskBoxesTests.Place(world, 0, 4);
      SetStage(world, SandBedBoxesTests.Origin, s);
      drawn.Add(DrawnCell.Of(world, SandBedBoxesTests.Origin).Vertices);
    }
    Assert.True(drawn[0] > 0, "nothing drawn at stage 0");
    for (int s = 1; s < drawn.Count; s++)
      if (s == 6)
        Assert.Equal(drawn[5], drawn[s]);
      else
        Assert.True(
          drawn[s] > drawn[s - 1],
          $"stage {s} draws {drawn[s]} vertices after {drawn[s - 1]}"
        );
  }

  // Fails when the small flask's shape stops drawing.
  [Fact]
  public void The_small_flask_draws_its_board() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    world.ClientTesselates = true;
    ExBlockDef def = BlockSandCastingSmallFlask.Definitions("iiex").Single();
    foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
      world.DefineBlock(def, variant);
    world.Place(
      SandBedBoxesTests.Origin,
      world.World.GetBlock(new AssetLocation("iiex:casting-smallflask-n"))
    );
    Assert.True(DrawnCell.Of(world, SandBedBoxesTests.Origin).Vertices > 0);
  }
}
