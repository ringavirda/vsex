using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The cold blast furnace's two info panels, the hearth's and the top door's, read in the shipped English lang:
/// each holds the status law's six lines at most and together they hold every line the one panel held before.</summary>
[Collection(LangCollection.Name)]
public class ColdBlastPanelTests(ITestOutputHelper output) {
  private const int StatusLines = 6;

  private static string[] Lines(string text) =>
    [.. text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];

  internal static string[] Hearth(ColdBlastFurnaceRig rig, bool slagTap = false) {
    IPlayer player = rig.World.Player().Player;
    player.CurrentBlockSelection.Returns(
      slagTap
        ? new BlockSelection {
          Position = rig.Core.Pos.Copy(),
          SelectionBoxId = BlockColdBlastHearth.SlagNotchControl,
        }
        : null
    );
    rig.CoreInfo();
    var sb = new StringBuilder();
    rig.Core.GetBlockInfo(player, sb);
    return Lines(sb.ToString());
  }

  internal static string[] Top(ColdBlastFurnaceRig rig) {
    rig.CoreInfo();
    var sb = new StringBuilder();
    rig.Hopper.GetBlockInfo(rig.World.Player().Player, sb);
    return Lines(sb.ToString());
  }

  internal static ColdBlastFurnaceRig Lit() {
    var rig = ColdBlastFurnaceScenes.Complete();
    Assert.True(rig.RunUntil(s => s.State == FurnaceState.Melting, 900) > 0);
    ReflectionHelpers.SetField(rig.Core, "<IronMade>k__BackingField", true);
    return rig;
  }

  internal static ColdBlastFurnaceRig BurdenDue() {
    var rig = Lit();
    ReflectionHelpers.SetField(rig.Hopper, "_tipped", 99);
    return rig;
  }

  internal static ColdBlastFurnaceRig Choked() {
    var rig = ColdBlastFurnaceScenes.CompleteUnlit(charge: -1);
    ReflectionHelpers.SetProperty(rig.Core, nameof(rig.Core.IsChoked), true);
    return rig;
  }

  internal static ColdBlastFurnaceRig Tapping() {
    var rig = Lit();
    rig.RunLive(300);
    Assert.True(rig.OpenIronTap());
    return rig;
  }

  internal static ColdBlastFurnaceRig Cooling() => Lit().PutOut();

  public static TheoryData<string> Scenes =>
    new() { "lit", "charging", "burden-due", "choked", "tapping", "cooling" };

  internal static ColdBlastFurnaceRig Scene(string name) =>
    name switch {
      "charging" => ColdBlastFurnaceScenes.CompleteUnlit(),
      "burden-due" => BurdenDue(),
      "choked" => Choked(),
      "tapping" => Tapping(),
      "cooling" => Cooling(),
      _ => Lit(),
    };

  // Fails when the hearth panel prints a seventh line (mutant: AppendChargeLine called on the hearth's branch, which
  // takes the tapping hearth to seven), or the melt line it falls under is a line of its own again.
  [Theory]
  [MemberData(nameof(Scenes))]
  public void The_hearth_panel_holds_six_lines(string scene) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Scene(scene);

    string[] lines = Hearth(rig, slagTap: scene == "tapping");
    output.WriteLine(string.Join("\n", lines));

    Assert.InRange(lines.Length, 1, StatusLines);
  }

  // Fails when the top panel prints a seventh line (mutant: the tank line left beside the shutter line, the
  // dropped and burn lines apart, or the hearth's lines written on the board's branch).
  [Theory]
  [MemberData(nameof(Scenes))]
  public void The_top_panel_holds_six_lines(string scene) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Scene(scene);

    string[] lines = Top(rig);
    output.WriteLine(string.Join("\n", lines));

    Assert.InRange(lines.Length, 1, StatusLines);
  }

  // Fails when the fuel or the burden box call is not the one the round is at (mutant: the due line keyed on one
  // box alone).
  [Fact]
  public void The_top_names_the_box_due_in_the_round() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();

    string[] fuel = Top(Lit());
    string[] burden = Top(BurdenDue());

    Assert.Contains(fuel, l => l.Contains("Due: a fuel box"));
    Assert.Contains(burden, l => l.Contains("Due: a burden box"));
  }

  private static string Head(string key) {
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
      )
    );
    string value = (string)
      (
        strings[key]
        ?? strings["iiex:" + key]
        ?? strings[key.Replace("iiex:", "")]
      )!;
    int at = value.IndexOf('{');
    return (at < 0 ? value : value[..at]).Trim();
  }

  // Fails when a line the one panel held is on neither now (mutants: the notch line, the make rate, the charge line,
  // the taps line, the grade, the tally, the dropped or the burn line dropped from its branch).
  [Fact]
  public void Every_line_the_one_panel_held_shows_on_one_of_the_two() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Tapping();
    string both = string.Join(
      "\n",
      Hearth(rig, slagTap: true).Concat(Top(rig))
    );
    output.WriteLine(both);

    foreach (
      string key in new[]
      {
        "bf-info-hearth",
        "bf-info-moltenslag",
        "bf-info-taps",
        "bf-info-charged",
        "bf-info-makerate",
        "bf-info-notchunder",
        "bf-info-heat",
        "bf-info-burdengrade",
        "iiex:tunneldoor-state",
        "iiex:tunneldoor-tally",
        "iiex:tunneldoor-due-fuel",
        "iiex:tunneldoor-dropped-round",
        "iiex:tunneldoor-burn-days",
      }
    ) {
      string head = Head(key);
      Assert.True(
        head.Length == 0 || both.Contains(head),
        $"{key} ('{head}') is on neither panel:\n{both}"
      );
    }
  }

  // Fails when the empty door's line leaves the top (mutant: FoldsTankLine false, or TankLine left out of the folded
  // line), or stands on its own line again.
  [Fact]
  public void The_empty_door_folds_into_the_shutter_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();

    string[] lines = Top(Lit());

    Assert.Single(
      lines,
      l => l.StartsWith("Shutter: shut; Door: empty; Round:")
    );
    Assert.DoesNotContain("Door: empty", lines);
  }

  // Fails when the burn line stands on a line of its own again (mutant: the dropped line written without it, and the
  // burn line after it).
  [Fact]
  public void The_burn_line_joins_the_dropped_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();

    string[] lines = Top(Lit());

    Assert.Single(
      lines,
      l => l.StartsWith("Dropped this round:") && l.Contains("; Carbon lasts")
    );
    Assert.DoesNotContain(lines, l => l.StartsWith("Carbon lasts"));
  }

  // Fails when the melt line a cold hearth falls under stands on a line of its own (mutant: the stall line written
  // beside the heat line, not joined to it).
  [Fact]
  public void A_hearth_under_its_melt_line_joins_it_to_the_heat_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Lit();
    ReflectionHelpers.SetProperty(rig.Core, "_internalTemp", 1000f);

    string[] lines = Hearth(rig);
    output.WriteLine(string.Join("\n", lines));

    Assert.Single(
      lines,
      l => l.StartsWith("Heat: in ") && l.Contains("; Under the")
    );
    Assert.DoesNotContain(lines, l => l.StartsWith("Under the"));
  }

  // Fails when a cooling hearth stays silent on the problem (mutant: ProblemLine dropped from the state line) or
  // the two panels' state lines part.
  [Fact]
  public void A_cooling_furnace_names_its_problem_on_both_state_lines() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Cooling();

    string[] hearth = Hearth(rig);
    string[] top = Top(rig);

    Assert.Contains("Burden at the tuyeres", hearth[0]);
    Assert.Equal(hearth[0], top[0]);
  }
}
