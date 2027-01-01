using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using LaidPose = IronIndustryExpanded.Shared.HandLaid;

namespace IronIndustryExpanded.Structures.Furnaces.HollowFire;

/// <summary>What a hollow fire holds, takes in and burns: seven places on the hearth, admission by size,
/// the leaves each place needs past, the leaks at shut leaves, vanilla's forge numbers for coke and blast.
/// Positions are in the principal's voxels (the hollow is x -12..28, z 8..32).</summary>
public static class HollowFireLayout {
  /// <summary>A place a piece lies in, each named for the drawing's <c>Bed/*</c> node; the value indexes an occupancy span.</summary>
  public enum Place {
    /// <summary>A short pile on the west stove, back row.</summary>
    WestBack,

    /// <summary>A short pile on the west stove, front row.</summary>
    WestFront,

    /// <summary>A short pile on the east stove, back row.</summary>
    EastBack,

    /// <summary>A short pile on the east stove, front row.</summary>
    EastFront,

    /// <summary>A long bar along the back row, bridging the fire.</summary>
    LongBack,

    /// <summary>A long bar along the front row, bridging the fire.</summary>
    LongFront,

    /// <summary>A plate flat across both rows, bridging the fire.</summary>
    Plate,
  }

  /// <summary>The kind of place a piece lies in, by its size.</summary>
  public enum Kind {
    /// <summary>A short pile on a stove.</summary>
    Short,

    /// <summary>A long bar along a row.</summary>
    Long,

    /// <summary>A plate across both rows.</summary>
    Plate,
  }

  /// <summary>The door leaves a piece must pass.</summary>
  [Flags]
  public enum Leaves {
    /// <summary>No leaf.</summary>
    None = 0,

    /// <summary>The west leaf.</summary>
    West = 1,

    /// <summary>The east leaf.</summary>
    East = 2,

    /// <summary>Both leaves.</summary>
    Both = West | East,
  }

  /// <summary>Why a held item is not laid in the hollow.</summary>
  public enum Refusal {
    /// <summary>The item is laid.</summary>
    None,

    /// <summary>No seat of the piece's kind has a floor clear of the pieces already laid.</summary>
    Full,

    /// <summary>The item is not one the fire heats.</summary>
    NotStock,

    /// <summary>The item is a cast or pig iron ingot, which cannot be forged.</summary>
    NotSmithable,

    /// <summary>The piece is longer than the hollow.</summary>
    TooLong,

    /// <summary>The piece is wider than the plate place.</summary>
    TooWide,

    /// <summary>The piece is thicker than a place.</summary>
    TooThick,

    /// <summary>The heap already holds <see cref="CokeCapacity"/>.</summary>
    CokeFull,

    /// <summary>The fire has no fuel to light.</summary>
    NoCoke,

    /// <summary>The heap holds a fuel of another kind; the fire burns one kind at a time.</summary>
    WrongFuel,

    /// <summary>A leaf the piece must pass is shut.</summary>
    DoorShut,

    /// <summary>The west leaf, which the piece passes, is shut.</summary>
    WestLeafShut,

    /// <summary>The east leaf, which the piece passes, is shut.</summary>
    EastLeafShut,

    /// <summary>Both leaves, which the piece passes, are shut.</summary>
    BothLeavesShut,

    /// <summary>The stack lying on the place is not equal to the piece.</summary>
    MixedPile,

    /// <summary>The fire is not yet built through its last construction stage.</summary>
    Unbuilt,

    /// <summary>A refit is begun and not finished.</summary>
    Refitting,
  }

  /// <summary>The box a heated item takes in a place, in voxels.</summary>
  /// <param name="Length">The longer side along the floor.</param>
  /// <param name="Width">The shorter side along the floor.</param>
  /// <param name="Thickness">The height.</param>
  /// <param name="Alone">Whether the item lies alone in its place however small it is.</param>
  /// <param name="Lump">Whether the item lies in one layer only, its rows and columns sharing out the floor left
  /// free between and around them evenly.</param>
  public readonly record struct Heated(
    float Length,
    float Width,
    float Thickness,
    bool Alone = false,
    bool Lump = false
  );

  /// <summary>How an item is packed in a place.</summary>
  /// <param name="Cols">Pieces along the place's length.</param>
  /// <param name="Rows">Pieces across the place.</param>
  /// <param name="Layers">Layers up.</param>
  /// <param name="Turned">Whether the pieces of the bottom layer lie with their length across the place.</param>
  /// <param name="Crossed">Whether each layer lies turned a quarter from the one below it.</param>
  /// <param name="Piles">Crossed piles side by side along the place, each filled before the next; 1 for any other packing.</param>
  public readonly record struct Grid(
    int Cols,
    int Rows,
    int Layers,
    bool Turned,
    bool Crossed = false,
    int Piles = 1
  ) {
    /// <summary>Pieces in one layer.</summary>
    public int PerLayer => Cols * Rows;

    /// <summary>Pieces in one pile, or in the whole grid when it is not piled.</summary>
    public int PileSize => PerLayer * Layers;

    /// <summary>Pieces the place takes.</summary>
    public int Capacity => PileSize * Piles;
  }

  /// <summary>Where the piece laid <c>index</c>th in a place sits.</summary>
  /// <param name="Layer">The layer it lies in, 0 the bottom one.</param>
  /// <param name="Rise">The height of the layers under it, in voxels.</param>
  /// <param name="X">Offset along the hollow from the place's anchor, in voxels.</param>
  /// <param name="Z">Offset across the hollow from the place's anchor, in voxels.</param>
  /// <param name="Turned">Whether it lies with its length across the place.</param>
  /// <param name="Yaw">Degrees it is turned about its own centre off its line, 0 for a piece laid square.</param>
  public readonly record struct Seat(
    int Layer,
    float Rise,
    float X,
    float Z,
    bool Turned,
    float Yaw = 0f
  );

  /// <summary>The floor one laid piece covers, seen from above, in the principal's voxels.</summary>
  /// <param name="Place">The place it lies in.</param>
  /// <param name="MinX">Its west end.</param>
  /// <param name="MaxX">Its east end.</param>
  /// <param name="MinZ">Its back edge.</param>
  /// <param name="MaxZ">Its front edge.</param>
  public readonly record struct Floor(
    Place Place,
    float MinX,
    float MaxX,
    float MinZ,
    float MaxZ
  ) {
    /// <summary>Whether the two cover floor in common; edges that only touch do not.</summary>
    public bool Overlaps(Floor other) =>
      MinX < other.MaxX - Tolerance
      && other.MinX < MaxX - Tolerance
      && MinZ < other.MaxZ - Tolerance
      && other.MinZ < MaxZ - Tolerance;

    /// <summary>The distance from a point to the covered floor, in voxels; 0 over it.</summary>
    public float DistanceTo(float x, float z) {
      float dx = MathF.Max(0f, MathF.Max(MinX - x, x - MaxX));
      float dz = MathF.Max(0f, MathF.Max(MinZ - z, z - MaxZ));
      return MathF.Sqrt(dx * dx + dz * dz);
    }
  }

  /// <summary>Smoke and flame tongues one leak anchor shows in one emission.</summary>
  /// <param name="Smoke">Smoke quads.</param>
  /// <param name="Tongues">Flame tongues.</param>
  public readonly record struct Leak(int Smoke, int Tongues);

  /// <summary>Places on the hearth.</summary>
  public const int Places = 7;

  /// <summary>Widest a short or long place takes, in voxels.</summary>
  public const float RowWidth = 8f;

  /// <summary>Longest a short place takes, in voxels.</summary>
  public const float ShortLength = 14f;

  /// <summary>The x, in voxels, under which a hit is over the west stove.</summary>
  public const float WestStoveEndX = 8f;

  /// <summary>The z, in voxels, under which a hit is over the back row.</summary>
  public const float BackRowEndZ = 19.25f;

  /// <summary>The hollow's extent along x, in voxels.</summary>
  public const float HollowMinX = -12f,
    HollowMaxX = 28f;

  /// <summary>The hollow's extent up, in voxels.</summary>
  public const float HollowMinY = 20f,
    HollowMaxY = 27f;

  /// <summary>The hollow's extent front to back, in voxels.</summary>
  public const float HollowMinZ = 8f,
    HollowMaxZ = 32f;

  /// <summary>The fire's trough along x, in voxels, under both rows.</summary>
  public const float FireMinX = 3f,
    FireMaxX = 13f;

  /// <summary>The west stove floor along x, in voxels, from the hollow's end to the fire (hollow-fire.md, "two stoves").</summary>
  public const float WestStoveMinX = HollowMinX,
    WestStoveMaxX = FireMinX;

  /// <summary>The east stove floor along x, in voxels, from the fire to the hollow's end (hollow-fire.md, "two stoves").</summary>
  public const float EastStoveMinX = FireMaxX,
    EastStoveMaxX = HollowMaxX;

  /// <summary>The height of the stoves' tops, the rests the stock lies on, in voxels (hollow-fire.md, "two stoves").</summary>
  public const float RestY = 20f;

  /// <summary>The cell, from the principal and before the structure's turn, where a vanilla bellows must stand to blow the fire.</summary>
  public static readonly (int X, int Y, int Z) BellowsSeat = (2, 0, 1);

  /// <summary>Game-clock milliseconds between emissions of the leaks while the fire is lit.</summary>
  public const int LeakIntervalMs = 150;

  private const float Tolerance = 1e-3f;

  /// <summary>Coke the bed holds.</summary>
  public const int CokeCapacity = 8;

  /// <summary>Coke burned a game hour unblown, vanilla's forge rate (<c>BlockEntityForge.BurnRate</c>).</summary>
  public const float CokePerHour = 0.5f;

  /// <summary>The fire's temperature unblown before coke's gain, vanilla's forge cap base (<c>BlockEntityForge.MaxTemperature</c>), in C.</summary>
  public const float BaseTempC = 700f;

  /// <summary>Coke's <c>inForge.tempGainDeg</c>, in C.</summary>
  public const float CokeGainC = 100f;

  /// <summary>Coke's burn temperature, in C: the fuel the fire's heat and burn rate are counted against.</summary>
  public const float CokeBurnTempC = 1340f;

  /// <summary>Coke's burn duration, in seconds a unit: the fuel the burn rate is counted against.</summary>
  public const float CokeBurnS = 40f;

  /// <summary>A damped fire's temperature on coke, C.</summary>
  public const float DampedTempC = 600f;

  /// <summary>The share of its unblown rate a damped fire burns.</summary>
  public const float DampedBurnShare = 1f / 3f;

  /// <summary>The item code the heap holds when no other kind is recorded, which is what saved worlds from before the
  /// heap took other fuels hold.</summary>
  public const string CokeCode = "game:coke";

  /// <summary>The most blast <c>x</c> a fire takes, vanilla's extra-oxygen unit (<c>BlockEntityForge.MaxExtraHeatRate</c>).</summary>
  public const float MaxBlast = 1150f / 700f - 1f;

  /// <summary>The share of the blast that reaches the coke with the cleaning opening clear.</summary>
  public const float OpenBlastShare = 0.5f;

  /// <summary>Blast one bellows stroke adds, as at vanilla's forge.</summary>
  public const float StrokeBlast = 0.2f;

  /// <summary>Per game hour, the share of a stroke's blast that is gone: nothing is left after 0.1 hour.</summary>
  public const float StrokeDecayPerHour = 30f;

  /// <summary>A point in world blocks, measured from the principal cell's corner, in the principal's own voxels: turned
  /// back about the cell's centre by <paramref name="angle"/>.</summary>
  /// <param name="dx">Offset along world x, in blocks.</param>
  /// <param name="dy">Offset up, in blocks.</param>
  /// <param name="dz">Offset along world z, in blocks.</param>
  /// <param name="angle">The structure's turn, in degrees.</param>
  public static (float X, float Y, float Z) ToPrincipalVoxels(
    double dx,
    double dy,
    double dz,
    int angle
  ) {
    (double x, double z) = ExOrientation.UnrotateXZ(dx - 0.5, dz - 0.5, angle);
    return (
      (float)((x + 0.5) * 16.0),
      (float)(dy * 16.0),
      (float)((z + 0.5) * 16.0)
    );
  }

  /// <summary>Whether a point in principal voxels lies in the hollow, where a click is the mouth's.</summary>
  public static bool InHollow(float x, float y, float z) =>
    x >= HollowMinX
    && x <= HollowMaxX
    && y >= HollowMinY
    && y <= HollowMaxY
    && z >= HollowMinZ
    && z <= HollowMaxZ;

  /// <summary>The kind of place a piece of this size lies in: wider than <see cref="RowWidth"/> the plate place, else
  /// up to <see cref="ShortLength"/> long a short place, else a long place. In voxels.</summary>
  public static Kind KindOf(float length, float width) =>
    width > RowWidth + Tolerance ? Kind.Plate
    : length > ShortLength + Tolerance ? Kind.Long
    : Kind.Short;

  /// <summary>The kind of place <paramref name="piece"/> lies in, as it is.</summary>
  public static Kind KindOf(WorkPiece piece) =>
    KindOf(piece.Length, piece.Width);

  /// <summary>Whether the hollow takes a piece of this size, and which limit it breaks when it does not. In voxels.</summary>
  /// <returns><see cref="Refusal.None"/> when it fits; else the first limit broken, length then width then thickness.
  /// A piece over <see cref="HandlingLimits.HollowThickness"/> thick is taken up to <see cref="HandlingLimits.HollowMouthThickness"/>.</returns>
  public static Refusal Admit(float length, float width, float thickness) {
    if (length > HandlingLimits.HollowLength + Tolerance)
      return Refusal.TooLong;
    if (width > HandlingLimits.HollowWidth + Tolerance)
      return Refusal.TooWide;
    return thickness > HandlingLimits.HollowMouthThickness + Tolerance
      ? Refusal.TooThick
      : Refusal.None;
  }

  /// <summary>Whether the hollow takes <paramref name="heated"/> by size.</summary>
  public static Refusal Admit(Heated heated) =>
    Admit(heated.Length, heated.Width, heated.Thickness);

  /// <summary>Whether the hollow takes <paramref name="piece"/> by size.</summary>
  /// <param name="piece">The stock piece as it is, or null for an item that is not mill stock.</param>
  /// <returns><see cref="Refusal.None"/> when it fits; <see cref="Refusal.NotStock"/> for null.</returns>
  public static Refusal Admit(WorkPiece? piece) =>
    piece == null
      ? Refusal.NotStock
      : Admit(piece.Length, piece.Width, piece.Thickness);

  private const float PlaceHeight = HandlingLimits.HollowThickness;

  private static (float Length, float Width) PlaceSize(Kind kind) =>
    kind switch {
      Kind.Short => (ShortLength, RowWidth),
      Kind.Long => (HandlingLimits.HollowLength, RowWidth),
      _ => (HandlingLimits.HollowLength, HandlingLimits.HollowWidth),
    };

  private static int Fit(float room, float size) =>
    (int)MathF.Floor(room / size + Tolerance);

  // Pieces of this size in a row with a gap between each.
  private static int Spaced(float room, float size, float gap) =>
    (int)MathF.Floor((room + gap) / (size + gap) + Tolerance);

  // The side of the square a crossed pile of this many rows covers.
  private static float PileSpan(Heated heated, int rows) =>
    MathF.Max(heated.Length, (rows - 1) * 2f * heated.Width + heated.Width);

  // The offset along the place, from its anchor, of the centre of a pile.
  private static float PileCentre(Grid grid, Heated heated, int pile) =>
    grid.Piles <= 1
      ? 0f
      : (pile - (grid.Piles - 1) / 2f)
        * (PileSpan(heated, grid.Rows) + heated.Width);

  private static int LayersOf(Heated heated) =>
    Math.Max(Fit(PlaceHeight, heated.Thickness), 2);

  // The layers of a floor of this many pieces: the least, and more while the place would hold fewer than it did packed
  // close and the next layer stays under the mouth's thickness.
  private static int LayersFor(int perLayer, Heated heated, int least) {
    int layers = LayersOf(heated);
    while (
      perLayer * layers < least
      && (layers + 1) * heated.Thickness
        <= HandlingLimits.HollowMouthThickness + Tolerance
    )
      layers++;
    return layers;
  }

  // Pieces a place takes with their ends touching and a width between rows, in the layers a thin piece has: the
  // least a place holds.
  private static Grid Packed(Kind kind, Heated heated) {
    (float length, float width) = PlaceSize(kind);
    var along = new Grid(
      Fit(length, heated.Length),
      Spaced(width, heated.Width, heated.Width),
      1,
      false
    );
    var across = new Grid(
      Spaced(length, heated.Width, heated.Width),
      Fit(width, heated.Length),
      1,
      true
    );
    Grid floor = across.PerLayer > along.PerLayer ? across : along;
    if (floor.PerLayer < 1)
      floor = new Grid(1, 1, 1, false);
    return floor with {
      Layers = Math.Max(1, Fit(PlaceHeight, heated.Thickness)),
    };
  }

  /// <summary>How <paramref name="heated"/> packs in a place of <paramref name="kind"/>. A piece that lies alone or is
  /// over <see cref="HandlingLimits.HollowThickness"/> thick is one piece.</summary>
  /// <remarks>Whole pieces lie a piece's width apart, in the turn that takes more (lengthwise on a tie), in two layers
  /// at least and more, up to <see cref="HandlingLimits.HollowMouthThickness"/>, where the place would hold fewer than
  /// the floor packed close. Pieces no longer than <see cref="RowWidth"/> in a short place lie as piles, each layer
  /// turned a quarter from the one below. Lumps lie as many as fit the floor, in one layer.</remarks>
  public static Grid GridOf(Kind kind, Heated heated) {
    (float length, float width) = PlaceSize(kind);
    if (heated.Lump)
      return new Grid(
        Fit(length, heated.Length),
        Fit(width, heated.Width),
        1,
        false
      );
    if (heated.Alone || heated.Thickness > PlaceHeight + Tolerance)
      return new Grid(1, 1, 1, false);
    float gap = heated.Width;
    int least = Packed(kind, heated).Capacity;
    if (kind == Kind.Short && heated.Length <= width + Tolerance) {
      int rows = Spaced(width, heated.Width, gap);
      var pile = new Grid(1, rows, LayersFor(rows, heated, least), false, true);
      if (pile.Capacity >= least)
        return pile with {
          Piles = Math.Max(1, Spaced(length, PileSpan(heated, rows), gap)),
        };
    }
    var along = new Grid(
      kind == Kind.Long
        ? LongColumns(heated.Length, gap).Length
        : Spaced(length, heated.Length, gap),
      Spaced(width, heated.Width, gap),
      1,
      false
    );
    var across = new Grid(
      Spaced(length, heated.Width, gap),
      Spaced(width, heated.Length, gap),
      1,
      true
    );
    Grid floor = across.PerLayer > along.PerLayer ? across : along;
    if (floor.PerLayer < 1)
      floor = new Grid(1, 1, 1, false);
    return floor with { Layers = LayersFor(floor.PerLayer, heated, least) };
  }

  // Whether a bar of this length with its west end at x (absolute, in voxels) rests on a stove: its middle over one, or
  // its ends on both.
  private static bool Rests(float west, float length) {
    float middle = west + length / 2f;
    return middle <= FireMinX + Tolerance
      || middle >= FireMaxX - Tolerance
      || (
        west <= FireMinX + Tolerance && west + length >= FireMaxX - Tolerance
      );
  }

  // The centres, from the anchor, of the columns of a long place for bars of this length: from the hollow's west end,
  // a gap apart, each sliding east to where it rests on a stove.
  private static float[] LongColumns(float length, float gap) {
    var centres = new List<float>();
    float west = HollowMinX;
    while (west + length <= HollowMaxX + Tolerance) {
      if (!Rests(west, length)) {
        float next = float.MaxValue;
        foreach (
          float start in new[] { FireMaxX - length, FireMaxX - length / 2f }
        )
          if (start > west + Tolerance)
            next = MathF.Min(next, start);
        if (next == float.MaxValue)
          break;
        west = next;
        continue;
      }
      centres.Add(
        west + length / 2f - HollowFireMesh.PlaceAnchors[(int)Place.LongBack].X
      );
      west += length + gap;
    }
    return [.. centres];
  }

  /// <summary>Where the piece in seat <paramref name="index"/> of a place of <paramref name="kind"/> lies: a seat is a
  /// number, a layer filled before the next, and its position follows from the number and the piece alone. The grid
  /// is centred on the place's anchor, except a long bar's, whose columns start at the hollow's west end and each
  /// rest on a stove.</summary>
  /// <param name="index">The seat, 0 for the first.</param>
  public static Seat SeatOf(Kind kind, Heated heated, int index) {
    Grid grid = GridOf(kind, heated);
    int pile = grid.Piles > 1 ? index / grid.PileSize : 0;
    int inPile = grid.Piles > 1 ? index % grid.PileSize : index;
    int layer = inPile / grid.PerLayer;
    int cell = inPile % grid.PerLayer;
    bool turned = grid.Turned ^ (grid.Crossed && layer % 2 == 1);
    float gap = heated.Width;
    float pitchX = turned ? 2f * heated.Width : heated.Length + gap;
    float pitchZ = turned ? heated.Length + gap : 2f * heated.Width;
    if (heated.Lump) {
      (float length, float width) = PlaceSize(kind);
      pitchX =
        heated.Length + (length - grid.Cols * heated.Length) / (grid.Cols + 1);
      pitchZ =
        heated.Width + (width - grid.Rows * heated.Width) / (grid.Rows + 1);
    }
    int col = cell % grid.Cols;
    int row = cell / grid.Cols;
    if (grid.Crossed) {
      col = turned ? cell : 0;
      row = turned ? 0 : cell;
    }
    int cols = grid.Crossed ? (turned ? grid.Rows : 1) : grid.Cols;
    int rows = grid.Crossed ? (turned ? 1 : grid.Rows) : grid.Rows;
    float x = (col - (cols - 1) / 2f) * pitchX + PileCentre(grid, heated, pile);
    if (kind == Kind.Long && !turned)
      x = LongColumns(heated.Length, gap)[col];
    float z = (row - (rows - 1) / 2f) * pitchZ;
    return new Seat(layer, layer * heated.Thickness, x, z, turned);
  }

  /// <summary>The seat of the piece laid <paramref name="slot"/>th in <paramref name="place"/> as a hand lays it: turned
  /// a few degrees off its line and a little off its cell across its width, fixed by the place and the slot alone so a
  /// redraw never moves it. The turn and the shift stay inside the gap beside the piece.</summary>
  /// <param name="seat">The seat <see cref="SeatOf"/> gives the piece.</param>
  /// <param name="slot">Pieces already lying in the place, 0 for the first.</param>
  public static Seat HandLaid(
    Place place,
    Kind kind,
    Heated heated,
    int slot,
    Seat seat
  ) {
    (float placeLength, float room) = PlaceSize(kind);
    Grid grid = GridOf(kind, heated);
    float centre = 0f;
    if (grid.Piles > 1) {
      centre = PileCentre(
        grid,
        heated,
        Math.Min(slot / grid.PileSize, grid.Piles - 1)
      );
      placeLength = PileSpan(heated, grid.Rows);
    }
    float along = seat.Turned ? heated.Width : heated.Length;
    float across = seat.Turned ? heated.Length : heated.Width;
    // What lies between the piece's box and the place's walls, lengthwise and crosswise; the turn and the shift together
    // stay within it.
    float freeAlong = MathF.Max(
      0f,
      placeLength / 2f - (MathF.Abs(seat.X - centre) + along / 2f)
    );
    float freeAcross = MathF.Max(
      0f,
      room / 2f - (MathF.Abs(seat.Z) + across / 2f)
    );
    float clear = heated.Alone
      ? MathF.Min(0.5f, MathF.Max(0f, room - heated.Width) / 4f)
      : heated.Width / 4f;
    float sideFree = seat.Turned ? freeAlong : freeAcross;
    float endFree = seat.Turned ? freeAcross : freeAlong;
    clear = MathF.Min(clear, sideFree * 2f / 3f);
    float yawLimit =
      MathF.Min(
        MathF.Asin(MathF.Min(1f, clear / (heated.Length / 2f))),
        MathF.Asin(MathF.Min(1f, 2f * endFree / heated.Width))
      )
      * 180f
      / MathF.PI;
    LaidPose.Pose pose = LaidPose.Of(((int)place + 1) * 4096 + slot);
    float yaw =
      pose.YawDegrees
      / LaidPose.MaxYawDegrees
      * MathF.Min(LaidPose.MaxYawDegrees, yawLimit);
    float shift =
      (seat.Turned ? pose.X : pose.Z)
      / LaidPose.MaxShift
      * MathF.Min(LaidPose.MaxShift, clear / 2f);
    return seat.Turned
      ? seat with {
        X = seat.X + shift,
        Yaw = yaw,
      }
      : seat with {
        Z = seat.Z + shift,
        Yaw = yaw,
      };
  }

  /// <summary>The box the fire heats <paramref name="stack"/> as: a stock piece or a rolled product at its size, an ingot, plate, bloom,
  /// puddled ball or anvil face at its drawn size, a work item at the box of its voxels.</summary>
  /// <returns><see cref="Refusal.None"/> when the item is heated; <see cref="Refusal.NotSmithable"/> for a cast or pig
  /// iron ingot; <see cref="Refusal.NotStock"/> for anything else, an empty work item included.</returns>
  public static Refusal Classify(ItemStack? stack, out Heated heated) {
    heated = default;
    if (stack?.Collectible?.Code is not { } code)
      return Refusal.NotStock;
    if (
      MetalRegistry.TryGet(stack, out MetalDef def)
      && def.GenerateItemFamily
      && def.RequiresAnvilTier is null
    )
      return Refusal.NotSmithable;
    if (WorkPiece.FromStack(stack) is { } piece) {
      heated = new Heated(piece.Length, piece.Width, piece.Thickness);
      return Refusal.None;
    }
    string path = code.Path;
    if (
      code.Domain == "iiex"
      && RolledItemDefinitions.Sizes.TryGetValue(path, out var rolled)
    )
      heated = new Heated(
        (float)rolled.Length,
        (float)rolled.Width,
        (float)rolled.Height
      );
    else if (path.StartsWith("ingot-"))
      heated = new Heated(7f, 3f, 2f);
    else if (path.StartsWith("metalplate-"))
      heated = new Heated(9f, 9f, 1f);
    else if (path.StartsWith("anvilface-"))
      heated = new Heated(16f, 6f, 2f);
    else if (code.ToString() == "game:ironbloom")
      heated = new Heated(7f, 5f, 5f, true);
    else if (code.ToString() == "iiex:puddled-ironball")
      heated = new Heated(
        WroughtBallItemDefinitions.Length,
        WroughtBallItemDefinitions.Width,
        WroughtBallItemDefinitions.Height,
        Lump: true
      );
    else if (
      path.StartsWith("workitem-") || path.StartsWith("shingleworkitem-")
    )
      return VoxelBox(stack, out heated);
    else
      return Refusal.NotStock;
    return Refusal.None;
  }

  // The box of a work item's occupied voxels; its x and z spans give length and width, its y span thickness.
  private static Refusal VoxelBox(ItemStack stack, out Heated heated) {
    heated = default;
    byte[]? bytes = stack.Attributes?.GetBytes("voxels");
    if (bytes == null)
      return Refusal.NotStock;
    byte[,,] voxels = BlockEntityAnvil.deserializeVoxels(bytes);
    int minX = int.MaxValue,
      maxX = -1,
      minY = int.MaxValue,
      maxY = -1,
      minZ = int.MaxValue,
      maxZ = -1;
    for (int x = 0; x < voxels.GetLength(0); x++)
      for (int y = 0; y < voxels.GetLength(1); y++)
        for (int z = 0; z < voxels.GetLength(2); z++) {
          if (voxels[x, y, z] == 0)
            continue;
          minX = Math.Min(minX, x);
          maxX = Math.Max(maxX, x);
          minY = Math.Min(minY, y);
          maxY = Math.Max(maxY, y);
          minZ = Math.Min(minZ, z);
          maxZ = Math.Max(maxZ, z);
        }
    if (maxX < 0)
      return Refusal.NotStock;
    int spanX = maxX - minX + 1,
      spanZ = maxZ - minZ + 1;
    heated = new Heated(
      Math.Max(spanX, spanZ),
      Math.Min(spanX, spanZ),
      maxY - minY + 1,
      true
    );
    return Refusal.None;
  }

  /// <summary>The in-game error naming <paramref name="refusal"/>, or null for <see cref="Refusal.None"/>.</summary>
  public static string? ErrorOf(Refusal refusal) =>
    refusal switch {
      Refusal.Full => "iiex-hollowfire-full",
      Refusal.NotStock => "iiex-hollowfire-notstock",
      Refusal.NotSmithable => "iiex-hollowfire-notsmithable",
      Refusal.TooLong => "iiex-hollowfire-toolong",
      Refusal.TooWide => "iiex-hollowfire-toowide",
      Refusal.TooThick => "iiex-hollowfire-toothick",
      Refusal.CokeFull => "iiex-hollowfire-cokefull",
      Refusal.NoCoke => "iiex-hollowfire-nocoke",
      Refusal.WrongFuel => "iiex-hollowfire-wrongfuel",
      Refusal.DoorShut => "iiex-hollowfire-doorshut",
      Refusal.WestLeafShut => "iiex-hollowfire-westleafshut",
      Refusal.EastLeafShut => "iiex-hollowfire-eastleafshut",
      Refusal.BothLeavesShut => "iiex-hollowfire-bothleavesshut",
      Refusal.MixedPile => "iiex-hollowfire-mixedpile",
      Refusal.Unbuilt => "iiex-hollowfire-unbuilt",
      Refusal.Refitting => "exlib-refit-begun",
      _ => null,
    };

  private static bool IsShort(Place place) => place < Place.LongBack;

  private static Kind KindOfPlace(Place place) =>
    place == Place.Plate ? Kind.Plate
    : IsShort(place) ? Kind.Short
    : Kind.Long;

  /// <summary>The floor the piece in seat <paramref name="slot"/> of <paramref name="place"/> covers as it is drawn,
  /// its <see cref="HandLaid"/> turn and shift included.</summary>
  public static Floor FloorOf(Place place, Heated heated, int slot) {
    Kind kind = KindOf(heated.Length, heated.Width);
    Seat seat = HandLaid(place, kind, heated, slot, SeatOf(kind, heated, slot));
    (float along, float across) = seat.Turned
      ? (heated.Width, heated.Length)
      : (heated.Length, heated.Width);
    float yaw = MathF.Abs(seat.Yaw) * MathF.PI / 180f;
    float halfX = (along * MathF.Cos(yaw) + across * MathF.Sin(yaw)) / 2f;
    float halfZ = (across * MathF.Cos(yaw) + along * MathF.Sin(yaw)) / 2f;
    var anchor = HollowFireMesh.PlaceAnchors[(int)place];
    float x = anchor.X + seat.X,
      z = anchor.Z + seat.Z;
    return new Floor(place, x - halfX, x + halfX, z - halfZ, z + halfZ);
  }

  // Whether pieces of two places can meet: the plate with any other, else two places of one row.
  private static bool Shares(Place a, Place b) =>
    a != b && (a == Place.Plate || b == Place.Plate || IsBack(a) == IsBack(b));

  private static bool IsBack(Place place) =>
    place is Place.WestBack or Place.EastBack or Place.LongBack;

  private static int LayerOf(Grid grid, int slot) =>
    (grid.Piles > 1 ? slot % grid.PileSize : slot) / grid.PerLayer;

  private static int PileOf(Grid grid, int slot) =>
    grid.Piles > 1 ? Math.Min(slot / grid.PileSize, grid.Piles - 1) : 0;

  /// <summary>The pile of <paramref name="place"/> whose seats <paramref name="x"/> lies nearest, 0 where the place holds
  /// one pile.</summary>
  /// <param name="x">Hit point along the hollow, in voxels.</param>
  public static int PileAt(Place place, Heated heated, float x) {
    Grid grid = GridOf(KindOf(heated.Length, heated.Width), heated);
    if (grid.Piles <= 1)
      return 0;
    float pitch = PileSpan(heated, grid.Rows) + heated.Width;
    float at = (x - HollowFireMesh.PlaceAnchors[(int)place].X) / pitch;
    return Math.Clamp(
      (int)MathF.Round(at + (grid.Piles - 1) / 2f),
      0,
      grid.Piles - 1
    );
  }

  /// <summary>The pile that seat <paramref name="slot"/> of <paramref name="heated"/> in a short place belongs to.</summary>
  public static int PileOfSlot(Heated heated, int slot) =>
    PileOf(GridOf(KindOf(heated.Length, heated.Width), heated), slot);

  /// <summary>The first seat of <paramref name="place"/> that takes <paramref name="heated"/>: not taken, resting on a
  /// piece of the layer under it, and clear of every piece lying in another place.</summary>
  /// <param name="taken">The seats the equal pieces already in the place lie in.</param>
  /// <param name="laid">The floor of every piece in the hollow; those of <paramref name="place"/> are passed over.</param>
  /// <returns>The seat, or null when the place has none.</returns>
  public static int? FreeSlot(
    Place place,
    Heated heated,
    IReadOnlyCollection<int> taken,
    IReadOnlyCollection<Floor> laid
  ) {
    Grid grid = GridOf(KindOf(heated.Length, heated.Width), heated);
    for (int slot = 0; slot < grid.Capacity; slot++) {
      if (taken.Contains(slot))
        continue;
      Floor floor = FloorOf(place, heated, slot);
      int layer = LayerOf(grid, slot);
      if (
        layer > 0
        && !taken.Any(t =>
          PileOf(grid, t) == PileOf(grid, slot)
          && LayerOf(grid, t) == layer - 1
          && FloorOf(place, heated, t).Overlaps(floor)
        )
      )
        continue;
      if (!laid.Any(f => Shares(place, f.Place) && f.Overlaps(floor)))
        return slot;
    }
    return null;
  }

  /// <summary>The x, in voxels, where the leaves part: a piece whose floor lies west of it passes the west leaf, east of it
  /// the east leaf, across it both.</summary>
  public const float LeafJointX = 8f;

  /// <summary>The leaves the piece in seat <paramref name="slot"/> of <paramref name="place"/> passes to go in or out:
  /// those its floor lies behind.</summary>
  public static Leaves LeavesFor(Place place, Heated heated, int slot) {
    Kind kind = KindOf(heated.Length, heated.Width);
    Seat seat = SeatOf(kind, heated, slot);
    float along = seat.Turned ? heated.Width : heated.Length;
    float x = HollowFireMesh.PlaceAnchors[(int)place].X + seat.X;
    Leaves needs = Leaves.None;
    if (x - along / 2f < LeafJointX - Tolerance)
      needs |= Leaves.West;
    if (x + along / 2f > LeafJointX + Tolerance)
      needs |= Leaves.East;
    return needs;
  }

  /// <summary>The place of <paramref name="kind"/> the cursor is over, free or not.</summary>
  /// <param name="x">Hit point along the hollow, in voxels.</param>
  /// <param name="z">Hit point front to back, in voxels.</param>
  public static Place Under(Kind kind, float x, float z) {
    bool back = z < BackRowEndZ;
    return kind switch {
      Kind.Plate => Place.Plate,
      Kind.Long => back ? Place.LongBack : Place.LongFront,
      _ => x < WestStoveEndX
        ? (back ? Place.WestBack : Place.WestFront)
        : (back ? Place.EastBack : Place.EastFront),
    };
  }

  /// <summary>The empty place and the seat in it <paramref name="heated"/> is laid in when the cursor is at
  /// <paramref name="x"/>, <paramref name="z"/>: the place under the cursor when the piece fits there, else the first
  /// place of its kind where it does.</summary>
  /// <param name="x">Hit point along the hollow, in voxels.</param>
  /// <param name="z">Hit point front to back, in voxels.</param>
  /// <param name="laid">The floor of every piece in the hollow.</param>
  /// <returns>The place and seat, or null when no empty place of the kind has room.</returns>
  public static (Place Place, int Slot)? Pick(
    Heated heated,
    float x,
    float z,
    IReadOnlyCollection<Floor> laid
  ) {
    Kind kind = KindOf(heated.Length, heated.Width);
    Place under = Under(kind, x, z);
    foreach (
      Place place in Enum.GetValues<Place>()
        .Where(p => KindOfPlace(p) == kind)
        .OrderBy(p => p == under ? 0 : 1)
    )
      if (
        laid.All(f => f.Place != place)
        && FreeSlot(place, heated, [], laid) is { } slot
      )
        return (place, slot);
    return null;
  }

  /// <summary>The place a hand at <paramref name="x"/>, <paramref name="z"/> takes from: that of the piece nearest the
  /// cursor among the plate, the long bars of the row under the cursor and the short pieces of the stove and row under
  /// it, else the stove's other row.</summary>
  /// <param name="x">Hit point along the hollow, in voxels.</param>
  /// <param name="z">Hit point front to back, in voxels.</param>
  /// <param name="laid">The floor of every piece in the hollow.</param>
  /// <returns>The place, or null when none of these holds a piece.</returns>
  public static Place? TakeAt(float x, float z, IReadOnlyCollection<Floor> laid) {
    Place bar = Under(Kind.Long, x, z);
    Place here = Under(Kind.Short, x, z);
    Place other = here switch {
      Place.WestBack => Place.WestFront,
      Place.WestFront => Place.WestBack,
      Place.EastBack => Place.EastFront,
      _ => Place.EastBack,
    };
    Place? nearest = null;
    float least = float.MaxValue;
    foreach (Floor floor in laid) {
      if (
        floor.Place != Place.Plate
        && floor.Place != bar
        && floor.Place != here
      )
        continue;
      float distance = floor.DistanceTo(x, z);
      if (distance >= least)
        continue;
      least = distance;
      nearest = floor.Place;
    }
    return nearest ?? (laid.Any(f => f.Place == other) ? other : null);
  }

  /// <summary>The factor on a piece's soak rate behind the leaves <paramref name="needs"/>:
  /// <c>HollowFireOpenDoorSoak</c> when one of them is lifted, else 1.</summary>
  public static float SoakFactor(Leaves needs, bool westLifted, bool eastLifted) {
    bool lifted =
      (westLifted && needs.HasFlag(Leaves.West))
      || (eastLifted && needs.HasFlag(Leaves.East));
    return lifted ? IiexValues.HollowFireOpenDoorSoak : 1f;
  }

  /// <summary>What one leak anchor shows each <see cref="LeakIntervalMs"/> at blast <paramref name="blast"/> while the
  /// fire is lit: one smoke quad unblown and <c>1 + round(2 x / 0.643)</c> blown, flame tongues
  /// <c>round(3 x / 0.643)</c>, at least one once blown.</summary>
  public static Leak LeakCounts(float blast) {
    float x = Math.Clamp(blast, 0f, MaxBlast);
    if (x <= 0f)
      return new Leak(1, 0);
    return new Leak(
      1 + (int)Math.Round(2f * x / MaxBlast, MidpointRounding.AwayFromZero),
      Math.Max(
        1,
        (int)Math.Round(3f * x / MaxBlast, MidpointRounding.AwayFromZero)
      )
    );
  }

  /// <summary>The fire's temperature at blast <paramref name="blast"/> on a fuel burning at
  /// <paramref name="burnTempC"/>: <c>(700 + 100) x (burnTempC / 1340) x (1 + x)</c>, in C; coke's 1340 C gives
  /// vanilla's forge cap. A damped fire, <paramref name="shut"/> with no blast, gives <c>600 x (burnTempC /
  /// 1340)</c>.</summary>
  /// <param name="blast">The air in vanilla's extra-oxygen unit, 0 to <see cref="MaxBlast"/>.</param>
  /// <param name="shut">Whether both leaves are shut.</param>
  /// <param name="burnTempC">The fuel's burn temperature, C.</param>
  public static float FireTempC(
    float blast,
    bool shut,
    float burnTempC = CokeBurnTempC
  ) =>
    (Damped(blast, shut) ? DampedTempC : (BaseTempC + CokeGainC) * (1f + blast))
    * (burnTempC / CokeBurnTempC);

  /// <summary>Fuel burned a game hour at blast <paramref name="blast"/> by a fuel lasting
  /// <paramref name="burnS"/> seconds a unit: <c>0.5 x (40 / burnS) x (1 + x)</c>, as coke's rate scaled by
  /// burn time. A damped fire, <paramref name="shut"/> with no blast, burns a third of its unblown rate.</summary>
  /// <param name="blast">The air in vanilla's extra-oxygen unit, 0 to <see cref="MaxBlast"/>.</param>
  /// <param name="shut">Whether both leaves are shut.</param>
  /// <param name="burnS">The fuel's burn time a unit, s; under 1 counts as 1.</param>
  public static float CokeBurnPerHour(
    float blast,
    bool shut,
    float burnS = CokeBurnS
  ) =>
    CokePerHour
    * (CokeBurnS / Math.Max(1f, burnS))
    * (Damped(blast, shut) ? DampedBurnShare : 1f + blast);

  /// <summary>Whether a fire at blast <paramref name="blast"/> is damped: both leaves shut and no air.</summary>
  /// <param name="blast">The air in vanilla's extra-oxygen unit.</param>
  /// <param name="shut">Whether both leaves are shut.</param>
  public static bool Damped(float blast, bool shut) => shut && blast <= 0f;

  /// <summary>The air through the fire: the larger of the blast's, half of it lost in front with the cleaning opening
  /// clear, and the stack's, which passes a clear opening only.</summary>
  /// <param name="blast">The blast in vanilla's extra-oxygen unit.</param>
  /// <param name="share">The share of its full draught the stack gives, 0 to 1.</param>
  /// <param name="opened">Whether the door of the cleaning opening stands open.</param>
  /// <returns>The air in vanilla's extra-oxygen unit.</returns>
  public static float AirOf(float blast, float share, bool opened) =>
    opened
      ? Math.Max(blast * OpenBlastShare, IiexValues.HollowFireStackX * share)
      : blast;

  /// <summary>Blast after one bellows stroke on <paramref name="blast"/>, held at <see cref="MaxBlast"/>.</summary>
  public static float Stroked(float blast) =>
    Math.Min(MaxBlast, blast + StrokeBlast);

  /// <summary>The blast a blast main gives the fire: <see cref="MaxBlast"/> times the flow the fire draws over the flow it
  /// needs, at most <see cref="MaxBlast"/>.</summary>
  /// <param name="flowM3s">Free air the fire draws, m3/s; negative counts as 0.</param>
  /// <param name="needM3s">Free air that gives full blast, m3/s; 0 or under gives 0.</param>
  public static float MainBlastOf(float flowM3s, float needM3s) =>
    needM3s > 0f
      ? MaxBlast * Math.Min(1f, Math.Max(0f, flowM3s) / needM3s)
      : 0f;

  /// <summary>A stroke's blast <paramref name="blast"/> after <paramref name="hours"/> game hours.</summary>
  public static float Decayed(float blast, double hours) =>
    blast * Math.Max(0f, 1f - (float)hours * StrokeDecayPerHour);
}
