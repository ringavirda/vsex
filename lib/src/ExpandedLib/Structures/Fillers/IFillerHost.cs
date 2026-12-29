using System;
using ExpandedLib.Helpers;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Structures;

/// <summary>A mega-block whose footprint cells are declared by its <c>fillerOffsets</c> attribute node.</summary>
public interface IFillerHost {
  /// <summary>The block's <c>fillerOffsets</c> JSON node, or null if none.</summary>
  JsonObject? FillerOffsets { get; }

  /// <summary>The turn in degrees (0, 90, 180 or 270) that takes the north-frame <c>fillerOffsets</c>
  /// to this variant's placement.</summary>
  /// <remarks>Unless overridden, a <see cref="Block"/> reads its <c>side</c> variant, or its <c>orientation</c>
  /// variant without one, through <see cref="ExOrientation.AngleFromSide"/> (0 with neither), adds its
  /// <c>structureTurn</c> attribute (degrees in quarter turns, default 0) and folds the sum below 360; any other
  /// host is 0. A block of a mod compiled against an exlib older than 0.9.0 answers with its own
  /// <c>StructureAngle</c> or <c>BodyAngle</c> where it has one.</remarks>
  int StructureAngle =>
    this is Block block ? OlderFillerHost.TurnOf(block) ?? AngleOf(block) : 0;

  internal static int AngleOf(Block block) =>
    (
      ExOrientation.AngleFromSide(
        block.Variant?["side"] ?? block.Variant?["orientation"]
      ) + StructureTurn(block.Attributes?.Token)
    ) % 360;

  // As JsonObject's indexer and AsInt read it, without the wrapper they allocate.
  private static int StructureTurn(JToken? attributes) =>
    attributes is JObject node
    && node.TryGetValue(
      "structureTurn",
      StringComparison.OrdinalIgnoreCase,
      out JToken? turn
    )
      ? (turn as JValue)?.Value switch {
        long whole => (int)whole,
        int whole => whole,
        float real => (int)real,
        double real => (int)real,
        string text when int.TryParse(text, out int parsed) => parsed,
        _ => 0,
      }
      : 0;
}
