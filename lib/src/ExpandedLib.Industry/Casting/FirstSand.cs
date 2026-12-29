using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Casting;

/// <summary>The sand a diagram click pays for a station's first stage, kept on the station so breaking it
/// at that stage gives the sand back at the salvage ratio; from the second stage on the construction returns it
/// with the stages' sand.</summary>
public static class FirstSand {
  private const string Key = "rock";

  /// <summary>Records the rock of the sand a click paid on the station's construction.</summary>
  /// <param name="station">The placed station; nothing is recorded when it has no construction.</param>
  /// <param name="rock">The paid sand's <c>rock</c> variant.</param>
  public static void Record(BlockEntity station, string rock) {
    if (
      station.GetBehavior<ExRightClickConstructable>() is not { } construction
    )
      return;
    var tree = new TreeAttribute();
    construction.ToTreeAttributes(tree);
    var wildcards = tree["wildcards"] as TreeAttribute ?? new TreeAttribute();
    wildcards[Key] = new StringAttribute(rock);
    tree["wildcards"] = wildcards;
    construction.FromTreeAttributes(tree, station.Api.World);
    station.MarkDirty(true);
  }

  internal static bool IsRecorded(BlockEntity station) =>
    station.GetBehavior<ExRightClickConstructable>()?.StoredVariant(Key)
    != null;

  /// <summary>Drops the recorded sand at the salvage ratio of the station's domain (all of it when the domain
  /// registers none) when the station breaks before its second stage.</summary>
  /// <param name="station">The station being broken.</param>
  /// <param name="count">Sand blocks the click paid.</param>
  /// <param name="byPlayer">Who broke it; a creative player and an unrecorded click get nothing back.</param>
  public static void Refund(BlockEntity station, int count, IPlayer? byPlayer) {
    if (
      byPlayer?.WorldData.CurrentGameMode == EnumGameMode.Creative
      || station.GetBehavior<ExRightClickConstructable>()
        is not { IsAsPlaced: true } construction
    )
      return;
    var tree = new TreeAttribute();
    construction.ToTreeAttributes(tree);
    if (
      (tree["wildcards"] as TreeAttribute)?[Key] is not StringAttribute rock
      || station.Api.World.GetBlock(
        new AssetLocation("game:sand-" + rock.value)
      )
        is not { Id: not 0 } sand
    )
      return;
    float ratio =
      ExRccSettings.BrokenDropsRatio(station.Block.Code.Domain) ?? 1f;
    int returned = GameMath.RoundRandom(station.Api.World.Rand, count * ratio);
    if (returned > 0)
      station.Api.World.SpawnItemEntity(
        new ItemStack(sand, returned),
        station.Pos
      );
  }
}
