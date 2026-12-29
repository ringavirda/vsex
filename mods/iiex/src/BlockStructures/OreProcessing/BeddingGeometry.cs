using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Rendering;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.OreProcessing;

/// <summary>How a drawn course is shaped, set by its stock.</summary>
public enum BedForm {
  /// <summary>A flat course whose grain is the texture: crushed ore, flux, burden, flint, kiln charge.</summary>
  Granular = 0,

  /// <summary>Coarse axis-aligned lumps on a 5 vx grid: kiln fuel.</summary>
  Fuel = 1,

  /// <summary>Separate chunks at a yaw in two tiers: ore chunks and lumps, cast scrap.</summary>
  Lumps = 2,

  /// <summary>Small pieces at a yaw on 4 vx tiles: nuggets and metal bits.</summary>
  Bits = 3,

  /// <summary>Long pieces at a yaw in two tiers: pigs and pig chunks.</summary>
  Bars = 4,
}

/// <summary>The bedding floor's boxes per cell: cells <c>cx</c> -1..1 and <c>cz</c> -2..1 around the principal at (0, 0), the
/// open face at +z. Voxels (vx) are 1/16 block from the principal cell's corner; returned boxes are in the cell's own block
/// units. The sizes of the drawn pieces are the forms of <c>surfaces/ore/beddingbed.json</c>.</summary>
public static class BeddingGeometry {
  /// <summary>The first cell column.</summary>
  public const int MinCx = -1;

  /// <summary>The last cell column.</summary>
  public const int MaxCx = 1;

  /// <summary>The first cell row, the back wall's.</summary>
  public const int MinCz = -2;

  /// <summary>The last cell row, at the open face.</summary>
  public const int MaxCz = 1;

  private const int BedMinX = -12;
  private const int BedMaxX = 28;
  private const int BedMinZ = -28;
  private const int BedMaxZ = 32;
  private const int FloorTop = 2;
  private const int WallTop = 16;
  private const double MaxStack = 10;
  internal const double ItemsPerVoxel = 112.5;

  /// <summary>The most courses drawn; the counts beyond it are folded into the last one for drawing
  /// only.</summary>
  public const int MaxDrawnLayers = 12;

  /// <summary>One cuboid of a drawn course inside one cell, in vx from the principal cell's corner.</summary>
  /// <param name="Layer">The drawn course, 0 at the bottom.</param>
  /// <param name="Cx">The cell column.</param>
  /// <param name="Cz">The cell row.</param>
  /// <param name="Top">Whether the top face shows: the piece is the last of its step, or a lump tile.</param>
  /// <param name="Face">Whether the cut or open face shows: the piece reaches the bed's face.</param>
  /// <param name="Flank">Whether the piece also shows its other sides, as a lump of the top does.</param>
  /// <param name="RotateY">The yaw in degrees about the middle of the piece's bottom face; 0 for none.</param>
  /// <param name="UvOrigin">The texel in the texture the piece's faces start from, in 0..11 on each axis; null
  /// when the faces take the cell's own texels.</param>
  /// <param name="Ends">Whether the east and west faces show on a piece that is not a flank: a fuel
  /// face segment.</param>
  /// <param name="Lodged">Whether the piece is lodged in a course's riser rather than lying on the top.</param>
  public readonly record struct BedPiece(
    int Layer,
    int Cx,
    int Cz,
    double X0,
    double X1,
    double Y0,
    double Y1,
    double Z0,
    double Z1,
    bool Top,
    bool Face,
    bool Flank,
    float RotateY = 0,
    (float U, float V)? UvOrigin = null,
    bool Ends = false,
    bool Lodged = false
  ) {
    /// <summary>The faces drawn: the top, the south face, and the north, east and west faces of a flank; a
    /// segment's east and west.</summary>
    public int FaceCount =>
      (Top ? 1 : 0)
      + (Face || Flank ? 1 : 0)
      + (
        Flank ? 3
        : Ends ? 2
        : 0
      );
  }

  private readonly record struct Region(
    int X0,
    int X1,
    int Y0,
    int Y1,
    int Z0,
    int Z1
  );

  private static readonly Region Floor = new(-16, 32, 0, FloorTop, -32, 32);

  private static readonly Region[] Walls =
  [
    new(-16, 32, FloorTop, WallTop, -32, -28),
    new(-16, -12, FloorTop, WallTop, -28, 32),
    new(28, 32, FloorTop, WallTop, -28, 32),
  ];

  /// <summary>The paved floor in a cell; null outside the footprint.</summary>
  public static Cuboidf? FloorBox(int cx, int cz) => Clip(Floor, cx, cz);

  /// <summary>The wall boxes in a cell: the back wall on the back row, a side wall on each outer column.</summary>
  public static IReadOnlyList<Cuboidf> WallBoxes(int cx, int cz) =>
    Walls.Select(w => Clip(w, cx, cz)).OfType<Cuboidf>().ToList();

  /// <summary>
  /// The cell's share of the bed's selection, x -12..28 and z -28..32 up to the wall top, so a thin
  /// bed is still struck; null where the cell holds none of it.
  /// </summary>
  public static Cuboidf? BedSelectionBox(int cx, int cz) =>
    Clip(
      new Region(BedMinX, BedMaxX, FloorTop, WallTop, BedMinZ, BedMaxZ),
      cx,
      cz
    );

  /// <summary>
  /// Each layer's thickness in vx, bottom first: <c>count / 112.5</c>, the stack scaled down to 10 vx
  /// when it is over. A thin layer is thinner than 1 vx, so the stack's height follows the items laid.
  /// </summary>
  public static IReadOnlyList<double> LayerThickness(
    IReadOnlyList<BedLayer> layers
  ) {
    double[] raw = layers.Select(l => l.Count / ItemsPerVoxel).ToArray();
    double sum = raw.Sum();
    double scale = sum > MaxStack ? MaxStack / sum : 1;
    return raw.Select(t => t * scale).ToArray();
  }

  /// <summary>The bed's height above the floor in vx, 0 when nothing is laid.</summary>
  public static double BedHeight(IReadOnlyList<BedLayer> layers) =>
    LayerThickness(layers).Sum();

  /// <summary>The cut face's run in vx per vx of rise: a loose pile's angle, about 37 degrees.</summary>
  public const double SlopeRun = 4.0 / 3;

  /// <summary>The most the top course's surface rises above its course line, in vx; it falls at most half of it.</summary>
  /// <exception cref="SurfaceException">The bed's surface file is missing or is not a surface file.</exception>
  public static double LumpRange => Form("granular").Number("range");

  private const double Eps = 1e-9;

  /// <summary>The z in vx of the slope's toe on a laid bed, 1 vx inside the floor's open front edge.</summary>
  public const double FrontToeZ = BedMaxZ - 1;

  /// <summary>
  /// The z in vx where the bed's slope line meets the floor: <see cref="FrontToeZ"/> before the cut,
  /// then drawn back so the profile left holds <c>Left / BurdenAtCut</c> of the laid bed's profile.
  /// </summary>
  public static double ToeZ(BeddingBed bed) {
    double height = DrawnHeight(bed);
    if (!bed.IsCut)
      return FrontToeZ;

    double laid = FrontToeZ - BedMinZ;
    double target =
      (double)bed.Left
      / Math.Max(1, bed.BurdenAtCut)
      * ProfileArea(laid, height);
    double lo = 0;
    double hi = laid;
    for (int i = 0; i < 48; i++) {
      double mid = (lo + hi) / 2;
      if (ProfileArea(mid, height) < target)
        lo = mid;
      else
        hi = mid;
    }
    return BedMinZ + hi;
  }

  /// <summary>
  /// The z of the face of row <paramref name="row"/> (1 vx of height, 0 at the floor) of a slope with
  /// the given toe, at the row's middle; at or below
  /// <see cref="BedMinZ"/> the row is not part of the bed.
  /// </summary>
  private static double RowFace(double toe, int row, double height) {
    double mid = row >= height ? height : (row + Math.Min(row + 1, height)) / 2;
    return toe - mid * SlopeRun;
  }

  private static double ProfileArea(double a, double height) {
    double end = Math.Clamp(a / SlopeRun, 0, height);
    return a * end - SlopeRun * end * end / 2;
  }

  private static BedLayer[] Drawn(BeddingBed bed) {
    BedLayer[] drawn = [.. bed.Layers.Take(MaxDrawnLayers)];
    if (bed.Layers.Count > MaxDrawnLayers)
      drawn[^1] = drawn[^1] with {
        Count = bed.Layers.Skip(MaxDrawnLayers - 1).Sum(l => l.Count),
      };
    return drawn;
  }

  private static double DrawnHeight(BeddingBed bed) => BedHeight(Drawn(bed));

  /// <summary>
  /// The collision boxes over the bed in a cell, empty when the bed is empty or holds none of the
  /// cell: the laid slope or the cut face as steps, each a 2 vx band at its own level, its top the
  /// bed's height there rounded up to 2 vx and its front the face of its lowest row.
  /// </summary>
  public static IReadOnlyList<Cuboidf> BedCollisionBoxes(
    BeddingBed bed,
    int cx,
    int cz
  ) {
    double height = DrawnHeight(bed);
    if (height <= 0)
      return [];

    double toe = ToeZ(bed);
    int steps = (int)Math.Ceiling(height / 2 - Eps);
    var boxes = new List<Cuboidf>();
    int x0 = Math.Max(BedMinX, 16 * cx);
    int x1 = Math.Min(BedMaxX, 16 * cx + 16);
    double z0 = Math.Max(BedMinZ, 16 * cz);
    for (int g = 0; g < steps; g++) {
      double face = FirstRowFace(toe, 2 * g, height);
      double z1 = Math.Min(face, 16 * cz + 16);
      if (g > 0 && face <= BedMinZ)
        break;
      if (x1 <= x0 || z1 <= z0)
        continue;

      boxes.Add(
        new Cuboidf(
          (x0 - 16 * cx) / 16f,
          (FloorTop + 2 * g) / 16f,
          (float)(z0 - 16 * cz) / 16f,
          (x1 - 16 * cx) / 16f,
          (FloorTop + 2 * g + 2) / 16f,
          (float)(z1 - 16 * cz) / 16f
        )
      );
    }
    return boxes;
  }

  private static double FirstRowFace(double toe, int row, double height) {
    double face = RowFace(toe, row, height);
    return row == 0 ? Math.Max(face, BedMinZ + 1) : face;
  }

  private static readonly AssetLocation SurfaceFile = new(
    "iiex:surfaces/ore/beddingbed.json"
  );

  /// <summary>The surfaces a bedding floor of <paramref name="shape"/> reads.</summary>
  internal static SurfaceUse Use(AssetLocation shape) =>
    new(
      shape,
      new SurfaceContext(
        [],
        [],
        Forms: new Dictionary<string, SurfaceFormFields> {
          ["lumps"] = new([.. ScaleFields, "tier"], []),
          ["bits"] = new(ScaleFields, ["prefixes"]),
          ["bars"] = new(
            [
              "tile",
              "length",
              "maxLength",
              "section",
              "count",
              "tier",
              "yaw",
              "lodgedYaw",
            ],
            ["codes"]
          ),
          ["fuel"] = new(["pitch", "size", "rise", "recess"], []),
          ["granular"] = new(["tile", "range"], []),
        }
      ),
      SurfaceFile
    );

  private static readonly string[] ScaleFields =
  [
    "tile",
    "w",
    "d",
    "h",
    "count",
    "lodgedW",
    "lodgedD",
    "lodgedH",
    "yaw",
    "lodgedYaw",
  ];

  private static SurfaceForm Form(string name) =>
    ShapeSurfaces.For(SurfaceFile, SurfaceFile).Form(name);

  private sealed record PieceScale(
    int Tile,
    IReadOnlyList<double> W,
    IReadOnlyList<double> D,
    IReadOnlyList<double> H,
    IReadOnlyList<double> Count,
    IReadOnlyList<double>? Tier,
    IReadOnlyList<double> LodgedW,
    double LodgedD,
    double LodgedH,
    IReadOnlyList<double> Yaw,
    IReadOnlyList<double> LodgedYaw
  );

  private static PieceScale ScaleFrom(string name) {
    SurfaceForm form = Form(name);
    return new PieceScale(
      (int)form.Number("tile"),
      form.Numbers["w"],
      form.Numbers["d"],
      form.Numbers["h"],
      form.Numbers["count"],
      form.Numbers.GetValueOrDefault("tier"),
      form.Numbers["lodgedW"],
      form.Number("lodgedD"),
      form.Number("lodgedH"),
      form.Numbers["yaw"],
      form.Numbers["lodgedYaw"]
    );
  }

  // The length of the item's shape in vx to the nearest half vx and at most maxLength.
  private static PieceScale BarScaleOf(string code) {
    SurfaceForm form = Form("bars");
    double shape = form.Numbers["length"][
      form.Words["codes"].ToList().IndexOf(code)
    ];
    double length = Math.Min(
      Math.Round(shape * 2) / 2,
      form.Number("maxLength")
    );
    double section = form.Number("section");
    return new PieceScale(
      (int)form.Number("tile"),
      [length],
      [section],
      [section],
      form.Numbers["count"],
      form.Numbers["tier"],
      [length],
      section,
      section,
      form.Numbers["yaw"],
      form.Numbers["lodgedYaw"]
    );
  }

  /// <summary>The form a layer is drawn in: kiln fuel as lumps of fuel; nuggets, metal bits and
  /// cuttings as bits; pigs and pig chunks as bars; every other lump bed stock as chunks; the rest granular.</summary>
  public static BedForm FormOf(BedLayer layer) {
    if (layer.Role == BedRole.KilnFuel)
      return BedForm.Fuel;
    if (layer.Role != BedRole.Lump)
      return BedForm.Granular;
    if (Form("bars").Words["codes"].Contains(layer.Code))
      return BedForm.Bars;
    string path = layer.Code[(layer.Code.IndexOf(':') + 1)..];
    bool bits = Form("bits")
      .Words["prefixes"]
      .Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal));
    return bits ? BedForm.Bits : BedForm.Lumps;
  }

  private static PieceScale? ScaleOf(BedLayer layer, BedForm form) =>
    form switch {
      BedForm.Lumps => ScaleFrom("lumps"),
      BedForm.Bits => ScaleFrom("bits"),
      BedForm.Bars => BarScaleOf(layer.Code),
      _ => null,
    };

  /// <summary>
  /// The bed as the mesh draws it, one piece per cell a course covers: courses as 1 vx bands along the cut
  /// face, the top course's last vx in its <see cref="BedForm"/>'s surface. Empty when nothing is laid.
  /// Layers past <see cref="MaxDrawnLayers"/> fold into the last, which takes its form.
  /// </summary>
  /// <param name="bed">The bed.</param>
  /// <param name="seed">Seeds every choice with the drawn layer's index and the tile or grid cell, so a layer
  /// keeps its pieces' place and yaw while it thickens; the same seed gives the same bed.</param>
  public static IReadOnlyList<BedPiece> Pieces(BeddingBed bed, int seed) {
    BedLayer[] drawn = Drawn(bed);
    if (drawn.Length == 0)
      return [];

    IReadOnlyList<double> thickness = LayerThickness(drawn);
    double height = thickness.Sum();
    double toe = ToeZ(bed);
    int top = drawn.Length - 1;
    BedForm[] forms = [.. drawn.Select(FormOf)];
    var starts = new double[drawn.Length];
    for (int i = 1; i < drawn.Length; i++)
      starts[i] = starts[i - 1] + thickness[i - 1];

    double lumpBase = Math.Max(starts[top], height - LumpRange);
    var pieces = new List<BedPiece>();
    int bodyRows = (int)Math.Ceiling(lumpBase - Eps);
    int lastRow = Math.Max(bodyRows, 1) - 1;
    for (int row = 0; row < Math.Max(bodyRows, 1); row++) {
      double face = FirstRowFace(toe, row, height);
      if (face <= BedMinZ)
        break;
      for (int layer = 0; layer < drawn.Length; layer++) {
        double ya = Math.Max(starts[layer], row);
        double yb = Math.Min(
          layer == top ? lumpBase : starts[layer] + thickness[layer],
          row + 1
        );
        if (yb - ya <= Eps)
          continue;
        bool stepTop =
          yb >= row + 1 - Eps
          || (forms[top] != BedForm.Granular && layer == top && row == lastRow);
        AddCells(
          pieces,
          layer,
          FloorTop + ya,
          FloorTop + yb,
          face,
          stepTop,
          forms[layer] == BedForm.Fuel ? (seed, row) : null
        );
        if (
          ScaleOf(drawn[layer], forms[layer]) is { } scale
          && row < bodyRows - 1
          && yb >= row + 1 - Eps
        )
          AddLodged(pieces, seed, layer, row, face, scale);
      }
    }

    double crest = FirstRowFace(toe, (int)Math.Floor(lumpBase), height);
    switch (forms[top]) {
      case BedForm.Granular:
        AddGranularTop(pieces, seed, top, lumpBase, height, toe);
        break;
      case BedForm.Fuel:
        AddFuelTop(pieces, seed, top, lumpBase, height, crest);
        break;
      default:
        AddPieceTop(
          pieces,
          seed,
          top,
          lumpBase,
          crest,
          ScaleOf(drawn[top], forms[top])!
        );
        break;
    }
    return pieces;
  }

  /// <summary>The seeded hash of a form's choices, 0 to 2^31 - 1: the block seed, the drawn layer, the tile or
  /// grid cell and a salt per choice.</summary>
  internal static int Hash(params int[] key) {
    unchecked {
      uint h = 0x2545F491;
      foreach (int x in key) {
        h = (h ^ (uint)x) * 0x5BD1E995;
        h ^= h >> 13;
      }
      h *= 0x5BD1E995;
      h ^= h >> 15;
      return (int)(h & 0x7FFFFFFF);
    }
  }

  private static double Pick(IReadOnlyList<double> options, params int[] key) =>
    options[Hash(key) % options.Count];

  /// <summary>The z in vx behind which a top piece stands: the face of the row at the top course's base line.</summary>
  internal static double CrestZ(BeddingBed bed) {
    BedLayer[] drawn = Drawn(bed);
    IReadOnlyList<double> thickness = LayerThickness(drawn);
    double height = thickness.Sum();
    double start = height - thickness[^1];
    double lumpBase = Math.Max(start, height - LumpRange);
    return FirstRowFace(ToeZ(bed), (int)Math.Floor(lumpBase), height);
  }

  private static void AddGranularTop(
    List<BedPiece> pieces,
    int seed,
    int top,
    double lumpBase,
    double height,
    double toe
  ) {
    SurfaceForm form = Form("granular");
    int tile = (int)form.Number("tile");
    double range = form.Number("range");
    for (
      int tx = (int)Math.Floor(BedMinX / (double)tile);
      tx * tile < BedMaxX;
      tx++
    )
      for (
        int tz = (int)Math.Floor(BedMinZ / (double)tile);
        tz * tile < BedMaxZ;
        tz++
      ) {
        int x0 = Math.Max(BedMinX, tile * tx);
        int x1 = Math.Min(BedMaxX, tile * tx + tile);
        int z0 = Math.Max(BedMinZ, tile * tz);
        int z1 = Math.Min(BedMaxZ, tile * tz + tile);
        if (x1 <= x0 || z1 <= z0)
          continue;

        double tileTop = Math.Max(
          lumpBase + 0.5,
          height + LumpOffset(seed, tx, tz, range)
        );
        int cx = (int)Math.Floor(x0 / 16.0);
        int cz = (int)Math.Floor(z0 / 16.0);
        for (int row = (int)Math.Floor(lumpBase); row < tileTop; row++) {
          double face = FirstRowFace(toe, row, height);
          double ya = Math.Max(lumpBase, row);
          double yb = Math.Min(tileTop, row + 1);
          double zEnd = Math.Min(z1, face);
          if (face <= BedMinZ || yb - ya <= Eps || zEnd <= z0)
            continue;
          pieces.Add(
            new BedPiece(
              top,
              cx,
              cz,
              x0,
              x1,
              FloorTop + ya,
              FloorTop + yb,
              z0,
              zEnd,
              true,
              zEnd == face,
              true
            )
          );
        }
      }
  }

  private static void AddFuelTop(
    List<BedPiece> pieces,
    int seed,
    int top,
    double lumpBase,
    double height,
    double crest
  ) {
    SurfaceForm form = Form("fuel");
    int pitch = (int)form.Number("pitch");
    IReadOnlyList<double> sizes = form.Numbers["size"];
    IReadOnlyList<double> rise = form.Numbers["rise"];
    for (int i = 0; i < (BedMaxX - BedMinX) / pitch; i++)
      for (int k = 0; k < (BedMaxZ - BedMinZ) / pitch; k++) {
        int sx = (int)Pick(sizes, seed, top, i, k, 2);
        int sz = (int)Pick(sizes, seed, top, i, k, 3);
        int x0 =
          BedMinX + pitch * i + Hash(seed, top, i, k, 4) % (pitch - sx + 1);
        int z0 =
          BedMinZ + pitch * k + Hash(seed, top, i, k, 5) % (pitch - sz + 1);
        double z1 = Math.Min(z0 + sz, crest);
        if (z1 - z0 < 1)
          continue;

        double lumpTop = Math.Max(
          lumpBase + 1,
          height + Pick(rise, seed, top, i, k, 6)
        );
        pieces.Add(
          new BedPiece(
            top,
            (int)Math.Floor(x0 / 16.0),
            (int)Math.Floor(z0 / 16.0),
            x0,
            x0 + sx,
            FloorTop + lumpBase,
            FloorTop + lumpTop,
            z0,
            z1,
            true,
            true,
            true
          )
        );
      }
  }

  private static (double Ex, double Ez) HalfExtents(
    double w,
    double d,
    float yaw
  ) {
    double a = yaw * Math.PI / 180;
    double c = Math.Abs(Math.Cos(a));
    double s = Math.Abs(Math.Sin(a));
    return ((w * c + d * s) / 2, (w * s + d * c) / 2);
  }

  private static (float U, float V) UvOriginOf(
    int saltU,
    int saltV,
    params int[] key
  ) => (Hash([.. key, saltU]) % 11, Hash([.. key, saltV]) % 11);

  private static void AddPieceTop(
    List<BedPiece> pieces,
    int seed,
    int top,
    double lumpBase,
    double crest,
    PieceScale scale
  ) {
    int t = scale.Tile;
    for (
      int tx = (int)Math.Floor(BedMinX / (double)t);
      tx < (int)Math.Ceiling(BedMaxX / (double)t);
      tx++
    )
      for (
        int tz = (int)Math.Floor(BedMinZ / (double)t);
        tz < (int)Math.Ceiling(BedMaxZ / (double)t);
        tz++
      ) {
        double x0 = Math.Max(BedMinX, t * tx);
        double x1 = Math.Min(BedMaxX, t * tx + t);
        double z0 = Math.Max(BedMinZ, t * tz);
        double z1 = Math.Min(BedMaxZ, t * tz + t);
        var placed = new Dictionary<int, (double X, double Z)?>();
        foreach (
          var (p, region, b, h, on) in PieceSlots(
            scale,
            seed,
            top,
            tx,
            tz,
            x0,
            x1,
            z0,
            z1,
            lumpBase
          )
        ) {
          double w = Pick(scale.W, seed, top, tx, tz, p, 8);
          double d = Pick(scale.D, seed, top, tx, tz, p, 9);
          float yaw = (float)Pick(scale.Yaw, seed, top, tx, tz, p, 11);
          var (ex, ez) = HalfExtents(w, d, yaw);
          if (on is { } below && placed.GetValueOrDefault(below) is null)
            continue;

          double cx;
          double cz;
          if (on is null) {
            double jx = (Hash(seed, top, tx, tz, p, 12) % 9 - 4) / 4.0;
            double jz = (Hash(seed, top, tx, tz, p, 13) % 9 - 4) / 4.0;
            cx =
              (region.Item1 + region.Item2) / 2
              + jx * Math.Max(0, (region.Item2 - region.Item1) / 2 - ex - 0.25);
            cz =
              (region.Item3 + region.Item4) / 2
              + jz * Math.Max(0, (region.Item4 - region.Item3) / 2 - ez - 0.25);
          } else {
            var at = placed[on.Value]!.Value;
            cx = at.X + (Hash(seed, top, tx, tz, 14) % 3 - 1);
            cz = at.Z + (Hash(seed, top, tx, tz, 15) % 3 - 1);
          }
          cx = Math.Min(Math.Max(cx, x0 + ex + 0.25), x1 - ex - 0.25);
          cz = Math.Min(Math.Max(cz, z0 + ez + 0.25), z1 - ez - 0.25);
          if (
            (x1 - x0) / 2 < ex + 0.25
            || (z1 - z0) / 2 < ez + 0.25
            || cz + ez > crest - 0.25
          ) {
            placed[p] = null;
            continue;
          }
          placed[p] = (cx, cz);
          pieces.Add(
            new BedPiece(
              top,
              (int)Math.Floor(x0 / 16),
              (int)Math.Floor(z0 / 16),
              cx - w / 2,
              cx + w / 2,
              FloorTop + b,
              FloorTop + b + h,
              cz - d / 2,
              cz + d / 2,
              true,
              true,
              true,
              yaw,
              UvOriginOf(16, 17, seed, top, tx, tz, p)
            )
          );
        }
      }
  }

  // A tile's pieces as index, region, base, height and the index rested on: tiered, one per half and in a tile
  // of two a third across one; otherwise none, one or two, the second on the first.
  private static List<(
    int P,
    (double, double, double, double) Region,
    double Base,
    double H,
    int? On
  )> PieceSlots(
    PieceScale scale,
    int seed,
    int top,
    int tx,
    int tz,
    double x0,
    double x1,
    double z0,
    double z1,
    double b
  ) {
    var slots =
      new List<(int, (double, double, double, double), double, double, int?)>();
    if (scale.Tier is { } tier) {
      double mx = (x0 + x1) / 2;
      double mz = (z0 + z1) / 2;
      bool alongX = Hash(seed, top, tx, tz, 30) % 2 != 0;
      slots.Add(
        (0, alongX ? (x0, mx, z0, z1) : (x0, x1, z0, mz), b, tier[0], null)
      );
      slots.Add(
        (1, alongX ? (mx, x1, z0, z1) : (x0, x1, mz, z1), b, tier[1], null)
      );
      if (Hash(seed, top, tx, tz, 31) % 2 == 0)
        slots.Add(
          (
            2,
            (x0, x1, z0, z1),
            b + 1.5,
            tier[2],
            Hash(seed, top, tx, tz, 32) % 2
          )
        );
      return slots;
    }

    int n = (int)Pick(scale.Count, seed, top, tx, tz, 7);
    for (int p = 0; p < n; p++) {
      double h = Pick(scale.H, seed, top, tx, tz, p, 10);
      double firstH = slots.Count > 0 ? slots[0].Item4 : h;
      slots.Add(
        (
          p,
          (x0, x1, z0, z1),
          p == 0 ? b : b + firstH - Math.Min(1, firstH / 2),
          h,
          p == 0 ? null : 0
        )
      );
    }
    return slots;
  }

  // Pieces lodged in a course's riser: per tile, one in two rows, on the tread below and rising past its own tread,
  // its front 0.5 vx past the row's face.
  private static void AddLodged(
    List<BedPiece> pieces,
    int seed,
    int layer,
    int row,
    double face,
    PieceScale scale
  ) {
    int t = scale.Tile;
    for (
      int tx = (int)Math.Floor(BedMinX / (double)t);
      tx < (int)Math.Ceiling(BedMaxX / (double)t);
      tx++
    ) {
      if (Hash(seed, layer, row, tx, 20) % 2 != 0)
        continue;

      double x0 = Math.Max(BedMinX, t * tx);
      double x1 = Math.Min(BedMaxX, t * tx + t);
      double w = Pick(scale.LodgedW, seed, layer, row, tx, 21);
      double d = scale.LodgedD;
      float yaw = (float)Pick(scale.LodgedYaw, seed, layer, row, tx, 22);
      var (ex, ez) = HalfExtents(w, d, yaw);
      if ((x1 - x0) / 2 < ex + 0.25)
        continue;

      double cx =
        (x0 + x1) / 2
        + (Hash(seed, layer, row, tx, 23) % 5 - 2)
          / 2.0
          * ((x1 - x0) / 2 - ex - 0.25);
      double cz = face + 0.5 - ez;
      if (cz - ez <= BedMinZ)
        continue;

      pieces.Add(
        new BedPiece(
          layer,
          (int)Math.Floor(x0 / 16),
          (int)Math.Floor((cz - d / 2) / 16),
          cx - w / 2,
          cx + w / 2,
          FloorTop + row,
          FloorTop + row + scale.LodgedH,
          cz - d / 2,
          cz + d / 2,
          true,
          true,
          true,
          yaw,
          UvOriginOf(24, 25, seed, layer, row, tx),
          Lodged: true
        )
      );
    }
  }

  private static double LumpOffset(int seed, int tx, int tz, double range) {
    unchecked {
      int h = seed * 73856093 ^ tx * 19349663 ^ tz * 83492791;
      h ^= h >>> 13;
      h *= 0x5bd1e995;
      h ^= h >>> 15;
      return ((h & 0x7fffffff) % 5 - 2) * 0.5 * range;
    }
  }

  private static void AddCells(
    List<BedPiece> pieces,
    int layer,
    double y0,
    double y1,
    double face,
    bool top,
    (int Seed, int Row)? fuel
  ) {
    for (int cx = MinCx; cx <= MaxCx; cx++)
      for (int cz = MinCz; cz <= MaxCz; cz++) {
        double x0 = Math.Max(BedMinX, 16 * cx);
        double x1 = Math.Min(BedMaxX, 16 * cx + 16);
        double z0 = Math.Max(BedMinZ, 16 * cz);
        double z1 = Math.Min(face, 16 * cz + 16);
        if (x1 <= x0 || z1 <= z0)
          continue;

        if (fuel is { } f && z1 == face) {
          SurfaceForm form = Form("fuel");
          int pitch = (int)form.Number("pitch");
          for (int gx = BedMinX; gx < x1; gx += pitch) {
            double sx0 = Math.Max(gx, x0);
            double sx1 = Math.Min(gx + pitch, x1);
            if (sx1 <= sx0)
              continue;

            double recess = Pick(
              form.Numbers["recess"],
              f.Seed,
              layer,
              f.Row,
              (gx - BedMinX) / pitch,
              1
            );
            double zEnd = Math.Max(z0, face - recess);
            if (zEnd - z0 > Eps)
              pieces.Add(
                new BedPiece(
                  layer,
                  cx,
                  cz,
                  sx0,
                  sx1,
                  y0,
                  y1,
                  z0,
                  zEnd,
                  top,
                  true,
                  false,
                  Ends: true
                )
              );
          }
          continue;
        }
        pieces.Add(
          new BedPiece(
            layer,
            cx,
            cz,
            x0,
            x1,
            y0,
            y1,
            z0,
            z1,
            top,
            z1 == face,
            false
          )
        );
      }
  }

  private static Cuboidf? Clip(Region r, int cx, int cz) {
    int x0 = Math.Max(r.X0, 16 * cx);
    int x1 = Math.Min(r.X1, 16 * cx + 16);
    int z0 = Math.Max(r.Z0, 16 * cz);
    int z1 = Math.Min(r.Z1, 16 * cz + 16);
    if (x1 <= x0 || z1 <= z0)
      return null;
    return new Cuboidf(
      (x0 - 16 * cx) / 16f,
      r.Y0 / 16f,
      (z0 - 16 * cz) / 16f,
      (x1 - 16 * cx) / 16f,
      r.Y1 / 16f,
      (z1 - 16 * cz) / 16f
    );
  }
}
