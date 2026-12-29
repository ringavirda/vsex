using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;

namespace IronIndustryExpanded.Tests;

/// <summary>Registers the seam lumps the seam, cracked and loose ore blocks drop, for the block-only
/// worlds the block laws stand, which define no iiex items.</summary>
internal static class SeamLumpItems {
  /// <summary>Registers an item for each seam lump in <paramref name="world"/>; call from a block
  /// law's prepare step, before the blocks are defined.</summary>
  public static void Register(TestWorld world) {
    world.RegisterItem(
      $"iiex:{BulkOreItemDefinitions.LumpCode(BulkOreItemDefinitions.Ironstone)}"
    );
    world.RegisterItem(
      $"iiex:{BulkOreItemDefinitions.LumpCode(BulkOreItemDefinitions.Hematite)}"
    );
  }
}
