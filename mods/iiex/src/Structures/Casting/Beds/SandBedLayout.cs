using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>What a bed slot currently is.</summary>
public enum BedSlotState {
  /// <summary>Full, flat sand - never carved, or carved and since shaken out.</summary>
  Sand,

  /// <summary>The carved main channel. The main channel only.</summary>
  Runner,

  /// <summary>A carved sow with its furrows. Rows only.</summary>
  Mold,
}

/// <summary>One carvable slot: the main channel, or a sow row with its furrows. A click on the slot's control
/// works the whole slot.</summary>
/// <param name="Row">0 for the main channel, 1-5 for the sow rows, 1 nearest the basin.</param>
public readonly record struct BedSlot(int Row) {
  /// <summary>The main channel's row number.</summary>
  public const int MainRow = 0;

  /// <summary>Whether this slot is the main channel.</summary>
  public bool IsMain => Row == MainRow;

  /// <summary>A sow row is a mold: its furrows cast the pigs.</summary>
  public bool IsMold => !IsMain;

  /// <summary>The id of the control that works this slot: <c>basin</c> for the main channel,
  /// <c>row1</c>..<c>row5</c> for the rows.</summary>
  public string ControlId => IsMain ? SandBedLayout.BasinControl : $"row{Row}";

  /// <summary>Whether this slot can be carved into <paramref name="state"/> at all.</summary>
  public bool Accepts(BedSlotState state) =>
    state switch {
      BedSlotState.Sand => true,
      BedSlotState.Runner => IsMain,
      BedSlotState.Mold => IsMold,
      _ => false,
    };
}

/// <summary>
/// Maps the sand casting bed's slot states to shape elements: six slots, each a group of elements. Paths
/// follow VS's hierarchical <c>SelectiveElements</c> matcher, never a bare ancestor.
/// </summary>
public static class SandBedLayout {
  /// <summary>The group holding every carvable element, added by the last construction stage.</summary>
  public const string RunnersGroup = "SandRunners";

  /// <summary>The control id of the main channel; the bed's pour basin sits on it.</summary>
  public const string BasinControl = "basin";

  /// <summary>How many cells wide a row across the pit is.</summary>
  public const int CellsPerRow = 4;

  /// <summary>How many sow rows the bed has.</summary>
  public const int Rows = 5;

  /// <summary>The row farthest from the basin.</summary>
  public const int LastRow = Rows;

  /// <summary>Furrows (pig moulds) a sow feeds.</summary>
  public const int FurrowsPerSow = 18;

  /// <summary>Every slot on the bed, in a stable order - the order slot states are persisted in: the main
  /// channel, then rows 1 to 5.</summary>
  public static readonly BedSlot[] Slots =
  [
    .. Enumerable.Range(BedSlot.MainRow, Rows + 1).Select(r => new BedSlot(r)),
  ];

  /// <summary>The sow rows, nearest the basin first.</summary>
  public static IEnumerable<BedSlot> RowSlots => Slots.Where(s => s.IsMold);

  /// <summary>The index of <paramref name="slot"/> in <see cref="Slots"/>, or -1 if it is not a real slot.</summary>
  public static int IndexOf(BedSlot slot) => Array.IndexOf(Slots, slot);

  /// <summary>The slot a control id works, or null for an unknown id.</summary>
  public static BedSlot? SlotOfControl(string? controlId) =>
    Slots.Cast<BedSlot?>().FirstOrDefault(s => s!.Value.ControlId == controlId);

  private static readonly (int Dx, int Dz)[] Homes =
  [
    (0, 1),
    (-2, 0),
    (-2, 1),
    (-2, 2),
    (-2, 3),
    (-2, 4),
  ];

  /// <summary>The pit's cells as offsets from the principal in the north frame, the principal included: the
  /// rectangle the layout file <c>iiex:casting/sandbed</c> fills.</summary>
  public static IReadOnlyCollection<Vec3i> PitCells { get; } =
  [
    .. from dx in Enumerable.Range(1 - CellsPerRow, CellsPerRow)
    from dz in Enumerable.Range(0, Rows + 1)
    select new Vec3i(dx, 0, dz),
  ];

  /// <summary>The north-orientation footprint offset, from the principal, of the one cell that gives the bed's
  /// light: near the middle of the 4 by 6 pit.</summary>
  public static readonly (int Dx, int Dz) LightHome = (-1, 2);

  /// <summary>The north-orientation footprint offset, from the principal, of the cell that holds
  /// <paramref name="slot"/>'s metal. The slot's other cells only collide, select and draw.</summary>
  public static (int Dx, int Dz) HomeOf(BedSlot slot) => Homes[IndexOf(slot)];

  /// <summary>The slot whose metal a north-orientation footprint offset holds, or null if that cell holds none.</summary>
  public static BedSlot? SlotAt(int dx, int dz) {
    int i = Array.IndexOf(Homes, (dx, dz));
    return i < 0 ? null : Slots[i];
  }

  /// <summary>Units the main channel holds: 3 x 74 x 1 voxels at 2.5 u/vx^3.</summary>
  public const int MainCapacity = 555;

  /// <summary>Units a sow holds: 54 x 2 x 1 voxels at 2.5 u/vx^3.</summary>
  public const int SowCapacity = 270;

  /// <summary>Units a sow row holds, its sow and its furrows: 1620.</summary>
  public static int RowCapacity =>
    SowCapacity + FurrowsPerSow * Items.Materials.ItemPig.PigUnits;

  /// <summary>Pigs a fully carved, fully poured bed yields from its furrows: 90.</summary>
  public static int BedCapacity => Rows * FurrowsPerSow;

  /// <summary>Units a fully carved bed holds to the metal level: 8655.</summary>
  public static int BedUnits => MainCapacity + Rows * RowCapacity;

  /// <summary>Units the pour basin, the principal's own cell, holds before the main channel takes it.</summary>
  public const int BasinCapacity = 200;

  /// <summary>Voxels the main channel is long.</summary>
  public const float MainLength = 74f;

  /// <summary>Voxels the main channel is wide.</summary>
  public const float MainWidth = 3f;

  /// <summary>Voxels a sow is long.</summary>
  public const float SowLength = 54f;

  /// <summary>Voxels a sow is wide.</summary>
  public const float SowWidth = 2f;

  /// <summary>Surface over volume (1 per voxel) of a drawn pig furrow's metal, from the bed shape's furrow
  /// elements.</summary>
  public const float PigSurfaceOverVolume = 3.17f;

  /// <summary>Surface over volume (1 per voxel) of metal filling the main channel or the pour basin: an open
  /// channel of straight walls.</summary>
  public static float MainSurfaceOverVolume =>
    MoltenCooling.OpenVessel(
      MainCapacity,
      MainLength * MainWidth,
      2f * (MainLength + MainWidth)
    );

  /// <summary>Surface over volume (1 per voxel) of a row's metal, its sow and its furrows weighed by volume.</summary>
  public static float RowSurfaceOverVolume {
    get {
      float sowVolume = SowCapacity / MoltenCooling.UnitsPerVoxel;
      float pigVolume =
        FurrowsPerSow
        * Items.Materials.ItemPig.PigUnits
        / MoltenCooling.UnitsPerVoxel;
      float sowSurface =
        sowVolume
        * MoltenCooling.OpenVessel(
          SowCapacity,
          SowLength * SowWidth,
          2f * (SowLength + SowWidth)
        );
      return (sowSurface + PigSurfaceOverVolume * pigVolume)
        / (sowVolume + pigVolume);
    }
  }

  /// <summary>How much metal <paramref name="slot"/> holds once carved into <paramref name="state"/>,
  /// in units.</summary>
  public static int CapacityOf(BedSlot slot, BedSlotState state) =>
    state switch {
      BedSlotState.Mold when slot.IsMold => RowCapacity,
      BedSlotState.Runner when slot.IsMain => MainCapacity,
      _ => 0,
    };

  /// <summary>The element group holding a slot's elements.</summary>
  public static string GroupOf(BedSlot slot) =>
    slot.IsMain ? "Main" : $"Sow{slot.Row}";

  /// <summary>The names of the elements that draw <paramref name="slot"/> carved: the channel, and for a row
  /// each furrow.</summary>
  public static IEnumerable<string> CarvedNames(BedSlot slot) =>
    slot.IsMain
      ? ["MainChannel"]
      :
      [
        $"SowChannel{slot.Row}",
        .. Enumerable
          .Range(1, FurrowsPerSow)
          .Select(m => $"Furrow{slot.Row}_{m}"),
      ];

  /// <summary>The selective-element paths drawing <paramref name="slot"/> in <paramref name="state"/>: each
  /// carved element, or its <c>Full</c> twin of sand. A state the slot cannot hold falls back to sand.</summary>
  public static IEnumerable<string> PathsFor(BedSlot slot, BedSlotState state) {
    string suffix =
      slot.Accepts(state) && state != BedSlotState.Sand ? "" : "Full";
    return CarvedNames(slot)
      .Select(n => $"{RunnersGroup}/{GroupOf(slot)}/{n}{suffix}/*");
  }

  /// <summary>The full selective-element list for a carved bed: every path of every slot, missing entries
  /// reading as plain sand.</summary>
  public static string[] CarvedElements(IReadOnlyList<BedSlotState>? states) {
    var paths = new List<string>();
    for (int i = 0; i < Slots.Length; i++) {
      BedSlotState state =
        states != null && i < states.Count ? states[i] : BedSlotState.Sand;
      paths.AddRange(PathsFor(Slots[i], state));
    }
    return [.. paths];
  }

  /// <summary>Composes what the animator should draw from what the construction behaviour has built
  /// (<paramref name="built"/>) and the current slot states.</summary>
  public static string[] Compose(
    IReadOnlyList<string>? built,
    IReadOnlyList<BedSlotState>? states,
    bool constructed
  ) {
    IEnumerable<string> baseElements = built ?? [];
    if (!constructed)
      return [.. baseElements];

    // Drop the group entry (and anything under it) - the per-slot paths replace it whole.
    string[] kept =
    [
      .. baseElements.Where(e =>
        e != RunnersGroup
        && !e.StartsWith(RunnersGroup + "/", StringComparison.Ordinal)
      ),
    ];
    return [.. kept, .. CarvedElements(states)];
  }
}
