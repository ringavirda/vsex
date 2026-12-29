using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ExpandedLib.Rendering;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Casting;

/// <summary>The surfaces files fillings' metal is drawn by, one named by each station kind, each read once per world. Process-wide: a singleplayer client reads its own server's (<see cref="Registries.ExWorldState.ResetsOnLoad"/>).</summary>
internal static class FillingSurfaces {
  /// <summary>The asset location of the surfaces file exlib ships.</summary>
  public static readonly AssetLocation File = new(
    "exlib",
    "surfaces/casting/filling.json"
  );

  /// <summary>The region of the castings, one index to a piece.</summary>
  public const string Piece = "piece";

  /// <summary>The region of the cuts the metal runs through.</summary>
  public const string Feed = "feed";

  // The elements are the parts every filling with metal has.
  private static readonly SurfaceContext Context = new(
    ["level", "metal", "temperature"],
    [Piece, Feed],
    [
      FillingShape.MetalGroup,
      $"{FillingShape.MetalGroup}/Piece1",
      $"{FillingShape.MetalGroup}/Tap",
    ]
  );

  private static volatile ConcurrentDictionary<
    string,
    Lazy<(SurfaceAsset? Read, string? Fault)>
  > _files = new();

  /// <summary>Reads the loaded world's <see cref="File"/> and the files the station kinds name.</summary>
  /// <param name="surfaces">The kinds' <see cref="CastingStationKind.Surface"/> values.</param>
  /// <returns>What is wrong with them, or null.</returns>
  public static string? Load(IEnumerable<string>? surfaces = null) {
    ResetForWorld();
    string[] faults =
    [
      .. (surfaces ?? [])
        .Select(Locate)
        .Prepend(File)
        .DistinctBy(at => at.ToString())
        .Select(at => Of(at).Fault)
        .OfType<string>(),
    ];
    return faults.Length == 0 ? null : string.Join("; ", faults);
  }

  /// <summary>The height in voxels at which a region draws metal of a level.</summary>
  /// <param name="region"><see cref="Piece"/> or <see cref="Feed"/>.</param>
  /// <param name="level">The height the metal stands at, in voxels of the filling's frame.</param>
  /// <param name="surface">The station kind's <see cref="CastingStationKind.Surface"/>; null for <see cref="File"/>.</param>
  /// <returns><paramref name="level"/> itself when the file cannot be read.</returns>
  public static float Stand(
    string region,
    float level,
    string? surface = null
  ) =>
    Of(surface == null ? File : Locate(surface)).Read?.Region(region).Fill
      is { } fill
      ? fill.From + fill.Rise * level
      : level;

  /// <summary>Drops the last world's files.</summary>
  public static void ResetForWorld() => _files = new();

  private static AssetLocation Locate(string surface) =>
    SurfaceLoader.Locate(new AssetLocation(surface));

  private static (SurfaceAsset? Read, string? Fault) Of(AssetLocation at) =>
    _files
      .GetOrAdd(
        at.ToString(),
        _ =>
          new(
            () => {
              try {
                return (ShapeSurfaces.Read(at, Context), null);
              } catch (SurfaceException failure) {
                return (null, failure.Message);
              }
            },
            LazyThreadSafetyMode.ExecutionAndPublication
          )
      )
      .Value;
}
