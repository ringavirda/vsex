using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's two info panels, the hearth's and the top door's, read in the shipped English lang: each holds
/// the status law's six lines at most and together they hold every line the one panel held before.</summary>
[Collection(LangCollection.Name)]
public class CupolaPanelTests(ITestOutputHelper output) {
  private const int StatusLines = 6;

  private static string[] Lines(string text) =>
    [.. text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];

  internal static string[] Hearth(CupolaRig rig, bool ironTap = false) {
    IPlayer player = rig.World.Player().Player;
    player.CurrentBlockSelection.Returns(
      ironTap
        ? new BlockSelection { Position = rig.Furnace.IronHole.Pos.Copy() }
        : null
    );
    var sb = new StringBuilder();
    rig.Furnace.GetBlockInfo(player, sb);
    return Lines(sb.ToString());
  }

  internal static string[] Top(CupolaRig rig) {
    var sb = new StringBuilder();
    rig.Door!.GetBlockInfo(rig.World.Player().Player, sb);
    return Lines(sb.ToString());
  }

  // A lit, melting cupola with iron and slag in the well, as the casting setup holds it.
  internal static CupolaRig Melting() {
    var rig = new CupolaRig()
      .WithTunnelDoor()
      .FeedBlast()
      .BlowIn()
      .Tick(2)
      .SetTemp(1800f)
      .SetMoltenCastIron(120)
      .SetMoltenSlag(40);
    ReflectionHelpers.SetField(rig.Furnace, "<IronMade>k__BackingField", true);
    ReflectionHelpers.SetField(rig.Furnace, "_state", FurnaceState.Melting);
    return rig;
  }

  internal static CupolaRig Cooling() =>
    new CupolaRig(charge: -1).WithTunnelDoor().SetTemp(500f);

  internal static CupolaRig Choked() {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    ReflectionHelpers.SetProperty(
      rig.Furnace,
      nameof(rig.Furnace.IsChoked),
      true
    );
    return rig;
  }

  private static CupolaRig Stalled() =>
    new CupolaRig().WithTunnelDoor().FeedBlast().BlowIn().Tick(2).SetTemp(300f);

  public static TheoryData<string> Scenes =>
    new()
    {
      "choked",
      "cooling",
      "melting",
      "stalled",
      "melting-iron-tap",
      "under-melt-iron-tap",
    };

  private static CupolaRig Scene(string name) =>
    name switch {
      "choked" => Choked(),
      "cooling" => Cooling(),
      "stalled" => Stalled(),
      "under-melt-iron-tap" => Melting().SetTemp(1000f),
      _ => Melting(),
    };

  // Fails when the hearth panel prints a seventh line (mutant: AppendChargeLine called on the hearth's branch), or the
  // melt line it falls under is a line of its own again (mutant: the stall line written beside the heat line).
  [Theory]
  [MemberData(nameof(Scenes))]
  public void The_hearth_panel_holds_six_lines(string scene) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Scene(scene);

    string[] lines = Hearth(rig, ironTap: scene.EndsWith("iron-tap"));
    output.WriteLine(string.Join("\n", lines));

    Assert.InRange(lines.Length, 1, StatusLines);
  }

  // Fails when the top panel prints a seventh line (mutant: the shaft's hearth lines written on the board's branch, or
  // the tank line left beside the shutter line).
  [Theory]
  [MemberData(nameof(Scenes))]
  public void The_top_panel_holds_six_lines(string scene) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Scene(scene);

    string[] lines = Top(rig);
    output.WriteLine(string.Join("\n", lines));

    Assert.InRange(lines.Length, 1, StatusLines);
  }

  private const string Coke = "game:coke";

  // A lit cupola on its well's coke, with the bed over it laid to <bed> units of coke.
  internal static CupolaRig OnCoke(int bed) {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor().FeedBlast();
    rig.Stock(Coke);
    rig.Stock("iiex:pig", materialUnits: ItemPig.PigUnits);
    rig.World.Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>(),
        Arg.Any<double>()
      )
      .Returns(_ => new ClimateCondition { Temperature = 20f });
    rig.World.Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>()
      )
      .Returns(_ => new ClimateCondition { Temperature = 20f });
    var (x, z) = rig.Furnace.ShaftColumns.Keys.Single();
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.Single();
    column.Push(
      Coke,
      rig.Furnace.CrucibleUnits(x, z),
      rig.Furnace.ChargeTemperature,
      default,
      BlockEntityShaftFurnace.CrucibleRound
    );
    if (bed > 0)
      column.Push(
        Coke,
        bed,
        rig.Furnace.ChargeTemperature,
        default,
        rig.Furnace.RoundFor(Coke)
      );
    return rig.BlowIn().Tick(2).SetTemp(1800f);
  }

  // Fails when a box call line goes missing from the top at either call (mutant: the due line keyed on the coke call
  // alone), or the panel breaks six at either.
  [Fact]
  public void The_top_panel_holds_six_lines_with_coke_due_and_with_metal_due() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var coke = OnCoke(0);
    ChargeColumn low = coke.Furnace.ShaftColumns.Values.Single();
    low.RewriteLowest(
      low.TotalUnits,
      segment => segment with { Units = coke.Furnace.BedCallUnits - 1 }
    );
    var metal = OnCoke(coke.Furnace.BedCallUnits);

    string[] cokeLines = Top(coke);
    string[] metalLines = Top(metal);
    output.WriteLine(string.Join("\n", cokeLines));
    output.WriteLine(string.Join("\n", metalLines));

    Assert.Contains("Due: a fuel box", cokeLines);
    Assert.Contains("Due: a metal box", metalLines);
    Assert.InRange(cokeLines.Length, 1, StatusLines);
    Assert.InRange(metalLines.Length, 1, StatusLines);
  }

  // The head of a lang value, the text before its first argument.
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

  // Fails when a line the one panel held is on neither now (mutants: the make rate, the charge line,
  // the taps line or the course dropped from its branch; the tank line dropped from the folded door line).
  [Fact]
  public void Every_line_the_one_panel_held_shows_on_one_of_the_two() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Melting();
    string both = string.Join(
      "\n",
      Hearth(rig, ironTap: true).Concat(Top(rig))
    );
    output.WriteLine(both);

    foreach (
      string key in new[]
      {
        "bf-info-hearth",
        "bf-info-moltenslag",
        "cupola-info-tap",
        "bf-info-chargedbed",
        "bf-info-makerate",
        "bf-info-heat",
        "iiex:tunneldoor-state",
        "iiex:tunneldoor-course",
        "iiex:tunneldoor-due-none",
        "iiex:tunneldoor-dropped-cupola",
      }
    ) {
      string head = Head(key);
      Assert.True(
        head.Length == 0 || both.Contains(head),
        $"{key} ('{head}') is on neither panel:\n{both}"
      );
    }
  }

  // Fails when the empty door's line leaves the top (mutant: FoldsTankLine true on an unbuilt top, or TankLine left
  // out of the folded line), or stands on its own line again.
  [Fact]
  public void The_empty_door_folds_into_the_shutter_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Cooling();

    string[] lines = Top(rig);

    Assert.Single(
      lines,
      l => l.StartsWith("Shutter: open; Door: empty; Charge:")
    );
    Assert.DoesNotContain("Door: empty", lines);
  }

  // Fails when the melt line a cold hearth falls under stands on a line of its own (mutant: the stall line written
  // beside the heat line, not joined to it).
  [Fact]
  public void A_hearth_under_its_melt_line_joins_it_to_the_heat_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Melting().SetTemp(1000f);

    string[] lines = Hearth(rig, ironTap: true);
    output.WriteLine(string.Join("\n", lines));

    Assert.Single(
      lines,
      l => l.StartsWith("Heat: in ") && l.Contains("; Under the")
    );
    Assert.DoesNotContain(lines, l => l.StartsWith("Under the"));
  }

  // Fails when a held box's line leaves the top (mutant: TankLine's holds branch dropped from the folded line).
  [Fact]
  public void A_held_box_folds_into_the_shutter_line_too() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = OnCoke(0);
    rig.Stock(Coke);
    Assert.True(
      rig.Door!.TryDeposit(
        new DummySlot(
          new ItemStack(
            rig.World.GetItem(new AssetLocation(Coke)),
            ItemChargingBox.ItemMeasure
          )
        ),
        wholeStack: true
      )
    );

    string[] lines = Top(rig);
    output.WriteLine(string.Join("\n", lines));

    Assert.Single(lines, l => l.StartsWith("Shutter: open; Door holds: "));
    Assert.InRange(lines.Length, 1, StatusLines);
  }

  // Fails when the hearth stays silent on a cooling cupola's problem (mutant: ProblemLine dropped from the state
  // line), the state line the player acts on.
  [Fact]
  public void A_cooling_hearth_names_the_missing_fuel_on_its_state_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = Cooling();

    string[] lines = Hearth(rig);

    Assert.Contains("No fuel at the tuyeres", lines[0]);
    Assert.StartsWith(Top(rig)[0], lines[0]);
  }
}
