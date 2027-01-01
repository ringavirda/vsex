using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>
/// The trade, stage, kind and systems of each diagram, as the design table reads them from the item's
/// <c>design</c> attribute: <c>{"trade": "furnaces", "stage": 3, "kind": "megablock", "systems": ["air"]}</c>.
/// </summary>
/// <remarks>
/// <c>trade</c> is one of <see cref="TradeCodes"/>, or <c>domain:name</c> for another mod's own trade,
/// named by that domain's <c>diagramtrade-{name}</c>. <c>stage</c>, <c>kind</c> and <c>systems</c> are
/// optional; without <c>kind</c> it comes from what the diagram's keyed recipes make.
/// </remarks>
public static class DiagramTypes {
  /// <summary>The item attribute holding a diagram's design.</summary>
  public const string DesignAttribute = "design";

  /// <summary>The trade of a diagram whose <c>design</c> names none.</summary>
  public const string OtherTrade = "other";

  /// <summary>The eight systems, in the order the categories are held.</summary>
  public static readonly IReadOnlyList<string> SystemCodes =
  [
    "steam",
    "water",
    "air",
    "mpenergy",
    "vanillamp",
    "molten",
    "fire",
    "items",
  ];

  /// <summary>Our seven trades, in the order the design table's column lists them.</summary>
  public static readonly IReadOnlyList<string> TradeCodes =
  [
    "furnaces",
    "casting",
    "power",
    "machinetools",
    "forming",
    "pipes",
    "benches",
  ];

  /// <summary>The six kinds, in the order the category list holds them.</summary>
  public static readonly IReadOnlyList<string> KindCodes =
  [
    "multiblock",
    "megablock",
    "item",
    "block",
    "set",
    "refit",
  ];

  private const string DefaultKind = "item";

  /// <summary>Receives one message for each diagram without a usable <c>design</c> and for each unknown
  /// trade, kind or system code; null drops silently.</summary>
  public static ILogger? Logger { get; set; }

  /// <summary>The kind of a diagram.</summary>
  /// <param name="world">The world whose recipes are read.</param>
  /// <param name="diagram">A diagram item.</param>
  /// <returns>One of <see cref="KindCodes"/>.</returns>
  public static string Kind(IWorldAccessor world, Item diagram) =>
    Find(world, diagram).Kind ?? DefaultKindOf(world, diagram);

  /// <summary>The systems of a diagram.</summary>
  /// <param name="world">The world the diagram is loaded in.</param>
  /// <param name="diagram">A diagram item.</param>
  /// <returns>The known codes of <see cref="SystemCodes"/> in the attribute's order; empty when it names
  /// none.</returns>
  public static IReadOnlyList<string> Systems(
    IWorldAccessor world,
    Item diagram
  ) => Find(world, diagram).Systems;

  /// <summary>The trade of a diagram.</summary>
  /// <param name="world">The world the diagram is loaded in.</param>
  /// <param name="diagram">A diagram item.</param>
  /// <returns>One of <see cref="TradeCodes"/>, another mod's <c>domain:name</c>, or
  /// <see cref="OtherTrade"/>.</returns>
  public static string Trade(IWorldAccessor world, Item diagram) =>
    Find(world, diagram).Trade;

  /// <summary>The playthrough stage that first needs a diagram.</summary>
  /// <param name="world">The world the diagram is loaded in.</param>
  /// <param name="diagram">A diagram item.</param>
  /// <returns>The stage, from 1; <see cref="int.MaxValue"/> for a diagram no stage needs.</returns>
  public static int Stage(IWorldAccessor world, Item diagram) =>
    Find(world, diagram).Stage is > 0 and int stage ? stage : int.MaxValue;

  private static readonly ConditionalWeakTable<
    ICoreAPI,
    Dictionary<AssetLocation, Entry>
  > Cache = new();

  private static Entry Find(IWorldAccessor world, Item diagram) {
    Dictionary<AssetLocation, Entry> read = Cache.GetValue(world.Api, _ => []);
    if (!read.TryGetValue(diagram.Code, out Entry? entry))
      read[diagram.Code] = entry = Read(diagram);
    return entry;
  }

  private static Entry Read(Item diagram) {
    if (diagram.Attributes?[DesignAttribute].Token is not JObject design) {
      Logger?.Warning(
        "[iiex] diagram {0} has no '{1}' attribute; listed under Other.",
        diagram.Code,
        DesignAttribute
      );
      return new Entry(OtherTrade, 0, null, []);
    }

    string? kind = (string?)design["kind"];
    if (kind != null && !KindCodes.Contains(kind)) {
      Logger?.Warning(
        "[iiex] diagram {0}: design.kind '{1}' is unknown; using {2}.",
        diagram.Code,
        kind,
        DefaultKind
      );
      kind = DefaultKind;
    }

    var systems = new List<string>();
    foreach (JToken token in design["systems"] as JArray ?? []) {
      string system = token.ToString();
      if (SystemCodes.Contains(system))
        systems.Add(system);
      else
        Logger?.Warning(
          "[iiex] diagram {0}: design.systems '{1}' is unknown; dropped.",
          diagram.Code,
          system
        );
    }

    return new Entry(
      TradeOf(diagram, (string?)design["trade"]),
      design["stage"]?.Type == JTokenType.Integer ? (int)design["stage"]! : 0,
      kind,
      systems
    );
  }

  private static string TradeOf(Item diagram, string? trade) {
    string[] parts = trade?.Split(':') ?? [];
    // Ours may be written with or without the iiex domain.
    string? bare = parts.Length == 2 && parts[0] == "iiex" ? parts[1] : trade;
    if (bare != null && TradeCodes.Contains(bare))
      return bare;
    if (
      parts.Length == 2
      && parts[0] != "iiex"
      && parts[0].Length > 0
      && parts[1].Length > 0
    )
      return trade!;
    Logger?.Warning(
      "[iiex] diagram {0}: design.trade '{1}' is no trade; listed under Other.",
      diagram.Code,
      trade ?? ""
    );
    return OtherTrade;
  }

  private static string DefaultKindOf(IWorldAccessor world, Item diagram) {
    var made = RecipeDiagram
      .Makes(world, diagram.Code.ToString())
      .Select(r => r.Output?.ResolvedItemStack?.Block)
      .Where(b => b != null && b.Id != 0)
      .ToList();
    if (
      made.Any(b =>
        b!.Attributes?["multiblockLayout"].Exists == true
        || b.Attributes?["multiblockStructure"].Exists == true
      )
    )
      return "multiblock";
    return made.Any(b => BlockLayouts.FillerOffsets(b!)?.Exists == true)
      ? "megablock"
      : DefaultKind;
  }

  private sealed record Entry(
    string Trade,
    int Stage,
    string? Kind,
    IReadOnlyList<string> Systems
  );
}
