using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockStructures.Boiler;
using PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Xunit;
using BoilerState = PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// Boilers a published server saved with construction stages left, their walls standing and their
/// structure recorded complete: a player pays the stages left and the boiler makes steam.
/// </summary>
public class HalfBuiltBoilerTests {
  private static readonly IReadOnlyDictionary<string, RecordedCell> Recorded =
    RecordedCells.Of("ppex", "half-built");

  private static readonly Lazy<RecordedCells> Loaded = new();

  /// <summary>The structure monitor's interval in milliseconds.</summary>
  private const int MonitorMs = 3000;

  // Fails when a load drops the paid stage, when the recorded flag keeps an unfinished boiler
  // complete, or when the stages left cannot be paid.
  [Theory]
  [InlineData("boilers 0,40,90", 1, 180, "iron")]
  [InlineData("boilers 28,40,90", 2, 270, "iron")]
  [InlineData("boilers 56,40,90", 2, 0, "steel")]
  public void A_recorded_half_built_boiler_is_finished_and_steams(
    string from,
    int stage,
    int layoutAngle,
    string metal
  ) {
    RecordedCells cells = Loaded.Value;
    TestWorld world = cells.World;
    RecordedCell cell = Recorded[from];
    TreeAttribute tree = cells.Place(cell);
    Assert.True(tree.GetBool("structureComplete"));
    var boiler = (BlockEntityBoiler)cells.Load(cell, tree);
    var construction = boiler.GetBehavior<ExRightClickConstructable>()!;
    Assert.Equal(stage, construction.CurrentCompletedStage);

    StructureRig rig = StructureRig.Around(world, boiler, layoutAngle).Raise();
    world.AdvanceBlockEntityTime(MonitorMs);
    Assert.False(boiler.StructureComplete);

    TestPlayer player = world.Player("builder");
    player.GameMode = EnumGameMode.Survival;
    string[] bill =
    [
      $"game:metalplate-{metal}",
      $"game:metalnailsandstrips-{metal}",
      $"game:rod-{metal}",
      "game:burnedbrick-fire",
    ];
    for (int i = 0; i < bill.Length; i++) {
      Item item =
        world.GetItem(new AssetLocation(bill[i]))
        ?? world.RegisterItem(bill[i]);
      item.Variant = new RelaxedReadOnlyDictionary<string, string>(
        new Dictionary<string, string> { ["metal"] = metal }
      );
      player.Hotbar[i].Itemstack = new ItemStack(item, 64);
    }
    for (int next = stage + 1; next <= construction.StageCount; next++) {
      Assert.True(player.Interact(boiler.Pos));
      Assert.Equal(next, construction.CurrentCompletedStage);
    }

    Assert.True(rig.AwaitCompletion(), rig.MissingReport);
    Assert.Equal(metal, construction.StoredVariant("metal"));

    var fuel = ((BlockBoiler)boiler.Block).FuelWorldPos(boiler.Pos);
    world.Place(
      fuel,
      cells.BlockOf(new AssetLocation("game:coalpile")),
      BoilerFakes.BurningPile(fuel)
    );
    ReflectionHelpers.SetField(boiler, "_waterVolume", 400f);
    world.AdvanceBlockEntityTime(
      1000 * ((int)PpexValues.BoilerHeatUpSeconds + 10)
    );

    Assert.Equal(
      BoilerState.Boiling,
      ReflectionHelpers.GetField(boiler, "_state")
    );
    Assert.True((float)ReflectionHelpers.GetField(boiler, "_steamVolume")! > 0);
  }
}
