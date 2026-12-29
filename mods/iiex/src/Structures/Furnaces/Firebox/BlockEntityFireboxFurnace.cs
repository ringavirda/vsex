using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Firebox;

/// <summary>
/// A furnace whose fire is a firebox beside the work rather than a burden column over it; runs on natural
/// draught, so <see cref="RequiresBlast"/> is false.
/// </summary>
public abstract class BlockEntityFireboxFurnace : BlockEntityFurnaceCore {
  #region Draught

  // Natural draught; nothing to blow.
  protected override bool RequiresBlast => false;

  // A hearth's drawing marks no tuyere or gas outlet; both role queries answer empty.

  // The drawn stack, read off the role cells when ScanForOutlets runs; until then read afresh.
  private (float HeightM, float RunM)? _stack;

  private (float HeightM, float RunM) DrawnStack() {
    if (_stack is { } cached)
      return cached;

    var flue = LocalCellsWithRole(FurnaceCellRoles.Flue);
    var fire = LocalCellsWithRole(FurnaceCellRoles.Firebox);
    if (flue.Count == 0 || fire.Count == 0)
      return (0f, 0f);

    int top = flue.Max(c => c.Y) + 1;
    int foot = fire.Min(c => c.Y);
    var lowest = flue.OrderBy(c => c.Y).First();
    int run = fire.Min(f =>
      Math.Abs(f.X - lowest.X) + Math.Abs(f.Z - lowest.Z)
    );
    return (top - foot, run);
  }

  /// <summary>Height in m of the drawn stack: from the lowest <see cref="FurnaceCellRoles.Firebox"/> cell to the top of the highest <see cref="FurnaceCellRoles.Flue"/> cell, a cell being 1 m. Zero with no flue cell.</summary>
  protected override float StackHeightMetres => DrawnStack().HeightM;

  /// <summary>Horizontal run in m from the nearest firebox cell to the lowest flue cell. Zero with no flue cell.</summary>
  protected override float FlueRunMetres => DrawnStack().RunM;

  /// <summary>Stack height in m the furnace is rated at, as opposed to <see cref="StackHeightMetres"/> standing now.</summary>
  public virtual float RatedStackHeightMetres => StackHeightMetres;

  /// <summary>The damper regulating the stack, at the cell over <see cref="StackTopCell"/>; null when none stands there.</summary>
  protected IStackDamper? Cap { get; private set; }

  /// <summary>The work door, whose opening spills the stack's pull into the room.</summary>
  protected BlockEntityChargeDoor? Door { get; private set; }

  /// <summary>The bed the work stands on, at <c>ShaftCentre</c>; null until the structure completes.</summary>
  protected BlockEntityFurnacePart? HearthPart { get; private set; }

  protected override bool DamperOpen =>
    (Cap ?? CapAtStackTop())?.IsOpen ?? true;

  /// <summary>The highest cell of the flue, where the smoke leaves; null with no flue cell.</summary>
  protected virtual BlockPos? StackTopCell =>
    CellsWithRole(FurnaceCellRoles.Flue) is { Count: > 0 } flue
      ? flue.Aggregate((a, b) => b.Y > a.Y ? b : a)
      : null;

  // The client never scans for outlets, so it finds the damper where the stack ends.
  /// <summary>The damper over <see cref="StackTopCell"/>, looked up in the world; null when none stands there.</summary>
  protected virtual IStackDamper? CapAtStackTop() =>
    Api is null || StackTopCell is not { } top
      ? null
      : BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityStackDamper>(
        Api.World,
        top.UpCopy()
      );

  protected override bool Venting => (Door ?? DoorAtCell())?.IsVenting ?? false;

  // The client never scans for outlets, so it finds the door at its drawn cell.
  private BlockEntityChargeDoor? DoorAtCell() =>
    Api is null || DoorCell is not { } local
      ? null
      : BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityChargeDoor>(
        Api.World,
        GlobalOf(local)
      );

  /// <summary>The shared ledger with a stall line that names what holds the chamber down: the open main door, the shut damper, or the fuel.</summary>
  protected override HeatBalanceLedgerKeys LedgerKeys =>
    HeatLedgerKeys with {
      HeatStall =
        Venting ? IiexLang.BfInfoHeatstallVenting
        : !DamperOpen ? IiexLang.BfInfoHeatstallDamped
        : IiexLang.BfInfoHeatstallFuel,
    };

  /// <summary>Resolves the damper and the door alongside the outlets, on the same schedule as the taps.</summary>
  protected override void ScanForOutlets() {
    base.ScanForOutlets();
    _stack = null;
    _stack = DrawnStack();

    if (Api is null) {
      Cap = null;
      Door = null;
      HearthPart = null;
      return;
    }

    // Each part may stand as a filler of another's footprint or of its own; the lookup takes the principal.
    Cap = CapAtStackTop();
    Door = DoorAtCell();
    // ShaftCentrePos already applies rotation; do not hand-rotate here.
    HearthPart =
      BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityFurnacePart>(
        Api.World,
        ShaftCentrePos
      );
  }

  /// <summary>Where this hearth's work door stands, in structure-local coordinates; hand-declared like <c>ShaftCentre</c>.</summary>
  protected virtual Vec3i? DoorCell => new(-2, 1, 1);

  #endregion

  #region Flame and smoke

  private const int FlameIntervalMs = 150;

  /// <summary>Seconds a lick over the grate lives.</summary>
  internal const float FlameLife = 0.9f;

  // m/s: the quickest a lick climbs off the coal.
  private const float FlameRise = 0.5f;

  // m: the grate's edge a lick keeps clear of, and the sideways run it has inside that edge.
  private const double LickInset = 0.1;
  private const float LickSway = 0.05f;

  // m a spark of ExParticles.FireSparks flies in its 0.1 s: up at 4 m/s, every way at 3 m/s off a still fire and
  // at 1 m/s along the draught off a blown one, which starts over this air.
  private const double SparkRise = 0.4;
  private const double StillSparkInset = 0.32;
  private const double BlownSparkInset = 0.12;
  private const float BlownAir = 0.15f;

  /// <summary>Half the damper plate's side (m): the drawn plate is 18 x 18 voxels, centred on the bore.</summary>
  internal const double DamperPlateHalfWidthM = 9.0 / 16.0;

  /// <summary>Height (m) of the shut plate's underside over the floor of the cell above the bore: 0.5 voxel.</summary>
  internal const double DamperPlateRestM = 0.5 / 16.0;

  /// <summary>How far (m) the open clip lifts the plate: 4.2671 voxels at its held frame.</summary>
  internal const double DamperPlateLiftM = 4.2671 / 16.0;

  /// <summary>The drawn plate's thickness (m): 1 voxel.</summary>
  internal const double DamperPlateThicknessM = 1.0 / 16.0;

  /// <summary>Width (m) of the smoke's spawn strip outside each plate edge.</summary>
  internal const double SmokeRingWidthM = 2.0 / 16.0;

  /// <summary>Sideways speed range (m/s) of the smoke leaking round the shut plate.</summary>
  internal const float SmokeRingOutMinSpeed = 0.1f;
  internal const float SmokeRingOutMaxSpeed = 0.4f;

  /// <summary>Share of the open stack's rising speed the smoke keeps under a shut plate; the same quantity hangs closer
  /// over the stack.</summary>
  internal const float DampedRise = 0.5f;

  /// <summary>The near-black smoke of a fire starved by the shut damper.</summary>
  internal static readonly int DampedSmoke = ColorUtil.ToRgba(240, 25, 25, 25);

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(_ => EmitFlame(), FlameIntervalMs);
  }

  /// <summary>While the fire is lit, flame licking up off the coal of every grate and along <see cref="BridgeLicks"/> toward the foot of the stack, with the fuel bed's ember sparks over one grate a call at the air the draught draws through it, and, where a stack stands, smoke at the stack top in a quantity that follows the open stack's <see cref="DraughtShare"/>: out under the open damper's plate, and round a shut one slower, in <see cref="DampedSmoke"/>. Client only.</summary>
  internal void EmitFlame() {
    if (Api is null || !IsLit)
      return;

    IReadOnlyList<BlockPos> flue = CellsWithRole(FurnaceCellRoles.Flue);
    IReadOnlyList<BlockPos> fire = CellsWithRole(FurnaceCellRoles.Firebox);
    if (flue.Count == 0 || fire.Count == 0 || StackTopCell is not { } top)
      return;

    CoalSurface[] coal = [.. CoalSurfaces()];
    foreach (CoalSurface surface in coal)
      Lick(RiseOff(surface, coal.Length));
    foreach (FlameLick lick in BridgeLicks)
      Lick(lick);
    if (coal.Length > 0)
      Spark(coal[_sparkGrate++ % coal.Length]);

    float height = StackHeightMetres;
    if (height <= 0f)
      return;
    float share = GameMath.Clamp(
      DraughtShare(_internalTemp, height, true, Venting),
      0f,
      1f
    );
    float quantity = 1f + 3f * share;
    if ((Cap ?? CapAtStackTop()) == null) {
      SpawnStackSmoke(
        new Vec3d(top.X + 0.3, top.Y + 0.6, top.Z + 0.3),
        new Vec3d(top.X + 0.7, top.Y + 1.0, top.Z + 0.7),
        new Vec3f(-0.1f, 0.5f, -0.1f),
        new Vec3f(0.1f, 1.2f, 0.1f),
        quantity,
        ExParticles.Smoke
      );
      return;
    }

    if (DamperOpen) {
      float quarter = quantity / 4f * PlumeQuads.Scale(StackSmokeMaxSize);
      foreach (BlockFacing side in BlockFacing.HORIZONTALS)
        new GapVent(
          new Vec3d(top.X + 0.5, top.Y + 1, top.Z + 0.5),
          side,
          DamperPlateHalfWidthM,
          DamperPlateRestM + DamperPlateLiftM
        ).Smoke(Api.World, ExParticles.Smoke, quarter * 0.5f, quarter);
      return;
    }

    // Under the shut plate the smoke leaks round its edge: four strips, each thrown outward and up, sharing the
    // quantity.
    double centreX = top.X + 0.5;
    double centreZ = top.Z + 0.5;
    double low = top.Y + 1 + DamperPlateRestM;
    double high = low + DamperPlateThicknessM;
    double inner = DamperPlateHalfWidthM;
    double outer = inner + SmokeRingWidthM;
    float share4 = quantity / 4f;
    (double x0, double z0, double x1, double z1, int ox, int oz)[] strips =
    [
      (-outer, -outer, outer, -inner, 0, -1),
      (-outer, inner, outer, outer, 0, 1),
      (-outer, -inner, -inner, inner, -1, 0),
      (inner, -inner, outer, inner, 1, 0),
    ];
    foreach (var (x0, z0, x1, z1, ox, oz) in strips)
      SpawnStackSmoke(
        new Vec3d(centreX + x0, low, centreZ + z0),
        new Vec3d(centreX + x1, high, centreZ + z1),
        new Vec3f(
          ox * SmokeRingOutMinSpeed,
          0.5f * DampedRise,
          oz * SmokeRingOutMinSpeed
        ),
        new Vec3f(
          ox * SmokeRingOutMaxSpeed,
          1.2f * DampedRise,
          oz * SmokeRingOutMaxSpeed
        ),
        share4,
        DampedSmoke
      );
  }

  private void SpawnStackSmoke(
    Vec3d min,
    Vec3d max,
    Vec3f minVel,
    Vec3f maxVel,
    float quantity,
    int color
  ) =>
    Spawn(
      color,
      min,
      max,
      minVel,
      maxVel,
      quantity * 0.5f,
      quantity,
      2.5f,
      -0.04f,
      0.6f,
      StackSmokeMaxSize,
      1.5f,
      0
    );

  // Blocks, before PlumeQuads caps it.
  private const float StackSmokeMaxSize = 1.6f;

  // The grate the next call sparks over.
  private int _sparkGrate;

  /// <summary>The licks that carry the flame off the grate, through the opening over the bridge and down to the work.
  /// None by default.</summary>
  internal virtual IEnumerable<FlameLick> BridgeLicks => [];

  /// <summary>Structure-local height (m) of the lowest masonry over the grate; by default one open cell stands over the
  /// firebox.</summary>
  internal virtual double ChamberTop =>
    LocalCellsWithRole(FurnaceCellRoles.Firebox).Max(c => c.Y) + 2;

  /// <summary>Fewest and most licks a call off all the grates together, before <see cref="PlumeQuads.Cap"/>.</summary>
  protected virtual (float Min, float Max) GrateLicks => (1f, 1.5f);

  /// <summary>The part of the plan the grate at <paramref name="cell"/> covers, structure-local.</summary>
  protected virtual (double X0, double Z0, double X1, double Z1) GratePlan(
    Vec3i cell
  ) => (cell.X, cell.Z, cell.X + 1, cell.Z + 1);

  // m, over the floor of the grate's cell: a course is drawn 2 voxels high and the first starts 2 voxels up.
  private const double CourseHeight = 2.0 / 16.0;

  /// <summary>The fuel standing on each grate that holds any; a fireplace bed beside a grate is not one.</summary>
  internal IEnumerable<CoalSurface> CoalSurfaces() {
    foreach (var (cell, beds) in FireboxCellBeds()) {
      if (
        beds?.Find(b => b is not BEBehaviorSecondFuelBed)
        is not { Units: > 0 } bed
      )
        continue;
      Vec3i local = LocalOf(cell);
      var (x0, z0, x1, z1) = GratePlan(local);
      yield return new CoalSurface(
        x0,
        z0,
        x1,
        z1,
        local.Y + CourseHeight * (1 + bed.LayerCount)
      );
    }
  }

  // The climb and the quad's size shrink with the room over the coal.
  private FlameLick RiseOff(CoalSurface coal, int grates) {
    const double start = 0.04;
    float room = (float)(ChamberTop - coal.Y - start);
    float rise = GameMath.Clamp((room - 0.03f) / FlameLife, 0f, FlameRise);
    float size = GameMath.Clamp(2f * room, 0.1f, 0.6f);
    return new FlameLick(
      new Vec3d(coal.X0 + LickInset, coal.Y + 0.02, coal.Z0 + LickInset),
      new Vec3d(coal.X1 - LickInset, coal.Y + start, coal.Z1 - LickInset),
      new Vec3f(-LickSway, Math.Min(0.1f, rise), -LickSway),
      new Vec3f(LickSway, rise, LickSway),
      FlameLife,
      GrateLicks.Min / grates,
      GrateLicks.Max / grates,
      size,
      GameMath.Clamp(2f * room - size, 0f, 0.6f)
    );
  }

  private void Spark(CoalSurface coal) {
    float air = DraughtShare(
      _internalTemp,
      StackHeightMetres,
      DamperOpen,
      Venting
    );
    double inset = air > BlownAir ? BlownSparkInset : StillSparkInset;
    double y = Math.Min(coal.Y + 0.02, ChamberTop - SparkRise - 0.04);
    var (min, max) = WorldBox(
      new Vec3d(coal.X0 + inset, y, coal.Z0 + inset),
      new Vec3d(coal.X1 - inset, y + 0.02, coal.Z1 - inset)
    );
    ExParticles.FireSparks(Api!.World, min, max, air);
  }

  private void Lick(FlameLick lick) {
    var (min, max) = WorldBox(lick.Min, lick.Max);
    Vec3f a = WorldDirection(lick.MinVelocity);
    Vec3f b = WorldDirection(lick.MaxVelocity);
    Spawn(
      ExParticles.GlowSpark,
      min,
      max,
      new Vec3f(Math.Min(a.X, b.X), a.Y, Math.Min(a.Z, b.Z)),
      new Vec3f(Math.Max(a.X, b.X), b.Y, Math.Max(a.Z, b.Z)),
      lick.MinQuantity,
      lick.MaxQuantity,
      lick.Life,
      0f,
      Math.Min(0.3f, lick.MaxSize),
      lick.MaxSize,
      lick.Growth,
      128
    );
  }

  // The structure turns about the middle of the core's cell.
  private (Vec3d Min, Vec3d Max) WorldBox(Vec3d min, Vec3d max) {
    BlockPos core = GlobalOf(new Vec3i(0, 0, 0));
    Vec3f a = WorldDirection(
      new Vec3f((float)min.X - 0.5f, 0f, (float)min.Z - 0.5f)
    );
    Vec3f b = WorldDirection(
      new Vec3f((float)max.X - 0.5f, 0f, (float)max.Z - 0.5f)
    );
    return (
      new Vec3d(
        core.X + 0.5 + Math.Min(a.X, b.X),
        core.Y + min.Y,
        core.Z + 0.5 + Math.Min(a.Z, b.Z)
      ),
      new Vec3d(
        core.X + 0.5 + Math.Max(a.X, b.X),
        core.Y + max.Y,
        core.Z + 0.5 + Math.Max(a.Z, b.Z)
      )
    );
  }

  private Vec3f WorldDirection(Vec3f local) {
    BlockPos core = GlobalOf(new Vec3i(0, 0, 0));
    BlockPos x = GlobalOf(new Vec3i(1, 0, 0)).SubCopy(core);
    BlockPos z = GlobalOf(new Vec3i(0, 0, 1)).SubCopy(core);
    return new Vec3f(
      local.X * x.X + local.Z * z.X,
      local.Y,
      local.X * x.Z + local.Z * z.Z
    );
  }

  private void Spawn(
    int color,
    Vec3d min,
    Vec3d max,
    Vec3f minVel,
    Vec3f maxVel,
    float minQuantity,
    float maxQuantity,
    float life,
    float gravity,
    float minSize,
    float maxSize,
    float growth,
    byte glow
  ) {
    PlumeQuads.Cap(ref minQuantity, ref maxQuantity, ref minSize, ref maxSize);
    PlumeQuads.Spawn(
      Api!.World,
      color,
      min,
      max,
      minVel,
      maxVel,
      minQuantity,
      maxQuantity,
      life,
      gravity,
      minSize,
      maxSize,
      new EvolvingNatFloat(
        EnumTransformFunction.LINEAR,
        glow > 0 ? -200f : -80f
      ),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, growth),
      glow
    );
  }

  #endregion

  #region Firebox charge

  /// <summary>A firebox never holds layered charge; sealed so a leaf cannot opt into the shaft's charge model.</summary>
  protected sealed override bool ShaftHoldsLayeredCharge => false;

  // A firebox refuses nothing: a fuel bed only makes flame and has no burden to recognise.

  /// <summary>Each <see cref="FurnaceCellRoles.Firebox"/> cell with the beds it stands for: a cell of a
  /// <see cref="BlockEntityPuddlingFirebox"/> part, found through its filler, gives both of the part's beds at the
  /// part's first cell and none at its others; any other cell gives the <see cref="BEBehaviorFuelBed"/> it holds
  /// itself, or null when it holds none.</summary>
  private List<(BlockPos Cell, List<BEBehaviorFuelBed>? Beds)> FireboxCellBeds() {
    var cells = new List<(BlockPos, List<BEBehaviorFuelBed>?)>();
    var parts = new HashSet<BlockEntityPuddlingFirebox>();
    foreach (BlockPos cell in FireboxCells) {
      if (
        BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
          Api.World,
          cell
        ) is { } part
      ) {
        cells.Add(
          (
            cell,
            parts.Add(part)
              ? [.. part.Behaviors.OfType<BEBehaviorFuelBed>()]
              : []
          )
        );
        continue;
      }
      cells.Add(
        (
          cell,
          Api
            .World.BlockAccessor.GetBlockEntity(cell)
            ?.GetBehavior<BEBehaviorFuelBed>()
            is { } bed
            ? [bed]
            : null
        )
      );
    }
    return cells;
  }

  /// <summary>The branch's charge walk: every <see cref="BEBehaviorFuelBed"/> bed this hearth's <see cref="FurnaceCellRoles.Firebox"/> cells stand for, by <see cref="FireboxCellBeds"/>.</summary>
  protected override object CollectCharge() {
    var beds = new List<(BlockPos pos, BEBehaviorFuelBed bed)>();
    foreach (var (cell, cellBeds) in FireboxCellBeds())
      foreach (BEBehaviorFuelBed bed in cellBeds ?? [])
        beds.Add((cell, bed));
    return beds;
  }

  /// <summary>Game hours the fuel in the beds lasts at the present draught; 0 while the fire is out, the beds are empty
  /// or the stack draws nothing.</summary>
  public float FuelHoursLeft() {
    float drawn = FuelDrawKgPerHour(
      _internalTemp,
      StackHeightMetres,
      DamperOpen,
      Venting
    );
    if (!Lit || drawn <= 0f)
      return 0f;
    float held = BedsOf(CollectCharge())
      .Sum(b =>
        b.bed.Units > 0 ? b.bed.Units * FuelItemMassKg(b.bed.FuelCode) : 0f
      );
    return Math.Max(0f, held - Fuel.OwedKg) / drawn;
  }

  /// <summary>Appends how long the fuel lasts, or nothing when <see cref="FuelHoursLeft"/> is 0.</summary>
  /// <param name="sb">The block info being written.</param>
  public void AppendFuelHours(StringBuilder sb) {
    if (FuelHoursLeft() is > 0f and var hours)
      sb.AppendLine(Lang.Get(IiexLang.FireboxFuelHours, hours));
  }

  /// <summary>The handle type <see cref="CollectCharge"/> hands out.</summary>
  private static List<(BlockPos pos, BEBehaviorFuelBed bed)> BedsOf(
    object chargeHandle
  ) => (List<(BlockPos pos, BEBehaviorFuelBed bed)>)chargeHandle;

  /// <summary>Reads the firebox; reports as pure fuel, with no burden fraction.</summary>
  protected override int ReadChargeMix(
    object chargeHandle,
    out bool isFull,
    out BurdenMix mix,
    out int rejectedCount
  ) {
    int count = 0;
    foreach (var (_, bed) in BedsOf(chargeHandle))
      count += bed.Units;

    isFull = count >= ChargeCapacityUnits;
    mix = new BurdenMix(0f, 0f, count);
    // Nothing is refused: a firebox takes any fuel.
    rejectedCount = 0;
    return count;
  }

  /// <summary>Whether any of the fire's sources has heat to catch from.</summary>
  protected override bool TryIgniteCharge(object chargeHandle) =>
    Fire.HasHeat(SourcesOf(chargeHandle));

  /// <summary>The beds the fire burns as one, and the fuel drawn from them but not yet burnt.</summary>
  internal FuelBeds Fuel { get; } = new(FuelItemMassKg);

  /// <summary>What the fire burns, in the order drawn on, each once: the beds of <paramref name="chargeHandle"/>
  /// as one, then every <see cref="IFurnaceHeat"/> that is a block entity or a behaviour in a
  /// <see cref="FurnaceCellRoles.Firebox"/> cell, or on the principal of a filler there.</summary>
  private IReadOnlyList<IFurnaceHeat> SourcesOf(object chargeHandle) {
    Fuel.Beds = [.. BedsOf(chargeHandle).Select(b => b.bed)];
    var sources = new List<IFurnaceHeat> { Fuel };
    foreach (BlockPos cell in FireboxCells) {
      BlockEntity? standing = Api.World.BlockAccessor.GetBlockEntity(cell);
      AddSources(sources, standing);
      if (standing is BlockEntityStructureFiller { Principal: { } principal })
        AddSources(sources, Api.World.BlockAccessor.GetBlockEntity(principal));
    }
    return sources;
  }

  private static void AddSources(
    List<IFurnaceHeat> sources,
    BlockEntity? entity
  ) {
    if (entity is null)
      return;
    foreach (
      IFurnaceHeat source in entity
        .Behaviors.Cast<object>()
        .Prepend(entity)
        .OfType<IFurnaceHeat>()
    )
      if (!sources.Contains(source))
        sources.Add(source);
  }

  // Share of the last ask the sources met, 0 to 1; not saved.
  private float _share = 1f;

  protected sealed override float FireShare => _share;

  /// <summary>The firebox's state is derived from <see cref="Lit"/>, the sources and the chamber each tick.</summary>
  protected sealed override bool DerivesState => true;

  private readonly Fire _fire = new();

  /// <summary>Whether the fire has caught and not gone out since.</summary>
  public bool Lit => _fire.Lit;

  /// <summary>Whether a flame held on a bed would light the fire: the furnace is unlit, complete and unchoked, and some source has heat.</summary>
  public bool CanIgnite =>
    !Lit && StructureComplete && !IsChoked && TryIgniteCharge(CollectCharge());

  /// <summary>The in-game error code naming why a held flame is refused for a reason other than the fire being lit or no source having heat; null when no such gate holds.</summary>
  public virtual string? IgniteRefusal =>
    Lit ? null
    : !StructureComplete ? IgniteRefusals.Incomplete
    : IsChoked ? IgniteRefusals.Choked
    : null;

  /// <summary>The not-lit line: the exhaust choke, the gate refusing a flame, a source with heat waiting for a flame, or none waiting for fuel.</summary>
  protected sealed override void AppendNotLitInfo(StringBuilder sb) {
    if (IsChoked)
      sb.AppendLine(Lang.Get("iiex:bf-info-exhaustfull"));
    else if (IgniteRefusal is { } refusal)
      sb.AppendLine(Lang.Get(IgniteRefusals.Info(refusal)));
    else
      sb.AppendLine(
        Lang.Get(
          Fire.HasHeat(SourcesOf(CollectCharge()))
            ? IiexLang.FireboxInfoLight
            : IiexLang.FireboxInfoEmpty
        )
      );
  }

  /// <summary>Unused: <see cref="AppendNotLitInfo"/> speaks for the unlit firebox.</summary>
  protected sealed override void AppendReadyInfo(StringBuilder sb) { }

  /// <summary>Lights the fire from a held flame at any fill, raising the chamber to <see cref="BlockEntityFurnaceCore.IgnitionTemp"/> when it is cooler.</summary>
  /// <returns>False when <see cref="CanIgnite"/> is false.</returns>
  public bool TryIgnite() {
    if (!CanIgnite || !_fire.TryLight(SourcesOf(CollectCharge())))
      return false;
    _share = 1f;
    _internalTemp = Math.Max(_internalTemp, IgnitionTemp);
    MarkDirty(true);
    return true;
  }

  /// <summary>The fire catches from the chamber alone once it is at <see cref="CatchTemp"/>, with no flame held to it.
  /// After the sources met none of an ask it does so only from a bed with fuel, or once no source has had heat.</summary>
  protected sealed override bool TryLight(object chargeHandle) {
    if (
      Lit
      || !StructureComplete
      || IsChoked
      || _internalTemp < CatchTemp
      || !TryIgniteCharge(chargeHandle)
      || (_share <= 0f && !Fuel.HasHeat)
      || !_fire.TryLight(SourcesOf(chargeHandle))
    )
      return false;
    _share = 1f;
    return true;
  }

  /// <summary>Going out ends the burn along with everything else it ends.</summary>
  protected override void ExtinguishResidue() {
    _fire.GoOut(SourcesOf(CollectCharge()));
    base.ExtinguishResidue();
  }

  protected sealed override FurnaceState DeriveState(object chargeHandle) {
    IReadOnlyList<IFurnaceHeat> sources = SourcesOf(chargeHandle);
    _fire.Show(sources);
    bool heat = Fire.HasHeat(sources);
    if (!heat)
      _share = 1f;
    if (!Lit || !heat || _share <= 0f)
      return FurnaceState.Idle;

    // A breached furnace keeps burning but can never be re-lit.
    if (!StructureComplete && State == FurnaceState.Idle)
      return FurnaceState.Idle;

    return AtMeltingTemperature(chargeHandle)
      ? FurnaceState.Melting
      : FurnaceState.Firing;
  }

  /// <summary>Asks the fire's sources for the heat the stack draws for over <paramref name="span"/> game hours: the draught's share of the rated fire, and its kilograms of fuel.</summary>
  protected sealed override void SpendFuel(object chargeHandle, float span) {
    var ask = new HeatAsk(
      DraughtShare(_internalTemp, StackHeightMetres, DamperOpen, Venting)
        * span,
      FuelDrawKgPerHour(_internalTemp, StackHeightMetres, DamperOpen, Venting)
        * span
    );
    _share = Fire.Burn(SourcesOf(chargeHandle), ask);
  }

  /// <summary>This machine's own rule over a fuel its bed already burns (<see cref="BEBehaviorFuelBed.Burns"/>): not a coal too low-rank for a metallurgical heat.</summary>
  public virtual bool AcceptsFireboxFuel(ItemStack? stack) =>
    !IsLowRank(stack?.Collectible?.Code?.ToString());

  /// <summary>Whether <paramref name="stack"/> is fuel a fire with no bed takes: fuel-hot at the default, and not a coal too low-rank for a metallurgical heat.</summary>
  public static bool TakesAsFuel(ItemStack? stack) =>
    BEBehaviorFuelBed.IsFuel(stack)
    && !IsLowRank(stack?.Collectible?.Code?.ToString());

  /// <summary>Low-rank, high-moisture, high-ash coal that cannot carry a metallurgical heat.</summary>
  private static bool IsLowRank(string? code) =>
    FuelBedRegistry.For(code)?.As == FuelKind.Lignite;

  /// <summary>Tells <paramref name="player"/> why this machine turned down a stack that burns hot enough to be firebox fuel.</summary>
  public virtual void RefuseFireboxFuel(IServerPlayer? player) =>
    player?.SendIngameError("iiex-firebox-refused");

  /// <summary>Puts the bed out by burning most of it off, keeping <c>BfBurnoutFuelRetainedBottom</c> as salvage.</summary>
  protected override void BurnOutCharge() {
    foreach (var (_, bed) in BedsOf(CollectCharge())) {
      if (bed.Units <= 0)
        continue;
      int keep = (int)(bed.Units * IiexValues.BfBurnoutFuelRetainedBottom);
      bed.Consume(bed.Units - keep);
    }
  }

  #endregion

  #region Tunables

  /// <summary>Zero: unused on this branch, whose campaign ends when the beds are spent.</summary>
  protected sealed override float MaxFuelBurnHours => 0f;

  /// <summary>Zero on this branch: the label follows the chamber's temperature with no delay.</summary>
  protected sealed override float MeltStartDelayHours => 0f;

  // Melt cadence is shared across the furnace machine, not set per hearth; only the temperatures differ.
  protected override float MeltIntervalHours =>
    IiexValues.FireboxMeltIntervalHours;

  /// <summary>Cells the drawing marks <see cref="FurnaceCellRoles.Firebox"/>.</summary>
  protected int FireboxCellCount =>
    LocalCellsWithRole(FurnaceCellRoles.Firebox).Count;

  /// <summary>A firebox fires when its own cells are loaded; capacity is geometry rather than a constant. Each
  /// cell counts the beds it stands for by <see cref="FireboxCellBeds"/>: a bed that states its own capacity counts
  /// that, any other bed and a cell with no bed count <see cref="IiexConfig.FireboxMixPerCell"/>. With no world,
  /// every cell counts <see cref="IiexConfig.FireboxMixPerCell"/>.</summary>
  protected sealed override int ChargeCapacityUnits {
    get {
      if (Api is null || Pos is null)
        return FireboxCellCount * IiexValues.FireboxMixPerCell;
      int total = 0;
      foreach (var (_, beds) in FireboxCellBeds())
        total +=
          beds?.Sum(b =>
            b.HasOwnCapacity ? b.CellCapacity : IiexValues.FireboxMixPerCell
          ) ?? IiexValues.FireboxMixPerCell;
      return total;
    }
  }

  /// <summary>A share of the bed rather than the shaft's flat value, sized to the loaded firebox.</summary>
  protected sealed override int DisruptionMixFloor =>
    (int)(ChargeCapacityUnits * IiexValues.FireboxDisruptionFloorFraction);

  /// <summary>A bed charge or a few pots, not a descending column of cold ore.</summary>
  protected override float ChargeLossFull => IiexValues.FireboxChargeLossFull;

  /// <summary>The bridge between the fire and the work; a firebox whose work sits in the bed itself overrides this to zero.</summary>
  protected override float TransferLoss => IiexValues.ReverberatoryTransferLoss;

  #endregion

  #region Serialization

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    _fire.Declare(state, "fireboxLit");
    Fuel.Declare(state, "bedBurnOwed");
  }

  #endregion

  #region HUD

  /// <summary>A lit firebox furnace reads Firing whatever the heat; Melting is never shown.</summary>
  protected override FurnaceState StateShown =>
    State == FurnaceState.Melting ? FurnaceState.Firing : State;

  /// <summary>A firebox furnace has no blast or melt line: the heat balance stops at the chamber and its threshold.</summary>
  protected override bool ShowsHeatBalance => false;

  protected override bool ShowsMeltRate => false;

  protected override bool ShowsMeltProgress => false;

  /// <summary>The line a naturally-aspirated furnace needs: what the stack is pulling, and the draught's causes.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) =>
    AppendDraughtInfo(sb);

  /// <summary>The draught line, and the damper and door lines that explain a weak one.</summary>
  /// <param name="sb">The block info being written.</param>
  public void AppendDraughtInfo(StringBuilder sb) {
    sb.AppendLine(
      Lang.Get(
        IiexLang.BfInfoDraught,
        (int)Math.Round(StackHeadPa(_internalTemp, StackHeightMetres)),
        (int)StackHeightMetres,
        (int)
          Math.Round(
            DraughtShare(_internalTemp, StackHeightMetres, DamperOpen, Venting)
              * 100f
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
