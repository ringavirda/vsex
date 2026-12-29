using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;

/// <summary>
/// A furnace whose charge stands in a shaft and bakes, not smelts: no raceway, blast, molten
/// pool or taps. Coking coal is charged as this branch's own fuel-equivalent.
/// </summary>
public abstract class BlockEntityRetortFurnace : BlockEntityFurnaceCore {
  #region Draught

  // Natural draught: nothing to blow.
  protected override bool RequiresBlast => false;

  #endregion

  #region Tunables

  protected override float MaxFuelBurnHours =>
    IiexValues.FireboxMaxFuelBurnHours;
  protected override float MeltStartDelayHours =>
    IiexValues.FireboxMeltStartDelayHours;
  protected override float MeltIntervalHours =>
    IiexValues.FireboxMeltIntervalHours;

  /// <summary>Degrees C per game hour a retort falls: out, toward ambient; lit, toward a lower process temperature.</summary>
  protected sealed override float CoolRatePerHour =>
    IiexValues.RetortCoolRatePerHour;

  /// <summary>Charge capacity is chargeable cell count times the per-block quantum.</summary>
  protected sealed override int ChargeCapacityUnits =>
    ChargeableCells.Count * System.Math.Max(1, ChargeUnitsPerBlock);

  /// <summary>Disruption floor: a fraction of charge capacity.</summary>
  protected override int DisruptionMixFloor =>
    (int)(ChargeCapacityUnits * IiexValues.FireboxDisruptionFloorFraction);

  protected override float ChargeLossFull => IiexValues.FireboxChargeLossFull;
  protected override float TransferLoss => IiexValues.ReverberatoryTransferLoss;

  #endregion

  #region Charge model

  /// <summary>The charge is held as layers in the shaft.</summary>
  protected sealed override bool ShaftHoldsLayeredCharge => true;

  /// <summary>Returns the shaft's columns as the charge handle.</summary>
  protected sealed override object CollectCharge() => ShaftColumns;

  /// <summary>The handle type <see cref="CollectCharge"/> hands out.</summary>
  private static IReadOnlyDictionary<(int X, int Z), ChargeColumn> ColumnsOf(
    object chargeHandle
  ) => (IReadOnlyDictionary<(int X, int Z), ChargeColumn>)chargeHandle;

  /// <summary>
  /// Reads the charge as fuel-equivalent; units <see cref="BlockEntityFurnaceCore.IsChargeCode"/>
  /// refuses count as rejected, not excluded from the total.
  /// </summary>
  protected override int ReadChargeMix(
    object chargeHandle,
    out bool isFull,
    out BurdenMix mix,
    out int rejectedCount
  ) {
    int total = 0;
    int rejected = 0;
    foreach (ChargeColumn column in ColumnsOf(chargeHandle).Values)
      foreach (ChargeSegment segment in column.Segments) {
        total += segment.Units;
        if (!IsChargeCode(segment.Material))
          rejected += segment.Units;
      }

    mix = new BurdenMix(0f, 0f, total);
    isFull = total >= ChargeCapacityUnits;
    rejectedCount = rejected;
    return total;
  }

  /// <summary>Whether every column is loaded to capacity; an empty shaft is never full.</summary>
  private bool ChargeFull(object chargeHandle) {
    var columns = ColumnsOf(chargeHandle);
    if (columns.Count == 0)
      return false;
    foreach (var ((x, z), column) in columns)
      if (column.TotalUnits < Shaft.Capacity(x, z))
        return false;
    return true;
  }

  /// <summary>Catches on its own only when the chamber is still at <see cref="BlockEntityFurnaceCore.CatchTemp"/> and every column is full; a cold charge waits for <see cref="TryIgnite"/>.</summary>
  protected override bool TryIgniteCharge(object chargeHandle) =>
    _internalTemp >= CatchTemp && ChargeFull(chargeHandle);

  /// <summary>Whether a flame held to the door would light the charge: the furnace is out, complete and unchoked, and every column is full.</summary>
  public bool CanIgnite =>
    State == FurnaceState.Idle
    && StructureComplete
    && !IsChoked
    && ChargeFull(CollectCharge());

  /// <summary>The in-game error code naming why a held flame is refused; null when it lights, the furnace is burning or a gate has no reason to give.</summary>
  public string? IgniteRefusal =>
    State != FurnaceState.Idle ? null
    : !StructureComplete ? IgniteRefusals.Incomplete
    : IsChoked ? IgniteRefusals.Choked
    : !ChargeFull(CollectCharge()) ? IgniteRefusals.NoCharge
    : null;

  /// <summary>Lights the charge from a held flame, raising the chamber to <see cref="BlockEntityFurnaceCore.IgnitionTemp"/> when it is cooler.</summary>
  /// <returns>False when <see cref="CanIgnite"/> is false.</returns>
  public bool TryIgnite() {
    if (!CanIgnite)
      return false;
    Ignite();
    return true;
  }

  #endregion

  #region Break drops

  /// <summary>
  /// A player's break or an explosion drops every column's charge (see
  /// <see cref="BlockEntityFurnaceCore.DropCharge"/>). A removal that is not a break drops nothing.
  /// </summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    DropCharge(byPlayer);
    base.OnBlockBroken(byPlayer);
  }

  #endregion

  #region HUD

  protected override FurnaceState StateShown =>
    State == FurnaceState.Melting ? FurnaceState.Firing : State;

  /// <summary>The shared ledger with a stall line that names what holds the chamber down: venting, the shut damper, or the fuel.</summary>
  protected override HeatBalanceLedgerKeys LedgerKeys =>
    HeatLedgerKeys with {
      HeatStall =
        Venting ? IiexLang.BfInfoHeatstallVenting
        : !DamperOpen ? IiexLang.BfInfoHeatstallDamped
        : IiexLang.BfInfoHeatstallFuel,
    };

  /// <summary>Appends the draught HUD lines.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) {
    sb.AppendLine(
      Lang.Get(
        IiexLang.BfInfoDraughtColumn,
        (int)
          System.Math.Round(
            DraughtShare(_internalTemp, 0f, DamperOpen, Venting) * 100f
          )
      )
    );
    if (!DamperOpen)
      sb.Indented(IiexLang.BfInfoDraughtDamped);
    if (Venting)
      sb.Indented(IiexLang.BfInfoDraughtVenting);
  }

  #endregion
}
