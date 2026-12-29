using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>The box a cupola's board names at its charging door.</summary>
public enum CupolaBox {
  /// <summary>No box: the metal standing over the bed is more than it can melt (with a called metal box counted in,
  /// on a bed at the call), and the shaft must run down first.</summary>
  None,

  /// <summary>A coke box: the bed is under the call.</summary>
  Coke,

  /// <summary>A metal box.</summary>
  Metal,
}

/// <summary>
/// The cupola furnace: a <see cref="BlockEntityShaftFurnace"/> run as a scrap re-melter, charging metal
/// directly and draining cast iron, and after it the slag, out of one tap.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCupolaFurnace
  : BlockEntityShaftFurnace,
    ICourseIron,
    ILinedPart,
    IStructureFittings {
  private static readonly HeatBalanceLedgerKeys CupolaLedgerKeys =
    HeatLedgerKeys with {
      HeatStall = IiexLang.CupolaInfoHeatstall,
    };

  /// <summary>The shared ledger with a stall line that advises fuel alone: a cupola runs on cold blast.</summary>
  protected override HeatBalanceLedgerKeys LedgerKeys => CupolaLedgerKeys;

  protected override bool SlagLeavesByIronTap => true;

  /// <summary>Units of iron the hearth holds to the tuyeres beside the slag melted with it, to the ten
  /// below.</summary>
  public override int IronCapacityUnits => IronShare(PoolCapacityUnits);

  /// <summary>The iron part of <paramref name="units"/> of melt, to the ten below.</summary>
  /// <param name="units">Units of iron and slag together.</param>
  internal static int IronShare(int units) =>
    (int)(
      units
      * IiexValues.CupolaCastIronPerMeltCycle
      / (
        IiexValues.CupolaCastIronPerMeltCycle
        + IiexValues.CupolaSlagPerMeltCycle
      )
      / 10
    ) * 10;

  protected override string? PoolWarningLine =>
    PoolCapacityUnits - PooledMetalUnits - PooledSlagUnits
    < IiexValues.HearthUnitsPerBand
      ? Lang.Get(IiexLang.CupolaInfoTuyeresnear)
      : null;

  protected override string? ChargeOverLine =>
    ChargedProductUnits is var charged
    && charged > IronCapacityUnits - PooledMetalUnits
      ? Lang.Get(IiexLang.CupolaInfoChargeover, charged)
      : null;

  /// <summary>A cupola charges metal over coke and dries nothing at the top: no heat sink.</summary>
  protected override float TopHeatSinkFraction => 0f;

  protected override float ShaftGasTransferFrac =>
    IiexValues.CupolaShaftGasTransferFrac;

  /// <summary>Charge capacity per block, in metal units rather than items.</summary>
  public override int ChargeUnitsPerBlock =>
    IiexValues.CupolaChargeMetalUnitsPerBlock;

  /// <summary>Fuel counts <see cref="ChargeColumn.FuelUnitsPerItem"/> units an item; a cast iron part counts its units in <see cref="CastIronParts"/>; other metal counts its <c>materialUnits</c>, or for an item that declares none, its smelted share of an ingot; anything else counts one.</summary>
  public override int ChargeUnitsOf(ItemStack? stack) {
    if (stack?.Collectible is not { } item)
      return 1;
    if (IsFuelStack(stack))
      return ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock);
    if (CastIronParts.UnitsOf(stack) is > 0 and var cast)
      return cast;
    int declared = item.Attributes?["materialUnits"].AsInt(0) ?? 0;
    if (declared > 0)
      return declared;
    int ratio = item.CombustibleProps?.SmeltedRatio ?? 0;
    return ratio > 0 ? Math.Max(1, BlisterBreaking.IngotUnits / ratio) : 1;
  }

  #region What a cupola eats

  /// <summary>Whether <paramref name="stack"/> is scrap, a cast iron part or fuel; both charge seams and the fuel clause must stay paired with <see cref="IsChargeCode"/>.</summary>
  public override bool IsChargeItem(ItemStack? stack) =>
    IsScrapStack(stack)
    || CastIronParts.UnitsOf(stack) > 0
    || IsFuelStack(stack);

  /// <inheritdoc cref="IsChargeItem"/>
  public override bool IsChargeCode(string? material) =>
    IsScrapCode(material)
    || CastIronParts.UnitsOf(material) > 0
    || IsFuelCode(material);

  private static bool IsScrapStack(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && MaterialRoleRegistry.IsRole(Roles.Scrap, code);

  private static bool IsScrapCode(string? material) =>
    !string.IsNullOrEmpty(material)
    && MaterialRoleRegistry.IsRole(Roles.Scrap, new AssetLocation(material));

  // No family gate: families are a property of burden, which this furnace never takes.

  #endregion

  #region Product identity

  protected override string MetalProductCode => "castiron";

  protected override AssetLocation SolidProductBlock { get; } =
    new("iiex", "hearthmetal-castiron");

  #endregion

  #region Tunables (its own, slower cadence)

  protected override float MeltingPoint =>
    IiexValues.CupolaCastIronMeltingPoint;

  /// <summary>The cupola's own blast resistance, <see cref="IiexConfig.CupolaBlastDemandK"/>; it burns coke only, so the charcoal mix and the over-melt term of the blast furnace's do not apply.</summary>
  protected override float BlastDemandK(object chargeHandle) =>
    IiexValues.CupolaBlastDemandK;

  /// <summary>The cupola's air need, <see cref="IiexConfig.CupolaBlastNeedPerCell"/> for each chargeable cell above the well, on
  /// coke whatever the raceway holds.</summary>
  protected override float BlastNeedLps(object chargeHandle) =>
    IiexValues.CupolaBlastNeedPerCell
    * ChargeableCells.Except(PoolCells).Count();

  // No cadence tunables of its own: `MaxFuelBurnHours`, `MeltStartDelayHours`, `MeltIntervalHours` and
  // `ChargeCapacityUnits` are sealed on the shaft branch.

  /// <summary>Gas the carbon wanted makes, at <see cref="IiexConfig.CupolaRacewayGasPerCarbonUnit"/> a unit.</summary>
  protected override float RacewayGasWanted(object chargeHandle, float dt) =>
    RacewayCarbonWanted(chargeHandle, dt)
    * IiexValues.CupolaRacewayGasPerCarbonUnit;

  /// <summary>Units of cast iron the cupola renders in a game hour at the blast it takes now: the carbon the blast burns
  /// times <see cref="MeltBurdenPerCarbon"/>. 0 with no blast.</summary>
  public override float MakePerHour {
    get {
      object handle = CollectCharge();
      return RacewayCarbonWanted(handle, 1f)
        * GameTime.MachineSecondsPerHour
        * MeltBurdenPerCarbon(handle);
    }
  }

  /// <summary>Metal rendered per unit of carbon burned, scaled by melt speed.</summary>
  protected override float MeltBurdenPerCarbon(object chargeHandle) =>
    IiexValues.CupolaMetalPerCarbonUnit * MeltSpeedFactor();

  /// <summary>The cupola keeps the raceway slice and its own melt figure.</summary>
  protected override bool ReadsMeltingZone => false;

  /// <summary>The cupola's charge is metal: its empty slice asks for a metal box.</summary>
  protected override string NoBurdenInZoneKey => IiexLang.CupolaInfoNometal;

  /// <summary>Metal over the slice stands on a bed deeper than the slice, which burns off down to it.</summary>
  protected override string BurdenAboveZoneKey => IiexLang.CupolaInfoBeddeep;

  /// <summary>The cupola's top course line names metal, not burden.</summary>
  protected override string CourseInfoKey => IiexLang.CupolaInfoCourse;

  /// <summary>The cupola keeps the original heat law.</summary>
  protected override bool ReratedHeatLaw => false;

  /// <summary>Cast iron per metal unit charged; flat, not scaled by an ore share: a cupola remelts rather than reduces.</summary>
  protected override float ProductPerUnit(BurdenMix mix) =>
    IiexValues.CupolaCastIronPerMeltCycle
    / Math.Max(1, IiexValues.CupolaBlastMixPerMeltCycle);

  /// <inheritdoc/>
  protected override string RacewayBlockedKey =>
    IiexLang.CupolaInfoMetalattuyeres;

  protected override float SlagPerUnit(BurdenMix mix) =>
    IiexValues.CupolaSlagPerMeltCycle
    / Math.Max(1, IiexValues.CupolaBlastMixPerMeltCycle);

  // No per-cupola melt rate: production is metered by carbon burned (`CupolaMetalPerCarbonUnit`).

  #endregion

  #region The bed's burn-off

  /// <summary>How many times the bed's burn rate the coke above the melting slice burns off at while the blast is
  /// on.</summary>
  public const int BedBurnOffFactor = 12;

  /// <summary>Burns the unbroken coke standing above the slice, lowest first, at <see cref="BedBurnOffFactor"/> times
  /// the <paramref name="burned"/> carbon the slice burned; that coke melts no metal and adds no heat.</summary>
  protected override void BurnPastZone(
    ChargeColumn column,
    int depth,
    float burned
  ) {
    float left = burned * BedBurnOffFactor;
    int offset = 0;
    bool bed = true;
    column.RewriteLowest(
      column.TotalUnits,
      segment => {
        int start = offset;
        offset += segment.Units;
        float carbon = CarbonPerUnit(segment.Material);
        if (!bed || carbon <= 0f) {
          bed = false;
          return segment;
        }

        int above = Math.Min(segment.Units, offset - depth);
        if (above <= 0 || left <= 0f)
          return segment;

        int burn = (int)Math.Min(above, left / carbon);
        left -= burn * carbon;
        return segment with { Units = segment.Units - burn };
      }
    );
  }

  /// <summary>Whether the blast is on over a bed deeper than the melting slice, burning off. The bed is the coke over
  /// the well's <see cref="BlockEntityShaftFurnace.CrucibleUnits"/>.</summary>
  public bool BedBurningOff {
    get {
      if (!BlownIn)
        return false;
      int bed = 0;
      foreach (ChargeColumn column in ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments) {
          if (!IsFuelCode(segment.Material))
            return OverWell(bed) > RacewayDepthUnits;
          bed += segment.Units;
        }
      return OverWell(bed) > RacewayDepthUnits;
    }
  }

  private int OverWell(int fuelUnits) =>
    Math.Max(
      0,
      fuelUnits - ShaftColumns.Keys.Sum(key => CrucibleUnits(key.X, key.Z))
    );

  #endregion

  #region The board's call

  /// <summary>Coke items in the bed under which the board calls a coke box.</summary>
  public const int BedCallItems = 4;

  /// <summary>The call in column units: <see cref="BedCallItems"/> items of coke, which with a called box of
  /// <see cref="ItemChargingBox.ItemMeasure"/> items fill the melting slice; before the blow-in the well's
  /// <see cref="BlockEntityShaftFurnace.CrucibleUnits"/> besides, so the well is laid full.</summary>
  public int BedCallUnits =>
    BedCallItems * ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock)
    + (BlownIn ? 0 : ShaftColumns.Keys.Sum(key => CrucibleUnits(key.X, key.Z)));

  /// <summary>The coke standing in the bed over the tuyeres, in coke boxes of
  /// <see cref="ItemChargingBox.ItemMeasure"/> items; 0 for no bed.</summary>
  public float BedBoxes {
    get {
      int bed = 0;
      foreach (ChargeColumn column in ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments) {
          if (!IsFuelCode(segment.Material))
            return BoxesOf(bed);
          bed += segment.Units;
        }
      return BoxesOf(bed);
    }
  }

  private float BoxesOf(int fuelUnits) =>
    fuelUnits
    / (float)(
      ItemChargingBox.ItemMeasure
      * ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock)
    );

  /// <summary>The box the board names with <paramref name="tank"/> in the door: none while fuel stands over the metal
  /// (<see cref="CokeStandsOverMetal"/>). Otherwise, with the bed under <see cref="BedCallUnits"/>, coke while the metal
  /// on it is within <see cref="BedMeltLimit"/>; at the call and over, metal while that metal and a called box are
  /// within the limit with <see cref="CupolaBox.Metal"/> called; none while it is more.</summary>
  /// <param name="tank">The door's loads, the one dripping first, read as lying on top of the column; empty for none.</param>
  public CupolaBox BoxDue(IReadOnlyList<ItemStack> tank) {
    List<ChargeSegment> stack = StackWith(tank);
    int i = 0;
    int bed = 0;
    for (; i < stack.Count && IsFuelCode(stack[i].Material); i++)
      bed += stack[i].Units;
    int metal = 0;
    for (; i < stack.Count && !IsFuelCode(stack[i].Material); i++)
      metal += stack[i].Units;
    if (i < stack.Count)
      return CupolaBox.None;

    if (bed >= BedCallUnits)
      return
        metal + ItemChargingBox.MetalMeasure
        > BedMeltLimit(tank, CupolaBox.Metal)
        ? CupolaBox.None
        : CupolaBox.Metal;
    return metal > BedMeltLimit(tank) ? CupolaBox.None : CupolaBox.Coke;
  }

  /// <summary>Whether fuel stands over metal that stands on the bed: a coke box laid on the metal, not yet down in the
  /// bed.</summary>
  /// <param name="tank">The door's loads, the one dripping first, read as lying on top of the column; empty for none.</param>
  public bool CokeStandsOverMetal(IReadOnlyList<ItemStack> tank) {
    List<ChargeSegment> stack = StackWith(tank);
    int i = 0;
    for (; i < stack.Count && IsFuelCode(stack[i].Material); i++) { }
    int metalStart = i;
    for (; i < stack.Count && !IsFuelCode(stack[i].Material); i++) { }
    return i > metalStart && i < stack.Count;
  }

  /// <summary>Units of the metal on the bed melted before the flame falls under the melting point, one unit of fuel a
  /// step through <see cref="BlockEntityFurnaceCore.HeatBalanceWithDoor"/> at the last tick's blast, the world's
  /// temperature and the fill, with the <paramref name="called"/> box on top. Each step burns the slice's lowest fuel
  /// and melts its carbon's metal from the slice's lowest; band heat is not read.</summary>
  /// <param name="tank">The door's loads, the one dripping first, read as lying on top of the column; empty for none.</param>
  /// <param name="called">The box laid on top: <see cref="CupolaBox.Coke"/> unless fuel already stands over that
  /// metal; <see cref="CupolaBox.Metal"/> always, a box of <see cref="ItemChargingBox.MetalMeasure"/> units that is
  /// part of that metal when nothing but metal stands above the bed; <see cref="CupolaBox.None"/> for none.</param>
  /// <returns>The units melted, or <see cref="float.PositiveInfinity"/> when all of that metal melts.</returns>
  public float BedMeltLimit(
    IReadOnlyList<ItemStack> tank,
    CupolaBox called = CupolaBox.Coke
  ) {
    List<ChargeSegment> stack = StackWith(tank);
    if (called == CupolaBox.Metal)
      stack.Add(
        new ChargeSegment(
          "pig",
          ItemChargingBox.MetalMeasure,
          ChargeTemperature,
          default
        )
      );
    int first = stack.FindIndex(s => !IsFuelCode(s.Material));
    if (first < 0)
      return float.PositiveInfinity;
    int end = stack.FindIndex(first, s => IsFuelCode(s.Material));
    if (end < 0) {
      end = stack.Count;
      if (called == CupolaBox.Coke)
        stack.Add(
          new ChargeSegment(
            "coke",
            ItemChargingBox.ItemMeasure
              * ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock),
            ChargeTemperature,
            default
          )
        );
    }

    var units = new float[stack.Count];
    var carbon = new float?[stack.Count];
    float fill = 0f;
    for (int k = 0; k < stack.Count; k++) {
      fill += units[k] = stack[k].Units;
      if (IsFuelCode(stack[k].Material))
        carbon[k] = CarbonPerUnit(stack[k].Material);
    }
    float doorTopLoss = OpenDoorTopLoss;
    float blastTemp = _lastHeatBalance.BlastSupplied
      ? _lastHeatBalance.BlastTemp
      : _ambientTemp;
    float temp = BlownIn ? _internalTemp : _ironMeltingPoint;
    float supply = BlownIn ? _lastBlastSupplyFrac : 1f;
    float melted = 0f;
    while (true) {
      float iron = 0f;
      float flux = 0f;
      float fuel = 0f;
      int slice = 0;
      float depth = 0f;
      for (; slice < stack.Count && depth < RacewayDepthUnits; slice++) {
        float take = Math.Min(units[slice], RacewayDepthUnits - depth);
        depth += take;
        Accumulate(
          stack[slice] with {
            Units = (int)MathF.Round(take),
          },
          carbon[slice],
          ref iron,
          ref flux,
          ref fuel
        );
      }

      temp = HeatBalanceWithDoor(
        new BurdenMix(iron, flux, fuel),
        supply,
        blastTemp,
        (int)fill,
        NaturalDraughtAt(temp, StackHeightMetres, DamperOpen, Venting),
        doorTopLoss
      ).TProcess;
      if (temp < _ironMeltingPoint)
        return melted;

      int burn = FirstIn(carbon, units, slice, fuel: true);
      if (burn < 0)
        return melted;
      float burned = Math.Min(1f, units[burn]);
      units[burn] -= burned;
      fill -= burned;

      float melt =
        burned
        * carbon[burn]!.Value
        * IiexValues.CupolaMetalPerCarbonUnit
        * MeltSpeedFactorAt(temp);
      while (melt > 0f) {
        int k = FirstIn(carbon, units, slice, fuel: false);
        if (k < 0)
          break;
        float taken = Math.Min(melt, units[k]);
        units[k] -= taken;
        melt -= taken;
        fill -= taken;
        if (k >= first && k < end)
          melted += taken;
      }

      bool left = false;
      for (int k = first; k < end && !left; k++)
        left = units[k] > 0f;
      if (!left)
        return float.PositiveInfinity;
    }
  }

  /// <inheritdoc/>
  protected override string? BedProblemLine =>
    BedBurningOff ? Lang.Get(IiexLang.CupolaInfoBeddeep) : null;

  /// <inheritdoc/>
  protected override float? BedBoxesShown => BedBoxes;

  /// <inheritdoc/>
  protected override bool BoardBoxDue =>
    BoxDue(ChargeDoorEntity?.TankLoads ?? []) != CupolaBox.None;

  /// <summary>Once blown in and no box due: coke coming down into the bed when coke stands over the metal, else the
  /// shaft holding all the bed can melt.</summary>
  protected override string? BoardWaitLine {
    get {
      IReadOnlyList<ItemStack> tank = ChargeDoorEntity?.TankLoads ?? [];
      if (!BlownIn || BoxDue(tank) != CupolaBox.None)
        return null;
      return Lang.Get(
        CokeStandsOverMetal(tank)
          ? IiexLang.CupolaInfoCokedown
          : IiexLang.CupolaInfoRundown
      );
    }
  }

  // The cupola's one column, bottom first, with the door's loads laid on top, the one dripping first.
  private List<ChargeSegment> StackWith(IReadOnlyList<ItemStack> tank) {
    var stack = new List<ChargeSegment>();
    foreach (ChargeColumn column in ShaftColumns.Values)
      stack.AddRange(column.Segments);
    foreach (ItemStack load in tank)
      if (
        load is { StackSize: > 0 }
        && load.Collectible?.Code?.ToShortString() is { Length: > 0 } material
      )
        stack.Add(
          new ChargeSegment(
            material,
            load.StackSize * ChargeUnitsOf(load),
            ChargeTemperature,
            Burden.Read(load)
          )
        );
    return stack;
  }

  // The lowest band of the first `slice` bands still holding units, of fuel or of anything else; -1 for none. `carbon`
  // is null at a band that is not fuel.
  private static int FirstIn(
    float?[] carbon,
    float[] units,
    int slice,
    bool fuel
  ) {
    for (int k = 0; k < slice; k++)
      if (units[k] > 0.001f && carbon[k].HasValue == fuel)
        return k;
    return -1;
  }

  #endregion

  #region Construction

  /// <summary>Both parts want their courses ironed and the two laid courses want their lining and irons, one kind of
  /// iron on all nine courses. A part's line stands at its own cell; a laid brick names its missing lining before the
  /// irons, and a cell of a built part's unlined course names the lining.</summary>
  protected override string? UnfinishedReason(BlockPos at) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    if (at.Equals(Pos))
      return CupolaCourse.IronLine(
          blocks,
          Pos,
          0,
          CupolaHearthLayout.IronCourses
        ) ?? PartToLineText(at);
    if (ChargeDoorEntity is { } door && at.Equals(door.Pos))
      return CupolaCourse.IronLine(blocks, Pos, door.Pos.Y - Pos.Y)
        ?? PartToLineText(at);

    int course = at.Y - Pos.Y;
    int x = at.X - Pos.X;
    int z = at.Z - Pos.Z;
    if (
      !LiningFurnace.Cupola.Levels.Contains(course)
      || Math.Max(Math.Abs(x), Math.Abs(z)) != 1
    )
      return PartToLineText(at);
    Block block = blocks.GetBlock(at);
    if (!CupolaCourse.IsBrick(block))
      return null;
    if (
      !LiningCourse.IsLining(block)
      && LiningFurnace
        .Cupola.CellsOf(course)
        .Any(c => c.Pos.X == x && c.Pos.Z == z)
    )
      return ToLineText();
    return BrickUnhoop.Worn(blocks, at) == CourseIron.None
      ? CupolaCourse.IronLine(blocks, Pos)
      : null;
  }

  /// <inheritdoc/>
  /// <remarks>Bands on a furnace that wears one already, hoops otherwise.</remarks>
  public void FitRemaining() {
    bool banded = CupolaCourse.Kind(Api.World.BlockAccessor, Pos).Banded;
    CourseIron[] offered = banded
      ? [CourseIron.Band, CourseIron.SmallBand]
      : [CourseIron.Hoop, CourseIron.ThinHoop];
    for (int course = 0; course < CupolaHearthLayout.IronCourses; course++)
      PartIronClick.Fit(this, Pos.UpCopy(course), offered);
    if (IsConstructed)
      foreach (int course in HearthLining.Levels)
        Line(course);
    if (ChargeDoorEntity is not { } door)
      return;
    // Upwards: the chimney's upper course takes no iron over a bare lower one.
    for (int up = 0; door.Carries(door.Pos.UpCopy(up)); up++)
      PartIronClick.Fit(door, door.Pos.UpCopy(up), offered);
    if (door.IsConstructed)
      foreach (int course in ((ILinedPart)door).Lining.Levels)
        door.Line(course);
  }

  private string? PartToLineText(BlockPos at) =>
    IsConstructed && PartLining.IsBare(this, Pos, at)
    || ChargeDoorEntity is { IsConstructed: true } door
      && PartLining.IsBare(door, door.Pos, at)
      ? ToLineText()
      : null;

  private string? ToLineText() {
    (int bare, int total) = LiningCourse.ToLine(
      Api.World.BlockAccessor,
      Pos,
      LiningFurnace.Cupola
    );
    (int hearthBare, int hearthTotal) = LiningCourse.ToLine(this);
    int topTotal = LiningFurnace.CupolaTops[0].Courses;
    int topBare = ChargeDoorEntity is { } door
      ? LiningCourse.ToLine(door).Bare
      : topTotal;
    bare += hearthBare + topBare;
    return bare > 0
      ? Lang.Get(IiexLang.BfInfoToline, bare, total + hearthTotal + topTotal)
      : null;
  }

  /// <inheritdoc/>
  protected override void BuildInfo(
    StringBuilder sb,
    FurnaceTapHole? tap,
    bool board
  ) {
    base.BuildInfo(sb, tap, board);
    if (ToLineText() is { } line)
      sb.AppendLine(line);
    if (CupolaCourse.IronLine(Api.World.BlockAccessor, Pos) is { } irons)
      sb.AppendLine(irons);
  }

  private readonly PartLining _lining = new(CupolaHearthLayout.LinedCourses);

  /// <summary>The lined courses of the hearth part as a mask, see
  /// <see cref="CupolaHearthLayout.LinedCourses"/>.</summary>
  public int LinedCourses => _lining.Lined;

  LiningFurnace ILinedPart.Lining => HearthLining;

  private LiningFurnace HearthLining =>
    LiningFurnace.CupolaHearths[SideAngle / 90];

  /// <inheritdoc/>
  int? ILinedPart.CourseAt(BlockPos cell) =>
    IsConstructed ? PartLining.CourseAt(this, Pos, cell) : null;

  /// <inheritdoc/>
  public bool IsLined(int course) => _lining.IsLined(course);

  /// <inheritdoc/>
  public void Line(int course) {
    if (_lining.Line(course))
      MarkDirty(true);
  }

  private void LineOldBuild() {
    if (Api != null)
      _lining.LineOldBuild(IsConstructed);
  }

  private int _hoops;
  private int _bands;

  /// <summary>The hooped courses of the hearth part, one bit a course: bit c is the course c cells above the
  /// principal. Saved with the part.</summary>
  public int Hoops => _hoops;

  /// <summary>The banded courses of the hearth part, a mask as <see cref="Hoops"/>.</summary>
  public int Bands => _bands;

  /// <inheritdoc/>
  public IReadOnlyList<BlockPos> Course(BlockPos cell) {
    int course = cell.Y - Pos.Y;
    if (course is < 0 or >= CupolaHearthLayout.IronCourses)
      return [];
    List<BlockPos> cells = course == 0 ? [Pos.Copy()] : [];
    foreach (FillerCellSpec c in BlockCupolaHearth.Footprint)
      if (c.Y == course)
        cells.Add(ExOrientation.GlobalPos(Pos, c.X, c.Y, c.Z, SideAngle));
    return cells;
  }

  /// <inheritdoc/>
  public CourseIron IronAt(BlockPos cell) {
    int course = cell.Y - Pos.Y;
    return Wears(_hoops, course) ? CourseIron.Hoop
      : Wears(_bands, course) ? CourseIron.Band
      : CourseIron.None;
  }

  /// <inheritdoc/>
  /// <remarks>A finished part takes the wide band or the wide hoop at no cost, one kind on the whole
  /// furnace.</remarks>
  public CourseAnswer Asks(BlockPos cell, CourseIron iron) =>
    Course(cell).Count == 0
      ? new(
        iron is CourseIron.Hoop or CourseIron.ThinHoop
          ? ItemHoop.NothingToHoopCode
          : ItemBand.NothingToBandCode
      )
      : new(
        CupolaCourse.PartRefusal(
          Api.World.BlockAccessor,
          Pos,
          IsConstructed,
          IronAt(cell),
          iron
        )
      );

  /// <inheritdoc/>
  /// <remarks>An iron other than the wide band, the wide hoop or none is ignored.</remarks>
  public void Set(BlockPos cell, CourseIron iron) {
    if (
      iron is not (CourseIron.None or CourseIron.Band or CourseIron.Hoop)
      || Course(cell).Count == 0
    )
      return;
    int bit = 1 << (cell.Y - Pos.Y);
    _hoops = iron == CourseIron.Hoop ? _hoops | bit : _hoops & ~bit;
    _bands = iron == CourseIron.Band ? _bands | bit : _bands & ~bit;
    MarkDirty(true);
  }

  /// <inheritdoc/>
  public string? KeepsIron(BlockPos cell) => null;

  private static bool Wears(int mask, int course) => (mask >> course & 1) == 1;

  /// <summary>Besides the charge and the built stages, a survival player's break returns one hoop or band for
  /// each course wearing one, whole, and one refractory brick for each lined face of its lined courses.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    if (byPlayer?.WorldData.CurrentGameMode == EnumGameMode.Creative)
      return;
    for (int course = 0; course < CupolaHearthLayout.IronCourses; course++)
      if (
        CourseIrons.ItemCode(IronAt(Pos.UpCopy(course))) is { } code
        && Api.World.GetItem(new AssetLocation(code)) is { } item
      )
        Api.World.SpawnItemEntity(new ItemStack(item), Pos.ToVec3d());
    foreach (ItemStack lining in BlockBandedBrick.LiningDrops(Api.World, Pos))
      Api.World.SpawnItemEntity(lining, Pos.ToVec3d());
  }

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>Whether every stage of the hearth part is built; a part whose block declares no construction counts as built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>The index of the hearth part's last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the hearth is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  /// <summary>How the north tuyere is drawn, <see cref="HearthPartStages.Riveted"/> or
  /// <see cref="HearthPartStages.Cast"/>; null until its stage is built.</summary>
  public string? TuyereNorth =>
    HearthPartStages.TuyereKind(
      this,
      HearthPartStages.TuyereNorthKey,
      CupolahearthLayout.Stages.NorthTuyere
    );

  /// <summary>How the south tuyere is drawn, as <see cref="TuyereNorth"/>.</summary>
  public string? TuyereSouth =>
    HearthPartStages.TuyereKind(
      this,
      HearthPartStages.TuyereSouthKey,
      CupolahearthLayout.Stages.SouthTuyere
    );

  /// <summary>Whether the next stage takes <paramref name="stack"/> by hand, with no tool.</summary>
  public bool TakesHeld(ItemStack? stack) =>
    stack is not null && Construction?.NextStageTakesBlock(stack) == true;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (Construction is { } construction)
      construction.EntityDrawsShape = true;
    LineOldBuild();
    LiningCourse.ClaimCorners(api, Pos, LiningFurnace.Cupola);
    if (api.Side == EnumAppSide.Server)
      RegisterGameTickListener(_ => EndStalePours(), 1000);
    else
      IronHole.Build();
  }

  public override void OnBlockRemoved() {
    LiningCourse.ReleaseCorners(Api, Pos);
    IronHole.Dispose();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    LiningCourse.ReleaseCorners(Api, Pos);
    IronHole.Dispose();
    base.OnBlockUnloaded();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    CupolaSlagHole.Rewrite(tree);
    AlphaCommon.Rewrite(tree, "brick1", "game:refractorybrick-fired-tier1");
    base.FromTreeAttributes(tree, worldForResolving);
    HearthTuyereKeys.Read(tree, Construction);
    _lining.Read(tree);
    LineOldBuild();
    if (Api?.Side == EnumAppSide.Client)
      IronHole.Refresh();
  }

  private void EndStalePours() => IronHole.EndStalePour();

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    int courses = (1 << CupolaHearthLayout.IronCourses) - 1;
    state.Int("hoops", () => _hoops, v => _hoops = v & courses);
    state.Int("bands", () => _bands, v => _bands = v & courses);
    _lining.Declare(state);
    IronHole.Declare(state, "iron");
  }

  private FurnaceTapHole? _ironHole;

  private int SideAngle => ExOrientation.AngleFromSide(Block.Variant["side"]);

  private float HoleTurnRad => (SideAngle + 270) % 360 * GameMath.DEG2RAD;

  /// <summary>The iron tap's spout in its cell's shape frame, its metal run from the hearth's end of the tap-hole.</summary>
  public static readonly MoltenSpout IronSpout = new(
    new Vec3f(8f, 2.5f, 22.5f),
    -2f,
    2f,
    1f,
    new Vec3f(8f, 2f, 0f)
  );

  /// <inheritdoc/>
  public override IReadOnlyList<BlockPos> TapGlowCells => [IronHole.Pos];

  /// <summary>The iron tap's hole, in the layout cell at (-1, 1, 0); plugged on a newly built hearth.</summary>
  public FurnaceTapHole IronHole =>
    _ironHole ??= new FurnaceTapHole(
      this,
      ExOrientation.GlobalPos(Pos, -1, 1, 0, SideAngle),
      IronSpout,
      HoleTurnRad,
      () => ExOrientation.RotateFacing(BlockFacing.EAST, SideAngle),
      () => this
    );

  /// <inheritdoc/>
  protected override (FurnaceTapHole Iron, FurnaceTapHole? Slag)? Taps =>
    IsConstructed ? (IronHole, null) : null;

  /// <summary>The hole of the tap at <paramref name="cell"/>.</summary>
  /// <param name="cell">A world cell.</param>
  /// <returns>The iron hole when the cell is its own; null for any other cell.</returns>
  public FurnaceTapHole? HoleAt(BlockPos cell) =>
    cell.Equals(IronHole.Pos) ? IronHole : null;

  /// <inheritdoc/>
  public override IFurnaceTap? TapAt(BlockPos pos) => HoleAt(pos);

  // Static mesh whose contents change: drawn through OnTesselation with a per-block-entity element set.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Construction is not { } construction || Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);

    ITexPositionSource source = construction.PaidTextureSource(
      tesselator,
      out string paidKey
    );
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        MeshKey + "|" + paidKey,
        () => BuildHearthMesh(tesselator, source)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);

    // True suppresses the default block mesh.
    return true;
  }

  /// <summary>The key the hearth's mesh is cached under: the built stage, the two tuyeres paid, the irons on the
  /// courses, the iron tap's plug and the lined courses.</summary>
  internal string MeshKey =>
    $"{Stage}|{TuyereNorth}|{TuyereSouth}|{_hoops}|{_bands}|{IronHole.IsPlugged}|{LinedCourses}";

  /// <inheritdoc/>
  protected override string? DrawnKey => MeshKey;

  /// <summary>The shape elements the hearth part draws for its built stages, the tuyeres paid, the irons on the
  /// courses, the plug standing in the iron tap and the lined courses.</summary>
  internal string[] DrawnElements() =>
    CupolaHearthLayout.DrawnElements(
      Stage,
      TuyereNorth,
      TuyereSouth,
      IronHole.IsPlugged,
      _hoops,
      _bands,
      LinedCourses
    );

  private MeshData? BuildHearthMesh(
    ITesselatorAPI tesselator,
    ITexPositionSource source
  ) {
    if (
      ExMeshCache.LoadShape(Api, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;

    tesselator.TesselateShape(
      "block shape",
      ExShapeElements.Pruned(shape, DrawnElements()),
      out MeshData mesh,
      source
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  #endregion

  #region Structure geometry

  /// <summary>The stack's top, structure-local: 10, raised by the top part's further chimney courses. 9 with no top part,
  /// and on a part still in its old form with a bare top course.</summary>
  public override int ChimneyTopY =>
    ChargeDoorEntity is { } part
      ? (
        part.IsGrown || part.IronAt(part.Pos.UpCopy(3)) != CourseIron.None
          ? 10
          : 9
      ) + part.ChimneyCourses
      : 9;

  /// <summary>How far the cap's brim reaches from the shaft's axis, in blocks.</summary>
  public const float HatBrimRadius = 1.06f;

  /// <summary>How high the cap's brim stands over the stack's top, in blocks.</summary>
  public const float HatBrimHeight = 0.375f;

  /// <summary>Without a cap the shaft furnace's own mouth. Under a cap four mouths over the stock surface at the throat's
  /// centre, one a side, each flame ending inside the stack's top, and its smoke leaving under the brim.</summary>
  public override IReadOnlyList<ThroatMouth> ThroatMouths() {
    if (ChargeDoorEntity is not { CapStands: true })
      return base.ThroatMouths();
    BlockPos top = GlobalOf(new Vec3i(0, ChimneyTopY, 0));
    double ends = top.Y - 0.05;
    double surface = Math.Min(StockSurfaceY(), ends - 0.3);
    const float life = 0.6f;
    float speed = (float)(
      (ends - (surface + 0.3)) / (life * GapVent.LifeFactor)
    );
    return
    [
      .. BlockFacing.HORIZONTALS.Select(side => new ThroatMouth(
        new Vec3d(top.X + 0.3, surface, top.Z + 0.3),
        new Vec3d(top.X + 0.7, surface + 0.3, top.Z + 0.7),
        new Vec3f(0f, speed * 0.8f, 0f),
        new Vec3f(0f, speed, 0f),
        life,
        Gravity: 0f,
        Vent: new GapVent(
          new Vec3d(top.X + 0.5, top.Y, top.Z + 0.5),
          side,
          HatBrimRadius,
          HatBrimHeight
        )
      )),
    ];
  }

  // Structure-local in the core's north frame (Origin(-1,-1)); must land on the shaft-column glyph 'c'.

  /// <summary>Structure-local centre of the single shaft column.</summary>
  protected override Vec3i ShaftCentre => new(0, 3, 0);

  #endregion
}
