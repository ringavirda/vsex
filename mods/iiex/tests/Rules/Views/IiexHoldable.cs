using System;
using System.IO;
using ExpandedLib.Testing;

namespace IronIndustryExpanded.Tests;

/// <summary>The census of which iiex codes a survival player can hold, built once on the shared world with the recipes
/// loaded and the kit the craft walk reads.</summary>
internal static class IiexHoldable {
  private static readonly Lazy<Holdable.Census> Built = new(Build);

  /// <summary>The census of the iiex collectibles.</summary>
  internal static Holdable.Census Census => Built.Value;

  private static Holdable.Census Build() {
    TestWorld world = SharedIiex.Get();
    CraftWalkGuards.StartPower(world);
    return Holdable.Run(
      world,
      "iiex",
      Path.Combine(
        RepoPaths.Mod("iiex"),
        "tests",
        "Rules",
        "Lists",
        "craft-kit.json"
      )
    );
  }
}
