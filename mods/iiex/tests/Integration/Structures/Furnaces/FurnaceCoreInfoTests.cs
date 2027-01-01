using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using NSubstitute;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>What a furnace core's block info says besides its own cached lines.</summary>
public class FurnaceCoreInfoTests {
  // Fails when the core's GetBlockInfo does not call base: its construction behaviour's stage line never shows.
  [Fact]
  public void An_unbuilt_core_names_the_next_stage() {
    TestLang.Init();
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false);
    var construction = new ExRightClickConstruction {
      Stages =
      [
        new ExConstructionStage(),
        new ExConstructionStage { Tool = "game:hammer-*" },
      ],
      CurrentCompletedStage = 0,
    };
    ReflectionHelpers.SetField(construction, "api", rig.Furnace.Api);
    var rcc = new ExRightClickConstructable(rig.Furnace);
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    ReflectionHelpers.SetField(rcc, "Api", rig.Furnace.Api);
    rig.Furnace.Behaviors.Add(rcc);
    rig.World.World.ElapsedMilliseconds.Returns(10000L);

    var sb = new StringBuilder();
    rig.Furnace.GetBlockInfo(rig.World.Player().Player, sb);

    Assert.Contains("construction-info-next", sb.ToString());
  }

  private static string UnlitPuddlerInfo(int units, bool cased) {
    TestLang.Init();
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, units, lit: false, cased: cased);
    if (!cased)
      CasingRig.SeatFoot(rig.World, furnace, false);
    rig.World.World.ElapsedMilliseconds.Returns(10000L);
    var sb = new StringBuilder();
    furnace.GetBlockInfo(rig.World.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the not-lit line reads the ignition refusal: a charged bed under an unfinished casing says empty.
  [Fact]
  public void A_charged_uncased_puddling_furnace_names_the_casing_and_never_empty() {
    string info = UnlitPuddlerInfo(FuelBedText.DefaultCellCapacity, false);

    Assert.Contains("puddling-casingunfinished", info);
    Assert.DoesNotContain("firebox-info-empty", info);
    Assert.Contains(IgniteRefusals.Info(IgniteRefusals.Casing), info);
  }

  // Fails when the owed line is shown for a finished casing, or an empty bed stops saying empty.
  [Fact]
  public void An_empty_cased_puddling_furnace_asks_for_fuel_without_the_casing_line() {
    string info = UnlitPuddlerInfo(0, true);

    Assert.DoesNotContain("puddling-casingunfinished", info);
    Assert.Contains("firebox-info-empty", info);
  }

  // Fails when the stall line goes back to the shaft furnace's advice, or a cause line is missing or shown for a
  // cause that is not there: the door and the damper are each set alone and together.
  [Theory]
  [InlineData(true, true, true, false)]
  [InlineData(false, false, false, true)]
  [InlineData(true, false, true, true)]
  [InlineData(false, true, false, false)]
  public void A_stalled_puddling_furnace_names_what_holds_it_down(
    bool doorOpen,
    bool damperOpen,
    bool venting,
    bool damped
  ) {
    TestLang.Init();
    var (furnace, rig) = FireboxTickTests.LoadedPuddler();
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    Assert.True(furnace.Lit);
    var damper = new BlockEntityPuddlingTop();
    ReflectionHelpers.SetProperty(damper, "IsOpen", damperOpen);
    ReflectionHelpers.SetProperty(furnace, "MainDoorOpen", doorOpen);
    ReflectionHelpers.SetField(furnace, "<Cap>k__BackingField", damper);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 900f);
    rig.World.World.ElapsedMilliseconds.Returns(10000L);

    var sb = new StringBuilder();
    furnace.GetBlockInfo(rig.World.Player().Player, sb);
    Assert.Contains("puddling-heatunder", sb.ToString());
    var top = new StringBuilder();
    furnace.AppendDraughtInfo(top);
    string draught = top.ToString();

    Assert.Equal(venting, draught.Contains("bf-info-draught-venting"));
    Assert.Equal(damped, draught.Contains("bf-info-draught-damped"));
  }
}
