using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Rendering;

/// <summary>The heat of a shape's parts, read once, so that the key of a mesh and the shape it is built from agree.
/// Immutable: it may be read on the main thread and used on the tesselation thread.</summary>
public sealed class HeatShape {
  // The declared groups that were read; null for one band over a whole shape.
  private readonly IReadOnlyCollection<string>? _groups;
  private readonly IReadOnlyDictionary<string, int> _bands;
  private readonly int _whole;
  private readonly bool _burning;
  private readonly IReadOnlyCollection<string> _fuel;

  // Group to the texture codes of its faces that are no metal, null for all of them.
  private readonly IReadOnlyDictionary<string, string[]?> _surfaces;
  private readonly bool _surface;

  private HeatShape(
    IReadOnlyCollection<string>? groups,
    IReadOnlyDictionary<string, int> bands,
    int whole,
    string key,
    bool burning = false,
    IReadOnlyCollection<string>? fuel = null,
    IReadOnlyDictionary<string, string[]?>? surfaces = null,
    bool surface = false
  ) {
    _groups = groups;
    _bands = bands;
    _whole = whole;
    _burning = burning;
    _fuel = fuel ?? [];
    _surfaces = surfaces ?? new Dictionary<string, string[]?>();
    _surface = surface;
    Key = key;
  }

  /// <summary>What a mesh of <see cref="Heated"/> is keyed by, beside the elements drawn: the bands read. Empty when
  /// nothing glows.</summary>
  public string Key { get; }

  /// <summary>Reads the band of every declared part of <paramref name="shape"/>, asking <paramref name="source"/> once
  /// a part.</summary>
  /// <param name="shape">The shape whose parts are read, not modified; a part it lacks draws cold. Give the drawn
  /// elements only, so that the <see cref="Key"/> does not move for a part nobody sees.</param>
  /// <param name="block">The block whose <c>heatGlow</c> attribute declares the groups. A group declared
  /// <c>"as": "fuel"</c> is burning fuel, drawn as <see cref="Fuel"/> draws it. A group declared
  /// <c>"as": "surface"</c>, and a face of a texture code the group lists under <c>surfaceTextures</c>, is no metal.</param>
  /// <param name="source">Answers the temperature of each part.</param>
  /// <param name="shown">The reading drawn until now, whose falling bands are held as
  /// <see cref="HeatGlow.Band(float, int)"/> holds them; null holds none.</param>
  public static HeatShape Read(
    Shape shape,
    Block block,
    IGlowsWithHeat source,
    HeatShape? shown = null
  ) {
    IReadOnlyCollection<string> declared = HeatGroups.Of(block);
    var bands = new Dictionary<string, int>();
    var read = new List<int>();
    foreach ((string path, _, _) in Parts(shape, declared)) {
      int band = BandOf(
        source.HeatOf(path),
        shown?._bands.GetValueOrDefault(path) ?? 0
      );
      bands[path] = band;
      read.Add(band);
    }
    return new HeatShape(
      declared,
      bands,
      0,
      read.Any(band => band > 0) ? string.Join(',', read) : "",
      fuel: HeatGroups.FuelOf(block),
      surfaces: HeatGroups.SurfacesOf(block)
    );
  }

  /// <summary>One band over every element of a shape, declared or not, all of it hot metal: a hot item or a moving
  /// part.</summary>
  /// <param name="tempC">Degrees C, or null for no heat.</param>
  /// <param name="shown">The reading of the same kind drawn until now, whose falling band is held as
  /// <see cref="HeatGlow.Band(float, int)"/> holds it; null holds none.</param>
  public static HeatShape At(float? tempC, HeatShape? shown = null) {
    int band = BandOf(tempC, shown?._whole ?? 0);
    return new HeatShape(
      null,
      new Dictionary<string, int>(),
      band,
      band > 0 ? band.ToString(CultureInfo.InvariantCulture) : ""
    );
  }

  /// <summary>As <see cref="At"/> for what is no metal piece: slag, cinder, lining or a set surface.</summary>
  /// <param name="tempC">Degrees C, or null for no heat.</param>
  public static HeatShape Surface(float? tempC) {
    int band = BandOf(tempC, 0);
    return new HeatShape(
      null,
      new Dictionary<string, int>(),
      band,
      band > 0 ? band.ToString(CultureInfo.InvariantCulture) + "s" : "",
      surface: true
    );
  }

  /// <summary>One band of burning fuel over every element of a shape: as <see cref="At"/>, and the fuel's own texture
  /// turns by the band to the game's ember texture, which a band that <see cref="HeatGlow.Embers"/> takes
  /// whole.</summary>
  /// <param name="tempC">Degrees C, or null for no heat.</param>
  public static HeatShape Fuel(float? tempC) {
    int band = BandOf(tempC, 0);
    return new HeatShape(
      null,
      new Dictionary<string, int>(),
      band,
      band > 0 ? band.ToString(CultureInfo.InvariantCulture) + "f" : "",
      burning: true
    );
  }

  /// <summary>A copy of <paramref name="shape"/> in which every face of a part that was read has the vertex glow of its
  /// band in place of its own, and the texture code of a glowing face is marked for
  /// <see cref="HeatTextures"/>. Tesselate it with a source of <c>HeatTextures.For</c>, also when
  /// <see cref="Key"/> is empty.</summary>
  /// <param name="shape">The shape that was read, or one pruned from it; not modified. For <see cref="At"/>,
  /// <see cref="Surface"/> and <see cref="Fuel"/>, any shape.</param>
  public Shape Heated(Shape shape) {
    Shape copy = shape.Clone();
    if (_groups is null) {
      foreach (ShapeElement el in copy.Elements)
        Glow(el, _whole, true, _burning, _ => _surface);
      return copy;
    }
    foreach ((string path, ShapeElement el, bool whole) in Parts(copy, _groups)) {
      int band = _bands.GetValueOrDefault(path);
      string group = path[..path.IndexOf('/')];
      Glow(
        el,
        band,
        whole,
        _fuel.Contains(group),
        _surfaces.TryGetValue(group, out string[]? codes)
          ? code => codes?.Contains(code.TrimStart('#')) ?? true
          : _ => false
      );
    }
    return copy;
  }

  // A declared group's own faces are the part "Group/*"; each child is a part with its whole subtree. A group
  // of no size is a point that draws nothing.
  private static IEnumerable<(
    string Path,
    ShapeElement Element,
    bool Whole
  )> Parts(Shape shape, IReadOnlyCollection<string> declared) {
    foreach (ShapeElement group in shape.Elements) {
      if (!declared.Contains(group.Name))
        continue;
      if (HasSize(group))
        yield return (group.Name + "/*", group, false);
      foreach (ShapeElement child in group.Children ?? [])
        yield return (group.Name + "/" + child.Name, child, true);
    }
  }

  private static bool HasSize(ShapeElement el) =>
    el.From is { } from && el.To is { } to && !from.SequenceEqual(to);

  private static int BandOf(float? tempC, int shown) =>
    tempC is { } heat ? HeatGlow.Band(heat, shown) : 0;

  // ShapeElement.Clone shares FacesResolved's face objects with the source; the array slot is ours to
  // overwrite, the face behind it is not.
  private static void Glow(
    ShapeElement el,
    int band,
    bool whole,
    bool burning,
    System.Func<string, bool> surface
  ) {
    int glow = band > 0 ? HeatGlow.Vertex(HeatGlow.BandTemp(band)) : 0;
    ShapeElementFace[] faces = el.FacesResolved ?? [];
    for (int i = 0; i < faces.Length; i++)
      if (faces[i] is { } face)
        faces[i] = new ShapeElementFace {
          Texture =
            band <= 0 || face.Texture == null ? face.Texture
            : burning ? HeatTextures.Burning(face.Texture, band)
            : HeatTextures.Marked(face.Texture, band, surface(face.Texture)),
          Uv = (float[]?)face.Uv?.Clone(),
          Rotation = face.Rotation,
          Glow = glow,
          Enabled = face.Enabled,
          ReflectiveMode = face.ReflectiveMode,
          WindMode = (sbyte[]?)face.WindMode?.Clone(),
          WindData = (sbyte[]?)face.WindData?.Clone(),
        };
    if (!whole)
      return;
    foreach (ShapeElement child in el.Children ?? [])
      Glow(child, band, whole, burning, surface);
  }
}
