using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;

/// <summary>
/// The casing fit of one part of the puddling furnace: the fit state of each of the part's
/// <see cref="PuddlingCasingLayout.Row"/>s, its saved form, its mesh and the irons it has been paid.
/// </summary>
public sealed class PartCasing {
  private const string StateKey = "casingfits";
  private const char Unfitted = '0';

  private readonly IReadOnlyList<PuddlingCasingLayout.Row> _rows;
  private readonly string[] _fits;

  /// <summary>Holds the cells of one part, all unfitted.</summary>
  /// <param name="part"><see cref="PuddlingCasingLayout.FirePart"/> or <see cref="PuddlingCasingLayout.HearthPart"/>.</param>
  public PartCasing(string part) {
    _rows = PuddlingCasingLayout.RowsOf(part);
    _fits = [.. _rows.Select(_ => "")];
  }

  /// <summary>The rows the part holds.</summary>
  public IReadOnlyList<PuddlingCasingLayout.Row> Rows => _rows;

  /// <summary>The fit state of a row of the part.</summary>
  /// <returns>An element of <see cref="FurnaceCasing.Fits"/>, or empty for a cell still plain brick; empty for a row the part does not hold.</returns>
  public string FitOf(PuddlingCasingLayout.Row row) {
    int at = IndexOf(row);
    return at < 0 ? "" : _fits[at];
  }

  /// <summary>Sets the fit state of a row of the part; a row the part does not hold is ignored.</summary>
  public void Set(PuddlingCasingLayout.Row row, string fit) {
    int at = IndexOf(row);
    if (at >= 0)
      _fits[at] = fit;
  }

  private int IndexOf(PuddlingCasingLayout.Row row) {
    for (int i = 0; i < _rows.Count; i++)
      if (_rows[i] == row)
        return i;
    return -1;
  }

  /// <summary>Whether every cell of the part is at its kind's last fit state.</summary>
  public bool Complete =>
    _rows
      .Select((r, i) => _fits[i] == FurnaceCasing.KindOf(r.Kind).LastFit)
      .All(done => done);

  /// <summary>The key of the part's drawn state: one digit per cell.</summary>
  public string Key => string.Concat(_fits.Select(Digit));

  private static char Digit(string fit) =>
    fit == ""
      ? Unfitted
      : (char)('1' + System.Array.IndexOf(FurnaceCasing.Fits, fit));

  /// <summary>Declares the fits into the part's saved state; a saved digit no fit has is read as an unfitted cell.</summary>
  public void Declare(ExBlockState state) =>
    state.String(
      StateKey,
      () => Key,
      v => {
        for (int i = 0; i < _fits.Length; i++) {
          int at = v is { } s && i < s.Length ? s[i] - '1' : -1;
          _fits[i] =
            at >= 0 && at < FurnaceCasing.Fits.Length
              ? FurnaceCasing.Fits[at]
              : "";
        }
      }
    );

  /// <summary>Every iron the fitted cells were paid, by item code.</summary>
  /// <returns>Plates, buckstay lengths, bands and bolts the cells' fits cost, none with a zero count.</returns>
  public IEnumerable<(string Code, int Count)> Paid() {
    var total = new Dictionary<string, int>();
    void Add(string code, int count) {
      if (count > 0)
        total[code] = total.GetValueOrDefault(code) + count;
    }
    HashSet<(int X, int Y)> rodsPaid = [];
    for (int i = 0; i < _rows.Count; i++) {
      if (_fits[i] == "")
        continue;
      FurnaceCasing.Kind kind = FurnaceCasing.KindOf(_rows[i].Kind);
      foreach (string fit in kind.ReachableFits) {
        Add(
          CasingFit.CodeOf(fit),
          fit == FurnaceCasing.PlatesFit ? kind.Plates : 1
        );
        if (
          fit != FurnaceCasing.RodFit
          || rodsPaid.Add((_rows[i].Cell.X, _rows[i].Cell.Y))
        )
          Add(CasingFit.BoltCode, kind.BoltsOf(fit));
        if (fit == _fits[i])
          break;
      }
    }
    return total.Select(p => (p.Key, p.Value));
  }

  /// <summary>The stacks of everything <see cref="Paid"/> returns, split to the items' stack sizes.</summary>
  /// <param name="world">The world that resolves the item codes.</param>
  public IEnumerable<ItemStack> Drops(IWorldAccessor world) {
    foreach ((string code, int count) in Paid()) {
      Item? item = world.GetItem(new AssetLocation(code));
      if (item == null)
        continue;
      for (int left = count; left > 0;) {
        int size = System.Math.Min(left, item.MaxStackSize);
        yield return new ItemStack(item, size);
        left -= size;
      }
    }
  }

  /// <summary>Draws the fitted cells into one mesh in the part's north frame, each cell turned to its wall and set at its offset from the part's principal cell.</summary>
  /// <param name="capi">The client API.</param>
  /// <param name="tesselator">The tesselator of the chunk being drawn.</param>
  /// <param name="block">The part's block, whose textures resolve the shapes'.</param>
  /// <returns>The mesh, not yet turned by the block's own rotation; null when no cell is fitted.</returns>
  public MeshData? Draw(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Block block
  ) {
    PuddlingFrame frame = PuddlingFrame.Of(block) with { Angle = 0 };
    MeshData? all = null;
    for (int i = 0; i < _rows.Count; i++) {
      if (_fits[i] == "")
        continue;
      PuddlingCasingLayout.Row row = _rows[i];
      FurnaceCasing.Kind kind = FurnaceCasing.KindOf(row.Kind);
      if (
        ExMeshCache.LoadShape(
          capi,
          new AssetLocation(
            "iiex",
            $"shapes/furnace/{frame.KindDrawn(row.Kind)}.json"
          )
        )
        is not { } shape
      )
        continue;
      List<string> keep =
      [
        .. (kind.ShownAt(_fits[i]) ?? kind.Elements).Where(e => e != "Brick"),
      ];
      tesselator.TesselateShape(
        block,
        ExShapeElements.Pruned(shape, keep),
        out MeshData cell
      );
      cell.Rotate(
        new Vec3f(0.5f, 0.5f, 0.5f),
        0,
        ExOrientation.AngleFromSide(frame.Side(row.Side)) * GameMath.DEG2RAD,
        0
      );
      Vec3i at = frame.Offset(PuddlingCasingLayout.LocalOf(row));
      cell.Translate(at.X, at.Y, at.Z);
      if (all == null)
        all = cell;
      else
        all.AddMeshData(cell);
    }
    return all;
  }
}
