using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>
/// The charging door of a shaft furnace's tunnel head: the shared burden tank and drip, behind a sheet
/// shutter that a lever lifts on its chain. The tank drips only while the shutter is up.
/// </summary>
[BlockEntityRegister]
public class BlockEntityTunnelDoor
  : BlockEntityChargeHopper,
    IControlStates,
    ICourseIron,
    ILinedPart,
    IClaimedCells,
    ICellSelection {
  /// <summary>The synced key of the shutter's bit.</summary>
  public const string OpenKey = "open";

  /// <summary>Fuel boxes a round at a blast furnace.</summary>
  public const int CokeBoxesPerRound = 1;

  /// <summary>Burden boxes a coke round at a blast furnace lays after its fuel box.</summary>
  public const int BurdenBoxesPerRound = 5;

  /// <summary>Burden boxes a round lays after a box of <paramref name="fuelCode"/>: coke's
  /// <see cref="BurdenBoxesPerRound"/> scaled by the fuel's burn per unit against coke's, so charcoal is 3.</summary>
  /// <param name="fuelCode">The fuel's item code; null or any fuel but charcoal reads as coke.</param>
  public static int BurdenBoxesFor(string? fuelCode) {
    float rate =
      FuelBedRegistry.For(fuelCode)?.As == FuelKind.Charcoal
        ? IiexValues.BfFuelPerUnitCharcoal
        : IiexValues.BfFuelPerUnitCoke;
    return Math.Max(
      1,
      (int)Math.Round(BurdenBoxesPerRound * IiexValues.BfFuelPerUnitCoke / rate)
    );
  }

  // Boxes tipped into the round so far; 0 at its start.
  [Persist("tipped")]
  private int _tipped;

  /// <summary>Whether the fuel box is due. At a cupola the bed calls it (<see cref="BlockEntityCupolaFurnace.BoxDue"/>,
  /// with this door's load); elsewhere the round runs its coke boxes, then its burden boxes, and every box tipped in, in
  /// turn or not, moves it on; a blast furnace's bed comes first (<see cref="BedBoxesLeft"/>), outside the round.</summary>
  public bool CokeDue =>
    Furnace is BlockEntityCupolaFurnace cupola
      ? cupola.BoxDue(TankLoads) == CupolaBox.Coke
      : BedBoxesLeft > 0 || _tipped % RoundLength < CokeBoxesPerRound;

  // The code of the last fuel box tipped, whose ratio the round's burden boxes follow.
  [Persist("lastfuel")]
  private string? _lastFuel;

  private int RoundLength => CokeBoxesPerRound + BurdenBoxesFor(_lastFuel);

  /// <summary>Coke boxes a blast furnace's bed still needs before the round starts; 0 at any other furnace, once the
  /// furnace is blown in or once every column holds charge.</summary>
  public int BedBoxesLeft =>
    Furnace is BlockEntityShaftFurnace shaft and not BlockEntityCupolaFurnace
      ? shaft.BedBoxesLeft
      : 0;

  // The fuel boxes tipped since the last burden or metal box before them; a fuel box after burden starts the count at 1.
  [Persist("droppedfuel")]
  private int _droppedFuel;

  // The burden or metal boxes tipped since the last fuel box.
  [Persist("droppedburden")]
  private int _droppedBurden;

  /// <summary>Fuel boxes tipped in this round: the run of them since the last burden or metal box before it began.
  /// Each <see cref="ItemChargingBox.ItemMeasure"/> fuel items charged by hand count as one.</summary>
  public int DroppedFuelBoxes => _droppedFuel;

  // Units of hand-charged metal not yet counted as a metal box.
  [Persist("droppedunits")]
  private int _droppedUnits;

  // Hand-charged fuel items not yet counted as a coke box.
  [Persist("droppedcoke")]
  private int _droppedCoke;

  /// <summary>Burden or metal boxes tipped in since the last fuel box; each
  /// <see cref="ItemChargingBox.MetalMeasure"/> units of metal charged by hand count as one.</summary>
  public int DroppedBurdenBoxes => _droppedBurden;

  // Whether the front of the tank is bed; with no "rounditems" in the save, all of the tank is.
  [Persist("bedload")]
  private bool _bedLoad;

  // Items at the back of the tank, behind the bed, that belong to the charging rounds; 0 while the tank holds no bed.
  [Persist("rounditems")]
  private int _roundItems;

  /// <inheritdoc/>
  protected override bool LaysBed => _bedLoad && TankCount > _roundItems;

  /// <inheritdoc/>
  protected override void BeforeDeposit(int items) {
    bool called = BedBoxesLeft > 0;
    bool behindBed = !called && LaysBed;
    _bedLoad = called || behindBed;
    _roundItems = behindBed ? _roundItems + items : 0;
  }

  /// <inheritdoc/>
  protected override void BeforeBoxTipped(ItemStack load) {
    int left = BedBoxesLeft;
    _bedBoxTipped = left > 0;
    if (left <= 0)
      _bedBoxesTotal = 0;
    else if (_bedBoxesTotal < left)
      _bedBoxesTotal = left;
  }

  // Boxes the bed called when its first box tipped, kept through the bed; 0 before that, and cleared by the first box tipped after the bed is laid.
  [Persist("bedtotal")]
  private int _bedBoxesTotal;

  /// <summary>Boxes the whole bed calls: the count when its first box tipped, held to the end of the bed, or the live <see cref="BedBoxesLeft"/> before any box has tipped. Cleared by the first box tipped after the bed is laid.</summary>
  public int BedBoxesTotal => Math.Max(_bedBoxesTotal, BedBoxesLeft);

  // Whether the box being tipped was called by the bed, judged before its load counts in the tank.
  private bool _bedBoxTipped;

  /// <inheritdoc/>
  protected override void OnBoxTipped(ItemStack load) {
    bool fuel = BlockEntityFurnaceCore.IsFuelStack(load);
    if (fuel)
      _lastFuel = load.Collectible?.Code?.ToShortString();
    if (!_bedBoxTipped)
      _tipped = (_tipped + 1) % RoundLength;
    if (!fuel)
      _droppedBurden++;
    else {
      _droppedFuel = _droppedBurden > 0 ? 1 : _droppedFuel + 1;
      _droppedBurden = 0;
      _droppedUnits = 0;
    }
  }

  /// <summary>True at a cupola for anything it charges, metal or fuel.</summary>
  protected override bool TakesByHand(ItemStack stack) =>
    Furnace is BlockEntityCupolaFurnace cupola && cupola.IsChargeItem(stack);

  /// <inheritdoc/>
  protected override void OnTakenByHand(ItemStack item) {
    if (BlockEntityFurnaceCore.IsFuelStack(item)) {
      if (++_droppedCoke >= ItemChargingBox.ItemMeasure) {
        _droppedCoke = 0;
        OnBoxTipped(item);
      }
      return;
    }
    for (
      _droppedUnits += UnitsOf(item);
      _droppedUnits >= ItemChargingBox.MetalMeasure;
      _droppedUnits -= ItemChargingBox.MetalMeasure
    ) {
      _tipped = (_tipped + 1) % RoundLength;
      _droppedBurden++;
    }
  }

  /// <summary>Whether the shutter stands lifted.</summary>
  [Persist(OpenKey)]
  public bool IsOpen { get; private set; }

  /// <inheritdoc/>
  protected override string LangStem => "tunneldoor";

  /// <inheritdoc/>
  public override int Capacity => IiexValues.TunnelDoorCapacity;

  /// <summary>At a cupola, column units: <see cref="Capacity"/> items of fuel; elsewhere <see cref="Capacity"/>.</summary>
  public override int CapacityUnits =>
    Furnace is BlockEntityCupolaFurnace cupola
      ? Capacity * ChargeColumn.FuelUnitsPerItem(cupola.ChargeUnitsPerBlock)
      : Capacity;

  /// <summary>At a cupola, the units the furnace's column counts an item at; elsewhere one.</summary>
  public override int UnitsOf(ItemStack stack) =>
    Furnace is BlockEntityCupolaFurnace cupola
      ? Math.Max(1, cupola.ChargeUnitsOf(stack))
      : 1;

  /// <summary>At a cupola, <see cref="IiexConfig.CupolaDoorDropUnitsPerSecond"/>.</summary>
  protected override int DripUnitsPerSecond =>
    Furnace is BlockEntityCupolaFurnace
      ? Math.Max(1, IiexValues.CupolaDoorDropUnitsPerSecond)
      : base.DripUnitsPerSecond;

  /// <summary>At a cupola, the units the furnace's column counts an item at; elsewhere the box share.</summary>
  protected override double DripCostOf(ItemStack stack) =>
    Furnace is BlockEntityCupolaFurnace
      ? Math.Max(1, UnitsOf(stack))
      : base.DripCostOf(stack);

  /// <summary>True at a cupola, whose metal box holds a mix of scrap.</summary>
  protected override bool QueuesMetal => Furnace is BlockEntityCupolaFurnace;

  /// <summary>False: the door charges a blast furnace or a cupola, which keep real ticks.</summary>
  protected override bool DripsByGameTime => false;

  /// <summary>True: a box tipped out of turn lies where it falls, fuel on fuel included.</summary>
  protected override bool FuelOnFuel => true;

  /// <summary>Whether the door charges a cupola, whose board calls a coke box or a metal box from the bed.</summary>
  public bool ChargesMetal => Furnace is BlockEntityCupolaFurnace;

  /// <inheritdoc/>
  protected override ChargeHeap.Surface? HeapSurface => ChargeHeap.Plate;

  /// <summary>True: the door takes only full charging boxes, and what <see cref="TakesByHand"/> names.</summary>
  protected override bool TakesBoxesOnly => true;

  /// <inheritdoc/>
  protected override bool Dripping => IsOpen;

  /// <inheritdoc/>
  protected override string? DepositRefusal =>
    IsOpen ? null : "iiex-tunneldoor-shut";

  /// <summary>The state of the shutter's door control, and of the controls whose boxes follow a course's
  /// finish (<see cref="BlockShaftTop.CourseState"/>).</summary>
  /// <returns>Null for any other id.</returns>
  public ControlState? StateOf(string controlId) =>
    controlId != TunnelDoorVerbs.DoorControl
      ? (Block as BlockShaftTop)?.CourseState(this, controlId)
    : IsOpen ? ControlState.Open
    : ControlState.Shown;

  /// <summary>Lifts the shutter when shut and lets it down when open.</summary>
  public void Toggle() {
    IsOpen = !IsOpen;
    MarkDirty(true);
    ApplyPose();
  }

  #region Frame

  /// <summary>The courses strapped with a hoop: bit i is the course i cells above the principal.</summary>
  [Persist("hoops")]
  public int HoopMask { get; private set; }

  /// <summary>The courses strapped with a band: bit i is the course i cells above the principal.</summary>
  [Persist("bands")]
  public int BandMask { get; private set; }

  // The brick paid for the chimney's two courses: empty when nothing was paid, null where none was recorded.
  [Persist("chimney7")]
  private string? _chimney7;

  [Persist("chimney8")]
  private string? _chimney8;

  private const int LowerChimney = 2;
  private const int UpperChimney = 3;

  /// <summary>The brick recorded for the course <paramref name="course"/> cells above the principal.</summary>
  /// <returns>Its item code; empty when the course was ironed for nothing; null where none is recorded.</returns>
  internal string? PaidBrick(int course) =>
    course switch {
      LowerChimney => _chimney7,
      UpperChimney => _chimney8,
      _ => null,
    };

  /// <summary>Records the brick paid for the chimney course holding <paramref name="cell"/>, and takes it as the
  /// part's kind where the part has none; server only.</summary>
  /// <param name="code">The brick's item code; empty when nothing was paid.</param>
  internal void StorePaid(BlockPos cell, string code) {
    switch (cell.Y - Pos.Y) {
      case LowerChimney:
        _chimney7 = code;
        break;
      case UpperChimney:
        _chimney8 = code;
        break;
      default:
        return;
    }
    if (code != "" && Construction?.StoredVariant(PartBrick.Key) == null)
      Construction?.StoreVariant(PartBrick.Key, code);
    MarkDirty(true);
  }

  /// <summary>Whether the cap is set on the part.</summary>
  [Persist("cap")]
  public bool IsCapped { get; private set; }

  /// <inheritdoc/>
  public IReadOnlyList<FillerCell> ClaimedCells =>
    StackCells(ChimneyCourses, IsCapped);

  // The cells over the drawn chimney that its further courses and the cap take.
  private IReadOnlyList<FillerCell> StackCells(int courses, bool capped) =>
    (Block as BlockShaftTop)?.StackCells(this, courses, capped) ?? [];

  // Claims the stack's cells, all or none, and lays the standing ones to the boxes the stack has now, a refused
  // claim's too. `asked`: a player laid the stack and the land claims were asked for him.
  private bool LayStack(bool asked = false) {
    IReadOnlyList<FillerCell> stack = ClaimedCells;
    bool refused =
      FootprintClaims.Refusing(Api.World, Block, Pos, stack).Count > 0
      || (
        !asked
        && LandClaims.AnyForeign(
          Api.World,
          Pos,
          Unheld(stack).Select(c => c.Pos)
        )
      );
    StructureFillers.PlaceFillers(
      Api.World,
      Pos,
      refused ? stack.Where(HoldsOtherwise) : stack
    );
    return !refused;
  }

  // Whether the part holds the cell with other boxes than the cell's own.
  private bool HoldsOtherwise(FillerCell cell) =>
    Holds(cell)
    && Api.World.BlockAccessor.GetBlockEntity(cell.Pos)
      is BlockEntityStructureFiller { CollisionBoxes: var boxes }
    && !(boxes ?? []).SequenceEqual(cell.CollisionBoxes ?? []);

  private bool Holds(FillerCell cell) =>
    Api?.World.BlockAccessor.GetBlockEntity(cell.Pos)
      is BlockEntityStructureFiller filler
    && Pos.Equals(filler.Principal);

  /// <summary>Those of <paramref name="cells"/> the part does not hold yet.</summary>
  private IEnumerable<FillerCell> Unheld(IEnumerable<FillerCell> cells) =>
    cells.Where(cell => !Holds(cell));

  /// <summary>Whether the cap stands over the stack: set, and its cell over the mouth held by the part. A set cap
  /// without that cell is kept, not drawn, and leaves the stack's one mouth.</summary>
  public bool CapStands =>
    IsCapped
    && (Block as BlockShaftTop)?.CapCell(this) is { } cap
    && Holds(cap);

  internal const string CapBlockedCode = "iiex-cupola-capblocked";

  /// <inheritdoc/>
  /// <remarks>The cap's cells answer each of its boxes.</remarks>
  public Cuboidf[]? SelectionAt(BlockPos cell) {
    if (!IsCapped || Block is not BlockShaftTop top)
      return null;
    foreach (FillerCell cap in top.CapCells(this))
      if (cap.Pos.Equals(cell))
        return cap.CollisionBoxes;
    return null;
  }

  /// <summary>The cells the cap would take besides those the part holds.</summary>
  internal IEnumerable<FillerCell> CapToLay =>
    Unheld((Block as BlockShaftTop)?.CapCells(this) ?? []);

  /// <summary>Why the cap may not be set now, resolved through <c>ingameerror-</c>; changes nothing.</summary>
  /// <param name="player">The player asking, whose land claims bind; null asks none.</param>
  /// <returns>Null when it may; <see cref="CellClaims.Code"/>, which has no such line, when a cell is
  /// claimed.</returns>
  internal string? CapRefusal(IPlayer? player) {
    if (IronAt(Pos.UpCopy(UpperChimney)) == CourseIron.None)
      return "iiex-cupola-capbind";
    if (IsCapped)
      return "iiex-cupola-capon";
    if (StructureFillers.ClaimedCells(Api.World, CapToLay, player).Count > 0)
      return CellClaims.Code;
    return
      (Block as BlockShaftTop)?.CapCells(this) is { } cap
      && FootprintClaims.Refusing(Api.World, Block, Pos, cap).Count > 0
      ? CapBlockedCode
      : null;
  }

  /// <summary>Sets the cap or takes it off and gives its cells back, spending and giving nothing. The caller asks
  /// <see cref="CapRefusal"/> first. Server only.</summary>
  internal void SetCap(bool capped) {
    if (
      !capped
      && IsCapped
      && (Block as BlockShaftTop)?.CapCells(this) is { } cap
    )
      FootprintClaims.Free(Api.World, Pos, cap);
    IsCapped = capped;
    if (capped)
      LayStack(asked: true);
    _claimWait = 0;
    StartGrowing(Api);
    MarkDirty(true);
  }

  /// <summary>Chimney courses built beyond the drawn ones.</summary>
  [Persist("courses")]
  public int ChimneyCourses { get; private set; }

  /// <summary>The cells one more course, and the cap over it on a capped part, would take besides those the part
  /// holds.</summary>
  internal IEnumerable<FillerCell> CourseToLay =>
    Unheld(StackCells(ChimneyCourses + 1, IsCapped));

  /// <summary>Whether the cells of one more course, and of the cap over it on a capped part, are free or held by
  /// the part.</summary>
  internal bool HasCourseRoom =>
    FootprintClaims
      .Refusing(Api.World, Block, Pos, StackCells(ChimneyCourses + 1, IsCapped))
      .Count == 0;

  /// <summary>Puts one course in under the head and claims its cells, spending nothing. Server only.</summary>
  /// <param name="brick">The item code of the brick paid, taken as the part's kind where the part has none; null
  /// when nothing was paid.</param>
  internal void RaiseCourse(string? brick) {
    if (brick != null && Construction?.StoredVariant(PartBrick.Key) == null)
      Construction?.StoreVariant(PartBrick.Key, brick);
    ChimneyCourses++;
    LayStack(asked: true);
    _claimWait = 0;
    StartGrowing(Api);
    MarkDirty(true);
  }

  /// <summary>Takes the top course out of an uncapped part and gives its cells back, giving nothing. Server
  /// only.</summary>
  internal void LowerCourse() {
    if (ChimneyCourses == 0)
      return;
    IReadOnlyList<FillerCell> left = StackCells(ChimneyCourses - 1, false);
    FootprintClaims.Free(
      Api.World,
      Pos,
      [.. ClaimedCells.Where(c => left.All(kept => !kept.Pos.Equals(c.Pos)))]
    );
    ChimneyCourses--;
    LayStack();
    MarkDirty(true);
  }

  /// <summary>What the crowbar gives back next at the head, asked before it comes off: the cap, else one course
  /// with its iron. Item codes with their domain and how many of each; empty when neither stands.</summary>
  internal IReadOnlyList<(string Code, int Count)> Fittings =>
    Block is not BlockShaftTop top ? []
    : IsCapped
      ? top.CapCode is { } cap ? [(cap, 1)]
        : []
    : ChimneyCourses > 0 ? top.CourseReturns(this)
    : [];

  /// <summary>Whether the part holds its block's whole footprint: true from placing, or from the claim of
  /// <see cref="BlockShaftTop.FurtherCells"/>.</summary>
  [Persist("grown")]
  public bool IsGrown { get; private set; }

  // Seconds between two claims of the further cells.
  private const float ClaimSeconds = 3f;

  private float _claimWait;

  private long _growId;

  private bool OwesCells =>
    (!IsGrown && (Block as BlockShaftTop)?.FurtherCells(this) is { Count: > 0 })
    || OwesStack;

  private bool OwesStack => ClaimedCells.Any(cell => !Holds(cell));

  // Whatever sets IsCapped or ChimneyCourses on a live part calls this.
  private void StartGrowing(ICoreAPI api) {
    if (api.Side == EnumAppSide.Server && _growId == 0 && OwesCells)
      _growId = RegisterGameTickListener(Grow, 200);
  }

  private void Grow(float dt) {
    if (!OwesCells) {
      UnregisterGameTickListener(_growId);
      _growId = 0;
      return;
    }
    if ((_claimWait -= dt) > 0)
      return;
    _claimWait = ClaimSeconds;
    bool stackOwed = OwesStack;
    if (
      !IsGrown
      && (Block as BlockShaftTop)?.FurtherCells(this) is { Count: > 0 } cells
      && !LandClaims.AnyForeign(
        Api.World,
        Pos,
        Unheld(cells).Select(c => c.Pos)
      )
      && FootprintClaims.Claim(Api.World, Pos, cells).Count == 0
    ) {
      IsGrown = true;
      // The standing cells take the boxes of the grown form; a block may stand in those over the stack.
      IReadOnlyList<FillerCell> stack = ClaimedCells;
      StructureFillers.PlaceFillers(
        Api.World,
        Pos,
        ((BlockShaftTop)Block)
          .ReservedCellsAt(Api.World, Pos)
          .Where(c => stack.All(own => !own.Pos.Equals(c.Pos)))
      );
      MarkDirty(true);
      Motion?.Refresh();
    }
    if (stackOwed && LayStack())
      MarkDirty(true);
  }

  public override void OnBlockPlaced(ItemStack? byItemStack = null) {
    base.OnBlockPlaced(byItemStack);
    IsGrown = true;
  }

  /// <inheritdoc/>
  public bool Carries(BlockPos cell) => Course(cell).Count > 0;

  /// <inheritdoc/>
  public IReadOnlyList<BlockPos> Course(BlockPos cell) =>
    Block is BlockShaftTop top ? top.CourseCells(Pos, cell) : [];

  /// <inheritdoc/>
  /// <remarks>None for a bare course, and for one marked both hooped and banded.</remarks>
  public CourseIron IronAt(BlockPos cell) {
    int course = cell.Y - Pos.Y;
    bool hooped = (HoopMask & (1 << course)) != 0;
    bool banded = (BandMask & (1 << course)) != 0;
    return hooped != banded && Block is BlockShaftTop top
      ? top.IronReturns(course, hooped)
      : CourseIron.None;
  }

  /// <inheritdoc/>
  public CourseAnswer Asks(BlockPos cell, CourseIron iron) =>
    Block is BlockShaftTop top
      ? top.Takes(this, cell, iron)
      : new(ItemBand.NothingToBandCode);

  /// <inheritdoc/>
  /// <remarks>Ignored where the part has no course. Either hoop marks the hoop mask and either band the band
  /// mask; none clears both.</remarks>
  public void Set(BlockPos cell, CourseIron iron) {
    if (!Carries(cell))
      return;
    int bit = 1 << (cell.Y - Pos.Y);
    switch (iron) {
      case CourseIron.Hoop or CourseIron.ThinHoop:
        HoopMask |= bit;
        break;
      case CourseIron.Band or CourseIron.SmallBand:
        BandMask |= bit;
        break;
      default:
        HoopMask &= ~bit;
        BandMask &= ~bit;
        if (cell.Y - Pos.Y == LowerChimney)
          _chimney7 = null;
        else if (cell.Y - Pos.Y == UpperChimney)
          _chimney8 = null;
        break;
    }
    MarkDirty(true);
    Motion?.Refresh();
  }

  /// <inheritdoc/>
  public string? KeepsIron(BlockPos cell) =>
    (Block as BlockShaftTop)?.KeepsIron(this, cell);

  /// <inheritdoc/>
  public IReadOnlyList<(string Code, int Count)> Returns(BlockPos cell) =>
    (Block as BlockShaftTop)?.Returns(this, cell) ?? [];

  // What the ironed courses cost besides their irons, at the construction's salvage ratio. Reads the iron masks.
  private void DropChimneyBrick() {
    for (int course = 0; course < 32; course++)
      foreach ((string code, int count) in Returns(Pos.UpCopy(course))) {
        int back = GameMath.RoundRandom(
          Api.World.Rand,
          count * IiexValues.RccBrokenDropsRatio
        );
        if (back > 0 && Api.World.GetItem(new AssetLocation(code)) is { } item)
          Api.World.SpawnItemEntity(
            new ItemStack(item, back),
            Pos.ToVec3d().Add(0.5, 0.5, 0.5)
          );
      }
  }

  // The course irons, the further courses whole and the cap.
  private void DropIrons() {
    for (int course = 0; course < 32; course++)
      DropItem(CourseIrons.ItemCode(IronAt(Pos.UpCopy(course))));
    for (int course = 0; course < ChimneyCourses; course++)
      foreach (
        (string code, int count) in (Block as BlockShaftTop)?.CourseReturns(
          this
        ) ?? []
      )
        DropItem(code, count);
    if (IsCapped)
      DropItem((Block as BlockShaftTop)?.CapCode);
  }

  private void DropItem(string? code, int count = 1) {
    if (code != null && Api.World.GetItem(new AssetLocation(code)) is { } item)
      Api.World.SpawnItemEntity(
        new ItemStack(item, count),
        Pos.ToVec3d().Add(0.5, 0.5, 0.5)
      );
  }

  private readonly PartLining _lining = new(CupolaTopLayout.LinedCourses);

  /// <inheritdoc/>
  LiningFurnace ILinedPart.Lining => Lining;

  private LiningFurnace Lining =>
    (Block as BlockShaftTop)?.Lining ?? LiningFurnace.None;

  /// <inheritdoc/>
  int? ILinedPart.CourseAt(BlockPos cell) =>
    IsConstructed ? PartLining.CourseAt(this, Pos, cell) : null;

  /// <inheritdoc/>
  public bool IsLined(int course) => _lining.IsLined(course);

  /// <inheritdoc/>
  public void Line(int course) {
    if (Lining.CellsOf(course).Count > 0 && _lining.Line(course))
      MarkDirty(true);
  }

  // Runs once the construction is read and the API is known.
  private void LineOldBuild() {
    if (Api != null)
      _lining.LineOldBuild(IsConstructed && Lining.Courses > 0);
  }

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    _lining.Declare(state);
  }

  internal MotionSetup FrameSetup() =>
    new() {
      Hidden = () => (Block as BlockShaftTop)?.HiddenGroups(this),
      Textures = () =>
        Api is ICoreClientAPI capi && Construction is { } construction
          ? PartBrick.Worn(construction, capi.Tesselator)
          : null,
    };

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    bool skip = base.OnTesselation(mesher, tesselator);
    if ((Block as BlockShaftTop)?.ExtraMesh(this, tesselator) is { } extra)
      mesher.AddMeshData(extra);
    return skip;
  }

  #endregion

  #region Construction

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>Whether every construction stage is built; an unfinished top part neither opens nor takes a charge. A
  /// door whose block declares no construction counts as built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <inheritdoc/>
  protected override bool ShowsWorkingInfo => IsConstructed;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the part is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  #endregion

  #region Pose

  // The 29 frames of a throw at 30 a second.
  private const float ThrowSeconds = 29f / 30f;

  private BEBehaviorMotion? Motion => GetBehavior<BEBehaviorMotion>();

  private string Clip => IsOpen ? "open" : "closed";

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    LineOldBuild();
    StartGrowing(api);
    if (this.IsOverAir() || Motion is not { } motion)
      return;
    motion.Drive(FrameSetup());
    motion.WarmStages();
    motion.Play(Clip, 0f);
  }

  private void ApplyPose() =>
    Motion?.Throw(Clip, IsOpen ? "closed" : "open", ThrowSeconds);

  /// <summary>Re-poses after the block is exchanged.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Motion?.Refresh();
  }

  // The door tank's charge falls with the part, and a filler cell's break arrives here through the principal.
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (
      Api?.Side == EnumAppSide.Server
      && byPlayer?.WorldData.CurrentGameMode != EnumGameMode.Creative
    ) {
      foreach (ItemStack charge in TankLoads)
        Api.World.SpawnItemEntity(
          charge.Clone(),
          Pos.ToVec3d().Add(0.5, 0.5, 0.5)
        );
      DropChimneyBrick();
      DropIrons();
      foreach (ItemStack brick in BlockBandedBrick.LiningDrops(Api.World, Pos))
        Api.World.SpawnItemEntity(brick, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    }
    base.OnBlockBroken(byPlayer);
  }

  #endregion

  #region Serialization

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasOpen = IsOpen;
    (int hoops, int bands) = (HoopMask, BandMask);
    if ((Block as BlockShaftTop)?.OldBrick is { } old)
      AlphaCommon.Rewrite(tree, old.Key, old.Code);
    (bool wasGrown, int courses) = (IsGrown, ChimneyCourses);
    int lined = _lining.Lined;
    base.FromTreeAttributes(tree, worldForResolving);
    _lining.Read(tree);
    LineOldBuild();
    // Re-pose only on a real change: restarting a clip already running makes the door twitch.
    if (Api?.Side == EnumAppSide.Client && wasOpen != IsOpen)
      ApplyPose();
    if (
      Api?.Side == EnumAppSide.Client
      && (hoops, bands, wasGrown, courses, lined)
        != (HoopMask, BandMask, IsGrown, ChimneyCourses, _lining.Lined)
    )
      Motion?.Refresh();
    if (Api != null)
      StartGrowing(Api);
  }

  #endregion

  #region HUD

  /// <summary>The shaft's loaded courses are listed while the player looks at the tally board's box.</summary>
  protected override bool ShowsShaftChargeInfo(IPlayer? forPlayer) =>
    ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id
    == TunnelDoorVerbs.TallyControl;

  /// <inheritdoc/>
  protected override bool FoldsTankLine =>
    IsConstructed && Furnace is BlockEntityShaftFurnace;

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (IsCapped && !CapStands)
      dsc.AppendLine(Lang.Get("iiex:tunneldoor-cap-noroom"));
    if (
      (
        !IsGrown
        && (Block as BlockShaftTop)?.FurtherCells(this) is { Count: > 0 }
      ) || StackCells(ChimneyCourses, false).Any(cell => !Holds(cell))
    )
      dsc.AppendLine(Lang.Get(IiexLang.TunneldoorChimneyroom));
    if (!IsConstructed)
      return;
    if ((Block as BlockShaftTop)?.IronInfo(this) is { } irons)
      dsc.AppendLine(irons);
    if (
      forPlayer?.CurrentBlockSelection?.Position is { } looked
      && CourseClick.Info(this, looked, forPlayer) is { } course
    )
      dsc.AppendLine(course);
    if (Furnace is BlockEntityShaftFurnace shaft)
      dsc.Append(shaft.InfoText(null, true));
    string shutter = Lang.Get(
      IiexLang.TunneldoorState,
      Lang.Get(IsOpen ? "iiex:chargedoor-open" : "iiex:chargedoor-closed")
    );
    if (Furnace is BlockEntityCupolaFurnace cupola) {
      dsc.AppendLine(
        Lang.Get(
          IiexLang.BfInfoJoined,
          Lang.Get(IiexLang.BfInfoJoined, shutter, TankLine()),
          Lang.Get("iiex:tunneldoor-course")
        )
      );
      dsc.AppendLine(
        Lang.Get(
          cupola.BoxDue(TankLoads) switch {
            CupolaBox.Coke => "iiex:tunneldoor-due-coke",
            CupolaBox.Metal => "iiex:tunneldoor-due-metal",
            _ => "iiex:tunneldoor-due-none",
          }
        )
      );
      dsc.AppendLine(
        Lang.Get("iiex:tunneldoor-dropped-cupola", _droppedBurden)
      );
      return;
    }
    string round =
      BedBoxesLeft > 0
        ? Lang.Get("iiex:tunneldoor-bed-left", BedBoxesLeft, BedBoxesTotal)
        : Lang.Get(
          "iiex:tunneldoor-tally",
          CokeBoxesPerRound,
          BurdenBoxesFor(_lastFuel)
        );
    string due = Lang.Get(
      CokeDue ? "iiex:tunneldoor-due-fuel" : "iiex:tunneldoor-due-burden"
    );
    string dropped = Lang.Get(
      "iiex:tunneldoor-dropped-round",
      _droppedFuel,
      _droppedBurden
    );
    if (Furnace is not BlockEntityShaftFurnace shaftFurnace) {
      dsc.AppendLine(shutter);
      if (Furnace is { } core)
        dsc.AppendLine(
          Lang.Get(IiexLang.BfInfoBurdengrade, Lang.Get(core.BurdenGradeKey))
        );
      dsc.AppendLine(round);
      dsc.AppendLine(due);
      dsc.AppendLine(dropped);
      return;
    }
    dsc.AppendLine(
      Lang.Get(
        IiexLang.BfInfoJoined,
        Lang.Get(IiexLang.BfInfoJoined, shutter, TankLine()),
        round
      )
    );
    dsc.AppendLine(
      Lang.Get(
        IiexLang.BfInfoJoined,
        Lang.Get(
          IiexLang.BfInfoBurdengrade,
          Lang.Get(shaftFurnace.BurdenGradeKey)
        ),
        due
      )
    );
    dsc.AppendLine(
      shaftFurnace.BurnGameHours is { } hours
        ? Lang.Get(IiexLang.BfInfoJoined, dropped, BurnLine(hours))
        : dropped
    );
  }

  private string BurnLine(float gameHours) {
    int perDay =
      Api.World.Calendar?.HoursPerDay > 0
        ? (int)Api.World.Calendar.HoursPerDay
        : 24;
    int total = (int)Math.Round(gameHours);
    return total >= perDay
      ? Lang.Get("iiex:tunneldoor-burn-days", total / perDay, total % perDay)
      : Lang.Get("iiex:tunneldoor-burn-hours", total);
  }

  #endregion
}
