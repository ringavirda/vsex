using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>One accepted pit: the diagram that plans it, the station block it makes, the pit's extent and
/// depth, and the sand its first course pays.</summary>
/// <param name="Name">Lang key of the form as a sentence names it.</param>
/// <param name="Diagram">Full item code of the diagram held in the main hand.</param>
/// <param name="Member">The member block code, <c>{side}</c> standing for the facing token.</param>
/// <param name="Width">Blocks across the pit's shorter side.</param>
/// <param name="Length">Blocks along the pit's longer side.</param>
/// <param name="Depth">Layers the pit is dug, the lowest being the member's principal layer.</param>
/// <param name="Sand">Sand blocks the click pays from the off hand.</param>
/// <param name="Cells">The member's footprint cells as offsets from its principal in the north frame; the
/// lowest layer is the pit's floor.</param>
public sealed record PitForm(
  string Name,
  string Diagram,
  string Member,
  int Width,
  int Length,
  int Depth,
  int Sand,
  IReadOnlyCollection<Vec3i> Cells
);

/// <summary>A dug pit as measured: the cells of its floor layer and how many layers deep it is.</summary>
/// <param name="Floor">World positions of the floor layer's cells, all at one height.</param>
/// <param name="Depth">Consecutive layers from the floor up holding the same cells.</param>
public sealed record PitShape(IReadOnlySet<BlockPos> Floor, int Depth);

/// <summary>A pit that stands as a form: the block side and origin that put the form's footprint over it.</summary>
public sealed record PitMatch(
  PitForm Form,
  string Side,
  int Turn,
  BlockPos Origin
);

/// <summary>What aiming a diagram at a pit found.</summary>
/// <param name="Shape">The measured pit.</param>
/// <param name="Nearest">The form the pit fits, or the one it breaks least.</param>
/// <param name="Match">Set when the pit's extent and depth are the form's.</param>
/// <param name="Red">The cells that break the form: the pit's cells beyond it and its cells the pit lacks, or
/// for a pit of the form's extent the cells whose floor or walls fail; empty for a pit of the nearest
/// extent whose depth alone is wrong.</param>
public sealed record PitVerdict(
  PitShape Shape,
  PitForm Nearest,
  PitMatch? Match,
  IReadOnlyList<BlockPos> Red
) {
  /// <summary>Whether a click places the member.</summary>
  public bool Fits => Match != null && Red.Count == 0;
}

/// <summary>The pits a diagram aimed at the ground can turn into a station, and the matcher that reads a dug
/// pit against them. A block stands in a pit by its attribute <c>pit</c>: <c>diagram</c>, the full item code
/// that plans it; <c>sand</c>, the sand blocks the click pays, at least 1; and optionally <c>name</c>, a lang
/// key. Without <c>name</c> the form takes its station kind's name, else the block's.</summary>
public static class FlaskPits {
  private const int DepthCap = 6;

  private static readonly ConditionalWeakTable<
    IWorldAccessor,
    IReadOnlyList<PitForm>
  > Loaded = new();

  /// <summary>The forms of a world's loaded blocks, one for each block that names a <c>pit</c>, its side
  /// variants counted once. The pit's cells are the block's own footprint: the lowest layer is the floor, and
  /// the depth counts the layers from it up that hold the floor's cells.</summary>
  /// <param name="world">The world; its blocks are read at the first call and held from then on.</param>
  /// <returns>Ordered by width, length, depth and member code. Of two blocks that name the same diagram and
  /// the same pit the first stands, and a warning names both. A block whose pit has no <c>diagram</c> or no
  /// <c>sand</c> is no form, and a warning names it.</returns>
  public static IReadOnlyList<PitForm> Of(IWorldAccessor world) =>
    Loaded.GetValue(world, Load);

  private static IReadOnlyList<PitForm> Load(IWorldAccessor world) {
    List<PitForm> forms = [];
    foreach (
      PitForm form in world
        .Blocks.Where(b =>
          b?.Code != null && b.Attributes?["pit"].Exists == true
        )
        .Select(FormOf)
        .DistinctBy(f => f.Member)
        .OrderBy(f => f.Width)
        .ThenBy(f => f.Length)
        .ThenBy(f => f.Depth)
        .ThenBy(f => f.Member, StringComparer.Ordinal)
    ) {
      string[] missing =
      [
        .. new[]
        {
          (Key: "diagram", Lacks: form.Diagram.Length == 0),
          (Key: "sand", Lacks: form.Sand <= 0),
        }
          .Where(k => k.Lacks)
          .Select(k => k.Key),
      ];
      if (missing.Length > 0) {
        world.Logger.Warning(
          "[iiex] {0} names a pit without {1}; it is left out",
          form.Member,
          string.Join(" and ", missing)
        );
        continue;
      }
      PitForm? first = forms.FirstOrDefault(f =>
        f.Diagram == form.Diagram
        && f.Width == form.Width
        && f.Length == form.Length
        && f.Depth == form.Depth
      );
      if (first == null)
        forms.Add(form);
      else
        world.Logger.Warning(
          "[iiex] {0} and {1} name the same pit of diagram {2}; {0} stands",
          first.Member,
          form.Member,
          form.Diagram
        );
    }
    return forms;
  }

  private static PitForm FormOf(Block block) {
    JsonObject pit = block.Attributes["pit"];
    Vec3i[] cells =
    [
      new Vec3i(0, 0, 0),
      .. StructureFillers
        .ReadOffsets(BlockLayouts.FillerOffsets(block))
        .Select(f => f.Offset),
    ];
    IReadOnlyList<Vec3i> held = PitCheck.CellsOf(cells);
    int low = held.Min(c => c.Y);
    int depth = held.Max(c => c.Y) - low + 1;
    HashSet<(int X, int Z)> floor =
    [
      .. held.Where(c => c.Y == low).Select(c => (c.X, c.Z)),
    ];
    var (across, along, _) = Extent(floor);

    string domain = block.Code.Domain;
    string path = block.Code.Path;
    string member =
      block.Variant["side"] is { } side && path.EndsWith("-" + side)
        ? $"{domain}:{path[..^side.Length]}{{side}}"
        : block.Code.ToString();
    string station = block.Attributes["sandStation"]["station"].AsString("");
    string name =
      pit["name"].AsString()
      ?? (
        CastingWork.TryStation(station, out CastingStationKind? kind)
          ? kind.Name
          : $"{domain}:block-{path}"
      );
    return new PitForm(
      name,
      pit["diagram"].AsString(""),
      member,
      Math.Min(across, along),
      Math.Max(across, along),
      depth,
      pit["sand"].AsInt(),
      held
    );
  }

  internal static JObject Attribute(
    string domain,
    string diagram,
    int sand,
    string form
  ) =>
    new() {
      ["diagram"] = $"{domain}:diagram-{diagram}",
      ["sand"] = sand,
      ["name"] = $"{domain}:flaskpit-form-{form}",
    };

  /// <summary>Most cells of a floor layer measured before the pit is taken for open ground: the largest
  /// form's extent with a one-block ring round it.</summary>
  /// <param name="forms">Every form of the world; not empty.</param>
  public static int MeasureCap(IReadOnlyList<PitForm> forms) =>
    forms.Max(f => (f.Width + 2) * (f.Length + 2));

  /// <summary>Measures the pit that holds <paramref name="aimed"/>.</summary>
  /// <param name="accessor">Reads the blocks.</param>
  /// <param name="aimed">The cell above the block aimed at.</param>
  /// <param name="cap">Most cells of a layer, as <see cref="MeasureCap"/> gives it.</param>
  /// <returns>The pit's floor layer and depth; null when the cell is not replaceable, the layer it
  /// floods into reaches more than <paramref name="cap"/> cells (open ground), or the layer above the
  /// pit's top does not open wider than it (a closed room).</returns>
  public static PitShape? Measure(
    IBlockAccessor accessor,
    BlockPos aimed,
    int cap
  ) {
    BlockPos floor = aimed.Copy();
    if (!IsClear(accessor, floor))
      return null;
    while (IsClear(accessor, floor.DownCopy()) && aimed.Y - floor.Y < DepthCap)
      floor.Down();
    HashSet<BlockPos>? cells = Flood(accessor, floor, cap, out _);
    if (cells == null)
      return null;
    int depth = 1;
    while (depth < DepthCap) {
      HashSet<BlockPos>? above = Flood(
        accessor,
        floor.UpCopy(depth),
        cap,
        out _
      );
      if (above == null || !SameLayer(above, cells, depth))
        break;
      depth++;
    }
    HashSet<BlockPos>? lid = Flood(
      accessor,
      floor.UpCopy(depth),
      cap,
      out bool open
    );
    return open || (lid != null && lid.Count > cells.Count)
      ? new PitShape(cells, depth)
      : null;
  }

  /// <summary>Reads a pit against the forms of a diagram.</summary>
  /// <param name="accessor">Reads the blocks.</param>
  /// <param name="turnOf">The structure angle of the member block with a side token, or null when the block
  /// does not exist.</param>
  /// <param name="launderOf">The launder faces of the member block with a side token, offsets in world terms,
  /// or null when canals may stand on any side of it.</param>
  /// <param name="forms">Every form of the world, as <see cref="Of"/> gives them.</param>
  /// <param name="diagram">The diagram's full item code; only forms planned by it are read.</param>
  /// <param name="aimed">The cell above the block aimed at.</param>
  /// <param name="facing">The side token tried first when the pit fits in several orientations.</param>
  /// <returns>The first side whose pit has nothing red, else the one tried first; null when the diagram plans no form or the aimed cell is no pit.</returns>
  public static PitVerdict? Judge(
    IBlockAccessor accessor,
    System.Func<PitForm, string, int?> turnOf,
    System.Func<PitForm, string, IReadOnlyList<LaunderFace>?> launderOf,
    IReadOnlyList<PitForm> forms,
    string diagram,
    BlockPos aimed,
    string facing
  ) {
    List<PitForm> rows = [.. forms.Where(f => f.Diagram == diagram)];
    if (
      rows.Count == 0
      || Measure(accessor, aimed, MeasureCap(forms)) is not { } shape
    )
      return null;
    string[] sides =
    [
      facing,
      .. new[] { "n", "e", "s", "w" }.Where(s => s != facing),
    ];
    foreach (PitForm form in rows) {
      if (!SameExtent(shape, form) || shape.Depth != form.Depth)
        continue;
      PitVerdict? facingSide = null;
      foreach (string side in sides) {
        if (turnOf(form, side) is not { } turn)
          continue;
        BlockPos? origin = OriginOver(shape, form, turn);
        if (origin == null)
          continue;
        IReadOnlyList<BlockPos> red = PitCheck.Breaks(
          accessor,
          origin,
          form.Cells,
          turn,
          requireClear: true,
          launderOf(form, side)
        );
        var verdict = new PitVerdict(
          shape,
          form,
          new PitMatch(form, side, turn, origin),
          red
        );
        if (red.Count == 0)
          return verdict;
        facingSide ??= verdict;
      }
      if (facingSide != null)
        return facingSide;
    }
    (PitForm nearest, List<BlockPos> breaking) = Nearest(shape, rows);
    return new PitVerdict(shape, nearest, null, breaking);
  }

  /// <summary>The lowest layer of a form's cells as (x, z) offsets.</summary>
  public static IReadOnlyList<Vec3i> FloorCells(PitForm form) {
    int low = form.Cells.Min(c => c.Y);
    return [.. form.Cells.Where(c => c.Y == low)];
  }

  /// <summary>The world cells a station placed over a pit takes.</summary>
  /// <param name="match">The pit's match; its origin is the principal's cell.</param>
  /// <returns>Every cell of the form's footprint, the principal's included, on every layer the form stands.</returns>
  public static IReadOnlyList<BlockPos> Footprint(PitMatch match) =>
    [
      .. match.Form.Cells.Select(c =>
      {
        Vec3i r = ExpandedLib.Helpers.ExOrientation.RotateOffset(c, match.Turn);
        return match.Origin.AddCopy(r.X, r.Y, r.Z);
      }),
    ];

  private static BlockPos At(BlockPos like, int x, int y, int z) {
    BlockPos at = like.Copy();
    at.Set(x, y, z);
    return at;
  }

  private static bool IsClear(IBlockAccessor accessor, BlockPos pos) =>
    accessor.GetBlock(pos).Replaceable >= 6000;

  private static HashSet<BlockPos>? Flood(
    IBlockAccessor accessor,
    BlockPos start,
    int cap,
    out bool capped
  ) {
    capped = false;
    if (!IsClear(accessor, start))
      return null;
    HashSet<BlockPos> seen = [start.Copy()];
    Queue<BlockPos> open = new([start.Copy()]);
    while (open.Count > 0) {
      BlockPos at = open.Dequeue();
      foreach (BlockFacing face in BlockFacing.HORIZONTALS) {
        BlockPos next = at.AddCopy(face);
        if (seen.Contains(next) || !IsClear(accessor, next))
          continue;
        if (seen.Count >= cap) {
          capped = true;
          return null;
        }
        seen.Add(next);
        open.Enqueue(next);
      }
    }
    return seen;
  }

  private static bool SameLayer(
    HashSet<BlockPos> above,
    IReadOnlySet<BlockPos> floor,
    int up
  ) =>
    above.Count == floor.Count && floor.All(p => above.Contains(p.UpCopy(up)));

  private static (int Across, int Along, bool Rectangle) Extent(
    IEnumerable<(int X, int Z)> cells
  ) {
    List<(int X, int Z)> list = [.. cells];
    int across = list.Max(c => c.X) - list.Min(c => c.X) + 1;
    int along = list.Max(c => c.Z) - list.Min(c => c.Z) + 1;
    return (across, along, list.Count == across * along);
  }

  private static bool SameExtent(PitShape shape, PitForm form) {
    var (across, along, rectangle) = Extent(
      shape.Floor.Select(p => (p.X, p.Z))
    );
    return rectangle
      && Math.Min(across, along) == form.Width
      && Math.Max(across, along) == form.Length;
  }

  private static HashSet<(int X, int Z)> Turned(PitForm form, int turn) =>
    [
      .. FloorCells(form)
        .Select(c => ExpandedLib.Helpers.ExOrientation.RotateOffset(c, turn))
        .Select(r => (r.X, r.Z)),
    ];

  private static BlockPos? OriginOver(PitShape shape, PitForm form, int turn) {
    HashSet<(int X, int Z)> turned = Turned(form, turn);
    int dx = shape.Floor.Min(p => p.X) - turned.Min(c => c.X);
    int dz = shape.Floor.Min(p => p.Z) - turned.Min(c => c.Z);
    HashSet<(int X, int Z)> placed =
    [
      .. turned.Select(c => (c.X + dx, c.Z + dz)),
    ];
    HashSet<(int X, int Z)> pit = [.. shape.Floor.Select(p => (p.X, p.Z))];
    if (!placed.SetEquals(pit))
      return null;
    int y = shape.Floor.First().Y - form.Cells.Min(c => c.Y);
    return At(shape.Floor.First(), dx, y, dz);
  }

  private static (PitForm Form, List<BlockPos> Red) Nearest(
    PitShape shape,
    List<PitForm> rows
  ) {
    int y = shape.Floor.First().Y;
    HashSet<(int X, int Z)> pit = [.. shape.Floor.Select(p => (p.X, p.Z))];
    PitForm best = rows[0];
    List<BlockPos> bestRed = [];
    int bestScore = int.MaxValue;
    foreach (PitForm form in rows)
      foreach (int turn in new[] { 0, 90, 180, 270 }) {
        HashSet<(int X, int Z)> turned = Turned(form, turn);
        for (
          int dx = pit.Min(c => c.X) - turned.Max(c => c.X);
          dx <= pit.Max(c => c.X) - turned.Min(c => c.X);
          dx++
        )
          for (
            int dz = pit.Min(c => c.Z) - turned.Max(c => c.Z);
            dz <= pit.Max(c => c.Z) - turned.Min(c => c.Z);
            dz++
          ) {
            HashSet<(int X, int Z)> placed =
            [
              .. turned.Select(c => (c.X + dx, c.Z + dz)),
        ];
            if (!placed.Overlaps(pit))
              continue;
            List<BlockPos> red =
            [
              .. pit.Except(placed)
            .Concat(placed.Except(pit))
            .Select(c => At(shape.Floor.First(), c.X, y, c.Z)),
        ];
            if (red.Count >= bestScore)
              continue;
            (best, bestRed, bestScore) = (form, red, red.Count);
          }
      }
    return (best, bestRed);
  }
}
