using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Heat;

/// <summary>The fuel an item stands for in a fuel bed: it decides the item's mass, the texture the bed wears and whether
/// a furnace refuses it.</summary>
public enum FuelKind {
  /// <summary><c>coke</c>.</summary>
  Coke,

  /// <summary><c>charcoal</c>.</summary>
  Charcoal,

  /// <summary><c>bituminous</c>.</summary>
  Bituminous,

  /// <summary><c>anthracite</c>.</summary>
  Anthracite,

  /// <summary><c>lignite</c>.</summary>
  Lignite,
}

/// <summary>An item's or block's <c>fuelbed</c> attribute:
/// <c>{ "as": "coke", "kg": 0.4, "texture": "domain:block/path" }</c>, every field optional.</summary>
/// <param name="As">The fuel it stands for (<c>as</c>), or null when it names none.</param>
/// <param name="Kg">Mass of one item in kg, above 0 (<c>kg</c>), or null to take the mass of <paramref name="As"/>.</param>
/// <param name="Texture">The texture a bed of it wears (<c>texture</c>), without <c>textures/</c> or <c>.png</c>, or null
/// to take that of <paramref name="As"/>.</param>
public sealed record FuelBedData(
  FuelKind? As,
  float? Kg,
  AssetLocation? Texture
);

/// <summary>The <see cref="FuelBedData"/> of every item and block that carries a <c>fuelbed</c> attribute, filled once
/// a world loads.</summary>
public static class FuelBedRegistry {
  /// <summary>The attribute the registry reads.</summary>
  public const string Attribute = "fuelbed";

  private static readonly ConcurrentDictionary<string, FuelBedData> ByCode =
    new(StringComparer.Ordinal);

  /// <summary>The fuel bed data of the item or block <paramref name="code"/>.</summary>
  /// <param name="code">A code as <c>domain:path</c>; one without a domain is the game's.</param>
  /// <returns>Null for a null code and for one that carries no <c>fuelbed</c> attribute.</returns>
  public static FuelBedData? For(string? code) =>
    code != null
    && ByCode.TryGetValue(
      code.Contains(':') ? code : "game:" + code,
      out FuelBedData? data
    )
      ? data
      : null;

  internal static void Register(string code, FuelBedData data) =>
    ByCode[code] = data;

  /// <summary>Empties the registry and fills it from <paramref name="collectibles"/>. A field at fault is reported
  /// and left null.</summary>
  internal static CatalogueLoadReport Load(
    IEnumerable<CollectibleObject> collectibles
  ) {
    ByCode.Clear();
    var errors = new List<string>();
    int read = 0;
    foreach (CollectibleObject collectible in collectibles) {
      if (
        collectible?.Code is not { } code
        || collectible.Attributes?[Attribute] is not { Exists: true } json
      )
        continue;
      read++;
      FuelKind? kind = null;
      if (json["as"] is { Exists: true } asJson) {
        kind = asJson.AsString() switch {
          "coke" => FuelKind.Coke,
          "charcoal" => FuelKind.Charcoal,
          "bituminous" => FuelKind.Bituminous,
          "anthracite" => FuelKind.Anthracite,
          "lignite" => FuelKind.Lignite,
          _ => null,
        };
        if (kind == null)
          errors.Add(
            $"{code}: attributes.fuelbed.as \"{asJson.AsString()}\" is none of coke, charcoal, bituminous, anthracite, lignite"
          );
      }
      float? kg = null;
      if (json["kg"] is { Exists: true } kgJson) {
        float value = kgJson.AsFloat(0f);
        if (value > 0f)
          kg = value;
        else
          errors.Add($"{code}: attributes.fuelbed.kg must be above 0");
      }
      AssetLocation? texture = json["texture"].AsString()
        is { Length: > 0 } path
        ? new AssetLocation(path)
        : null;
      Register(code.ToString(), new FuelBedData(kind, kg, texture));
    }
    return new CatalogueLoadReport("fuelbeds", read, ByCode.Count, errors);
  }

  /// <summary>Reports and drops every texture that is not an asset. Client only: a server holds no textures.</summary>
  internal static CatalogueLoadReport CheckTextures(IAssetManager assets) {
    var errors = new List<string>();
    foreach ((string code, FuelBedData data) in ByCode) {
      if (
        data.Texture is not { } texture
        || assets.Exists(
          texture
            .Clone()
            .WithPathPrefixOnce("textures/")
            .WithPathAppendixOnce(".png")
        )
      )
        continue;
      errors.Add(
        $"{code}: attributes.fuelbed.texture {texture} is not a texture"
      );
      ByCode[code] = data with { Texture = null };
    }
    return new CatalogueLoadReport(
      "fuelbed textures",
      ByCode.Count,
      ByCode.Count,
      errors
    );
  }

  /// <summary>Empties the registry; run when a world starts loading.</summary>
  internal static void ResetForWorld() => ByCode.Clear();
}
