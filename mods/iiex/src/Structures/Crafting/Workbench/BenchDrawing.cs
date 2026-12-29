using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>Where the workbench draws the work on its top. Coordinates are block units in the principal
/// cell's frame facing north: x runs along the bench (the top reaches x 0..2), z toward the vice side, y up.</summary>
public static class BenchDrawing {
  /// <summary>Height of the top's face, in blocks.</summary>
  public const float TopHeight = 16f / 16f;

  /// <summary>Side of one finished product's place on the top, in blocks.</summary>
  public const float CellSize = 2.4f / 16f;

  /// <summary>Scale of a vanilla ground pile's shape on the top: a dropped brick's ground size, 0.2 x its
  /// ground transform scale of 3. The pile spans 15 voxels of its block, so it comes to 9 voxels and fills its
  /// place.</summary>
  public const float PileScale = 0.6f;

  /// <summary>Blocks per unit of an item's ground transform scale, as a dropped item is rendered.</summary>
  public const float GroundScale = 0.2f;

  /// <summary>Ground transform scale of an item that declares none.</summary>
  public const float DefaultGroundTransformScale = 1.5f;

  /// <summary>A blank held in the face vice, gripped at its middle; it may overhang the jaws.</summary>
  public const string AtVice = "vice";

  /// <summary>A blank lying on the top at true size.</summary>
  public const string AtTop = "top";

  private const float PlaceSize = 9f / 16f;
  private const float PlaceZ = 7.5f / 16f;

  /// <summary>A square place on the top.</summary>
  /// <param name="X">Centre along the bench, in blocks.</param>
  /// <param name="Z">Centre across the bench, in blocks.</param>
  /// <param name="Size">Side of the square, in blocks.</param>
  public readonly record struct Cell(float X, float Z, float Size);

  /// <summary>One triangle of a piece's mesh.</summary>
  /// <param name="A">First corner, in blocks, the shape's own frame.</param>
  /// <param name="B">Second corner.</param>
  /// <param name="C">Third corner.</param>
  public readonly record struct Triangle(Vec3f A, Vec3f B, Vec3f C);

  /// <summary>Where the top draws one thing: a pile, or a finished product.</summary>
  /// <param name="Stack">The stack drawn; for a pile, the first stack of its item in the grid.</param>
  /// <param name="Cell">The place.</param>
  /// <param name="Step">1 to 4 for a pile of that size, 0 for a finished product laid at true size.</param>
  public readonly record struct Laying(ItemStack Stack, Cell Cell, int Step);

  /// <summary>The places of the piles, in the order the grid's items fill them: in a row along the raised
  /// platform of the top (x 1..24, z 3..12 voxels), 9 voxels square with centres at x 6 and 19, z 7.5, clear of the groove at its front and the rail at its back.</summary>
  public static IReadOnlyList<Cell> Places { get; } =
  [new(6f / 16f, PlaceZ, PlaceSize), new(19f / 16f, PlaceZ, PlaceSize)];

  /// <summary>Where a piece lies on the top: the centre of the top slab, x 1..32 and z 2..14 voxels.</summary>
  public static Cell TopCell => new(16.5f / 16f, 8f / 16f, 31f / 16f);

  /// <summary>The place a multi-step product is booked at, which replaces the piles: the middle of the platform,
  /// three cells wide. The product itself is drawn by <see cref="LayProduct"/>.</summary>
  public static Cell ProductCell => new(12.5f / 16f, PlaceZ, CellSize * 3f);

  /// <summary>Where the chips of a cut in the vice lie: the front edge of the top beside the vice's fit volume,
  /// 2 voxels square at x 11.5..13.5 and z 12..14, clear of the places and the product's cell.</summary>
  public static Cell ChipCell => new(12.5f / 16f, 13f / 16f, 2f / 16f);

  /// <summary>Where the chips of a cut on a piece laid on the top lie: the front edge of the top's right end,
  /// 2 voxels square at x 27..29 and z 12..14, clear of the places and the product's cell.</summary>
  public static Cell TopChipCell => new(28f / 16f, 13f / 16f, 2f / 16f);

  /// <summary>The size of a pile: the item's total laid against a full stack of it.</summary>
  /// <param name="total">Items of one kind laid in the grid.</param>
  /// <param name="fullStack">The item's full stack size.</param>
  /// <returns>1 up to a quarter of a full stack, then 2 up to a half, 3 up to three quarters, 4 above; never
  /// more than <paramref name="total"/>.</returns>
  public static int PileStep(int total, int fullStack) =>
    Math.Clamp(
      ((4 * total) + Math.Max(fullStack, 1) - 1) / Math.Max(fullStack, 1),
      1,
      Math.Clamp(total, 1, 4)
    );

  /// <summary>Where the copies of a heaped item lie, as fractions of the place's side and layers.</summary>
  /// <param name="copy">Copy number, 0 .. 3.</param>
  public static (float X, float Z, int Layer) HeapOffset(int copy) =>
    copy switch {
      0 => (-0.22f, -0.12f, 0),
      1 => (0.22f, -0.08f, 0),
      2 => (0f, 0.18f, 0),
      _ => (0f, 0f, 1),
    };

  /// <summary>What the top shows.</summary>
  /// <param name="grid">The grid's stacks in slot order; null entries are empty.</param>
  /// <param name="product">The product of a finished multi-step craft, or null.</param>
  /// <returns>The product at <see cref="ProductCell"/> when there is one; otherwise the grid as one pile per
  /// distinct item in the order the items first appear, each at the next of <see cref="Places"/> and the last
  /// place for those beyond them. Nothing for an empty grid and no product.</returns>
  public static List<Laying> Laid(
    IReadOnlyList<ItemStack?> grid,
    ItemStack? product
  ) {
    if (product != null)
      return [new Laying(product, ProductCell, 0)];
    return Piles(grid);
  }

  /// <summary>The piles of a grid, one per distinct item, each variant its own.</summary>
  /// <param name="grid">The grid's stacks in slot order; null entries are empty.</param>
  public static List<Laying> Piles(IReadOnlyList<ItemStack?> grid) {
    var kinds = new List<(ItemStack First, int Total)>();
    var at = new Dictionary<string, int>();
    foreach (ItemStack? stack in grid) {
      if (stack == null)
        continue;
      string key = $"{stack.Class}:{stack.Collectible.Code}";
      if (at.TryGetValue(key, out int i))
        kinds[i] = (kinds[i].First, kinds[i].Total + stack.StackSize);
      else {
        at[key] = kinds.Count;
        kinds.Add((stack, stack.StackSize));
      }
    }

    var piles = new List<Laying>();
    int placed = 0;
    foreach ((ItemStack first, int total) in kinds) {
      piles.Add(
        new Laying(
          first,
          Places[Math.Min(placed++, Places.Count - 1)],
          PileStep(total, first.Collectible.MaxStackSize)
        )
      );
    }
    return piles;
  }

  /// <summary>The transform that lays a finished product on the top slab: <see cref="Lay"/> at true size, scaled
  /// down about the slab's centre only when its longest side is longer than the slab.</summary>
  /// <param name="min">Lowest corner of the mesh's bounds.</param>
  /// <param name="max">Highest corner of the mesh's bounds.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>; the piece rests on the top and its longest side
  /// is never more than <see cref="TopCell"/>'s size.</returns>
  public static float[] LayProduct(Vec3f min, Vec3f max, float angle) {
    float longest = Math.Max(
      Math.Max(max.X - min.X, max.Y - min.Y),
      Math.Max(max.Z - min.Z, 1e-4f)
    );
    float scale = Math.Min(1f, TopCell.Size / longest);
    float[] turn = Turn(
      min,
      max,
      0,
      2,
      1,
      TopCell.X,
      TopCell.Z,
      TopHeight,
      false
    );
    float[] about = new Matrixf()
      .Translate(TopCell.X, TopHeight, TopCell.Z)
      .Scale(scale, scale, scale)
      .Translate(-TopCell.X, -TopHeight, -TopCell.Z)
      .Values;
    return Faced(Mat4f.Mul(new float[16], about, turn), angle);
  }

  private const float TopDepth = 12f / 16f;

  private const float BenchDepth = 16f / 16f;

  private const float BenchLength = 32f / 16f;

  private const float ThickAsWide = 1.2f;

  private const float StandingMargin = 1e-3f;

  /// <summary>Whether a piece's own pose stands it: it is taller than it is long or wide.</summary>
  /// <param name="min">Lowest corner of the mesh's bounds, in blocks.</param>
  /// <param name="max">Highest corner of the mesh's bounds.</param>
  public static bool Stands(Vec3f min, Vec3f max) =>
    max.Y - min.Y > Math.Max(max.X - min.X, max.Z - min.Z) + StandingMargin;

  /// <summary>Whether a piece's own pose rests it on an edge: its thinnest side is not the upright one, its middle
  /// side is more than a fifth longer than the thinnest, and that middle side is within the top slab's depth of
  /// 12 voxels.</summary>
  /// <param name="min">Lowest corner of the mesh's bounds, in blocks.</param>
  /// <param name="max">Highest corner of the mesh's bounds.</param>
  public static bool OnEdge(Vec3f min, Vec3f max) {
    float[] size = [max.X - min.X, max.Y - min.Y, max.Z - min.Z];
    Array.Sort(size);
    return max.Y - min.Y > size[0] + StandingMargin
      && size[1] > (size[0] * ThickAsWide) + StandingMargin
      && size[1] <= TopDepth + StandingMargin;
  }

  /// <summary>The transforms that lay standing and on-edge pieces flat, each as <see cref="Lay"/> turns it, none
  /// running into another.</summary>
  /// <remarks>A single piece, or a row no wider than the bench's 16 voxels, lies side by side across it in the order
  /// given, the row centred on the slab; a piece the slab's length holds lies at its place, moved as far as needed to
  /// stay within that length, and a longer one overhangs both ends evenly. A wider row lies end to end in layers
  /// centred on the slab, the longest pieces lowest and those of one length in the order given. A layer takes pieces
  /// while it is no longer than the layer under it, the lowest than the bench's 32 voxels, and at least one; it lies
  /// on the thickest piece below.</remarks>
  /// <param name="pieces">Each piece's mesh bounds in blocks and the place of its pile.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>One 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c> a piece, in the same order, every piece at true
  /// size. Empty for no pieces.</returns>
  public static List<float[]> LayBeside(
    IReadOnlyList<(Vec3f Min, Vec3f Max, Cell Place)> pieces,
    float angle
  ) {
    var boxes = pieces.Select(p => LaidBox(p.Min, p.Max)).ToList();
    float wide = boxes.Sum(b => b.ZSize);
    var laid = new float[boxes.Count][];
    void Put(int i, float x, float z, float y) =>
      laid[i] = Orient(pieces[i].Min, pieces[i].Max, 0, 2, 1, x, z, y, angle);

    if (boxes.Count < 2 || wide <= BenchDepth + StandingMargin) {
      float edge = TopCell.Z - (wide / 2f);
      for (int i = 0; i < boxes.Count; i++) {
        float slack = Math.Max(TopCell.Size - boxes[i].XSize, 0f) / 2f;
        float x = Math.Clamp(
          pieces[i].Place.X,
          TopCell.X - slack,
          TopCell.X + slack
        );
        Put(i, x, edge + (boxes[i].ZSize / 2f), TopHeight);
        edge += boxes[i].ZSize;
      }
      return [.. laid];
    }

    int[] order =
    [
      .. Enumerable
        .Range(0, boxes.Count)
        .OrderByDescending(i => boxes[i].XSize),
    ];
    float room = BenchLength;
    float foot = TopHeight;
    for (int start = 0, end = 0; start < order.Length; start = end) {
      float length = 0f;
      do
        length += boxes[order[end++]].XSize;
      while (
        end < order.Length
        && length + boxes[order[end]].XSize <= room + StandingMargin
      );
      float edge = TopCell.X - (length / 2f);
      float height = 0f;
      foreach (int i in order[start..end]) {
        Put(i, edge + (boxes[i].XSize / 2f), TopCell.Z, foot);
        edge += boxes[i].XSize;
        height = Math.Max(height, boxes[i].YSize);
      }
      foot += height;
      room = Math.Min(length, BenchLength);
    }
    return [.. laid];
  }

  private const float SlabStart = 1f / 16f;
  private const float SlabEnd = 32f / 16f;
  private const float SlabFront = 2f / 16f;
  private const float SlabBack = 14f / 16f;
  private const float PlatformEnd = 24f / 16f;
  private const float EndHeight = 15f / 16f;
  private const float Touching = 1e-4f;

  /// <summary>Moves the piles of a bill clear of the pieces lying on the top and of each other.</summary>
  /// <remarks>A pile whose footprint meets no lying piece and no pile kept before it stays. Each other one, in the
  /// order given, takes the free spot of the top (x 1..32, z 2..14 voxels) nearest its own that holds it whole; with
  /// none, the nearest spot clear of the other piles, on the lying pieces; with none of those either, it stays over
  /// its own place. It then rests on the highest box under its footprint, or on the top: 16 voxels high, 15 for a
  /// pile wholly past x 24.</remarks>
  /// <param name="piles">The box of each pile at its place, in blocks, in the frame facing north.</param>
  /// <param name="lying">The boxes of the lying pieces, same frame.</param>
  /// <returns>The move of each pile in blocks, same order and frame; zero for a pile that stays.</returns>
  public static List<Vec3f> Settle(
    IReadOnlyList<Cuboidf> piles,
    IReadOnlyList<Cuboidf> lying
  ) {
    var moves = new Vec3f?[piles.Count];
    var settled = new List<Cuboidf>();
    for (int i = 0; i < piles.Count; i++)
      if (!lying.Concat(settled).Any(o => Meets(o, piles[i]))) {
        moves[i] = new Vec3f();
        settled.Add(piles[i]);
      }
    for (int i = 0; i < piles.Count; i++) {
      if (moves[i] != null)
        continue;
      Cuboidf pile = piles[i];
      (float x, float z) =
        NearestClear(pile, [.. lying, .. settled])
        ?? NearestClear(pile, settled)
        ?? (0f, 0f);
      Cuboidf moved = pile.OffsetCopy(x, 0f, z);
      float foot = lying
        .Concat(settled)
        .Where(o => Meets(o, moved))
        .Select(o => o.Y2)
        .Append(moved.X1 >= PlatformEnd - Touching ? EndHeight : TopHeight)
        .Max();
      moves[i] = new Vec3f(x, foot - pile.Y1, z);
      settled.Add(pile.OffsetCopy(x, foot - pile.Y1, z));
    }
    return [.. moves.Select(m => m!)];
  }

  private static bool Meets(Cuboidf a, Cuboidf b) =>
    Math.Min(a.X2, b.X2) - Math.Max(a.X1, b.X1) > Touching
    && Math.Min(a.Z2, b.Z2) - Math.Max(a.Z1, b.Z1) > Touching;

  // The nearest such spot has, along each axis, no move or an edge of the pile against an edge of the slab or of a
  // box.
  private static (float X, float Z)? NearestClear(
    Cuboidf pile,
    IReadOnlyList<Cuboidf> taken
  ) {
    IEnumerable<float> alongX = taken
      .SelectMany(o => new[] { o.X1 - pile.X2, o.X2 - pile.X1 })
      .Concat([0f, SlabStart - pile.X1, SlabEnd - pile.X2]);
    IEnumerable<float> alongZ = taken
      .SelectMany(o => new[] { o.Z1 - pile.Z2, o.Z2 - pile.Z1 })
      .Concat([0f, SlabFront - pile.Z1, SlabBack - pile.Z2]);
    return alongX
      .SelectMany(x => alongZ.Select(z => (X: x, Z: z)))
      .Where(m => {
        Cuboidf moved = pile.OffsetCopy(m.X, 0f, m.Z);
        return moved.X1 >= SlabStart - Touching
          && moved.X2 <= SlabEnd + Touching
          && moved.Z1 >= SlabFront - Touching
          && moved.Z2 <= SlabBack + Touching
          && !taken.Any(o => Meets(o, moved));
      })
      .OrderBy(m => (m.X * m.X) + (m.Z * m.Z))
      .Select(m => ((float X, float Z)?)m)
      .FirstOrDefault();
  }

  /// <summary>A pose moved, then turned to the block's facing.</summary>
  /// <param name="pose">A transform in the frame facing north.</param>
  /// <param name="move">The move in that frame, in blocks.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>.</returns>
  public static float[] Moved(float[] pose, Vec3f move, float angle) {
    float[] shift = new Matrixf().Translate(move.X, move.Y, move.Z).Values;
    return Faced(Mat4f.Mul(new float[16], shift, pose), angle);
  }

  private const float JawsCentreX = 2.75f / 16f;
  private const float JawsFoot = 16.5f / 16f;
  private const float JawsFaceZ = 15.5f / 16f;

  /// <summary>Degrees the moving leg turns to stand the vice open by hand.</summary>
  public const float ViceOpenAngle = 16f;

  /// <summary>Frames of the vice's <c>open</c> clip: frame 0 repeats the shut leg at frame 1 so the shut vice never
  /// sits on the clip's first frame, and the leg turns <see cref="ViceFrameAngle"/> a frame from frame 1 on.</summary>
  public const int ViceClipFrames = 50;

  /// <summary>Degrees the leg turns per frame of the clip.</summary>
  public const float ViceFrameAngle = 0.5f;

  /// <summary>The leg's angle at the clip's last frame, in degrees.</summary>
  public const float ViceMaxAngle = (ViceClipFrames - 2) * ViceFrameAngle;

  private const float JawFaceMid = 17.115f;
  private const float LegPivotY = 2.5f;

  /// <summary>The angle the moving leg stands at when the jaw faces meet a piece, measured at the faces' mid height
  /// (y 17.115 voxels) with the shut faces touching at z 15.5.</summary>
  /// <param name="thickness">The piece's thickness between the faces, in voxels; 0 or less is the shut vice.</param>
  /// <returns>Degrees, 0 to <see cref="ViceMaxAngle"/>.</returns>
  public static float JawAngle(float thickness) {
    double up = JawFaceMid - LegPivotY;
    double across = Math.Max(thickness, 0f) - 1.0;
    double angle =
      Math.Atan2(across, up)
      + Math.Asin(1.0 / Math.Sqrt((up * up) + (across * across)));
    return Math.Clamp((float)(angle * 180.0 / Math.PI), 0f, ViceMaxAngle);
  }

  private const float FaceX0 = 0.52f;
  private const float FaceX1 = 4.98f;
  private const float FaceBottom = 16.5f;
  private const float FaceTop = 17.98f;
  private const float LegPivotZ = 16.5f;

  private delegate float Axis((float X, float Y, float Z) p);

  private static readonly Axis AxisX = p => p.X;
  private static readonly Axis AxisY = p => p.Y;

  /// <summary>The angle the moving leg stands at when the top edge of the moving jaw face meets a held piece's
  /// surface, the piece posed between the faces. The mesh is clipped to the faces' x range and height.</summary>
  /// <param name="mesh">The piece's triangles in blocks, the shape's own frame.</param>
  /// <param name="pose">The piece's pose in the bench's frame before the block's facing, as <see cref="Held"/>
  /// gives it for angle 0.</param>
  /// <returns>Degrees, 0 to <see cref="ViceMaxAngle"/>. The angle <see cref="JawAngle(float)"/> gives for the posed
  /// piece's depth across the jaws when no part of the mesh lies within the faces' reach.</returns>
  public static float JawAngle(IReadOnlyList<Triangle> mesh, float[] pose) {
    List<List<(float X, float Y, float Z)>> strip = Strip(mesh, pose);
    if (strip.Count > 0 && Solve(strip) is { } angle)
      return angle;
    float near = float.MaxValue;
    float far = float.MinValue;
    foreach (Triangle t in mesh)
      foreach (Vec3f v in new[] { t.A, t.B, t.C }) {
        float z = Placed(v, pose).Z;
        near = Math.Min(near, z);
        far = Math.Max(far, z);
      }
    return JawAngle(far > near ? far - near : 0f);
  }

  /// <summary>The transform that holds a vice route's piece where the route's pose puts it.</summary>
  /// <param name="origin">Where the centre of the piece's shape (voxel 8, 8, 8 of its own frame) stands, voxels in the
  /// bench's frame facing north.</param>
  /// <param name="rotation">The piece's turn about X, then Y, then Z, degrees, about that centre.</param>
  /// <param name="correction">A further turn about X, then Y, then Z, degrees, applied after
  /// <paramref name="rotation"/>, for a finished part whose shape stands in another frame than its blank's; null
  /// adds none.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>.</returns>
  public static float[] Held(
    Vec3f origin,
    Vec3f rotation,
    Vec3f? correction,
    float angle
  ) {
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, origin.X / 16f, origin.Y / 16f, origin.Z / 16f);
    Turned(m, rotation);
    if (correction != null)
      Turned(m, correction);
    Mat4f.Translate(m, m, -0.5f, -0.5f, -0.5f);
    return Faced(m, angle);
  }

  private static void Turned(float[] m, Vec3f degrees) {
    Mat4f.RotateX(m, m, degrees.X * GameMath.DEG2RAD);
    Mat4f.RotateY(m, m, degrees.Y * GameMath.DEG2RAD);
    Mat4f.RotateZ(m, m, degrees.Z * GameMath.DEG2RAD);
  }

  /// <summary>The box a piece fills under a transform.</summary>
  /// <param name="min">Lowest corner of the piece's bounds, blocks.</param>
  /// <param name="max">Highest corner of the piece's bounds, blocks.</param>
  /// <param name="pose">The transform, as <see cref="Held"/> or <see cref="Clamp"/> gives it.</param>
  /// <returns>The box around the eight transformed corners, blocks.</returns>
  public static Cuboidf PosedBox(Vec3f min, Vec3f max, float[] pose) {
    var box = new Cuboidf(
      float.MaxValue,
      float.MaxValue,
      float.MaxValue,
      float.MinValue,
      float.MinValue,
      float.MinValue
    );
    for (int i = 0; i < 8; i++) {
      (float x, float y, float z) = Placed(
        new Vec3f(
          (i & 1) == 0 ? min.X : max.X,
          (i & 2) == 0 ? min.Y : max.Y,
          (i & 4) == 0 ? min.Z : max.Z
        ),
        pose
      );
      box.X1 = Math.Min(box.X1, x / 16f);
      box.Y1 = Math.Min(box.Y1, y / 16f);
      box.Z1 = Math.Min(box.Z1, z / 16f);
      box.X2 = Math.Max(box.X2, x / 16f);
      box.Y2 = Math.Max(box.Y2, y / 16f);
      box.Z2 = Math.Max(box.Z2, z / 16f);
    }
    return box;
  }

  private static (float X, float Y, float Z) Placed(Vec3f v, float[] m) =>
    (
      16f * ((m[0] * v.X) + (m[4] * v.Y) + (m[8] * v.Z) + m[12]),
      16f * ((m[1] * v.X) + (m[5] * v.Y) + (m[9] * v.Z) + m[13]),
      16f * ((m[2] * v.X) + (m[6] * v.Y) + (m[10] * v.Z) + m[14])
    );

  private static List<(float X, float Y, float Z)> Cut(
    List<(float X, float Y, float Z)> polygon,
    Axis axis,
    float bound,
    bool keepAbove
  ) {
    var kept = new List<(float X, float Y, float Z)>();
    for (int i = 0; i < polygon.Count; i++) {
      (float X, float Y, float Z) a = polygon[i];
      (float X, float Y, float Z) b = polygon[(i + 1) % polygon.Count];
      float da = keepAbove ? axis(a) - bound : bound - axis(a);
      float db = keepAbove ? axis(b) - bound : bound - axis(b);
      if (da >= 0f)
        kept.Add(a);
      if (da * db < 0f) {
        float t = da / (da - db);
        kept.Add(
          (
            a.X + ((b.X - a.X) * t),
            a.Y + ((b.Y - a.Y) * t),
            a.Z + ((b.Z - a.Z) * t)
          )
        );
      }
    }
    return kept;
  }

  // The posed mesh clipped to the faces' x range, in voxels in the bench frame.
  private static List<List<(float X, float Y, float Z)>> Strip(
    IReadOnlyList<Triangle> mesh,
    float[] pose
  ) {
    var strip = new List<List<(float X, float Y, float Z)>>();
    foreach (Triangle t in mesh) {
      List<(float X, float Y, float Z)> polygon =
      [
        Placed(t.A, pose),
        Placed(t.B, pose),
        Placed(t.C, pose),
      ];
      polygon = Cut(Cut(polygon, AxisX, FaceX0, true), AxisX, FaceX1, false);
      if (polygon.Count >= 3)
        strip.Add(polygon);
    }
    return strip;
  }

  private static float? Solve(List<List<(float X, float Y, float Z)>> strip) {
    float top = strip.Max(p => p.Max(v => v.Y));

    float Back(float height) {
      float back = float.MinValue;
      foreach (List<(float X, float Y, float Z)> p in strip)
        for (int i = 0; i < p.Count; i++) {
          (float X, float Y, float Z) a = p[i];
          (float X, float Y, float Z) b = p[(i + 1) % p.Count];
          if ((a.Y - height) * (b.Y - height) > 0f)
            continue;
          back = Math.Max(
            back,
            a.Y == b.Y
              ? Math.Max(a.Z, b.Z)
              : a.Z + ((b.Z - a.Z) * ((height - a.Y) / (b.Y - a.Y)))
          );
        }
      return back;
    }

    float Reach(float degrees, out bool surface) {
      double s = Math.Sin(degrees * Math.PI / 180.0);
      double c = Math.Cos(degrees * Math.PI / 180.0);
      double rise = FaceTop - LegPivotY;
      float height = (float)Math.Min(top, LegPivotY + (rise * c) + s);
      double along = (height - LegPivotY - s) / c;
      float face = (float)(LegPivotZ + (along * s) - c);
      float back = Back(height);
      surface = back > float.MinValue;
      return face - back;
    }

    float low = 0f;
    float high = ViceMaxAngle;
    for (int i = 0; i < 40; i++) {
      float mid = (low + high) / 2f;
      if (Reach(mid, out _) < 0f)
        low = mid;
      else
        high = mid;
    }
    float angle = (low + high) / 2f;
    Reach(angle, out bool touched);
    return touched ? angle : null;
  }

  /// <summary>The transform that holds a blank between the face vice's jaw faces at true size: its longest side along
  /// the jaws, its thinnest between the jaw faces, the middle one upright standing proud of the jaws, centred
  /// on the jaw faces (x 2.75 voxels) however far it overhangs, and resting on the jaws' foot, then turned with the
  /// block's facing. The hold of a vice route without a pose.</summary>
  /// <param name="min">Lowest corner of the mesh's bounds.</param>
  /// <param name="max">Highest corner of the mesh's bounds.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>.</returns>
  public static float[] Clamp(Vec3f min, Vec3f max, float angle) {
    float thinnest = Math.Min(
      Math.Min(max.X - min.X, max.Y - min.Y),
      max.Z - min.Z
    );
    return Faced(
      Turn(
        min,
        max,
        0,
        1,
        2,
        JawsCentreX,
        JawsFaceZ + (thinnest / 2f),
        JawsFoot,
        false
      ),
      angle
    );
  }

  /// <summary>The transform that lays a piece on the top slab at true size: its longest side along the
  /// bench, its thinnest side up, centred on the slab and resting on the top, overhanging the ends when
  /// longer than the slab, then turned with the block's facing.</summary>
  /// <param name="min">Lowest corner of the mesh's bounds.</param>
  /// <param name="max">Highest corner of the mesh's bounds.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <param name="turnedOver">Whether the piece lies turned over, by a half turn about its long axis: the side that
  /// faces up in its shape lies down. The box <see cref="LaidBox"/> gives is the same.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>.</returns>
  public static float[] Lay(
    Vec3f min,
    Vec3f max,
    float angle,
    bool turnedOver = false
  ) =>
    Orient(
      min,
      max,
      0,
      2,
      1,
      TopCell.X,
      TopCell.Z,
      TopHeight,
      angle,
      turnedOver
    );

  /// <summary>The box a piece laid by <see cref="Lay"/> fills, in blocks.</summary>
  /// <param name="min">Lowest corner of the piece's bounds.</param>
  /// <param name="max">Highest corner of the piece's bounds.</param>
  /// <returns>The box in the principal cell's frame facing north: x along the bench (the top reaches x 0..2),
  /// y from the top's face up by the piece's thinnest side, z across. It runs past the bench's ends and sides
  /// when the piece is longer or wider than the slab.</returns>
  public static Cuboidf LaidBox(Vec3f min, Vec3f max) {
    float[] size = [max.X - min.X, max.Y - min.Y, max.Z - min.Z];
    Array.Sort(size);
    Array.Reverse(size);
    return new Cuboidf(
      TopCell.X - (size[0] / 2f),
      TopHeight,
      TopCell.Z - (size[1] / 2f),
      TopCell.X + (size[0] / 2f),
      TopHeight + size[2],
      TopCell.Z + (size[1] / 2f)
    );
  }

  /// <summary>The cells a box touches, at the offsets of the principal cell's frame facing north.</summary>
  /// <param name="box">A box in blocks in that frame.</param>
  /// <returns>Every cell whose interior the box enters, in x, then y, then z order; none for a box of no volume.</returns>
  public static List<Vec3i> CellsOf(Cuboidf box) {
    var cells = new List<Vec3i>();
    if (box.XSize <= 0f || box.YSize <= 0f || box.ZSize <= 0f)
      return cells;
    for (int x = (int)MathF.Floor(box.X1); x < MathF.Ceiling(box.X2); x++)
      for (int y = (int)MathF.Floor(box.Y1); y < MathF.Ceiling(box.Y2); y++)
        for (int z = (int)MathF.Floor(box.Z1); z < MathF.Ceiling(box.Z2); z++)
          cells.Add(new Vec3i(x, y, z));
    return cells;
  }

  /// <summary>The part of a box inside one cell.</summary>
  /// <param name="box">A box in blocks in the principal cell's frame facing north.</param>
  /// <param name="cell">The cell's offset from the principal in that frame.</param>
  /// <returns>The part in the cell's own 0..1 frame; null when the box does not enter the cell.</returns>
  public static Cuboidf? InCell(Cuboidf box, Vec3i cell) {
    var part = new Cuboidf(
      MathF.Max(box.X1, cell.X) - cell.X,
      MathF.Max(box.Y1, cell.Y) - cell.Y,
      MathF.Max(box.Z1, cell.Z) - cell.Z,
      MathF.Min(box.X2, cell.X + 1f) - cell.X,
      MathF.Min(box.Y2, cell.Y + 1f) - cell.Y,
      MathF.Min(box.Z2, cell.Z + 1f) - cell.Z
    );
    return part.XSize > 0f && part.YSize > 0f && part.ZSize > 0f ? part : null;
  }

  private static float[] Orient(
    Vec3f min,
    Vec3f max,
    int longest,
    int middle,
    int thinnest,
    float x,
    float z,
    float foot,
    float angle,
    bool turnedOver = false
  ) =>
    Faced(
      Turn(min, max, longest, middle, thinnest, x, z, foot, turnedOver),
      angle
    );

  private static float[] Faced(float[] turn, float angle) {
    float[] facing = new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateYDeg(angle)
      .Translate(-0.5f, 0f, -0.5f)
      .Values;
    return Mat4f.Mul(new float[16], facing, turn);
  }

  private static float[] Turn(
    Vec3f min,
    Vec3f max,
    int longest,
    int middle,
    int thinnest,
    float x,
    float z,
    float foot,
    bool turnedOver
  ) {
    float[] size = [max.X - min.X, max.Y - min.Y, max.Z - min.Z];
    float[] centre =
    [
      (min.X + max.X) / 2f,
      (min.Y + max.Y) / 2f,
      (min.Z + max.Z) / 2f,
    ];
    int[] axes = [0, 1, 2];
    Array.Sort(axes, (a, b) => size[b].CompareTo(size[a]));
    int[] to = new int[3];
    to[axes[0]] = longest;
    to[axes[1]] = middle;
    to[axes[2]] = thinnest;

    bool odd = to[0] > to[1] ^ to[1] > to[2] ^ to[0] > to[2];
    float[] turn = new float[16];
    turn[15] = 1f;
    for (int i = 0; i < 3; i++) {
      float sign = i == 2 && odd ? -1f : 1f;
      turn[(i * 4) + to[i]] = turnedOver && to[i] != longest ? -sign : sign;
    }

    float[] target = [x, foot + (size[Array.IndexOf(to, 1)] / 2f), z];
    for (int row = 0; row < 3; row++) {
      float moved = 0f;
      for (int i = 0; i < 3; i++)
        moved += turn[(i * 4) + row] * centre[i];
      turn[12 + row] = target[row] - moved;
    }
    return turn;
  }

  /// <summary>The transform that stands a mesh on the top at a scale, centred over a point, then turned with the
  /// block's facing.</summary>
  /// <param name="min">Lowest corner of the mesh's bounds.</param>
  /// <param name="max">Highest corner of the mesh's bounds.</param>
  /// <param name="x">Centre along the bench, in blocks.</param>
  /// <param name="z">Centre across the bench, in blocks.</param>
  /// <param name="lift">Height of the mesh's foot over the top, in blocks.</param>
  /// <param name="scale">Scale of the mesh.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <param name="turn">A further turn of the mesh about its own vertical axis, in degrees; 0 for none.</param>
  /// <returns>A 4 x 4 matrix for <c>ITerrainMeshPool.AddMeshData</c>.</returns>
  public static float[] Stand(
    Vec3f min,
    Vec3f max,
    float x,
    float z,
    float lift,
    float scale,
    float angle,
    float turn = 0f
  ) =>
    new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateYDeg(angle)
      .Translate(-0.5f, 0f, -0.5f)
      .Translate(x, TopHeight + lift, z)
      .RotateYDeg(turn)
      .Scale(scale, scale, scale)
      .Translate(-(min.X + max.X) / 2f, -min.Y, -(min.Z + max.Z) / 2f)
      .Values;
}
