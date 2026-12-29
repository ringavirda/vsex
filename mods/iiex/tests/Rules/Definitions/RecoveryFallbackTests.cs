using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped <see cref="IiexConfig.MetalRecoveryFallback"/> default against a recovery
/// that asks for the fallback, as the sand casting bed's runner harvest and the converter do. Fails
/// when the default names a block: the recovery resolves items only.</summary>
public class RecoveryFallbackTests {
  [Fact]
  public void A_fallback_recovery_under_the_shipped_default_drops_slag() {
    var world = new TestWorld();
    world.RegisterItem(SlagItemDefinitions.MoltenCode);

    // The registry is a process-wide static other tests share; restored in the finally block.
    AssetLocation? previous = MetalRegistry.DefaultRecoveryFallback;
    MetalRegistry.DefaultRecoveryFallback = new AssetLocation(
      new IiexConfig().MetalRecoveryFallback
    );
    try {
      // No gold bit is registered, so the solid drop does not resolve and the fallback applies.
      ItemStack? drop = MoltenChisel.BuildRecovery(
        world.World,
        new AssetLocation("game:ingot-gold"),
        900f,
        20,
        slagFallback: true
      );

      Assert.NotNull(drop);
      Assert.Equal(
        SlagItemDefinitions.MoltenCode,
        drop!.Collectible.Code.ToString()
      );
      Assert.Equal(4, drop.StackSize);
    } finally {
      MetalRegistry.DefaultRecoveryFallback = previous;
    }
  }
}
