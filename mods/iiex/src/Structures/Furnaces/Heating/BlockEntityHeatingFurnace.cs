using System.Collections.Generic;
using System.Text;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Heating;

/// <summary>
/// The heating (reheat) furnace: a <see cref="BlockEntityFireboxFurnace"/> that melts nothing, drawing the
/// firebox flame over stock laid on the hearth until it is hot enough to roll.
/// </summary>
[BlockEntityRegister]
public class BlockEntityHeatingFurnace : BlockEntityFireboxFurnace {
  #region Reverberatory geometry

  // No ShaftMin/ShaftMax override: the layout marks both F cells Firebox, and the base derives the
  // two-cell box from it.

  /// <summary>The hearth cell, where the work sits clear of the fire.</summary>
  protected override Vec3i ShaftCentre => new(-2, 0, 0);

  #endregion

  #region Parts

  /// <summary>The bed the work lies on.</summary>
  public BlockEntityHeatingHearth? Hearth =>
    HearthPart as BlockEntityHeatingHearth;

  #endregion

  #region Flame

  // Level over the bridge at x -4 and under the slab beside it, then down onto the bed before the wall at x -2.
  private static readonly FlameLick[] Course =
  [
    new(
      new Vec3d(-4.2, 2.1, -0.7),
      new Vec3d(-4.0, 2.3, 0.7),
      new Vec3f(0.8f, 0f, 0f),
      new Vec3f(1.6f, 0.05f, 0f),
      0.9f,
      0.5f,
      0.75f
    ),
    new(
      new Vec3d(-3.0, 2.05, -0.7),
      new Vec3d(-2.8, 2.2, 0.7),
      new Vec3f(0.4f, -1.2f, 0f),
      new Vec3f(1.6f, -0.5f, 0f),
      0.6f,
      0.5f,
      0.75f
    ),
  ];

  /// <inheritdoc/>
  internal override IEnumerable<FlameLick> BridgeLicks => Course;

  #endregion

  #region Render

  /// <summary>Constant: the core draws the block's own cube, which no furnace state changes.</summary>
  protected override string? DrawnKey => "";

  #endregion

  #region Firebox charge

  /// <summary>The melt cycle of a furnace that melts nothing: it soaks the bed instead.</summary>
  protected override void SmeltCycle(object chargeHandle, float dt) {
    Hearth?.SoakTick(InternalTemperature, dt);
  }

  #endregion

  #region Tunables

  // A reheat temperature, not a melting point; well under the metal's own 1482 C melting point.
  protected override float MeltingPoint => IiexValues.RollingTempC;

  protected override float FlueAreaM2 => IiexValues.HeatingFlueAreaM2;

  protected override float FiringKgPerHour => IiexValues.HeatingFiringKgPerHour;

  #endregion

  #region HUD

  /// <summary>What the bed is carrying, which the hearth's own block info cannot say.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) {
    base.AppendHeatExtras(sb);
    if (Hearth is not { } bed)
      sb.AppendLine(Lang.Get(IiexLang.HeatingNohearth));
    else if (bed.LoadedRows > 0)
      sb.AppendLine(
        Lang.Get(IiexLang.HeatingSoaking, bed.LoadedRows, bed.RowsAtRollingHeat)
      );
  }

  #endregion
}
