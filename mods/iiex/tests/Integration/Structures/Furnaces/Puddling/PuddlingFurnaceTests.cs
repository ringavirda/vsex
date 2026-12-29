using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling furnace's layout as the hearth anchors it: the flue, the firebox cells and the top of the
/// stack.</summary>
public class PuddlingFurnaceTests {
  private static ExBlockDef Def() =>
    BlockPuddlingHearth.Definitions("iiex").Single();

  [Fact]
  // Fails when the drawn flue is not the three courses at x 3, z -1 from y 1 to y 3 (mutant: layer 3's A as n).
  public void Puddling_flue_is_drawn_up_to_the_lowest_ring_course() {
    List<Vec3i> flue = RoleCellsOf(Def(), FurnaceCellRoles.Flue);

    Assert.Equal(
      Enumerable.Range(1, 3).Select(y => new Vec3i(3, y, -1)),
      flue.OrderBy(c => c.Y)
    );
  }

  [Fact]
  // Fails when the firebox cells stand anywhere but (-2, 1, -1) and (-2, 1, 0) (mutant: Origin(-4, -2)).
  public void Puddling_firebox_cells_stand_over_the_firebox_part() {
    List<Vec3i> firebox = RoleCellsOf(Def(), FurnaceCellRoles.Firebox);

    Assert.Equal(
      [new Vec3i(-2, 1, -1), new Vec3i(-2, 1, 0)],
      firebox.OrderBy(c => c.Z)
    );
  }

  // Fails when the furnace looks its damper up at any cell but the one over the stack's top flue cell, y 11: the
  // toggle never reaches the furnace's draught (mutant: StackTopCell left at the highest drawn flue cell).
  [Fact]
  public void The_damper_resolves_through_the_parts_own_filler_cell() {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      Def(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );

    BlockEntityPuddlingTop damper = SeatChimney(rig, "north", 9, 9);
    damper.Toggle();
    rig.Complete();

    Assert.True(furnace.StructureComplete, "the furnace did not complete");
    Assert.False((bool)ReflectionHelpers.GetProperty(furnace, "DamperOpen")!);

    damper.Toggle();

    Assert.True((bool)ReflectionHelpers.GetProperty(furnace, "DamperOpen")!);
  }

  // Fails when the cinder spout's surface stands off the lining top (y 16.75), starts at the plate's face instead of
  // inside the hole, runs past the lip or stays after the cinder stops.
  [Fact]
  public void The_cinder_run_lays_a_surface_on_the_spout_to_the_lip() {
    var furnace = new BlockEntityPuddlingFurnace();
    Stand(
      furnace,
      Def(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    furnace.Block.Attributes = new JsonObject(
      (JObject)Def().ToJson()["attributes"]!
    );
    var stream = (MoltenStream)MoltenFlowGuards.PortStream(furnace, "_tap");
    Assert.Null(furnace.Surface);

    stream.Update(true, "game:ingot-iron", 1400f);

    Cuboidf surface = furnace.Surface!;
    Assert.Equal(21f, surface.Z2);
    Assert.Equal(0f, surface.Z1);
    Assert.Equal(16.75f, surface.Y1);
    Assert.Equal(17.28f, surface.Y2, 0.0001f);

    stream.Update(false, "", 0f);
    Assert.Null(furnace.Surface);
  }
}
