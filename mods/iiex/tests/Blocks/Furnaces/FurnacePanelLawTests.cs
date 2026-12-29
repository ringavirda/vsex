using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The status law on every shaft furnace's two info panels in the states a player meets: at most six lines on a
/// block's panel, reached with no setup.</summary>
[Collection(LangCollection.Name)]
public class FurnacePanelLawTests {
  private const int StatusLines = 6;

  private static readonly string[] Furnaces = ["cupola", "coldblast"];

  public static TheoryData<string, string> Cases {
    get {
      var cases = new TheoryData<string, string>();
      foreach (string furnace in Furnaces)
        foreach (
          string state in new[]
          {
          "lit",
          "charging",
          "coke-due",
          "metal-due",
          "choked",
          "tapping",
          "cooling",
          }
        )
          cases.Add(furnace, state);
      return cases;
    }
  }

  private static (string[] Hearth, string[] Top) Panels(
    string furnace,
    string state
  ) {
    if (furnace == "cupola") {
      CupolaRig rig = state switch {
        "charging" => new CupolaRig().WithTunnelDoor(),
        "coke-due" => CupolaPanelTests.OnCoke(0),
        "metal-due" => CupolaPanelTests.OnCoke(
          CupolaPanelTests.OnCoke(0).Furnace.BedCallUnits
        ),
        "choked" => CupolaPanelTests.Choked(),
        "cooling" => CupolaPanelTests.Cooling(),
        _ => CupolaPanelTests.Melting(),
      };
      return (
        CupolaPanelTests.Hearth(rig, ironTap: state == "tapping"),
        CupolaPanelTests.Top(rig)
      );
    }
    ColdBlastFurnaceRig cold = state switch {
      "charging" => ColdBlastPanelTests.Scene("charging"),
      "metal-due" => ColdBlastPanelTests.Scene("burden-due"),
      "choked" => ColdBlastPanelTests.Scene("choked"),
      "tapping" => ColdBlastPanelTests.Scene("tapping"),
      "cooling" => ColdBlastPanelTests.Scene("cooling"),
      _ => ColdBlastPanelTests.Scene("lit"),
    };
    return (
      ColdBlastPanelTests.Hearth(cold, slagTap: state == "tapping"),
      ColdBlastPanelTests.Top(cold)
    );
  }

  // Fails when a furnace panel prints a seventh line in a state (mutant: AppendChargeLine called on the hearth's
  // branch of BlockEntityShaftFurnace.BuildInfo, which takes both furnaces' tapping hearths to seven).
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_shaft_furnace_panel_holds_six_lines(
    string furnace,
    string state
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();

    var (hearth, top) = Panels(furnace, state);

    Assert.InRange(hearth.Length, 1, StatusLines);
    Assert.InRange(top.Length, 1, StatusLines);
  }

  // Fails when a shaft furnace is added that the law above does not read (mutant: a subclass of
  // BlockEntityShaftFurnace added to the assembly).
  [Fact]
  public void Every_shaft_furnace_is_one_the_law_reads() {
    string[] kinds =
    [
      .. typeof(BlockEntityShaftFurnace)
        .Assembly.GetTypes()
        .Where(t =>
          !t.IsAbstract && t.IsSubclassOf(typeof(BlockEntityShaftFurnace))
        )
        .Select(t => t.Name)
        .Order(),
    ];

    Assert.Equal(
      ["BlockEntityBlastFurnaceCold", "BlockEntityCupolaFurnace"],
      kinds
    );
  }
}
