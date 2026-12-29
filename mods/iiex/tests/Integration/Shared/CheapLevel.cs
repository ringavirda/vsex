using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The recipe costs of a loaded world at the cheap level while it lives, and the normal level again once it
/// is disposed, so a world other classes share is left as it was found.</summary>
public sealed class CheapLevel : IDisposable {
  private readonly ICoreAPI _api;
  private readonly Dictionary<string, RecipeCostEntry> _catalogue =
    IiexRecipeConfig.DefaultCatalogue();

  /// <param name="world">A world holding the normal costs, as <see cref="SharedIiex"/> leaves it.</param>
  public CheapLevel(TestWorld world) {
    _api = world.Api;
    ExRecipeCosts.EnsureNormalExtracted(_api, _catalogue);
    ExRecipeCosts.EnsureScaledLevel(
      _catalogue,
      "cheap",
      0.5,
      IiexRecipeConfig.ScalesAtDerivedLevel
    );
    ExRecipeCosts.Apply(_api, _catalogue, "cheap");
  }

  public void Dispose() =>
    ExRecipeCosts.Apply(_api, _catalogue, ExRecipeCosts.ProfileNormal);
}

/// <summary>A stage's required stacks come back to the normal ones once a <see cref="CheapLevel"/> is disposed.</summary>
[Collection(SharedIiex.Name)]
public class CheapLevelTests(SharedIiex shared) {
  private static int[] Quantities(TestWorld world) =>
    [
      .. world
        .World.GetBlock(new AssetLocation("iiex:forming-lathe-n"))
        .BlockEntityBehaviors.First(b => b.Name == "ExRightClickConstructable")
        .properties.Token["stages"]![1]["requireStacks"]!.Select(r =>
        (int)r["quantity"]!
      ),
    ];

  // Fails when CheapLevel.Dispose does not apply the normal profile again, so the next class reads halved stacks.
  [Fact]
  public void A_disposed_cheap_level_leaves_the_normal_stacks() {
    TestWorld world = shared.World;
    int[] normal = Quantities(world);
    int[] cheap;
    using (new CheapLevel(world))
      cheap = Quantities(world);

    Assert.NotEqual(normal, cheap);
    Assert.Equal(normal, Quantities(world));
  }
}
