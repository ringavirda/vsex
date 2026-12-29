using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's block info, read in the shipped English lang.</summary>
[Collection(ItemViewsCollection.Name)]
public class BeddingFloorReadoutTests {
  // The rig prefixes every key with the domain; the game's loader leaves a key that carries one alone.
  private static WindowRig EnglishRig() {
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

  private static string Info(BeddingFloorRig rig) {
    var sb = new StringBuilder();
    rig.Be.GetBlockInfo(rig.Player(null).Player, sb);
    return sb.ToString();
  }

  // Fails when the empty bed prints any line.
  [Fact]
  public void An_empty_bed_prints_nothing() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();

    string info = Info(rig);

    Assert.DoesNotContain("Laid:", info);
    Assert.DoesNotContain("empty", info);
    Assert.DoesNotContain("Layers", info);
  }

  // Fails when a line is dropped or reads the wrong count: the laid counts, the grade at the bed's flux
  // share, the layers top first and the state.
  [Fact]
  public void A_laid_bed_reports_counts_grade_layers_and_state() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 60);
    rig.Lay(rig.Ore, 180);

    string info = Info(rig);

    Assert.Contains("Laid: ore 180, lime 60 of 1125", info);
    Assert.Contains("Digs as burden at 25% flux", info);
    Assert.Contains("Layers, top first: ", info);
    Assert.True(
      info.IndexOf("item-crushed-iron 180")
        < info.IndexOf("Crushed limestone 60"),
      info
    );
    Assert.Contains("Being laid", info);
  }

  // Fails when a cut bed reads from the laid counts, or still says it is being laid.
  [Fact]
  public void A_cut_bed_reports_what_is_left() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 60);
    rig.Lay(rig.Ore, 180);
    rig.Be.TryDig(new Vintagestory.API.MathTools.Vec3d(0, 0, 0));

    string info = Info(rig);

    Assert.Contains("Cut: 24 of 40 burden left", info);
    Assert.DoesNotContain("Being laid", info);
    Assert.Contains("Digs as burden at 25% flux", info);
    Assert.Contains("Digs to 40 burden, 38.2 u of iron each", info);
  }

  // Fails when the readout lists every layer, or leaves out how many it hides.
  [Fact]
  public void The_readout_shows_four_layers_and_counts_the_rest() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();
    for (int i = 0; i < 3; i++) {
      rig.Lay(rig.Lime, 1);
      rig.Lay(rig.Ore, 1);
    }

    string info = Info(rig);

    Assert.Contains("and 2 more", info);
  }

  // Fails when the flux share is cut down instead of rounded: 56 lime in 1125 is 4.98 percent.
  [Fact]
  public void The_standard_bed_reads_five_percent_flux() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 56);
    rig.Lay(rig.Ore, 1069);

    string info = Info(rig);
    Assert.Contains("Digs as burden at 5% flux", info);
    Assert.Contains("Digs as burden at 5% flux, standard", info);
    Assert.Contains("Digs to 187 burden, 48.5 u of iron each", info);
  }

  // Fails when the kiln mix is graded against the wrong lines: 1 coal to 20 ore is 700 C, the roast line, so lean
  // sits below it and rich at 1050 C.
  [Fact]
  public void Readout_right_at_1_to_20() {
    using WindowRig lang = EnglishRig();

    static Item coal(BeddingFloorRig r) =>
      r.World.RegisterItem("game:ore-bituminouscoal");

    var right = new BeddingFloorRig();
    right.Lay(right.Ore, 200);
    right.Lay(coal(right), 10);
    string info = Info(right);
    Assert.Contains("Laid: ore 200, kiln fuel 10 of 1125", info);
    Assert.Contains("Digs as kiln charge at 700 C a unit, right", info);
    Assert.Contains("Digs to 200 kiln charge", info);

    var lean = new BeddingFloorRig();
    lean.Lay(lean.Ore, 400);
    lean.Lay(coal(lean), 10);
    Assert.Contains("350 C a unit, lean", Info(lean));

    var rich = new BeddingFloorRig();
    rich.Lay(rich.Ore, 100);
    rich.Lay(coal(rich), 10);
    Assert.Contains("1400 C a unit, rich", Info(rich));
  }

  // Fails when a cut kiln bed reads burden lines.
  [Fact]
  public void A_cut_kiln_bed_reads_charge_left() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();
    rig.World.RegisterItem("iiex:kilncharge");
    rig.Lay(rig.Ore, 200);
    rig.Lay(rig.World.RegisterItem("game:ore-bituminouscoal"), 10);
    rig.Be.TryDig(new Vintagestory.API.MathTools.Vec3d(0, 0, 0));

    Assert.Contains("Cut: 104 of 200 charge left", Info(rig));
  }

  // Fails when roasted ore reads the raw ore's iron share on the burden readout.
  [Fact]
  public void Roasted_ore_reads_9_2_on_the_burden_line() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig();
    rig.Lay(rig.World.RegisterItem("iiex:roasted-ironstone"), 120);

    Assert.Contains("Digs to 20 burden, 55.2 u of iron each", Info(rig));
  }

  // Fails when a bed that is not built shows its lines.
  [Fact]
  public void An_unbuilt_bed_shows_no_readout() {
    using WindowRig lang = EnglishRig();
    var rig = new BeddingFloorRig(stage: 0);
    rig.Lay(rig.Ore, 10);

    Assert.DoesNotContain("Laid:", Info(rig));
  }
}
