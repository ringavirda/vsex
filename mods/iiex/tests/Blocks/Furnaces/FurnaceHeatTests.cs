using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FireboxTickTests;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins a firebox furnace fired by a source of heat that is not one of its fuel beds.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceHeatTests {
  private const double Second = FurnaceClock.Second;

  private sealed class Burner(BlockEntity be)
    : BlockEntityBehavior(be),
      IFurnaceHeat {
    public float Share = 1f;
    public bool Heat = true;
    public int Asked;
    public bool Lit;

    public bool HasHeat => Heat;

    public float Give(HeatAsk ask) {
      Asked++;
      return Share;
    }

    public void SetLit(bool lit) => Lit = lit;
  }

  private sealed class BurnerBox : BlockEntityFirebox, IFurnaceHeat {
    public int Asked;

    public bool HasHeat => true;

    public float Give(HeatAsk ask) {
      Asked++;
      return 1f;
    }

    public void SetLit(bool lit) { }
  }

  private static void Tick(BlockEntityFurnaceCore be, double hours) =>
    FurnaceClock.RunHours(be, hours);

  private static float Temp(BlockEntityFurnaceCore be) =>
    (float)ReflectionHelpers.GetProperty(be, "_internalTemp")!;

  private static float CatchTemp(BlockEntityFurnaceCore be) =>
    (float)ReflectionHelpers.GetProperty(be, "CatchTemp")!;

  private static BlockEntity At(StructureRig rig, BlockPos pos) =>
    rig.World.Accessor.GetBlockEntity(pos)!;

  private static BlockEntity Filler(
    StructureRig rig,
    BlockEntityFireboxFurnace furnace
  ) => At(rig, furnace.FireboxCells[0]);

  private static BlockEntity Part(
    StructureRig rig,
    BlockEntityFireboxFurnace furnace
  ) => At(rig, ((BlockEntityStructureFiller)Filler(rig, furnace)).Principal!);

  private static Burner Seat(BlockEntity host, float share = 1f) {
    var burner = new Burner(host) { Share = share };
    host.Behaviors.Add(burner);
    return burner;
  }

  /// <summary>A puddling furnace burnt out of its beds and lit again from a burner on its firebox part.</summary>
  private static (
    BlockEntityPuddlingFurnace Furnace,
    StructureRig Rig,
    Burner Burner
  ) FiredByBurner(float share) {
    var (furnace, rig) = LoadedPuddler();
    Tick(furnace, Second);
    SpendBeds(furnace);
    Tick(furnace, Second);
    Assert.False(furnace.Lit);
    Burner burner = Seat(Part(rig, furnace), share);
    Assert.True(furnace.TryIgnite());
    return (furnace, rig, burner);
  }

  // Fails when the principal of a filler is not looked at, when a source found through both cells is listed twice,
  // or when FireShare stays 1.
  [Fact]
  public void A_burner_on_the_firebox_heats_a_furnace_with_no_fuel_by_the_share_it_meets() {
    var (full, _, whole) = FiredByBurner(1f);
    var (half, _, partial) = FiredByBurner(0.5f);
    Assert.Equal(2, full.FireboxCells.Count);
    Tick(half, Second);
    int before = partial.Asked;
    Tick(half, Second);
    Assert.Equal(before + 1, partial.Asked);

    Tick(full, 3);
    Tick(half, 3);

    Assert.True(full.Lit);
    Assert.True(half.Lit);
    Assert.True(whole.Lit);
    Assert.True(partial.Lit);
    Assert.True(Temp(full) > 1000f, $"full {Temp(full)}");
    Assert.InRange(Temp(half), 300f, Temp(full) - 100f);
  }

  // Fails when DeriveState keeps a fire fed nothing, when the hot chamber relights it, or when a held flame does not
  // reset the share.
  [Fact]
  public void A_burner_that_gives_nothing_lets_the_fire_go_out_until_a_flame_is_held() {
    var (furnace, _, burner) = FiredByBurner(0f);

    Tick(furnace, 2 * Second);

    Assert.False(furnace.Lit);
    Assert.False(burner.Lit);
    Assert.True(Temp(furnace) >= CatchTemp(furnace));
    int asked = burner.Asked;
    Tick(furnace, 10 * Second);
    Assert.False(furnace.Lit);
    Assert.Equal(asked, burner.Asked);

    burner.Share = 1f;
    Assert.True(furnace.TryIgnite());
    Tick(furnace, 2 * Second);
    Assert.True(furnace.Lit);
    Assert.NotEqual(FurnaceState.Idle, furnace.State);
  }

  // Fails when the share is not forgotten once no source has heat.
  [Fact]
  public void A_burner_that_ran_dry_catches_from_the_chamber_again() {
    var (furnace, _, burner) = FiredByBurner(0f);
    Tick(furnace, 2 * Second);
    Assert.False(furnace.Lit);

    burner.Heat = false;
    Tick(furnace, Second);
    burner.Heat = true;
    burner.Share = 1f;
    Tick(furnace, 2 * Second);

    Assert.True(furnace.Lit);
  }

  // Fails when a charged bed does not catch from the chamber after a starved source, or when catching does not reset
  // the share, or when the burner is asked before the beds.
  [Fact]
  public void A_bed_charged_after_a_starved_burner_catches_and_is_drawn_on_first() {
    var (furnace, _, burner) = FiredByBurner(0f);
    Tick(furnace, 2 * Second);
    Assert.False(furnace.Lit);

    BEBehaviorFuelBed bed = BedsOf(furnace).First();
    var coke = new ItemStack(
      furnace.Api.World.GetItem(new AssetLocation("game:coke")),
      4
    );
    Assert.Equal(4, bed.TryAdd(coke, 4));
    int asked = burner.Asked;
    Tick(furnace, 3 * Second);

    Assert.True(furnace.Lit);
    Assert.NotEqual(FurnaceState.Idle, furnace.State);
    Assert.Equal(asked, burner.Asked);
  }

  // Fails when the cell's own entity is not looked at.
  [Fact]
  public void A_burner_hosted_on_a_firebox_filler_is_a_source() {
    var (furnace, rig) = LoadedPuddler();
    Tick(furnace, Second);
    Burner burner = Seat(Filler(rig, furnace));
    SpendBeds(furnace);

    Tick(furnace, 3 * Second);

    Assert.True(furnace.Lit);
    Assert.True(burner.Asked > 0);
  }

  // Fails when only behaviours are taken and not a block entity that is a source itself.
  [Fact]
  public void A_block_entity_in_a_firebox_cell_is_a_source() {
    var furnace = new BlockEntityHeatingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    FurnaceLayoutRig.LoadFireboxes(rig, furnace, 0, lit: false);
    BlockPos cell = furnace.FireboxCells[0];
    var box = new BurnerBox { Pos = cell.Copy() };
    ReflectionHelpers.SetField(
      box,
      "Behaviors",
      new List<BlockEntityBehavior> { new BEBehaviorFuelBed(box) }
    );
    rig.Occupy(cell, rig.World.Accessor.GetBlock(cell), box);

    Assert.True(furnace.TryIgnite());
    Tick(furnace, 2 * Second);

    Assert.True(furnace.Lit);
    Assert.True(box.Asked > 0);
  }
}
