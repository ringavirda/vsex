using System.Collections.Generic;
using ExpandedLib.Industry.Casting;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Tests;

/// <summary>Casting figures of patterns that stand in no job file, for the guards' own tests.</summary>
internal static class TestMolds {
  private static readonly string[] IronMetals =
  [
    "iiex:ingot-pigiron",
    "iiex:ingot-castiron",
  ];

  /// <summary>One pattern's casting figures, as <see cref="CastingJobSpecs.Molds"/> gives them.</summary>
  /// <param name="outputCode">Code of the item or block one piece casts.</param>
  /// <param name="units">Metal one piece holds; a station's capacity is its pieces times this.</param>
  /// <param name="stations">The stations the pattern is pressed at, one <see cref="At"/> each.</param>
  /// <param name="outputType">Whether the output is an <c>item</c> or a <c>block</c>.</param>
  /// <param name="minPourTemp">Pour temperature (C) below which a fill is a misrun.</param>
  public static JToken Mold(
    string outputCode,
    int units,
    object[] stations,
    string outputType = "item",
    float minPourTemp = 1300f,
    string[]? metals = null
  ) =>
    JObject.FromObject(
      new {
        schema = MoldSpec.CurrentSchema,
        output = new { type = outputType, code = outputCode },
        units,
        minPourTemp,
        metals = metals ?? IronMetals,
        stations,
      }
    );

  /// <summary>One station entry of a pattern.</summary>
  /// <param name="size">The <c>size</c> token of the station.</param>
  /// <param name="shape">The filling-shape asset shown while the impression is present.</param>
  /// <param name="pieces">Castings one pour yields, at least 1.</param>
  /// <param name="fill">The order the pressed pieces take metal: <c>chain</c>, <c>pairs</c> or <c>rows</c> (<see cref="FillOrder"/>).</param>
  /// <param name="share">Units of metal the pour's head holds beyond the pieces; 0 declares none.</param>
  /// <param name="core">Code of the dry core each piece is cast around; null declares none.</param>
  /// <param name="exposure">Surface over volume of one drawn piece in 1 per voxel; 0 leaves the cell's declared cooling rate.</param>
  /// <param name="right">What differs with the canal at the right cell, from <see cref="Right"/>; null when nothing does.</param>
  public static object At(
    string size,
    string shape,
    int pieces,
    string fill = "chain",
    int share = 0,
    string? core = null,
    float exposure = 0f,
    object? right = null
  ) {
    var entry = new Dictionary<string, object> {
      ["size"] = size,
      ["shape"] = shape,
      ["pieces"] = pieces,
      ["fill"] = fill,
    };
    if (share > 0)
      entry["share"] = share;
    if (core != null)
      entry["core"] = core;
    if (exposure > 0f)
      entry["exposure"] = exposure;
    if (right != null)
      entry["right"] = right;
    return entry;
  }

  /// <summary>The numbers of an entry that differ with the canal at the right cell of the face; the metal's boxes stand in the filling's <c>-right</c> twin. A null argument keeps the entry's own.</summary>
  /// <param name="pieces">Castings one pour yields on the right.</param>
  /// <param name="share">Units the right pour's head holds beyond the pieces.</param>
  /// <param name="exposure">Surface over volume of one piece as the right filling lays it, in 1 per voxel.</param>
  /// <param name="fill">The order the pressed pieces take metal.</param>
  public static object Right(
    int? pieces = null,
    int? share = null,
    float? exposure = null,
    string? fill = null
  ) {
    var entry = new Dictionary<string, object>();
    if (pieces is { } count)
      entry["pieces"] = count;
    if (share is { } units)
      entry["share"] = units;
    if (exposure is { } surface)
      entry["exposure"] = surface;
    if (fill != null)
      entry["fill"] = fill;
    return entry;
  }

  /// <summary>One closed station entry of a pattern: the long flask, moulded in the drag and closed under the cope.</summary>
  /// <param name="shape">The closed drag's filling-shape asset.</param>
  /// <param name="pieces">Castings one pour yields, at least 1.</param>
  /// <param name="share">Units of metal the pour's head holds beyond the pieces.</param>
  /// <param name="exposure">Surface over volume of one drawn piece in 1 per voxel; 0 leaves the cell's declared cooling rate.</param>
  /// <param name="core">Code of the dry core the piece is cast around; null declares none.</param>
  /// <param name="right">What differs with the canal at the right cell, from <see cref="Right"/>; null when nothing does.</param>
  public static object Closed(
    string shape,
    int pieces,
    int share,
    float exposure = 0f,
    string? core = null,
    object? right = null
  ) {
    var entry = new Dictionary<string, object> {
      ["size"] = "longflask",
      ["shape"] = shape,
      ["pieces"] = pieces,
      ["fill"] = "chain",
      ["mould"] = "closed",
      ["share"] = share,
      ["exposure"] = exposure,
    };
    if (core != null)
      entry["core"] = core;
    if (right != null)
      entry["right"] = right;
    return entry;
  }
}
