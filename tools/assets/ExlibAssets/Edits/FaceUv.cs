using System;
using System.Collections.Generic;

namespace ExpandedLib.Assets;

/// <summary>The uv of a face that is drawn at one texel a voxel.</summary>
public static class FaceUv {
  private const decimal Tolerance = 0.02m;

  /// <summary>The width and height of face <paramref name="face"/> (north, east, south, west, up,
  /// down) of a box of <paramref name="size"/> (x, y, z), before the face's rotation.</summary>
  /// <exception cref="ArgumentException">No face has that name.</exception>
  public static (decimal Width, decimal Height) Size(
    string face,
    IReadOnlyList<decimal> size
  ) =>
    face switch {
      "north" or "south" => (size[0], size[1]),
      "east" or "west" => (size[2], size[1]),
      "up" or "down" => (size[0], size[2]),
      _ => throw new ArgumentException($"no face {face}", nameof(face)),
    };

  /// <summary>The uv <c>u1, v1, u2, v2</c> of a resized face: the first corner and both directions
  /// stay, the spans are the new size, swapped for a rotation of 90 or 270, and the result is slid
  /// inside the texture. Null when the old spans are not the old size within 0.02.</summary>
  /// <param name="uv">The old uv.</param>
  /// <param name="rotation">The face's rotation in degrees.</param>
  /// <param name="old">The face's size before.</param>
  /// <param name="now">The face's size after.</param>
  /// <param name="texture">The texture's width and height.</param>
  /// <exception cref="ArgumentException">The new uv is larger than the texture.</exception>
  public static decimal[]? Follow(
    IReadOnlyList<decimal> uv,
    int rotation,
    (decimal Width, decimal Height) old,
    (decimal Width, decimal Height) now,
    (decimal Width, decimal Height) texture
  ) {
    if (rotation % 180 != 0) {
      old = (old.Height, old.Width);
      now = (now.Height, now.Width);
    }
    decimal u = uv[2] - uv[0],
      v = uv[3] - uv[1];
    if (
      Math.Abs(Math.Abs(u) - old.Width) > Tolerance
      || Math.Abs(Math.Abs(v) - old.Height) > Tolerance
    )
      return null;
    if (now.Width > texture.Width || now.Height > texture.Height)
      throw new ArgumentException(
        $"a uv of {now.Width} x {now.Height} is larger than the texture, "
          + $"{texture.Width} x {texture.Height}; unroll it with `vsshape uvunroll`"
      );
    var (u1, u2) = Slide(uv[0], u < 0 ? -now.Width : now.Width, texture.Width);
    var (v1, v2) = Slide(
      uv[1],
      v < 0 ? -now.Height : now.Height,
      texture.Height
    );
    return [u1, v1, u2, v2];
  }

  private static (decimal From, decimal To) Slide(
    decimal from,
    decimal span,
    decimal limit
  ) {
    decimal to = from + span;
    decimal low = Math.Min(from, to),
      high = Math.Max(from, to);
    decimal by =
      low < 0 ? -low
      : high > limit ? limit - high
      : 0;
    return (from + by, to + by);
  }
}
