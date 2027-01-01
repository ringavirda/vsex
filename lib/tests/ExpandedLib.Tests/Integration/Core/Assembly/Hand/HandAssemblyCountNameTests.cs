using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The name a hand assembly line gives the pieces it counts.</summary>
public class HandAssemblyCountNameTests {
  // Fails when a count of one reads the item's plural name, or another count reads the singular.
  [Theory]
  [InlineData("en", "Shaft key")]
  [InlineData("ru", "Шпонка вала")]
  [InlineData("uk", "Шпонка вала")]
  public void A_count_of_one_reads_in_the_singular(string locale, string one) {
    using var world = new TestWorld();
    world.RegisterItem("iiex:shaftkey");
    using var lang = RealLang.Use(locale);
    string plural = Vintagestory.API.Config.Lang.Get("iiex:item-shaftkey");

    Assert.Equal(
      one,
      HandAssemblyServer.FastenerName(world.World, "iiex:shaftkey", 1)
    );
    Assert.Equal(
      plural,
      HandAssemblyServer.FastenerName(world.World, "iiex:shaftkey", 2)
    );
    Assert.NotEqual(one, plural);
  }

  // Fails when a joint either item keys reads as its pattern or as one of the two (mutant: the WholeCodes branch out of HandAssemblyServer.ItemName).
  [Fact]
  public void An_any_of_reads_as_each_of_its_names() {
    using var world = new TestWorld();
    world.RegisterItem("iiex:shaftkey");
    world.RegisterItem("iiex:smallsquarehalf");
    using var lang = RealLang.Use("en");

    Assert.Equal(
      "Shaft key or small square half",
      HandAssemblyServer.FastenerName(
        world.World,
        "@(iiex:shaftkey|iiex:smallsquarehalf)",
        1
      )
    );
  }

  // Fails when a bolt cost of one reads a single bolt in place of the bundle's own name.
  [Theory]
  [InlineData("en", "Bolts and nuts")]
  [InlineData("ru", "Болты и гайки")]
  [InlineData("uk", "Болти та гайки")]
  public void One_bundle_of_bolts_reads_as_the_item(string locale, string one) {
    using var world = new TestWorld();
    world.RegisterItem("iiex:bolt");
    using var lang = RealLang.Use(locale);

    Assert.Equal(
      one,
      HandAssemblyServer.FastenerName(world.World, "iiex:bolt", 1)
    );
  }
}
