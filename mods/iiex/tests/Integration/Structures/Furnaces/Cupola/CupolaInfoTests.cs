using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's block info, read in the shipped English lang.</summary>
[Collection(LangCollection.Name)]
public class CupolaInfoTests {
  // The rig prefixes every key with the domain; the game's loader leaves a key that carries one alone.
  internal static WindowRig EnglishRig() {
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
      )
    );
    var keyed = new JObject(
      strings
        .Properties()
        .Select(p => new JProperty(p.Name.Replace("iiex:", ""), p.Value))
    );
    string path = Path.Combine(
      Path.GetTempPath(),
      $"iiex-en-{Guid.NewGuid():N}.json"
    );
    File.WriteAllText(path, keyed.ToString());
    try {
      var rig = new WindowRig(1f, 800, 600);
      rig.LoadLang("iiex", path);
      return rig;
    } finally {
      File.Delete(path);
    }
  }

  private static string Info(CupolaRig rig) {
    var sb = new StringBuilder();
    rig.Furnace.GetBlockInfo(rig.World.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the empty cupola's not-lit line is worded for the blast furnace or reads the shaft's fill.
  [Fact]
  public void An_unlit_cupola_names_no_blast_furnace() {
    using WindowRig lang = EnglishRig();
    var rig = new CupolaRig(charge: -1);

    string info = Info(rig);

    Assert.Contains("No coke at the tuyeres", info);
    Assert.DoesNotContain("Blast Furnace", info);
  }

  // Fails when the full cupola's ready line is worded for the blast furnace.
  [Fact]
  public void A_full_unlit_cupola_reads_ready_without_a_blast_furnace() {
    using WindowRig lang = EnglishRig();
    var rig = new CupolaRig().FeedBlast().Tick(2);

    string info = Info(rig);

    Assert.Contains("Charged: hold a flame at an open tap", info);
    Assert.DoesNotContain("Blast Furnace", info);
  }

  // Fails when a charge that chills on a cupola advises hot blast, which a cold-blast cupola cannot take.
  [Fact]
  public void A_chilling_charge_advises_fuel_and_no_hot_blast() {
    using WindowRig lang = EnglishRig();
    var rig = new CupolaRig(charge: -1)
      .ChargeWithoutCoke()
      .WithTunnelDoor()
      .Tick();

    IPlayer player = rig.World.Player().Player;
    player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = rig.Door!.Pos.Copy(),
        SelectionBoxId = TunnelDoorVerbs.TallyControl,
      }
    );
    var sb = new StringBuilder();
    rig.Door!.GetBlockInfo(player, sb);
    string info = sb.ToString();

    Assert.Contains("Charge chills", info);
    Assert.DoesNotContain("hot blast", info);
  }

  // Fails when a lit cupola still short of the heat it needs advises hot blast.
  [Fact]
  public void A_lit_cupola_short_of_heat_advises_fuel_and_no_hot_blast() {
    using WindowRig lang = EnglishRig();
    var rig = new CupolaRig().FeedBlast().BlowIn().Tick(2).SetTemp(300f);

    string info = Info(rig);

    Assert.Contains("Under the", info);
    Assert.DoesNotContain("hot blast", info);
  }

  // Fails when a lit cupola names a burden grade (mutant: the core printing the grade line) or drops its heat
  // in or heat loss lines.
  [Fact]
  public void A_lit_cupola_names_no_burden_grade_and_keeps_its_heat_lines() {
    using WindowRig lang = EnglishRig();
    var rig = new CupolaRig().FeedBlast().BlowIn().Tick(2);

    string info = Info(rig);

    Assert.DoesNotContain("Burden:", info);
    Assert.Contains("Heat: in ", info);
    Assert.Contains(", loss ", info);
  }

  // Fails when the unfinished top lists the box, shutter or due line, or the finished one drops them (mutant:
  // ShowsWorkingInfo true for an unbuilt top, or the early return in BlockEntityTunnelDoor.GetBlockInfo removed).
  [Fact]
  public void An_unbuilt_top_lists_no_working_lines_and_a_built_one_does() {
    using WindowRig lang = EnglishRig();
    var rig = new CupolaRig(charge: -1);
    var player = rig.World.Player().Player;

    var unbuilt = new StringBuilder();
    CupolaScenes
      .PlaceTop(
        rig.World,
        rig.Structure,
        DefinitionStages.Last(BlockCupolaTop.Definitions) - 1
      )
      .GetBlockInfo(player, unbuilt);
    Assert.DoesNotContain("Shutter", unbuilt.ToString());
    Assert.DoesNotContain("Due:", unbuilt.ToString());
    Assert.DoesNotContain("Empty.", unbuilt.ToString());

    var built = new StringBuilder();
    rig.WithTunnelDoor().Door!.GetBlockInfo(player, built);
    Assert.Contains("Shutter", built.ToString());
    Assert.Contains("Due:", built.ToString());
  }
}
