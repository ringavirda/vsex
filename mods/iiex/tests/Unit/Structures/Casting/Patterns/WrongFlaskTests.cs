using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A pattern with no entry for the flask in front of it is refused, naming the flasks it has.</summary>
public class WrongFlaskTests {
  private const string Refusal = "iiex-flask-wrongflask";

  private static CastingCellScenes Flask(string station) =>
    station switch {
      "smallflask" => CastingCellScenes.RammedFull(),
      "floorflask" => CastingCellScenes.RammedFullFloorFlask(),
      "pitflask" => CastingCellScenes.RammedFullPitFlask(),
      _ => CastingCellScenes.RammedFullLongFlask(),
    };

  private static ItemStack Pattern(
    CastingCellScenes rig,
    params string[] stations
  ) =>
    rig.StationsPatternStack(
      "castprobe",
      100,
      [.. stations.Select(s => (s, 1))]
    );

  public static TheoryData<string, string> Pairs() {
    var data = new TheoryData<string, string>();
    foreach (
      string flask in new[]
      {
        "smallflask",
        "floorflask",
        "pitflask",
        "longflask",
      }
    )
      data.Add(flask, flask == "smallflask" ? "longflask" : "smallflask");
    return data;
  }

  // Fails when a flask's click path does not reach the refusal (the override dropped from the cell, or from the long flask's chain).
  [Theory]
  [MemberData(nameof(Pairs))]
  public void The_block_click_refuses_a_pattern_of_another_flask(
    string flask,
    string other
  ) {
    var rig = Flask(flask);

    bool handled = rig.Click(Pattern(rig, other));

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal(Refusal, rig.LastError);
  }

  // Fails when the refusal names the flask that refused, or the flasks in another order than the stations are declared in.
  [Fact]
  public void The_refusal_names_the_flasks_the_pattern_has_in_flask_order() {
    var rig = Flask("smallflask");

    rig.Interact(Pattern(rig, "longflask", "floorflask", "pitflask"));

    Assert.Equal(Refusal, rig.LastError);
    Assert.Equal(
      [
        "iiex:castingstation-floorflask, iiex:castingstation-pitflask iiex:castingstation-or iiex:castingstation-longflask",
      ],
      rig.LastErrorParams
    );
  }

  // Fails when a single flask is named with the joining word.
  [Fact]
  public void The_refusal_names_one_flask_alone() {
    var rig = Flask("floorflask");

    rig.Interact(Pattern(rig, "pitflask"));

    Assert.Equal(["iiex:castingstation-pitflask"], rig.LastErrorParams);
  }

  // Fails when a pattern with an entry for the flask is refused.
  [Fact]
  public void A_pattern_with_an_entry_for_the_flask_is_imprinted() {
    var rig = Flask("pitflask");

    rig.Interact(Pattern(rig, "floorflask", "pitflask"));

    Assert.Null(rig.LastError);
    Assert.True(rig.Cell.HasImpression);
  }

  // Fails when the refusal is made over a flask that already holds an impression, hiding the other-pattern refusal.
  [Fact]
  public void A_flask_holding_an_impression_refuses_another_pattern_as_before() {
    var rig = Flask("floorflask");
    rig.Interact(Pattern(rig, "floorflask"));

    rig.Interact(
      rig.StationsPatternStack("castother", 100, [("smallflask", 1)])
    );

    Assert.NotEqual(Refusal, rig.LastError);
    Assert.True(rig.Cell.HasImpression);
  }

  // Fails when the wrong-flask refusal is made over sand that is not rammed.
  [Fact]
  public void A_flask_without_rammed_sand_asks_for_sand_before_it_judges_the_pattern() {
    var rig = CastingCellScenes.Empty();

    rig.Interact(Pattern(rig, "longflask"));

    Assert.Equal("exlib-sandstation-ramfirst", rig.LastError);
  }

  // Fails when the refusal is made for an item no casting job names.
  [Fact]
  public void A_hand_that_holds_no_pattern_is_not_refused() {
    var rig = Flask("smallflask");

    rig.Interact(rig.SandStack());
    rig.Interact(null);

    Assert.Null(rig.LastError);
  }

  // Fails when a pattern that builds no spec is taken as one for another flask.
  [Fact]
  public void A_pattern_with_no_spec_keeps_the_exlib_refusal() {
    var rig = Flask("smallflask");

    rig.Interact(rig.SpeclessPatternStack("iiex:longflask"));

    Assert.Equal("exlib-sandstation-badpattern", rig.LastError);
  }

  // Fails when a locale lacks the refusal or a flask's name in it.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_locale_holds_the_refusal_and_the_flask_names(string locale) {
    var lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{locale}.json")
      )
    );

    foreach (
      string key in new[]
      {
        "game:ingameerror-iiex-flask-wrongflask",
        "iiex:castingstation-smallflask",
        "iiex:castingstation-floorflask",
        "iiex:castingstation-pitflask",
        "iiex:castingstation-longflask",
        "iiex:castingstation-or",
      }
    )
      Assert.False(
        string.IsNullOrWhiteSpace((string?)lang[key]),
        $"{locale}: {key}"
      );
  }
}
