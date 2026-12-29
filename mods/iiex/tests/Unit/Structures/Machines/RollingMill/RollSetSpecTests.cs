using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.BlockStructures.Forming;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The roll-set tooling contract: family, accepted stock, barrel width and torque;
/// nothing about what the metal becomes.</summary>
public class RollSetSpecTests {
  private static JsonObject Json(string json) => new(JToken.Parse(json));

  private const string FlatSet = """
    {
      "schema": 1,
      "family": "flat",
      "accepts": [ "bloom", "billet" ],
      "barrelWidth": 4.0,
            "rollRadius": 3.7,
      "minTorque": 2.0
    }
    """;

  private static RollSetSpec Parse(string json) {
    Assert.True(
      RollSetSpec.TryParse(
        Json(json),
        out RollSetSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  private static string Rejects(string json) {
    Assert.False(RollSetSpec.TryParse(Json(json), out _, out string? error));
    Assert.NotNull(error);
    return error!;
  }

  #region Parsing

  [Fact]
  public void A_well_formed_set_parses_every_field() {
    RollSetSpec spec = Parse(FlatSet);

    Assert.Equal(1, spec.Schema);
    Assert.Equal("flat", spec.Family);
    Assert.Equal(["bloom", "billet"], spec.Accepts);
    Assert.Equal(4.0f, spec.BarrelWidth);
    Assert.Equal(3.7f, spec.RollRadius);
    Assert.Equal(2.0f, spec.MinTorque);
  }

  [Fact]
  public void An_undeclared_schema_reads_as_the_first_one() {
    Assert.Equal(1, Parse(FlatSet.Replace("\"schema\": 1,", "")).Schema);
  }

  [Fact]
  public void A_set_from_a_newer_build_is_refused_rather_than_mis_read() {
    Assert.Contains(
      "99",
      Rejects(FlatSet.Replace("\"schema\": 1,", "\"schema\": 99,"))
    );
  }

  [Fact]
  public void A_set_belonging_to_no_roller_family_is_rejected() {
    // The family selects the set's branch of a stage route.
    Assert.Contains(
      "family",
      Rejects(FlatSet.Replace("\"family\"", "\"unused\""))
    );
  }

  [Fact]
  public void A_set_that_bites_nothing_is_rejected() {
    Assert.Contains(
      "accepts",
      Rejects(FlatSet.Replace("[ \"bloom\", \"billet\" ]", "[ ]"))
    );
  }

  [Fact]
  public void A_barrel_width_is_required_because_the_mill_cannot_guess_it() {
    Assert.Contains(
      "barrelWidth",
      Rejects(FlatSet.Replace("\"barrelWidth\"", "\"unused\""))
    );
  }

  [Fact]
  public void A_roll_radius_is_required_because_the_bite_and_the_travel_read_it() {
    Assert.Contains(
      "rollRadius",
      Rejects(FlatSet.Replace("\"rollRadius\"", "\"unused\""))
    );
  }

  [Fact]
  public void A_missing_attribute_is_reported_rather_than_throwing() {
    Assert.False(RollSetSpec.TryParse(null, out _, out string? error));
    Assert.Contains(RollSetSpec.AttributeKey, error!);
  }

  [Fact]
  public void A_set_only_bites_the_forms_it_declares() {
    RollSetSpec spec = Parse(FlatSet);

    Assert.True(spec.AcceptsForm("bloom"));
    Assert.False(spec.AcceptsForm("pile4"));
    Assert.False(spec.AcceptsForm(null));
  }

  #endregion

  #region Overhang

  [Fact]
  public void Stock_wider_than_the_barrel_overhangs_it() {
    RollSetSpec spec = Parse(FlatSet); // barrel 4 wide

    Assert.False(spec.OverhangsBarrel(4f)); // exactly filling the barrel fits
    Assert.True(spec.OverhangsBarrel(4.24f));
  }

  #endregion
}
