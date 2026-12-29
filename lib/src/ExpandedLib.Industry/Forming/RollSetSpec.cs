using System;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Forming;

/// <summary>
/// The spec a roll set carries, parsed from the roll-set item's <c>rollset</c> attribute; the tooling
/// owns the data and the machine only reads it.
/// </summary>
/// <param name="Schema">Schema version of the declaration.</param>
/// <param name="Family">The roller family (e.g. <c>flat</c>, <c>grooved</c>); selects this set's branch of a stage route.</param>
/// <param name="Accepts">Stock forms this set will bite (e.g. <c>bloom</c>, <c>billet</c>, <c>slab</c>). Empty accepts nothing.</param>
/// <param name="BarrelWidth">Usable width of the roll barrel.</param>
/// <param name="RollRadius">Radius of the set's rolls in voxels; sets the deepest legal draft and the stock's travel per radian of roll.</param>
/// <param name="MinTorque">Drive torque the stand needs before this set will turn.</param>
public sealed record RollSetSpec(
  int Schema,
  string Family,
  string[] Accepts,
  float BarrelWidth,
  float RollRadius,
  float MinTorque
) {
  /// <summary>The attribute key a roll set carries its spec under.</summary>
  public const string AttributeKey = "rollset";

  /// <summary>The schema this parser writes and reads up to. Raise it only alongside the fallback that
  /// reads the form it replaces (<see cref="SpecSchema"/>).</summary>
  public const int CurrentSchema = SpecSchema.First;

  /// <summary>Whether stock of <paramref name="width"/> overhangs the barrel.</summary>
  public bool OverhangsBarrel(float width) =>
    BarrelWidth > 0f && width > BarrelWidth;

  /// <summary>Whether this set will bite <paramref name="form"/> at all, independent of the stage route.</summary>
  public bool AcceptsForm(string? form) =>
    form != null && Accepts.Contains(form);

  /// <summary>Parses and validates a roll set's <c>rollset</c> attribute. Returns false with a
  /// human-readable <paramref name="error"/> on any malformed field.</summary>
  public static bool TryParse(
    JsonObject? node,
    out RollSetSpec? spec,
    out string? error
  ) {
    spec = null;
    error = null;

    if (node is not { Exists: true }) {
      error = $"missing '{AttributeKey}' attribute";
      return false;
    }

    if (!SpecSchema.TryRead(node, CurrentSchema, out int schema, out error))
      return false;

    string family = node["family"].AsString("");
    if (string.IsNullOrWhiteSpace(family)) {
      error =
        "missing 'family' (nothing selects the set's branch of a stage route without it)";
      return false;
    }

    string[] accepts =
    [
      .. (node["accepts"].AsArray<string>([]) ?? []).Where(a =>
        !string.IsNullOrWhiteSpace(a)
      )!,
    ];
    if (accepts.Length == 0) {
      error = "missing 'accepts' forms (a set that bites nothing is useless)";
      return false;
    }

    float barrelWidth = node["barrelWidth"].AsFloat(0f);
    if (barrelWidth <= 0f) {
      error =
        "missing 'barrelWidth' (the mill cannot tell whether stock overhangs the rolls without it)";
      return false;
    }

    float rollRadius = node["rollRadius"].AsFloat(0f);
    if (rollRadius <= 0f) {
      error =
        "missing 'rollRadius' (the mill cannot tell what the set bites or how fast it draws stock without it)";
      return false;
    }

    spec = new RollSetSpec(
      schema,
      family,
      accepts,
      barrelWidth,
      rollRadius,
      node["minTorque"].AsFloat(0f)
    );
    return true;
  }
}
