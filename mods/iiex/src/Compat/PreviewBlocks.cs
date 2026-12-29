using System.Collections.Generic;
using ExpandedLib.Migrations;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockStructures.Structural;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// Gives a banded passthrough of a preview, saved without a side letter, the side its band faces: the block is placed
/// with its axis's first side and then turned to the side open to the outside. A plated one becomes riveted.
/// </summary>
public class PreviewBandedPassthroughs
  : IBlockCodeMigration,
    IBlockEntityMigration {
  /// <inheritdoc/>
  public string Name => "preview banded passthroughs";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach (Block block in api.World.Blocks) {
      if (
        block?.Code is not { Domain: "iiex" } code
        || block.Variant["type"] != "passthroughbanded"
        || block.Variant["side"]
          != (block.Variant["orientation"] == "we" ? "w" : "n")
      )
        continue;
      string old = code.Path[..^2];
      yield return (
        new AssetLocation("iiex", old.Replace("pipe-riveted-", "pipe-plated-")),
        code.Clone()
      );
    }
  }

  /// <inheritdoc/>
  public void MigrateBlockEntity(
    AssetLocation oldCode,
    AssetLocation newCode,
    ITreeAttribute? oldState,
    BlockEntity newBlockEntity,
    IWorldAccessor world
  ) {
    if (oldState != null)
      newBlockEntity.FromTreeAttributes(oldState, world);
    Block placed = world.BlockAccessor.GetBlock(newBlockEntity.Pos);
    string side = BandedPassthrough.SideOf(
      world.BlockAccessor,
      newBlockEntity.Pos,
      placed,
      null
    );
    if (side != placed.Variant["side"])
      world.BlockAccessor.ExchangeBlock(
        world.GetBlock(placed.CodeWithVariant("side", side)).BlockId,
        newBlockEntity.Pos
      );
  }
}

/// <summary>Moves a preview's cast-iron stair, saved with its railings in a <c>rail</c> state, onto the stair that
/// holds them in its block entity.</summary>
public class PreviewStairRails : IBlockCodeMigration, IBlockEntityMigration {
  private static readonly (string State, int Rails)[] States =
  [
    ("none", 0),
    ("left", 1),
    ("right", 2),
    ("both", 3),
  ];

  /// <inheritdoc/>
  public string Name => "preview stair railings";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach (Block block in api.World.Blocks) {
      if (
        block?.Code is not { Domain: "iiex" } code
        || !(
          code.Path.StartsWith("castiron-stairs-")
          || code.Path.StartsWith("castiron-gratestairs-")
        )
      )
        continue;
      foreach ((string state, _) in States)
        yield return (
          new AssetLocation("iiex", $"{code.Path}-{state}"),
          code.Clone()
        );
    }
  }

  /// <inheritdoc/>
  public void MigrateBlockEntity(
    AssetLocation oldCode,
    AssetLocation newCode,
    ITreeAttribute? oldState,
    BlockEntity newBlockEntity,
    IWorldAccessor world
  ) {
    if (newBlockEntity is not BlockEntityCastIronStair stair)
      return;
    foreach ((string state, int rails) in States)
      if (rails != 0 && oldCode.Path.EndsWith("-" + state))
        stair.Set(new StairRails(rails, 0, 0));
  }
}

/// <summary>
/// Moves a preview's level railing, a block for each type and side, into the railing cell: a straight one holds the
/// edge its side names, a <c>both</c> one that edge and the opposite, a corner one two edges and the newel between.
/// </summary>
public class PreviewRailings : IBlockCodeMigration, IBlockEntityMigration {
  private static readonly string[] Types = ["straight", "both", "corner"];
  private static readonly string[] Sides = ["n", "w", "s", "e"];

  /// <inheritdoc/>
  public string Name => "preview railings";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach (string type in Types)
      foreach (string side in Sides)
        yield return (
          new AssetLocation("iiex", $"castiron-railing-{type}-{side}"),
          new AssetLocation("iiex", "castiron-railing")
        );
  }

  /// <inheritdoc/>
  public void MigrateBlockEntity(
    AssetLocation oldCode,
    AssetLocation newCode,
    ITreeAttribute? oldState,
    BlockEntity newBlockEntity,
    IWorldAccessor world
  ) {
    if (newBlockEntity is not BlockEntityCastIronRailing railing)
      return;
    string[] parts = oldCode.Path.Split('-');
    (string type, string side) = (parts[^2], parts[^1]);
    int edge = System.Array.IndexOf(RailingCell.EdgeNames, side);
    // A corner saved by its side holds that edge and the one a quarter turn before it.
    int corner = side switch {
      "n" => 1,
      "w" => 0,
      "s" => 3,
      _ => 2,
    };
    railing.Set(
      type switch {
        "corner" => RailingCell.FromSaved(0, 1 << corner, 0),
        "both" => new RailingCell((1 << edge) | (1 << ((edge + 2) % 4)), 0),
        _ => new RailingCell(1 << edge, 0),
      }
    );
  }
}

/// <summary>Turns a preview's level railing held as a block into the straight railing item, two for a <c>both</c>
/// one.</summary>
public class PreviewRailingStacks : IBlockToItemMigration {
  /// <inheritdoc/>
  public string Name => "preview railing stacks";

  /// <inheritdoc/>
  public IEnumerable<(
    AssetLocation oldBlock,
    AssetLocation newItem,
    int itemsPerBlock
  )> GetRemaps(ICoreServerAPI api) {
    foreach (var (old, _) in new PreviewRailings().GetRemaps(api))
      yield return (
        old,
        new AssetLocation("iiex", "castiron-railing-straight"),
        old.Path.Contains("-both-") ? 2 : 1
      );
  }
}

/// <summary>Turns a preview's slope and drop canal pieces into the straight canal of their brick and axis. The metal
/// a piece held is not carried.</summary>
public class PreviewCanalSlopes : IBlockCodeMigration {
  /// <inheritdoc/>
  public string Name => "preview canal slopes";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach (Block block in api.World.Blocks) {
      if (
        block?.Code is not { Domain: "iiex" } code
        || !code.Path.StartsWith("molten-canal-straight-")
      )
        continue;
      string brick = block.Variant["brick"];
      bool ns = block.Variant["orientation"] == "ns";
      foreach (string facing in ns ? new[] { "ns", "sn" } : ["we", "ew"])
        yield return (
          new AssetLocation("iiex", $"molten-canal-slope-{brick}-{facing}"),
          code.Clone()
        );
      foreach (string facing in ns ? new[] { "n", "s" } : ["w", "e"])
        yield return (
          new AssetLocation("iiex", $"molten-canal-slopedrop-{brick}-{facing}"),
          code.Clone()
        );
    }
  }
}
