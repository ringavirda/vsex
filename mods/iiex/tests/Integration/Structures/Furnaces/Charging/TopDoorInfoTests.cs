using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The door line the cold blast top opens its block info with and the cupola top folds into its shutter line, read in the shipped English lang.</summary>
[Collection(LangCollection.Name)]
public class TopDoorInfoTests {
  private static string DoorInfo(BlockEntityTunnelDoor door, TestWorld world) {
    var sb = new StringBuilder();
    door.GetBlockInfo(world.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when either top's door line is worded "Empty" alone (mutant: tunneldoor-empty back to "Empty") or stands
  // apart from its shutter line (mutant: FoldsTankLine false).
  [Fact]
  public void Both_tops_open_their_info_with_the_door_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var cupola = new CupolaRig(charge: -1).WithTunnelDoor();
    var cold = ColdBlastFurnaceScenes.CompleteUnlit(-1);

    string cupolaTop = DoorInfo(cupola.Door!, cupola.World);
    string coldTop = DoorInfo(cold.Hopper, cold.World);

    Assert.Contains(
      cupolaTop.Split('\n').Select(l => l.Trim()),
      l => l.StartsWith("Shutter: open; Door: empty; Charge:")
    );
    Assert.Contains(
      coldTop.Split('\n').Select(l => l.Trim()),
      l => l.StartsWith("Shutter: shut; Door: empty; Bed:")
    );
  }

  private const string LightLine = "Charged: light it at an open tap";

  // Fails when the cold blast door leaves out the light line on a charged, unlit furnace (mutant: the CanBlowIn line
  // dropped from the door's info), or prints it on an empty or a blown-in one.
  [Fact]
  public void A_charged_unlit_cold_blast_door_says_to_light_it() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var unlit = ColdBlastFurnaceScenes.CompleteUnlit(2 * 320);
    unlit.RunLive(2);
    var empty = ColdBlastFurnaceScenes.CompleteUnlit(-1);
    var lit = ColdBlastFurnaceScenes.Complete();

    Assert.Contains(LightLine, DoorInfo(unlit.Hopper, unlit.World));
    Assert.DoesNotContain(LightLine, DoorInfo(empty.Hopper, empty.World));
    Assert.DoesNotContain(LightLine, DoorInfo(lit.Hopper, lit.World));
  }

  // Fails when the round line counts one box in the plural (mutant: tunneldoor-tally back to "{0} fuel boxes").
  [Fact]
  public void The_round_line_counts_one_box_singular_and_more_plural() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var cold = ColdBlastFurnaceScenes.CompleteUnlit(2 * 320);

    string[] lines =
    [
      .. DoorInfo(cold.Hopper, cold.World).Split('\n').Select(l => l.Trim()),
    ];

    Assert.Contains(
      lines,
      l => l.EndsWith("; Round: 1 fuel box, then 5 burden boxes")
    );
    Assert.Equal(
      "Round: 2 fuel boxes, then 1 burden box",
      Lang.Get("iiex:tunneldoor-tally", 2, 1)
    );
  }

  // Fails when the burn line is off a lit board (mutant: line dropped) or on an unlit one (mutant: no BlownIn guard),
  // ignores the shaft's fuel (mutant: constant carbon) or splits days wrong (mutant: BurnLine divides by 12).
  [Fact]
  public void A_lit_cold_blast_board_reads_how_long_the_carbon_lasts() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var lit = ColdBlastFurnaceScenes.Complete(charge: 0);
    Assert.True(lit.RunUntil(s => s.State != FurnaceState.Idle, 30) > 0);
    lit.RunLive(10);
    var unlit = ColdBlastFurnaceScenes.CompleteUnlit(2 * 320);
    string info = DoorInfo(lit.Hopper, lit.World);

    Assert.Contains("Carbon lasts about", info);
    Assert.DoesNotContain(
      "Carbon lasts about",
      DoorInfo(unlit.Hopper, unlit.World)
    );
    Assert.Null(unlit.Core.BurnGameHours);
    ReflectionHelpers.SetField(
      unlit.Core,
      "<BlastFlowLps>k__BackingField",
      100f
    );
    Assert.Null(unlit.Core.BurnGameHours);

    float whole = lit.Core.BurnGameHours!.Value;
    Assert.True(whole > 0f);
    foreach (var column in lit.Core.ShaftColumns.Values)
      column.TakeTop(column.TotalUnits / 2);
    Assert.True(lit.Core.BurnGameHours!.Value < whole * 0.75f);

    Assert.Equal(
      "Carbon lasts about 2 days 5 hours at this blast",
      ReflectionHelpers.Invoke(lit.Hopper, "BurnLine", 53f)
    );
    Assert.Equal(
      "Carbon lasts about 1 hour at this blast",
      ReflectionHelpers.Invoke(lit.Hopper, "BurnLine", 1f)
    );
  }

  // Fails when an empty cold blast board opens on the round (mutant: the bed line dropped from the door's info) or
  // counts the bed in one box (mutant: BedBoxesLeft counted a box a column).
  [Fact]
  public void An_empty_cold_blast_board_reads_the_bed_before_the_round() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var cold = ColdBlastFurnaceScenes.CompleteUnlit(-1);

    string[] lines =
    [
      .. DoorInfo(cold.Hopper, cold.World).Split('\n').Select(l => l.Trim()),
    ];

    Assert.Contains(
      lines,
      l => l.EndsWith("; Bed: 9 of 9 fuel boxes to lay first, then the round")
    );
    Assert.DoesNotContain(lines, l => l.StartsWith("Round:"));
    Assert.Contains(lines, l => l.EndsWith("; Due: a fuel box"));
  }

  // Fails when the board leaves out the course (mutant: the tunneldoor-course line dropped), prints the metal boxes dropped
  // as another count (mutant: the count read from _droppedFuel) or counts the load in items (mutant: perItem 1).
  [Fact]
  public void The_cupola_board_names_the_course_and_the_boxes_dropped_and_the_door_counts_in_box_units() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var cupola = new CupolaRig(charge: -1).WithTunnelDoor();
    BlockEntityTunnelDoor door = cupola.Door!;
    ReflectionHelpers.SetField(door, "_droppedBurden", 9);
    Item pig = cupola.Stock("iiex:pig", materialUnits: 5);
    Assert.True(door.TryDeposit(new ItemStack(pig, 22)));

    string[] lines =
    [
      .. DoorInfo(door, cupola.World).Split('\n').Select(l => l.Trim()),
    ];

    Assert.Contains(
      lines,
      l =>
        l.StartsWith("Shutter: open; Door holds: 110/28200 units of")
        && l.EndsWith("; Charge: coke bed, then metal boxes")
    );
    Assert.Contains("Dropped since the coke box: 9 metal boxes", lines);
  }

  // Fails when a shut door's refusal still sends the player to the lever, which works nothing (mutant: the line
  // back to "lift it with the lever first" in any one locale).
  [Theory]
  [InlineData("en", "empty hand", "lever")]
  [InlineData("ru", "пустой рукой", "рычаг")]
  [InlineData("uk", "порожньою рукою", "важел")]
  public void The_shut_door_refusal_says_an_empty_hand_lifts_the_shutter(
    string locale,
    string hand,
    string lever
  ) {
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{locale}.json")
      )
    );

    string refusal = (string)strings["game:ingameerror-iiex-tunneldoor-shut"]!;

    Assert.Contains(hand, refusal);
    Assert.DoesNotContain(lever, refusal);
  }
}
