using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>A furnace whose production tick changes only what its mesh does not draw syncs its block entity
/// without a redraw packet: an out furnace cooling a degree a tick sends none.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceRedrawTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The syncs a furnace asked for, and how many of them asked the client to redraw.</summary>
  private sealed class Marks {
    public int Syncs;
    public int Redraws;

    public void Note(bool redraw) {
      Syncs++;
      if (redraw)
        Redraws++;
    }
  }

  private sealed class CountedCupola : BlockEntityCupolaFurnace {
    public readonly Marks Marks = new();

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Marks.Note(redrawOnClient);
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  private sealed class CountedPuddler : BlockEntityPuddlingFurnace {
    public readonly Marks Marks = new();

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Marks.Note(redrawOnClient);
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  private sealed class CountedCrucible : BlockEntityCrucibleFurnace {
    public readonly Marks Marks = new();

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Marks.Note(redrawOnClient);
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  private sealed class CountedHeating : BlockEntityHeatingFurnace {
    public readonly Marks Marks = new();

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Marks.Note(redrawOnClient);
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  /// <summary>Puts <paramref name="core"/> out at 900 C, runs ten one-second ticks and returns its marks over them.</summary>
  private static Marks CoolTen(BlockEntityFurnaceCore core, Marks marks) {
    ReflectionHelpers.SetProperty(core, "_internalTemp", 900f);
    Assert.Equal(FurnaceState.Idle, core.State);
    marks.Syncs = 0;
    marks.Redraws = 0;

    FurnaceClock.RunHours(core, 10 * FurnaceClock.Second);

    Assert.True(core.InternalTemperature < 900f, "the chamber did not cool");
    return marks;
  }

  // Fails when BlockEntityCupolaFurnace.DrawnKey is removed: every cooling tick sends a redraw.
  [Fact]
  public void A_cooling_cupola_syncs_without_a_redraw() {
    var core = new CountedCupola();
    Stand(
      core,
      BlockCupolaHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cupolahearth",
      "north"
    );

    Marks marks = CoolTen(core, core.Marks);

    Assert.True(marks.Syncs > 0, "the cooling ticks synced nothing");
    Assert.Equal(0, marks.Redraws);
  }

  // Fails when BlockEntityPuddlingFurnace.DrawnKey is removed: every cooling tick sends a redraw.
  [Fact]
  public void A_cooling_puddling_furnace_syncs_without_a_redraw() {
    var core = new CountedPuddler();
    Stand(
      core,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );

    Marks marks = CoolTen(core, core.Marks);

    Assert.True(marks.Syncs > 0, "the cooling ticks synced nothing");
    Assert.Equal(0, marks.Redraws);
  }

  // Fails when BlockEntityCrucibleFurnace.DrawnKey is removed: every cooling tick sends a redraw.
  [Fact]
  public void A_cooling_crucible_furnace_syncs_without_a_redraw() {
    var core = new CountedCrucible();
    Stand(
      core,
      BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cruciblecore-tier1",
      "north"
    );

    Marks marks = CoolTen(core, core.Marks);

    Assert.True(marks.Syncs > 0, "the cooling ticks synced nothing");
    Assert.Equal(0, marks.Redraws);
  }

  // Fails when BlockEntityHeatingFurnace.DrawnKey is removed: every cooling tick sends a redraw.
  [Fact]
  public void A_cooling_heating_furnace_syncs_without_a_redraw() {
    var core = new CountedHeating();
    Stand(
      core,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );

    Marks marks = CoolTen(core, core.Marks);

    Assert.True(marks.Syncs > 0, "the cooling ticks synced nothing");
    Assert.Equal(0, marks.Redraws);
  }
}
