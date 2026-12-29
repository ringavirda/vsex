using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Casting;

/// <summary>How a station's pattern is moulded.</summary>
public enum MouldKind {
  /// <summary>Pressed into one bed of sand, its top face open.</summary>
  Open,

  /// <summary>Pressed into the drag and closed under a cope; only at a station whose kind lists it.</summary>
  Closed,
}

/// <summary>The order the pieces of a filling take metal.</summary>
public enum FillOrder {
  /// <summary>One piece at a time in pressing order, each fed through the one before.</summary>
  Chain,

  /// <summary>One row fed by a main runner: pairs of pieces in pressing order, outward from the drop.</summary>
  Pairs,

  /// <summary>Two rows, the back row behind the front: the front pieces take metal in pairs outward from the drop, each back piece after its front piece through the gate at the sand top.</summary>
  Rows,
}

/// <summary>The mould a pattern gives at one station, built from its casting job (<see cref="CastingWork"/>).</summary>
/// <param name="Schema">Schema version of the declaration.</param>
/// <param name="Station">The code of the <see cref="CastingStationKind"/> this spec is for.</param>
/// <param name="Shape">The filling-shape asset shown while the impression is present.</param>
/// <param name="Pieces">How many castings one pour at this station yields.</param>
/// <param name="Capacity">Units of metal the impression holds with every piece pressed: <paramref name="Pieces"/> times the pattern's <c>units</c>.</param>
/// <param name="Cavity">Molten-renderer fill boxes in 16-space, one per piece, in pressing order; a piece of several boxes gives the box that bounds them.</param>
/// <param name="Fill">The order the pressed pieces take metal.</param>
/// <param name="Output">What a full piece yields on shake-out; its quantity is <paramref name="Pieces"/>, the most a pour casts.</param>
/// <param name="MinPourTemp">Pour temperature (C) below which a fill is a misrun; 0 disables the check.</param>
/// <param name="Mould">How the pattern is moulded; <see cref="MouldKind.Open"/> unless declared.</param>
/// <param name="Share">Units of metal the pour's head holds beyond the pieces, returned as scrap on shake-out; 0 unless declared.</param>
/// <param name="Core">Item code of the dry core each piece is cast around; null when the pieces cast solid.</param>
/// <param name="PieceBoxes">The fill boxes of each piece in 16-space, one array per piece in pressing order; null when every piece is the one box of its <paramref name="Cavity"/> entry.</param>
/// <param name="Exposure">Surface over volume of one drawn piece, in 1 per voxel, which sets the station's cooling rate (<see cref="Molten.MoltenCooling.Rate"/>); 0 when undeclared, which leaves the cell's declared rate.</param>
public sealed record MoldSpec(
  int Schema,
  string Station,
  string Shape,
  int Pieces,
  int Capacity,
  Cuboidf[] Cavity,
  FillOrder Fill,
  JsonItemStack Output,
  float MinPourTemp,
  MouldKind Mould = MouldKind.Open,
  int Share = 0,
  string? Core = null,
  Cuboidf[][]? PieceBoxes = null,
  float Exposure = 0f
) {
  /// <summary>The cuts in the sand the metal runs through and stands in beside the pieces, in the order they stand in the filling's shape; empty when it has none.</summary>
  public IReadOnlyList<MoldFeed> Feeds { get; init; } = [];

  /// <summary>The spec of a pour whose canal stands at the right cell of the station's face: the metal of the filling's twin (<see cref="FillingShapes.RightOf"/>) and what the entry's <c>right</c> changes; null when the filling has no twin.</summary>
  public MoldSpec? Right { get; init; }

  /// <summary>Item codes, domain included, of the molten metals the pattern casts a piece from: the attribute's <c>metals</c> list. Empty when it declares none, and any metal then casts.</summary>
  public IReadOnlyList<string> Metals { get; init; } = [];

  /// <summary>Whether a cast of <paramref name="metal"/> gives the pieces; a cast of a metal the pattern does not take is all scrap.</summary>
  /// <param name="metal">Item code of the molten metal, domain included.</param>
  public bool Takes(string metal) =>
    Metals.Count == 0 || Metals.Contains(metal);

  /// <summary>The spec of a pour fed on <paramref name="side"/>: <see cref="Right"/> on the right where there is one, this spec otherwise.</summary>
  /// <param name="side">The recorded feed side.</param>
  public MoldSpec ForSide(FeedSide side) =>
    side == FeedSide.Right && Right is { } right ? right : this;

  /// <summary>Units of metal one piece holds.</summary>
  public int UnitsPerPiece => Capacity / Pieces;

  /// <summary>The fill boxes of each piece in pressing order: the boxes drawn for it, or its <see cref="Cavity"/> box alone.</summary>
  public Cuboidf[][] BoxesPerPiece =>
    PieceBoxes ?? [.. Cavity.Select(box => new[] { box })];

  /// <summary>Every fill box of the first <paramref name="pressed"/> pieces, in pressing order; at most all the pieces.</summary>
  /// <param name="pressed">Pieces pressed so far.</param>
  public Cuboidf[] PressedBoxes(int pressed) =>
    [.. BoxesPerPiece.Take(pressed).SelectMany(boxes => boxes)];

  /// <summary>The <see cref="Schema"/> of a spec built from a casting job.</summary>
  public const int CurrentSchema = SpecSchema.First;

  internal static bool TryParseMetals(
    JsonObject node,
    out string[] metals,
    out string? error
  ) {
    metals = [];
    error = null;
    if (!node.Exists)
      return true;
    if (
      node.Token is not JArray { Count: > 0 } list
      || list.Any(entry =>
        entry.Type != JTokenType.String
        || entry.Value<string>()!.Split(':')
          is not [{ Length: > 0 }, { Length: > 0 }]
        || entry.Value<string>()!.Contains('*')
      )
    ) {
      error =
        "'metals' must be a list of metal item codes, each with its domain and without wildcards";
      return false;
    }
    metals =
    [
      .. list.Select(entry =>
        new AssetLocation(entry.Value<string>()).ToString()
      ),
    ];
    return true;
  }

  internal static bool TryParseMould(string name, out MouldKind mould) {
    switch (name) {
      case "open":
        mould = MouldKind.Open;
        return true;
      case "closed":
        mould = MouldKind.Closed;
        return true;
      default:
        mould = default;
        return false;
    }
  }

  private static readonly string[] RightKeys =
  [
    "pieces",
    "fill",
    "share",
    "exposure",
  ];

  private static readonly string[] BoxKeys = ["cavity", "feeds"];

  private static string OwnBoxes(string key) =>
    $"'{key}' is not read: the boxes of the metal stand in the filling's shape, under its top-level group '{FillingShape.MetalGroup}'";

  internal static bool TryParseStation(
    JsonObject node,
    int schema,
    CastingStationKind kind,
    int units,
    float minPourTemp,
    JsonItemStack output,
    out MoldSpec? spec,
    out string? error,
    bool isRight = false
  ) {
    spec = null;

    string? typed = BoxKeys.FirstOrDefault(key => node[key].Exists);
    if (typed != null) {
      error = OwnBoxes(typed);
      return false;
    }

    string shape = node["shape"].AsString("");
    if (string.IsNullOrWhiteSpace(shape)) {
      error = "missing 'shape'";
      return false;
    }

    int pieces = node["pieces"].AsInt(0);
    if (pieces < 1) {
      error = $"pieces must be >= 1 (was {pieces})";
      return false;
    }

    if (
      !TryReadFilling(
        isRight ? FillingShapes.RightOf(shape) : shape,
        pieces,
        out FillingShape? filling,
        out error
      )
    )
      return false;
    FillingShape? twin = null;
    if (!isRight) {
      twin = FillingShapes.For(FillingShapes.RightOf(shape), out error);
      if (error != null)
        return false;
    }
    IReadOnlyList<Cuboidf[]> pieceBoxes = filling!.Pieces;
    Cuboidf[] boxes = [.. pieceBoxes.Select(Bounds)];
    bool grouped = pieceBoxes.Any(group => group.Length > 1);

    string fillStr = node["fill"].AsString("chain");
    FillOrder? fill = fillStr switch {
      "chain" => FillOrder.Chain,
      "pairs" => FillOrder.Pairs,
      "rows" => FillOrder.Rows,
      _ => null,
    };
    if (fill is null) {
      error = $"invalid fill '{fillStr}' (expected 'chain', 'pairs' or 'rows')";
      return false;
    }
    if (fill == FillOrder.Rows && pieces % 2 != 0) {
      error = $"fill 'rows' needs an even number of pieces (was {pieces})";
      return false;
    }

    string mouldStr = node["mould"].AsString("open");
    if (!TryParseMould(mouldStr, out MouldKind mould)) {
      error = $"invalid mould '{mouldStr}' (expected 'open' or 'closed')";
      return false;
    }
    if (!kind.Takes(mould)) {
      error =
        $"mould '{mouldStr}' is not taken by '{kind.Code}' (takes {string.Join(", ", kind.Moulds.Select(m => $"'{m.ToString().ToLowerInvariant()}'"))})";
      return false;
    }

    int share = node["share"].AsInt(0);
    if (share < 0) {
      error = $"share must be >= 0 (was {share})";
      return false;
    }

    string? core = node["core"].AsString();
    if (node["core"].Exists && string.IsNullOrWhiteSpace(core)) {
      error = "'core' must name an item";
      return false;
    }

    MoldSpec? right = null;
    if (node["right"].Exists || twin != null) {
      JToken? changes = node["right"].Exists
        ? node["right"].Token
        : new JObject();
      if (
        (changes as JObject)
          ?.Properties()
          .FirstOrDefault(p => BoxKeys.Contains(p.Name)) is { } moved
      ) {
        error = $"right: {OwnBoxes(moved.Name)}";
        return false;
      }
      if (
        changes is not JObject changed
        || changed.Properties().Any(p => !RightKeys.Contains(p.Name))
      ) {
        error =
          $"'right' may change only {string.Join(", ", RightKeys.Select(k => $"'{k}'"))}";
        return false;
      }
      var laid = (JObject)node.Token!.DeepClone();
      laid.Remove("right");
      foreach (JProperty p in changed.Properties())
        laid[p.Name] = p.Value.DeepClone();
      if (
        !TryParseStation(
          new JsonObject(laid),
          schema,
          kind,
          units,
          minPourTemp,
          output,
          out right,
          out error,
          isRight: true
        )
      ) {
        error = $"right: {error}";
        return false;
      }
    }

    float exposure = node["exposure"].AsFloat(0f);

    JsonItemStack stationOutput = output.Clone();
    stationOutput.Quantity = pieces;

    error = null;
    spec = new MoldSpec(
      schema,
      kind.Code,
      shape,
      pieces,
      pieces * units,
      boxes,
      fill.Value,
      stationOutput,
      minPourTemp,
      mould,
      share,
      core,
      grouped ? [.. pieceBoxes] : null,
      exposure
    ) {
      Feeds = filling.Feeds,
      Right = right,
    };
    return true;
  }

  private static bool TryReadFilling(
    string shape,
    int pieces,
    out FillingShape? filling,
    out string? error
  ) {
    filling = FillingShapes.For(shape, out error);
    if (filling is null) {
      error ??= $"the filling '{shape}' is missing";
      return false;
    }
    int drawn = filling.Pieces.Count;
    if (drawn == pieces)
      return true;
    error =
      drawn == 0
        ? $"{filling.File}: element '{FillingShape.MetalGroup}' is missing: it holds the boxes of the metal"
      : drawn < pieces
        ? $"{filling.File}: element '{FillingShape.MetalGroup}/Piece{drawn + 1}' is missing: the pattern says {pieces} pieces"
      : $"{filling.File}: element '{FillingShape.MetalGroup}/Piece{pieces + 1}' is one too many: the pattern says {pieces} {(pieces == 1 ? "piece" : "pieces")}";
    return false;
  }

  private static Cuboidf Bounds(Cuboidf[] group) =>
    group.Length == 1
      ? group[0]
      : new Cuboidf(
        group.Min(b => b.X1),
        group.Min(b => b.Y1),
        group.Min(b => b.Z1),
        group.Max(b => b.X2),
        group.Max(b => b.Y2),
        group.Max(b => b.Z2)
      );
}
