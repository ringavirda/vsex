using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Helpers;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>The breast wheel's water as a mesh for the chunk's liquid pass: world water's wave, fresnel alpha and
/// running texture.</summary>
internal static class BreastWheelWaterMesh {
  private const string TextureCode = "water";

  private const string SheetPath = "Water/WaterSheet";

  private const string SpillPrefix = "Spill";

  private const string ShuttlePath = "Shuttle";

  private const string PlatePrefix = "Plate";

  private const string FilmPrefix = "SheetFilm";

  private const string CrestPrefix = "CrestPocket";

  private const string FallPrefix = "CrestPocketFall";

  private const string PoolPrefix = "Pool";

  private const string FrontPrefix = "PoolFront";

  private const string EndPrefix = "PoolEnd";

  // Thickness (voxels) of a pool leaf under its surface.
  private const float PoolDepth = 0.2f;

  // Top (voxels) of the trough's floor plates over the pentrough row's floor.
  private const float TroughFloor = 2f;

  // Least depth (voxels) of water over the trough's floor that waves: the liquid shader's wave dips a shallower
  // surface under the floor.
  private const float WaveDepth = 3f;

  // Distance (voxels) of the pool's end face inside the cell face, clear of the race's own side face there.
  private const float EndInset = 0.1f;

  internal const float SideFlowCap = 0.65f;

  // Degrees under level the sheet runs down from its level stretch to the wheel.
  private const float FallAngle = 30f;

  private const float InPlaneLimit = 0.05f;

  private const int WaveBit = 1;

  private const int StillBit = 2;

  private const string TailPath = "Water/TailWater";

  private static readonly AssetLocation PlainTexture = new(
    "game:block/liquid/water"
  );

  private static readonly AssetLocation RapidTexture = new(
    "game:block/liquid/rapidwater"
  );

  private static readonly AssetLocation PlainBlock = new("game:water-still-7");

  private static readonly AssetLocation RapidBlock = new(
    "game:rapidwater-still-7"
  );

  private static readonly AssetLocation PlainMoving = new("game:water-e-7");

  private static readonly AssetLocation RapidMoving = new(
    "game:rapidwater-e-7"
  );

  // Push speed (blocks) that vanilla's liquid tesselator draws as a flow of 1.
  private const float PushPerFlow = 0.00075f;

  // The texture, colour map and pace of one kind of water: the atlas rectangle, the block that gives the colour map
  // and the flow in vanilla's units of its moving variant.
  private readonly record struct Look(
    TextureAtlasPosition Texture,
    Block Water,
    float Pace
  );

  /// <summary>What a water mesh is built for; the wheel redraws when it changes.</summary>
  /// <param name="Notch">Notch of the sluice, 0 to <see cref="BlockEntityBreastWheel.SluiceNotches"/>.</param>
  /// <param name="LetOn">True while water is let on, drawing the sheet, the tail and the overfall.</param>
  /// <param name="Surface">Height of the pool above the pentrough floor in voxels; 0 draws no pool.</param>
  /// <param name="Intake">The water at the intake.</param>
  internal readonly record struct Draw(
    int Notch,
    bool LetOn,
    float Surface,
    IntakeWater Intake
  );

  /// <summary>The leaf element paths of the water groups to draw.</summary>
  /// <param name="shape">A shape holding the water groups.</param>
  /// <param name="pool">Whether to include the pool leaves, the "Pool" leaves other than the overfall.</param>
  /// <param name="letOn">Whether to include every other water leaf: the overfall, the sheet, the tail and the
  /// spill.</param>
  internal static string[] Elements(Shape shape, bool pool, bool letOn) =>
    [
      .. LeafPaths(shape.Elements, "")
        .Where(p => p.StartsWith("Water/"))
        .Where(p => IsPool(p) ? pool : letOn),
    ];

  private static bool IsPool(string path) =>
    path.StartsWith("Water/PoolWater/")
    && path.Split('/')[^1] is var name
    && name.StartsWith(PoolPrefix)
    && !name.StartsWith(FrontPrefix);

  private static IEnumerable<string> LeafPaths(
    ShapeElement[]? elements,
    string parent
  ) {
    foreach (ShapeElement element in elements ?? []) {
      string path =
        parent.Length == 0 ? element.Name : $"{parent}/{element.Name}";
      if (element.Children is { Length: > 0 })
        foreach (string leaf in LeafPaths(element.Children, path))
          yield return leaf;
      else
        yield return path;
    }
  }

  /// <summary>Lays the pool leaves of <paramref name="shape"/> level, top <paramref name="surface"/> voxels over the
  /// pentrough row's floor, and runs the overfall leaves from the crest at <paramref name="notch"/> to it. Adds
  /// <c>PoolEnd</c> faces to the floor on a broad trough or a surface over the back cell's top.</summary>
  /// <param name="shape">The shape to change in place.</param>
  /// <param name="pentroughRow">The pentrough's row in blocks, from <c>BlockBreastWheel.PentroughRow</c>.</param>
  /// <param name="surface">Height of the water in voxels.</param>
  /// <param name="notch">Notch of the sluice, 0 to <see cref="BlockEntityBreastWheel.SluiceNotches"/>.</param>
  /// <returns>The paths of the overfall leaves under 0.1 voxel high, not to be drawn.</returns>
  internal static string[] SetPool(
    Shape shape,
    int pentroughRow,
    float surface,
    int notch
  ) {
    float top = pentroughRow * 16f + surface;
    var fronts = new List<(ShapeElement Leaf, string Path, double Offset)>();
    CollectFronts(shape.Elements, "", 0.0, fronts);
    double crest = double.MinValue;
    float turn =
      SheetAngle(shape, notch)
      - SheetAngle(shape, BlockEntityBreastWheel.SluiceNotches);
    double[] pivot = FindElement(shape, SheetPath)?.RotationOrigin ?? [0, 0, 0];
    foreach (var (leaf, _, offset) in fronts)
      crest = Math.Max(crest, offset + Crest(leaf, pivot, turn));
    SetPoolLevel(shape.Elements, "", 0.0, top);
    ShapeElement[] pools = [.. PoolLeaves(shape.Elements, "")];
    double edge = pools.Select(p => p.To![0]).DefaultIfEmpty().Max();
    ShapeElement[] ends = [.. pools.Where(p => p.To![0] == edge)];
    if (surface > 16f || ends.Length > 1)
      AddEnds(shape.Elements, 0.0, ends, pentroughRow * 16f, top);

    var dropped = new List<string>();
    foreach (var (leaf, path, offset) in fronts) {
      double sin = Math.Sin(leaf.RotationZ * Math.PI / 180.0);
      if (sin < 0.1 || top - crest < 0.1) {
        dropped.Add(path);
        continue;
      }
      (double low, double high) = Span(leaf);
      leaf.To[0] += (top - offset - high) / sin;
      leaf.From[0] += (crest - offset - low) / sin;
    }
    return [.. dropped];
  }

  // Cuts the film on the shuttle's edge back to the shuttle's face on the pool's side. Both groups turn about one
  // pivot, so the plate's From[1] is in the film's frame.
  private static void TrimFilm(Shape water, Shape shape) {
    if (
      FindElement(shape, ShuttlePath)
        ?.Children?.FirstOrDefault(c => c.Name.StartsWith(PlatePrefix))
      is not { } plate
    )
      return;
    foreach (ShapeElement film in FindElement(water, SheetPath)?.Children ?? [])
      if (film.Name.StartsWith(FilmPrefix))
        film.From[1] = plate.From[1];
  }

  // The height, in the shape frame, of the highest corner of the shuttle's plates at the notch. The shuttle turns by
  // the sheet's angle about its own pivot.
  private static double ShuttleTop(Shape shape, int notch) {
    if (FindElement(shape, ShuttlePath) is not { } shuttle)
      return double.MinValue;
    float turn = SheetAngle(shape, notch);
    return (shuttle.Children ?? [])
      .Where(c => c.Name.StartsWith(PlatePrefix))
      .Select(plate => -Crest(plate, shuttle.RotationOrigin, turn, -1))
      .DefaultIfEmpty(double.MinValue)
      .Max();
  }

  // For a pool under the shuttle's edge: no film, each crest pocket level at the pool's top from the shuttle's face
  // or the pool's end, then falling to the pocket's drawn inner radius, on the wheel.
  private static void LayOnWheel(Shape water, Shape shape, float top) {
    if (
      FindElement(water, SheetPath) is not { } sheet
      || FindElement(shape, ShuttlePath) is not { } shuttle
      || shuttle.Children?.FirstOrDefault(c => c.Name.StartsWith(PlatePrefix))
        is not { } plate
    )
      return;
    double[] pivot = shuttle.RotationOrigin;
    double face = pivot[1] - plate.To![1];
    var leaves = new List<ShapeElement>();
    foreach (ShapeElement pocket in sheet.Children ?? []) {
      if (!pocket.Name.StartsWith(CrestPrefix))
        continue;
      double thick = pocket.To![1] - pocket.From![1];
      double wheel = Math.Sqrt(
        Math.Pow(pocket.From[0] - pivot[0], 2)
          + Math.Pow(pocket.From[1] - pivot[1], 2)
      );
      double rise = top - pivot[1];
      double far = Math.Max(Math.Abs(rise), Math.Abs(rise - thick));
      // The large wheel's pool reaches past the shuttle's face over a low race.
      double outer = Math.Min(
        pivot[0] + Math.Sqrt(face * face - far * far),
        PoolLeaves(water.Elements, "").Min(p => p.From![0])
      );
      double inner = pivot[0] + Math.Sqrt(wheel * wheel - rise * rise);
      double bend = (inner + outer) / 2;
      // Distance along the fall from the bend to the wheel's circle.
      double cos = Math.Cos(FallAngle * GameMath.DEG2RAD),
        sin = Math.Sin(FallAngle * GameMath.DEG2RAD);
      double along = -((bend - pivot[0]) * cos + rise * sin);
      double off = Math.Pow(bend - pivot[0], 2) + rise * rise - wheel * wheel;
      double length = -along - Math.Sqrt(along * along - off);
      leaves.Add(
        Level(pocket, pocket.Name, bend, outer, top, thick, 0, BlockFacing.WEST)
      );
      leaves.Add(
        Level(
          pocket,
          FallPrefix + pocket.Name[CrestPrefix.Length..],
          bend - length,
          bend,
          top,
          thick,
          FallAngle,
          BlockFacing.EAST
        )
      );
    }
    sheet.Children = [.. leaves];
  }

  // A slab of the pocket's breadth and faces from x = from to x = to under height top, turned by angle degrees
  // about its upper edge at to, without the face named by open.
  private static ShapeElement Level(
    ShapeElement pocket,
    string name,
    double from,
    double to,
    double top,
    double thick,
    double angle,
    BlockFacing open
  ) {
    var faces = new ShapeElementFace[6];
    float length = (float)(to - from);
    float breadth = (float)(pocket.To![2] - pocket.From![2]);
    foreach (BlockFacing side in BlockFacing.ALLFACES) {
      if (side == open || pocket.FacesResolved?[side.Index] is not { } face)
        continue;
      (float u, float v) =
        side.Axis == EnumAxis.Y ? (length, breadth)
        : side.Axis == EnumAxis.Z ? (length, (float)thick)
        : (breadth, (float)thick);
      faces[side.Index] = new ShapeElementFace {
        Texture = face.Texture,
        Uv = [0f, 0f, u, v],
      };
    }
    return new ShapeElement {
      Name = name,
      From = [from, top - thick, pocket.From[2]],
      To = [to, top, pocket.To[2]],
      RotationOrigin = [to, top, pocket.From[2]],
      RotationZ = angle,
      FacesResolved = faces,
      ParentElement = pocket.ParentElement,
    };
  }

  private static void CollectFronts(
    ShapeElement[]? elements,
    string parent,
    double offset,
    List<(ShapeElement, string, double)> into
  ) {
    foreach (ShapeElement element in elements ?? []) {
      string path =
        parent.Length == 0 ? element.Name : $"{parent}/{element.Name}";
      if (element.Children is { Length: > 0 })
        CollectFronts(element.Children, path, offset + element.From[1], into);
      else if (
        path.StartsWith("Water/PoolWater/")
        && element.Name.StartsWith(FrontPrefix)
      )
        into.Add((element, path, offset));
    }
  }

  // The corners of a leaf's box in the plane of its rotation about Z: the shape frame's x and y, before the parents'
  // offsets.
  private static IEnumerable<(double X, double Y)> Corners(ShapeElement leaf) {
    double a = leaf.RotationZ * Math.PI / 180.0;
    double sin = Math.Sin(a),
      cos = Math.Cos(a);
    double ox = leaf.RotationOrigin[0],
      oy = leaf.RotationOrigin[1];
    foreach (double x in new[] { leaf.From[0], leaf.To[0] })
      foreach (double y in new[] { leaf.From[1], leaf.To[1] })
        yield return (
          ox + (x - ox) * cos - (y - oy) * sin,
          oy + (x - ox) * sin + (y - oy) * cos
        );
  }

  private static (double Low, double High) Span(ShapeElement leaf) {
    double[] ys = [.. Corners(leaf).Select(c => c.Y)];
    return (ys.Min(), ys.Max());
  }

  // The height of the leaf's lowest corner after its group turns by turn degrees about pivot; with sign -1, the
  // height of its highest corner, negated.
  private static double Crest(
    ShapeElement leaf,
    double[] pivot,
    float turn,
    int sign = 1
  ) {
    double a = turn * Math.PI / 180.0;
    double sin = Math.Sin(a),
      cos = Math.Cos(a);
    double ox = pivot[0],
      oy = pivot[1];
    return Corners(leaf)
      .Min(c => sign * (oy + (c.X - ox) * sin + (c.Y - oy) * cos));
  }

  private static IEnumerable<ShapeElement> PoolLeaves(
    ShapeElement[]? elements,
    string parent
  ) {
    foreach (ShapeElement element in elements ?? []) {
      string path =
        parent.Length == 0 ? element.Name : $"{parent}/{element.Name}";
      if (element.Children is { Length: > 0 })
        foreach (ShapeElement leaf in PoolLeaves(element.Children, path))
          yield return leaf;
      else if (IsPool(path))
        yield return element;
    }
  }

  private static void SetPoolLevel(
    ShapeElement[]? elements,
    string parent,
    double offset,
    float top
  ) {
    foreach (ShapeElement element in elements ?? []) {
      string path =
        parent.Length == 0 ? element.Name : $"{parent}/{element.Name}";
      double own = offset + element.From[1];
      if (element.Children is { Length: > 0 })
        SetPoolLevel(element.Children, path, own, top);
      else if (IsPool(path)) {
        element.To[1] = top - offset;
        element.From[1] = top - PoolDepth - offset;
      }
    }
  }

  private static void AddEnds(
    ShapeElement[]? elements,
    double offset,
    ShapeElement[] ends,
    float rowFloor,
    float top
  ) {
    foreach (ShapeElement element in elements ?? []) {
      if (element.Children is not { Length: > 0 } children)
        continue;
      double own = offset + element.From[1];
      element.Children =
      [
        .. children,
        .. children
          .Where(ends.Contains)
          .Select(leaf => End(leaf, own, rowFloor, top)),
      ];
      AddEnds(children, own, ends, rowFloor, top);
    }
  }

  // The leaf that closes the pool under one leaf at the intake: a box with its east face alone.
  private static ShapeElement End(
    ShapeElement leaf,
    double offset,
    float rowFloor,
    float top
  ) {
    double x = leaf.To[0] - EndInset;
    double low = rowFloor + TroughFloor;
    var faces = new ShapeElementFace[6];
    if (leaf.FacesResolved?[BlockFacing.EAST.Index] is { } face)
      faces[BlockFacing.EAST.Index] = new ShapeElementFace {
        Texture = face.Texture,
        Uv = [0f, 0f, (float)(leaf.To[2] - leaf.From[2]), (float)(top - low)],
      };
    return new ShapeElement {
      Name = EndPrefix + leaf.Name[PoolPrefix.Length..],
      From = [x - PoolDepth, low - offset, leaf.From[2]],
      To = [x, top - offset, leaf.To[2]],
      RotationOrigin = [x, low - offset, leaf.From[2]],
      FacesResolved = faces,
      ParentElement = leaf.ParentElement,
    };
  }

  /// <summary>Tesselates the water groups of the wheel's shape as liquid-pass faces: the pool at the intake's
  /// surface and, while water is let on, the sheet, overfall, tail and spill. With the pool under the shuttle's edge
  /// the sheet lies level at its surface and falls onto the wheel. The pool runs toward the tail race only while water
  /// is let on; the tail runs the same way at plain water's pace, the sheet and overfall downhill at the intake's, the
  /// spill down its slope at plain water's. Faces that face down are dropped.</summary>
  /// <remarks>Water standing less than 3 voxels over the trough's floor does not wave.</remarks>
  /// <param name="capi">The client api; main thread only.</param>
  /// <param name="block">The wheel's block, giving the shape and its rotation.</param>
  /// <param name="draw">What to draw; the sheet is drawn only with a notch of 1 or more.</param>
  /// <returns>The mesh, or null when the shape, the texture or the plain water is missing or nothing is to be drawn.
  /// The pool, the overfall and the sheet look like the intake's water, rapid for <see cref="IntakeWater.Rapid"/> and
  /// <see cref="IntakeWater.Mixed"/> and plain otherwise; the tail water and the spill look like plain water. A
  /// missing rapid texture or block draws the intake's water as plain.</returns>
  internal static MeshData? Build(ICoreClientAPI capi, Block block, Draw draw) {
    if (
      ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(block))
        is not { } shape
      || capi.BlockTextureAtlas[PlainTexture] is not { } plainTexture
      || capi.World.GetBlock(PlainBlock) is not { } plainBlock
      || block is not BlockBreastWheel wheel
    )
      return null;
    var plain = new Look(plainTexture, plainBlock, 0f);
    float running = PaceOf(capi, PlainMoving);
    Look incoming = plain with { Pace = running };
    if (
      draw.Intake is IntakeWater.Rapid or IntakeWater.Mixed
      && capi.BlockTextureAtlas[RapidTexture] is { } rapidTexture
      && capi.World.GetBlock(RapidBlock) is { } rapidBlock
    )
      incoming = new Look(rapidTexture, rapidBlock, PaceOf(capi, RapidMoving));

    Shape water = ExShapeElements.Pruned(
      shape,
      [BlockEntityBreastWheel.WaterElements]
    );
    bool pool = draw.Surface > 0f;
    string[] dropped = pool
      ? SetPool(water, wheel.PentroughRow, draw.Surface, draw.Notch)
      : [.. FrontPaths(water)];
    float top = wheel.PentroughRow * 16f + draw.Surface;
    bool under = top < ShuttleTop(shape, draw.Notch);
    if (dropped.Length > 0) {
      TrimFilm(water, shape);
      water = ExShapeElements.Without(water, dropped);
    }
    if (under)
      LayOnWheel(water, shape, top);
    string[] drawn = Elements(water, pool, draw.LetOn);
    if (drawn.Length == 0)
      return null;
    water = ExShapeElements.Pruned(water, drawn);
    if (!under && FindElement(water, SheetPath) is { } sheet)
      sheet.RotationZ += SheetAngle(shape, draw.Notch);

    string[] spill =
    [
      .. ExShapeElements
        .AllPaths(water)
        .Where(p => p.Split('/')[^1].StartsWith(SpillPrefix)),
    ];
    string[] front = [.. FrontPaths(water)];
    string[] tail = [TailPath];
    string[] sheetPath = [SheetPath];
    var rotation = new Vec3f(0, block.Shape.rotateY, 0);
    float turn = block.Shape.rotateY * GameMath.DEG2RAD;
    var downstream = new Vec3f(-MathF.Cos(turn), 0, MathF.Sin(turn));

    // Height (blocks) of the trough's floor; the tail water and the spill lie over no part of it.
    float floor = wheel.PentroughRow + TroughFloor / 16f;
    MeshData? result = null;
    void Add(
      Shape part,
      Look look,
      bool fall,
      float pace,
      float bed = float.NegativeInfinity
    ) {
      MeshData mesh = Tesselate(
        capi,
        part,
        new WaterSource(capi.Tesselator.GetTextureSource(block), look.Texture),
        rotation
      );
      DropDownFaces(mesh);
      if (mesh.VerticesCount == 0)
        return;
      ToLiquid(
        mesh,
        look.Texture,
        look.Water,
        downstream,
        pace,
        fall ? 0 : mesh.VerticesCount / 4,
        bed
      );
      if (result == null)
        result = mesh;
      else
        result.AddMeshData(mesh);
    }
    Add(
      ExShapeElements.Without(water, [.. tail, .. sheetPath, .. front]),
      incoming,
      false,
      draw.LetOn ? incoming.Pace : 0f,
      floor
    );
    Add(
      ExShapeElements.Pruned(water, front),
      incoming,
      true,
      incoming.Pace,
      floor
    );
    Add(
      ExShapeElements.Pruned(water, sheetPath),
      incoming,
      true,
      incoming.Pace,
      floor
    );
    Add(
      ExShapeElements.Without(ExShapeElements.Pruned(water, tail), spill),
      plain,
      false,
      running
    );
    Add(ExShapeElements.Pruned(water, spill), plain, true, running);
    return result;
  }

  private static IEnumerable<string> FrontPaths(Shape water) =>
    ExShapeElements
      .AllPaths(water)
      .Where(p =>
        p.StartsWith("Water/PoolWater/")
        && p.Split('/')[^1].StartsWith(FrontPrefix)
      );

  private static float PaceOf(ICoreClientAPI capi, AssetLocation moving) =>
    (capi.World.GetBlock(moving)?.PushSpeed ?? 0f) / PushPerFlow;

  // Removes the faces whose world normal points down: the liquid pass draws both sides, and a down face is lit from
  // the ground under the wheel.
  private static void DropDownFaces(MeshData mesh) {
    int faces = mesh.VerticesCount / 4;
    var normal = new float[3];
    int kept = 0;
    for (int face = 0; face < faces; face++) {
      VertexFlags.UnpackNormal(mesh.Flags[face * 4], normal);
      if (normal[1] < -0.5f)
        continue;
      if (kept != face) {
        for (int k = 0; k < 4; k++) {
          int from = face * 4 + k;
          int to = kept * 4 + k;
          Array.Copy(mesh.xyz, from * 3, mesh.xyz, to * 3, 3);
          Array.Copy(mesh.Uv, from * 2, mesh.Uv, to * 2, 2);
          mesh.Flags[to] = mesh.Flags[from];
          if (mesh.Rgba != null)
            Array.Copy(mesh.Rgba, from * 4, mesh.Rgba, to * 4, 4);
          if (mesh.Normals != null)
            mesh.Normals[to] = mesh.Normals[from];
        }
        for (int k = 0; k < 6; k++)
          mesh.Indices[kept * 6 + k] =
            mesh.Indices[face * 6 + k] - (face - kept) * 4;
        if (mesh.XyzFaces != null)
          mesh.XyzFaces[kept] = mesh.XyzFaces[face];
        if (mesh.TextureIndices != null)
          mesh.TextureIndices[kept] = mesh.TextureIndices[face];
      }
      kept++;
    }
    mesh.VerticesCount = kept * 4;
    mesh.IndicesCount = kept * 6;
    if (mesh.XyzFaces != null)
      mesh.XyzFacesCount = kept;
    if (mesh.TextureIndices != null)
      mesh.TextureIndicesCount = kept;
  }

  private static MeshData Tesselate(
    ICoreClientAPI capi,
    Shape shape,
    ITexPositionSource texSource,
    Vec3f rotation
  ) {
    capi.Tesselator.TesselateShape(
      "breast wheel water",
      shape,
      out MeshData mesh,
      texSource,
      rotation
    );
    return mesh;
  }

  /// <summary>The rotation about Z (degrees) the sluice clip gives the water sheet at <paramref name="notch"/>'s
  /// keyframe; 0 when the clip does not move it.</summary>
  internal static float SheetAngle(Shape shape, int notch) {
    int frame = BreastWheelClips.SluiceFrames[notch];
    AnimationKeyFrame? key = shape
      .Animations?.FirstOrDefault(a => a.Code == BreastWheelClips.SluiceClip)
      ?.KeyFrames?.FirstOrDefault(k => k.Frame == frame);
    return key?.Elements?.GetValueOrDefault("WaterSheet")?.RotationZ is double z
      ? (float)z
      : 0f;
  }

  private static ShapeElement? FindElement(Shape shape, string path) {
    ShapeElement? element = null;
    IEnumerable<ShapeElement>? level = shape.Elements;
    foreach (string name in path.Split('/')) {
      element = level?.FirstOrDefault(e => e.Name == name);
      level = element?.Children;
    }
    return element;
  }

  /// <summary>Turns a tesselated mesh of quads into liquid-pass water: sets every face's pass and colour map ids, one
  /// water flag per vertex and two flow floats per vertex.</summary>
  /// <param name="mesh">The mesh, four vertices a face, with uv and normals; changed in place. An empty mesh is left
  /// alone.</param>
  /// <param name="texture">The atlas rectangle the mesh's uv lie in.</param>
  /// <param name="water">The water block whose climate colour map tints every face; its map index plus one goes to
  /// each face, with no season map.</param>
  /// <param name="downstream">World direction the water runs on the faces before
  /// <paramref name="firstFallFace"/>.</param>
  /// <param name="flowScale">Flow speed over the texture, in vanilla's units; side faces are held to
  /// <see cref="SideFlowCap"/>. Faces that face up are laid over world x and z, one texture a block, and flow along
  /// the horizontal part of their run.</param>
  /// <param name="firstFallFace">Index of the first face that runs along its own downhill instead.</param>
  /// <param name="bed">Height of the floor under the water, in the mesh's units (blocks). A face whose highest
  /// vertex stands less than 3 voxels over it takes no wave; the default waves every face.</param>
  internal static void ToLiquid(
    MeshData mesh,
    TextureAtlasPosition texture,
    Block water,
    Vec3f downstream,
    float flowScale,
    int firstFallFace,
    float bed = float.NegativeInfinity
  ) {
    int faces = mesh.VerticesCount / 4;
    if (faces == 0)
      return;
    int vertices = faces * 4;
    mesh.RenderPassesAndExtraBits = new short[faces];
    Array.Fill(
      mesh.RenderPassesAndExtraBits,
      (short)EnumChunkRenderPass.Liquid
    );
    mesh.RenderPassCount = faces;
    byte climate = (byte)((water.ClimateColorMapResolved?.RectIndex ?? -1) + 1);
    mesh.ClimateColorMapIds = new byte[faces];
    mesh.SeasonColorMapIds = new byte[faces];
    Array.Fill(mesh.ClimateColorMapIds, climate);
    mesh.ColorMapIdsCount = faces;
    mesh.CustomInts = new CustomMeshDataPartInt(vertices) { Count = vertices };
    mesh.CustomFloats = new CustomMeshDataPartFloat(vertices * 2) {
      Count = vertices * 2,
    };

    var normal = new float[3];
    for (int face = 0; face < faces; face++) {
      int first = face * 4;
      VertexFlags.UnpackNormal(mesh.Flags[first], normal);
      float ny = normal[1];
      if (ny > 0.5f)
        PlaneUv(mesh, first, texture);
      int[] raised =
      [
        .. Enumerable
          .Range(0, 4)
          .OrderByDescending(k => mesh.xyz[(first + k) * 3 + 1])
          .Take(2),
      ];
      float depth = (mesh.xyz[(first + raised[0]) * 3 + 1] - bed) * 16f;
      bool deep = depth > WaveDepth - 1e-3f;
      for (int k = 0; k < 4; k++) {
        int v = first + k;
        bool wave = deep && (ny > 0.5f || (ny >= -0.5f && raised.Contains(k)));
        mesh.CustomInts.Values[v] =
          StillBit
          | (wave ? WaveBit : 0)
          | Corner(mesh.Uv[v * 2], texture.x1, texture.x2) << 10
          | Corner(mesh.Uv[v * 2 + 1], texture.y1, texture.y2) << 18
          | VertexFlags.LiquidWeakFoamBitMask;
      }

      Vector3 n = new(normal[0], ny, normal[2]);
      Vector3 run =
        face < firstFallFace
          ? new Vector3(downstream.X, downstream.Y, downstream.Z)
          : -Vector3.UnitY;
      float speed =
        MathF.Abs(ny) <= 0.5f ? MathF.Min(SideFlowCap, flowScale) : flowScale;
      (float fx, float fy) =
        ny > 0.5f ? Level(n, run) : Flow(mesh, first, n, run);
      if (ny < 0f && ny >= -0.5f)
        (fx, fy) = (-fx, -fy);
      for (int k = 0; k < 4; k++) {
        mesh.CustomFloats.Values[(first + k) * 2] = fx * speed;
        mesh.CustomFloats.Values[(first + k) * 2 + 1] = fy * speed;
      }
    }
  }

  // Lays the texture over world x and z the way vanilla's liquid cells do: u runs against x and v against z, one
  // texture per block cell.
  private static void PlaneUv(
    MeshData mesh,
    int first,
    TextureAtlasPosition texture
  ) {
    float xMin = float.MaxValue,
      xMax = float.MinValue,
      zMin = float.MaxValue,
      zMax = float.MinValue;
    for (int k = 0; k < 4; k++) {
      float x = mesh.xyz[(first + k) * 3];
      float z = mesh.xyz[(first + k) * 3 + 2];
      xMin = MathF.Min(xMin, x);
      xMax = MathF.Max(xMax, x);
      zMin = MathF.Min(zMin, z);
      zMax = MathF.Max(zMax, z);
    }
    float x0 = CellOf(xMin, xMax);
    float z0 = CellOf(zMin, zMax);
    for (int k = 0; k < 4; k++) {
      int v = first + k;
      float lx = mesh.xyz[v * 3] - x0;
      float lz = mesh.xyz[v * 3 + 2] - z0;
      mesh.Uv[v * 2] = texture.x1 + (1 - lx) * (texture.x2 - texture.x1);
      mesh.Uv[v * 2 + 1] = texture.y1 + (1 - lz) * (texture.y2 - texture.y1);
    }
  }

  private static float CellOf(float min, float max) {
    float cell = MathF.Floor(min);
    return max <= cell + 1 + 1e-4f ? cell : min;
  }

  // The horizontal part of the run along a face that faces up, as a unit direction in world x and z, which is
  // PlaneUv's uv flow; zero when the face has no horizontal extent along run.
  private static (float X, float Y) Level(Vector3 normal, Vector3 run) {
    Vector3 along = run - normal * Vector3.Dot(run, normal);
    var h = new Vector2(along.X, along.Z);
    if (h.Length() < InPlaneLimit * run.Length())
      return (0f, 0f);
    h = Vector2.Normalize(h);
    return (h.X, h.Y);
  }

  private static int Corner(float uv, float low, float high) =>
    (int)Math.Clamp(MathF.Round((uv - low) / (high - low) * 255f), 0f, 255f);

  // The unit direction in the face's uv in which the texture must slide for the pattern to move along run, negated
  // as the shader samples at uv + flow; zero when the face has no extent along run.
  private static (float X, float Y) Flow(
    MeshData mesh,
    int first,
    Vector3 normal,
    Vector3 run
  ) {
    Vector3 along = run - normal * Vector3.Dot(run, normal);
    if (along.Length() < InPlaneLimit * run.Length())
      return (0f, 0f);
    Vector3 p0 = Point(mesh, first);
    Vector3 e1 = Point(mesh, first + 1) - p0;
    Vector3 e2 = Point(mesh, first + 3) - p0;
    float du1 = mesh.Uv[(first + 1) * 2] - mesh.Uv[first * 2];
    float dv1 = mesh.Uv[(first + 1) * 2 + 1] - mesh.Uv[first * 2 + 1];
    float du2 = mesh.Uv[(first + 3) * 2] - mesh.Uv[first * 2];
    float dv2 = mesh.Uv[(first + 3) * 2 + 1] - mesh.Uv[first * 2 + 1];
    float det = du1 * dv2 - du2 * dv1;
    if (MathF.Abs(det) < 1e-12f)
      return (0f, 0f);
    Vector3 t = (e1 * dv2 - e2 * dv1) / det;
    Vector3 b = (e2 * du1 - e1 * du2) / det;
    if (t.LengthSquared() == 0f || b.LengthSquared() == 0f)
      return (0f, 0f);
    var g = new Vector2(
      Vector3.Dot(along, t) / t.LengthSquared(),
      Vector3.Dot(along, b) / b.LengthSquared()
    );
    if (g.LengthSquared() == 0f)
      return (0f, 0f);
    g = Vector2.Normalize(g);
    return (-g.X, -g.Y);
  }

  private static Vector3 Point(MeshData mesh, int vertex) =>
    new(
      mesh.xyz[vertex * 3],
      mesh.xyz[vertex * 3 + 1],
      mesh.xyz[vertex * 3 + 2]
    );

  // Answers the water texture code with the liquid atlas rectangle and every other code from the block.
  private sealed class WaterSource(
    ITexPositionSource inner,
    TextureAtlasPosition water
  ) : ITexPositionSource {
    public Size2i AtlasSize => inner.AtlasSize;

    public TextureAtlasPosition this[string textureCode] =>
      textureCode == TextureCode ? water : inner[textureCode];
  }
}
