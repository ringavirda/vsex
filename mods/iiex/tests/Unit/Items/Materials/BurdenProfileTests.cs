using ExpandedLib.Industry.Heat;
using IronIndustryExpanded;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The config-driven burden-grade classifier: how a mix's flux fraction maps to a named grade through
/// <see cref="IiexConfig.BurdenProfiles"/>, and that retuning the config re-grades the same mix. Burden
/// is ore and flux, flux its only quality.
/// </summary>
public class BurdenProfileTests {
  #region Default grades

  [Theory]
  [InlineData(0f, 0f, "iiex:burden-profile-empty")]
  // Boundaries belong to the earlier band: the list is scanned in order, both ends inclusive.
  [InlineData(99f, 1f, "iiex:burden-profile-underfluxed")]
  [InlineData(97f, 3f, "iiex:burden-profile-underfluxed")]
  [InlineData(96f, 4f, "iiex:burden-profile-standard")]
  [InlineData(95f, 5f, "iiex:burden-profile-standard")]
  [InlineData(92f, 8f, "iiex:burden-profile-standard")]
  [InlineData(90f, 10f, "iiex:burden-profile-overfluxed")]
  [InlineData(50f, 50f, "iiex:burden-profile-overfluxed")]
  public void Default_bands_classify_by_flux_fraction(
    float iron,
    float flux,
    string expected
  ) {
    Assert.Equal(
      expected,
      Burden.ProfileLangKey(new BurdenMix(iron, flux, 0f))
    );
  }

  // Fails when the bare grade key keeps the profile's advice key or loses a band's name.
  [Theory]
  [InlineData(97f, 3f, "iiex:burden-grade-underfluxed")]
  [InlineData(95f, 5f, "iiex:burden-grade-standard")]
  [InlineData(90f, 10f, "iiex:burden-grade-overfluxed")]
  [InlineData(0f, 0f, "iiex:burden-grade-empty")]
  public void The_grade_key_names_the_band_without_advice(
    float iron,
    float flux,
    string expected
  ) {
    Assert.Equal(expected, Burden.GradeLangKey(new BurdenMix(iron, flux, 0f)));
  }

  // Fails when the grade reads flux over the whole mix, fuel included (mutant: FluxShare divides by Sum).
  [Fact]
  public void A_stamped_fuel_part_cannot_change_the_grade() {
    Assert.Equal(
      Burden.ProfileLangKey(new BurdenMix(95f, 5f, 0f)),
      Burden.ProfileLangKey(new BurdenMix(95f, 5f, 50f))
    );
    Assert.Equal(
      "iiex:burden-profile-standard",
      Burden.ProfileLangKey(new BurdenMix(96.97f, 3.03f, 12f))
    );
  }

  // Fails when a mix of fuel alone grades by its fuel (mutant: the empty test reads HasContent).
  [Fact]
  public void A_mix_with_no_iron_or_flux_reads_unmixed() {
    Assert.Equal(
      "iiex:burden-profile-empty",
      Burden.ProfileLangKey(new BurdenMix(0f, 0f, 20f))
    );
  }

  [Fact]
  public void Two_batches_at_the_same_ratio_read_the_same_grade_and_merge() {
    // Two batches at the same ratio must carry identical attribute sets, or they read as different grades.
    // Written through Burden.Write, not hand-set attributes.
    var mix = new BurdenMix(190f, 10f, 0f);
    ItemStack first = TestStack();
    ItemStack second = TestStack();
    Burden.Write(first, mix);
    Burden.Write(second, mix);

    Assert.Equal(
      Burden.ProfileLangKey(mix),
      Burden.ProfileLangKey(Burden.Read(first))
    );
    Assert.Equal(
      Burden.ProfileLangKey(Burden.Read(first)),
      Burden.ProfileLangKey(Burden.Read(second))
    );
    // Indistinguishable attributes are what let them stack in a hopper.
    Assert.Equal(Burden.Read(first), Burden.Read(second));
    Assert.True(first.Attributes.Equals(null!, second.Attributes));
  }

  private static ItemStack TestStack() =>
    new(new Item { Code = new AssetLocation("iiex:burden"), ItemId = 9100 }, 1);

  #endregion

  #region Config-driven

  [Fact]
  public void Retuning_the_config_bands_regrades_the_same_mix() {
    var original = IiexValues.BurdenProfiles;
    try {
      IiexValues.Edit(c =>
        c.BurdenProfiles = [new() { Key = "heavyflux", MinFlux = 0.4f }]
      );

      // 10 % flux matches no band: the custom one needs >= 40 %; the mix is off-spec.
      Assert.Equal(
        "iiex:burden-profile-offspec",
        Burden.ProfileLangKey(new BurdenMix(90f, 10f, 0f))
      );
      // 50 % flux hits the single custom grade.
      Assert.Equal(
        "iiex:burden-profile-heavyflux",
        Burden.ProfileLangKey(new BurdenMix(50f, 50f, 0f))
      );
    } finally {
      IiexValues.Edit(c => c.BurdenProfiles = original);
    }
  }

  #endregion
}
