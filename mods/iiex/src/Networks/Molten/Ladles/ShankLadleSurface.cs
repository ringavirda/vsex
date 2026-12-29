using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Ladles;

/// <summary>
/// Where the shank ladle's metal surface sits and how the ladle's drawing is posed. Heights are in
/// shape voxels (16 to a block) above the bowl cell's floor; a pose is a matrix on a mesh in block
/// space (0 to 1 a side), the shape's own <c>fill</c> and <c>pour</c> clips evaluated in code.
/// </summary>
public static class ShankLadleSurface {
  private const string Coke = LadleCover.Coke;
  private const string Charcoal = LadleCover.Charcoal;

  // The shape's surface file by construction, riveted or cast.
  private static AssetLocation Shape(string construction) =>
    new("iiex", $"molten/shankladle-{construction}");

  private static SurfaceRegion Metal(string construction) =>
    MoltenSurfaces.Of(Shape(construction), MoltenSurfaces.Metal);

  /// <summary>The surfaces a ladle reads from the file of its <paramref name="shape"/>: the metal disc and the cover
  /// bed of each fuel.</summary>
  internal static SurfaceUse Use(AssetLocation shape) =>
    MoltenSurfaces.Use(shape, MoltenSurfaces.Metal, Coke, Charcoal);

  /// <summary>The element paths of the metal surface disc of a ladle of <paramref name="construction"/>.</summary>
  public static IReadOnlyList<string> Elements(string construction) =>
    Metal(construction).Elements;

  /// <summary>The element paths of the cover group of <paramref name="fuel"/> on a ladle of <paramref name="construction"/>.</summary>
  /// <param name="construction"><c>riveted</c> or <c>cast</c>.</param>
  /// <param name="fuel"><see cref="LadleCover.Charcoal"/> or <see cref="LadleCover.Coke"/>.</param>
  public static IReadOnlyList<string> CoverElements(
    string construction,
    string fuel
  ) =>
    MoltenSurfaces
      .Of(Shape(construction), fuel == Coke ? Coke : Charcoal)
      .Elements;

  /// <summary>The pour clip's frames a held ladle is posed at; the clip is 20 frames, 0 to 19.</summary>
  public static readonly int[] PourFrames = [0, 5, 10, 15, 19];

  /// <summary>The pour clip's last frame, where it holds.</summary>
  public const int PourLastFrame = 19;

  /// <summary>Degrees the ladle rolls about its shank by the pour clip's last frame; negative lowers the +x lip.</summary>
  public const float PourRollDegrees = -20f;

  /// <summary>The upright axis the ladle of <paramref name="construction"/> rolls about, in voxels, the metal's
  /// lift added to its heights.</summary>
  internal static SurfaceAxis Axis(string construction) {
    SurfaceRegion metal = Metal(construction);
    float lift = metal.Fill!.Lift;
    SurfaceAxis axis = metal.Axis!;
    return axis with { Pivot = axis.Pivot + lift, Tilt = axis.Tilt + lift };
  }

  /// <summary>Height of the surface's top for <paramref name="units"/> of <paramref name="maxUnits"/> in a ladle of <paramref name="construction"/> (<c>riveted</c> or <c>cast</c>); the level is not linear in units. Units clamp to 0 to <paramref name="maxUnits"/>.</summary>
  public static float Level(int units, int maxUnits, string construction) {
    SurfaceFill fill = Metal(construction).Fill!;
    float rated =
      maxUnits > 0
        ? GameMath.Clamp(units, 0, maxUnits)
          * ((fill.Levels.Count - 1) * 100f)
          / maxUnits
        : 0f;
    float hundreds = rated / 100f;
    int i = Math.Min((int)hundreds, fill.Levels.Count - 2);
    float level =
      fill.Levels[i] + (fill.Levels[i + 1] - fill.Levels[i]) * (hundreds - i);
    return level + fill.Lift;
  }

  /// <summary>Height of the surface's top as the shape draws it, the ladle full.</summary>
  public static float RestLevel(string construction) {
    SurfaceFill fill = Metal(construction).Fill!;
    return fill.Levels[^1] + fill.Lift;
  }

  /// <summary>Voxels the <c>Metal</c> group is raised from its drawn height to stand the surface at <see cref="Level"/>: zero when full, negative below.</summary>
  public static float FillOffset(
    int units,
    int maxUnits,
    string construction
  ) => Level(units, maxUnits, construction) - RestLevel(construction);

  /// <summary>The pour clip frame, from <see cref="PourFrames"/>, a pour held for <paramref name="secondsUsed"/> shows: the clip runs its 20 frames over the lead before metal runs, then holds.</summary>
  public static int PourFrame(float secondsUsed) {
    int frame = GameMath.Clamp(
      (int)(
        secondsUsed
        / Networks.Molten.Ladles.BlockShankLadle.PourLeadSeconds
        * 20f
      ),
      0,
      PourLastFrame
    );
    int posed = 0;
    foreach (int candidate in PourFrames)
      if (candidate <= frame)
        posed = candidate;
    return posed;
  }

  /// <summary>Degrees the ladle is rolled at <paramref name="frame"/> of the pour clip.</summary>
  public static float RollDegrees(int frame) =>
    PourRollDegrees * GameMath.Clamp(frame, 0, PourLastFrame) / PourLastFrame;

  /// <summary>The matrix that poses every drawn element but the surface at pour <paramref name="frame"/>: a roll about the shank's line.</summary>
  public static float[] BodyMatrix(string construction, int frame) {
    SurfaceAxis axis = Axis(construction);
    float px = axis.X / 16f;
    float py = axis.Pivot / 16f;
    float pz = axis.Z / 16f;
    return new Matrixf()
      .Translate(px, py, pz)
      .RotateZ(RollDegrees(frame) * GameMath.DEG2RAD)
      .Translate(-px, -py, -pz)
      .Values;
  }

  /// <summary>Factor on the surface disc's x and z about the bowl's axis: the daubed bowl's radius at <see cref="Level"/> over its radius at <see cref="RestLevel"/>. 1 when full, less below.</summary>
  public static float SurfaceScale(int units, int maxUnits, string construction) {
    SurfaceTaper taper = Metal(construction).Taper!;
    return (
        taper.Radius + taper.PerVoxel * Level(units, maxUnits, construction)
      ) / (taper.Radius + taper.PerVoxel * RestLevel(construction));
  }

  /// <summary>The matrix that poses the surface disc, as drawn at rest, at its fill level and pour <paramref name="frame"/>: narrowed by <see cref="SurfaceScale"/> to the daubed bowl, raised by <see cref="FillOffset"/>, then rolled with the ladle while <c>MetalTilt</c> turns it back, so it stays level.</summary>
  public static float[] SurfaceMatrix(
    int units,
    int maxUnits,
    string construction,
    int frame
  ) =>
    Pose(
      units,
      maxUnits,
      construction,
      frame,
      SurfaceScale(units, maxUnits, construction)
    );

  /// <summary>The matrix that poses the cover beds as <see cref="SurfaceMatrix"/> poses the disc, at full width.</summary>
  public static float[] CoverMatrix(
    int units,
    int maxUnits,
    string construction,
    int frame
  ) => Pose(units, maxUnits, construction, frame, 1f);

  private static float[] Pose(
    int units,
    int maxUnits,
    string construction,
    int frame,
    float scale
  ) {
    float roll = RollDegrees(frame) * GameMath.DEG2RAD;
    SurfaceAxis axis = Axis(construction);
    float px = axis.X / 16f;
    float pz = axis.Z / 16f;
    float py = axis.Pivot / 16f;
    float ty = axis.Tilt / 16f;
    return new Matrixf()
      .Translate(px, py, pz)
      .RotateZ(roll)
      .Translate(-px, -py, -pz)
      .Translate(0f, FillOffset(units, maxUnits, construction) / 16f, 0f)
      .Translate(px, ty, pz)
      .RotateZ(-roll)
      .Translate(-px, -ty, -pz)
      .Translate(px, 0f, pz)
      .Scale(scale, 1f, scale)
      .Translate(-px, 0f, -pz)
      .Values;
  }

  /// <summary>The surface disc of <paramref name="block"/>'s shape at rest, in block space, its UVs spread over <paramref name="tex"/> by top-down position; <c>null</c> when the shape does not load or tessellates to nothing. <paramref name="glow"/> is the vertex glow level, 0 to 255.</summary>
  public static MeshData? Mesh(
    ICoreClientAPI capi,
    Block block,
    TextureAtlasPosition tex,
    int glow
  ) =>
    Mesh(
      capi,
      block,
      tex,
      glow,
      Elements(Networks.Molten.Ladles.BlockShankLadle.ConstructionOf(block))
    );

  /// <summary>The elements <paramref name="elements"/> of <paramref name="block"/>'s shape at rest, in block space, their UVs spread over <paramref name="tex"/> by top-down position; <c>null</c> when the shape does not load or tessellates to nothing. <paramref name="glow"/> is the vertex glow level, 0 to 255.</summary>
  public static MeshData? Mesh(
    ICoreClientAPI capi,
    Block block,
    TextureAtlasPosition tex,
    int glow,
    IReadOnlyCollection<string> elements
  ) {
    if (
      ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(block))
      is not { } shape
    )
      return null;
    capi.Tesselator.TesselateShape(
      "molten surface",
      ExShapeElements.Pruned(shape, elements),
      out MeshData mesh,
      new OneTexture(tex),
      null,
      glow
    );
    if (mesh == null)
      return null;
    for (int i = 0; i < mesh.VerticesCount; i++) {
      mesh.Uv[2 * i] = tex.x1 + (tex.x2 - tex.x1) * mesh.xyz[3 * i];
      mesh.Uv[2 * i + 1] = tex.y1 + (tex.y2 - tex.y1) * mesh.xyz[3 * i + 2];
    }
    return mesh;
  }

  /// <summary>The cover of <paramref name="fuel"/> on <paramref name="block"/>'s shape at rest, in block space, in the block's own texture atlas; <c>null</c> when the shape does not load or tessellates to nothing.</summary>
  public static MeshData? CoverMesh(
    ICoreClientAPI capi,
    Block block,
    string fuel
  ) {
    if (
      ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(block))
      is not { } shape
    )
      return null;
    capi.Tesselator.TesselateShape(
      block,
      ExShapeElements.Pruned(
        shape,
        CoverElements(
          Networks.Molten.Ladles.BlockShankLadle.ConstructionOf(block),
          fuel
        )
      ),
      out MeshData mesh
    );
    return mesh;
  }

  private sealed class OneTexture(TextureAtlasPosition tex) : ITexPositionSource {
    public Size2i AtlasSize => new(256, 256);

    public TextureAtlasPosition this[string textureCode] => tex;
  }
}
