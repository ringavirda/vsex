using System.Reflection;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

[Collection("MetalRegistry")]
public class TestMetalsTests {
  private static AssetLocation Cinder => new(CinderMetal.Code);

  public TestMetalsTests() {
    MetalRegistry.Clear();
    MetalRegistry.RemoveRecoveryCount(CinderMetal.Code);
  }

  // Fails when the standing metal is registered over, or is taken out with the test's own.
  [Fact]
  public void A_standing_cinder_is_taken_as_it_is() {
    var standing = new MetalDef {
      Code = "tapcinder",
      MoltenItem = CinderMetal.Code,
    };
    MetalRegistry.Register(standing);

    CinderMetal.Register(new TestWorld());
    new RestoreTestMetalsAttribute().After(null!);

    Assert.True(MetalRegistry.TryGet(Cinder, out MetalDef held));
    Assert.Same(standing, held);
    MetalRegistry.Clear();
  }

  // Fails when no test of the assembly takes its metals out.
  [Fact]
  public void Every_test_of_the_assembly_is_restored() =>
    Assert.NotNull(
      typeof(TestMetalsTests).Assembly.GetCustomAttribute<RestoreTestMetalsAttribute>()
    );

  // Fails when the metal or its recovery rate is left behind.
  [Fact]
  public void A_registered_cinder_is_gone_after_the_test() {
    CinderMetal.Register(new TestWorld());
    Assert.True(MetalRegistry.TryGet(Cinder, out _));

    new RestoreTestMetalsAttribute().After(null!);

    Assert.False(MetalRegistry.TryGet(Cinder, out _));
    Assert.Empty(MetalRegistry.All);
    Assert.Null(MetalRegistry.RecoveryCountOf(Cinder));
  }
}
