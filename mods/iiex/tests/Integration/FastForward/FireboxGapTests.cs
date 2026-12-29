using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A lit firebox furnace over a calendar gap mid-burn: the gap leaves its fuel and heat where the same span
/// run in one-second ticks leaves them.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FireboxGapTests {
  // Seconds a furnace burns before the gap, and after it before it is read.
  private const int WarmSeconds = 30;
  private const int Settle = 3;

  public enum Kind {
    Heating,
    Crucible,
    Puddling,
  }

  private static BlockEntityFireboxFurnace Lit(Kind kind) {
    BlockEntityFireboxFurnace furnace = kind switch {
      Kind.Heating => FireboxTickTests.LoadedHearth(
        FuelBedText.DefaultCellCapacity
      ),
      Kind.Puddling => FireboxTickTests.LoadedPuddler().Furnace,
      _ => Crucible(),
    };
    Assert.True(furnace.Lit);
    FurnaceClock.RunHours(furnace, WarmSeconds * FurnaceClock.Second);
    return furnace;
  }

  private static BlockEntityCrucibleFurnace Crucible() {
    var furnace = new BlockEntityCrucibleFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-cruciblecore-tier1",
      "north"
    );
    FurnaceLayoutRig.SeatCrucibleHearth(
      rig,
      furnace,
      FuelBedText.DefaultCellCapacity
    );
    furnace.TryIgnite();
    return furnace;
  }

  // Fails when a gap handed to one call burns other than its seconds do (GameStepHours 0 on the furnace core); the
  // gaps are a third and two thirds of the fuel's hours at light, fuel and temperature within 3%, still lit.
  [Theory]
  [InlineData(Kind.Heating, 1f / 3f)]
  [InlineData(Kind.Heating, 2f / 3f)]
  [InlineData(Kind.Crucible, 1f / 3f)]
  [InlineData(Kind.Crucible, 2f / 3f)]
  [InlineData(Kind.Puddling, 1f / 3f)]
  [InlineData(Kind.Puddling, 2f / 3f)]
  public void A_gap_mid_burn_leaves_the_fuel_the_span_played_leaves(
    Kind kind,
    float share
  ) {
    float hoursAtLight = Lit(kind).FuelHoursLeft();
    Assert.True(hoursAtLight > 0f);
    double gap =
      FurnaceClock.Seconds(hoursAtLight * share) * FurnaceClock.Second;

    BlockEntityFireboxFurnace played = Lit(kind);
    FurnaceClock.RunHours(played, gap + Settle * FurnaceClock.Second);
    BlockEntityFireboxFurnace skipped = Lit(kind);
    FurnaceClock.Jump(skipped, gap);
    FurnaceClock.RunHours(skipped, Settle * FurnaceClock.Second);

    Assert.True(played.Lit);
    Assert.Equal(played.Lit, skipped.Lit);
    Assert.Equal(
      played.FuelHoursLeft(),
      skipped.FuelHoursLeft(),
      0.03f * hoursAtLight
    );
    Assert.Equal(
      played.InternalTemperature,
      skipped.InternalTemperature,
      0.03f * played.InternalTemperature
    );
  }
}
