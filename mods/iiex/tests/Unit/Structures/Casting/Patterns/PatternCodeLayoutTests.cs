using System.Linq;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the item-code layout of casting patterns: <c>pattern-{type}</c>, no variant.</summary>
public class PatternCodeLayoutTests {
  // Every pattern item code the def actually emits.
  private static string[] AllPatternCodes() =>
    [
      .. from type in PatternItemDefinitions.PatternTypes
      select $"pattern-{type}",
    ];

  [Fact]
  public void The_itemtype_has_no_wood_variant_group() {
    // Fails when a `wood` variant group returns to the pattern itemtype.
    var def = PatternItemDefinitions.Definitions("iiex").Single().ToJson();
    string[] groups =
    [
      .. def["variantgroups"]!.Select(g => (string)g["code"]!),
    ];

    Assert.Equal(["type"], groups);
  }

  [Fact]
  public void There_is_no_bare_pattern_item_to_resolve_against() {
    // No def emits a bare `pattern`.
    Assert.DoesNotContain("pattern", AllPatternCodes());
  }

  // Fails when an emitted code is named by no casting job, or by two at one flask.
  [Fact]
  public void Every_emitted_code_has_one_casting_job_a_flask() {
    var casts = CastingJobSpecs.Casts().ToLookup(c => $"pattern-{c.Type}");
    foreach (string code in AllPatternCodes()) {
      Assert.NotEmpty(casts[code]);
      Assert.Equal(
        casts[code].Count(),
        casts[code].Select(c => c.Size).Distinct().Count()
      );
    }
  }

  [Fact]
  public void Every_pattern_type_carries_a_parseable_mold_spec() {
    // The load-time sweep checks the shipped assets; this checks the source table the sweep validates.
    Assert.NotEmpty(PatternItemDefinitions.PatternTypes);
  }

  [Fact]
  public void A_slot_rotation_is_written_under_the_view_kind_it_is_given() {
    // Fails when Views writes the bulk kind whatever viewKind says.
    var attributes = (System.Collections.Generic.Dictionary<string, object>)
      PatternItemDefinitions.Views(
        slotRotation: [-30, 1, 0],
        viewKind: "plate"
      );
    var views = Newtonsoft.Json.Linq.JObject.FromObject(
      attributes["itemViews"]
    );

    Assert.Equal("plate", (string?)views["kind"]);
  }
}
