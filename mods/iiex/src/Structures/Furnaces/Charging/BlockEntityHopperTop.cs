using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>
/// The top hopper's block entity: the shared burden tank and drip, over the chamber its throat opens on.
/// </summary>
[BlockEntityRegister]
public class BlockEntityHopperTop : BlockEntityChargeHopper {
  /// <inheritdoc/>
  protected override string LangStem => "hoppertop";

  /// <inheritdoc/>
  protected override ChargeHeap.Surface? HeapSurface => ChargeHeap.Funnel;

  /// <inheritdoc/>
  public override int Capacity => IiexValues.HopperTopCapacity;

  /// <summary>The structure-local <c>(x, z)</c> of every column in the chamber under this hopper's throat:
  /// the face-connected group of chargeable cells that holds the first chargeable cell below it, found
  /// down through the crown's air. Where none lies below, the groups of the chargeable cells beside the
  /// cell under the hopper (the kiln's pillar head opens onto the whole shaft). Empty when neither is found.</summary>
  public IReadOnlySet<(int X, int Z)> ChamberColumns(
    BlockEntityFurnaceCore core
  ) {
    BlockPos cell = Pos.DownCopy();
    for (int y = core.LocalOf(Pos).Y - 1; y >= 0; y--, cell.Down())
      if (core.ChargeableCells.Contains(cell))
        return ColumnsOf(core, core.ChargeGroupOf(cell));

    var beside = new List<BlockPos>();
    foreach (BlockFacing facing in BlockFacing.HORIZONTALS)
      beside.AddRange(core.ChargeGroupOf(Pos.DownCopy().Add(facing)));
    return ColumnsOf(core, beside);
  }

  private static HashSet<(int X, int Z)> ColumnsOf(
    BlockEntityFurnaceCore core,
    IEnumerable<BlockPos> cells
  ) =>
    cells
      .Select(member => core.LocalOf(member))
      .Select(local => (local.X, local.Z))
      .ToHashSet();

  /// <inheritdoc/>
  protected override void AppendLoadInfo(StringBuilder dsc, ItemStack tank) {
    if (Furnace is BlockEntityCalciningKiln && KilnCharge.Is(tank))
      dsc.AppendLine(
        Lang.Get(
          "iiex:hoppertop-kiln-mix",
          Lang.Get(
            BeddingBed.KilnGradeKeyAt(
              KilnCharge.FuelPerOreUnit(tank) * IiexValues.KilnHeatPerFuelUnit
            )
          )
        )
      );
  }

  /// <inheritdoc/>
  protected override ChargeColumn? NextColumn(
    BlockEntityFurnaceCore core,
    string material,
    out int room
  ) => core.NextChargeColumn(material, ChamberColumns(core), out room);
}
