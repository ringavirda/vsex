using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Structures.Furnaces.HollowFire;

/// <summary>The hollow fire: its two door leaves and blast valve, which stay where they are put, the stock lying in
/// its seven places, the coke heap, and the fire that burns the coke and soaks the stock by calendar time.</summary>
[BlockEntityRegister]
public class BlockEntityHollowFire
  : ExBlockEntity,
    IControlStates,
    IBellowsAirReceiver,
    IGlowsWithHeat,
    IRefitHost {
  /// <summary>The synced key of the west leaf's bit, which the <c>westopen</c> and <c>westclosed</c> clips follow.</summary>
  public const string WestKey = "doorWest";

  /// <summary>The synced key of the east leaf's bit, which the <c>eastopen</c> and <c>eastclosed</c> clips follow.</summary>
  public const string EastKey = "doorEast";

  /// <summary>The synced key of the blast valve's bit, which the <c>cockopen</c> and <c>cockclosed</c> clips follow.</summary>
  public const string CockKey = "cockOpen";

  /// <summary>The control ids of the west leaf, the east leaf, their levers, the valve, the coke bed and the bricks in the
  /// cleaning opening, as the plan names them.</summary>
  public const string WestDoorControl = "doorW",
    EastDoorControl = "doorE",
    WestLeverControl = "leverW",
    EastLeverControl = "leverE",
    CockControl = "cock",
    FuelControl = "fuel",
    StoppingControl = "stopping",
    CleanLeafControl = "cleanleaf";

  // The refit's name.
  private const string Flue = "iiex:flue";

  /// <summary>Whether the west leaf stands lifted off the mouth.</summary>
  [Persist(WestKey)]
  public bool WestLifted { get; private set; }

  /// <summary>Whether the east leaf stands lifted off the mouth.</summary>
  [Persist(EastKey)]
  public bool EastLifted { get; private set; }

  /// <summary>Whether the blast valve stands open.</summary>
  [Persist(CockKey)]
  public bool CockOpen { get; private set; }

  /// <summary>Units of the fuel in the heap, up to <see cref="CokeCapacity"/>; burns down while lit. The key is
  /// the one coke was saved under.</summary>
  [Persist("coke")]
  public float Coke { get; private set; }

  [Persist("fuel")]
  private string? _fuel;

  /// <summary>The item code of the fuel in the heap, one kind at a time; coke when none was recorded, as in a world
  /// saved before the heap took other fuels. While the heap is empty it is the kind last burned.</summary>
  public string FuelCode => string.IsNullOrEmpty(_fuel) ? CokeCode : _fuel;

  /// <summary>The burn temperature of <see cref="FuelCode"/>, in C; coke's when the item is not in the game.</summary>
  public float FuelBurnTempC =>
    FuelItem()?.CombustibleProps is { BurnTemperature: > 0 } props
      ? props.BurnTemperature
      : CokeBurnTempC;

  /// <summary>The burn duration of <see cref="FuelCode"/>, in seconds a unit; coke's when the item is not in the
  /// game.</summary>
  public float FuelBurnS =>
    FuelItem()?.CombustibleProps is { BurnDuration: > 0f } props
      ? props.BurnDuration
      : CokeBurnS;

  /// <summary>The name of the fuel in the heap, as its item shows it.</summary>
  public string FuelName =>
    FuelItem() is { } item ? new ItemStack(item).GetName() : FuelCode;

  private Item? FuelItem() => Api?.World.GetItem(new AssetLocation(FuelCode));

  private readonly Fire _fire = new();
  private readonly ExSoundLoop _burnLoop = new(ExSounds.Fire, 0.5f);

  /// <summary>Whether the coke burns.</summary>
  public bool Lit => _fire.Lit;

  /// <summary>The blast the bellows' strokes have left, in vanilla's extra-oxygen unit.</summary>
  [Persist("stroke")]
  public float Stroke { get; private set; }

  [Persist("lastHours")]
  private double _lastHours;

  /// <summary>The blast the main gives, in vanilla's extra-oxygen unit; 0 while no main feeds the fire. Synced to the
  /// client; the entity is marked dirty when it changes.</summary>
  [Persist("mainBlast")]
  public float MainBlast {
    get => _mainBlast;
    set {
      if (_mainBlast == value)
        return;
      _mainBlast = value;
      MarkDirty();
    }
  }

  private float _mainBlast;

  /// <summary>The fire's resistance on a blast main, kPa per (m3/s)^2: one cold-blast tuyere's, the coke furnace's
  /// <see cref="IiexValues.BfBlastDemandKCoke"/> for its two tuyeres times (2 / 1)^2.</summary>
  public static float MainK => IiexValues.BfBlastDemandKCoke * 4f;

  /// <summary>The free air in m3/s that <see cref="MainK"/> passes at the twin-tub blower's ceiling gauge,
  /// <see cref="IiexValues.TwinTubBlowerCeilingKPa"/>: the flow of full blast.</summary>
  public static float MainNeedM3s =>
    BlastOperatingPoint.CapacityM3s(MainK, IiexValues.TwinTubBlowerCeilingKPa);

  private bool _onMain;
  private AirPort? _air;

  /// <summary>The blast the fire burns at: the larger of the bellows' and the main's.</summary>
  public float Blast => Math.Max(Stroke, MainBlast);

  /// <summary>Whether the finished flue stands on the fire.</summary>
  public bool HasFlue =>
    Construction?.RefitStateOf(Flue) == ExRefitState.Complete;

  private bool _stoppingOut;

  /// <summary>Whether the door of the cleaning opening stands open; never before the last stage.</summary>
  public bool StoppingOut => _stoppingOut && IsConstructed;

  // The open door passes air only where a flue draws at it.
  private bool AirInFront => StoppingOut && HasFlue;

  private float? _stackShare;
  private FlueRun? _run;

  /// <summary>Whether the flue reaches a finished stack and has no open end, as the server last found it.</summary>
  public bool OnStack => _stackShare is not null && HasFlue;

  /// <summary>The share of its full draught the stack gives the fire, 0 to 1; 0 while <see cref="OnStack"/> is false, and while the
  /// fire is unlit.</summary>
  public float StackShare => OnStack ? _stackShare!.Value : 0f;

  /// <summary>The air through the fire in vanilla's extra-oxygen unit, of the blast and the stack
  /// (<see cref="AirOf"/>).</summary>
  public float X => AirOf(Blast, StackShare, AirInFront);

  /// <summary>Whether the fire's smoke comes out at its doors and out of its flue: lit, and not <see cref="OnStack"/>.</summary>
  internal bool SmokesHere => Lit && !OnStack;

  /// <summary>Whether half the blast blows sparks out of the clear cleaning opening.</summary>
  internal bool SparksInFront => Lit && AirInFront && Blast > 0f;

  /// <summary>The air through the fire, 0 (still) to 1 (<see cref="HollowFireLayout.MaxBlast"/>), the share the
  /// fire's sparks and smoke are drawn at.</summary>
  internal float Air => Math.Clamp(X / HollowFireLayout.MaxBlast, 0f, 1f);

  private readonly List<ItemStack>[] _layers = NewLayers();

  // The seat numbering the saved stock carries; stock saved without it takes the first seats of its place, in the
  // order of its stored seats.
  private const int SeatVersion = 2;

  // The seat each piece of _layers lies in, index for index, in rising seat order.
  private readonly List<int>[] _slots =
  [
    .. Enumerable.Range(0, Places).Select(_ => new List<int>()),
  ];

  private static List<ItemStack>[] NewLayers() {
    var layers = new List<ItemStack>[Places];
    for (int i = 0; i < Places; i++)
      layers[i] = [];
    return layers;
  }

  // Game hours a dying stroke is stepped by while a span is advanced.
  private const double StrokeStepHours = 0.01;

  // Game-clock milliseconds between fire ticks.
  private const int TickMs = 500;

  /// <summary>The piece lying in <paramref name="place"/>, if any; the top one where pieces are laid in layers.</summary>
  public ItemStack? StockIn(Place place) =>
    _layers[(int)place] is { Count: > 0 } layers ? layers[^1] : null;

  /// <summary>The pieces lying in <paramref name="place"/>, the bottom layer first; empty when none lies.</summary>
  public IReadOnlyList<ItemStack> LayersIn(Place place) => _layers[(int)place];

  /// <summary>The fire's temperature at its air on its fuel, in C; a damped fire's while both leaves are shut
  /// with no air.</summary>
  public float FireC => FireTempC(X, LeavesShut, FuelBurnTempC);

  private bool LeavesShut => !WestLifted && !EastLifted;

  #region Construction

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>Whether every construction stage is built; an unfinished fire takes no stock or coke, does not light and
  /// moves neither leaf nor valve. A fire whose block declares no construction counts as built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>Whether the fire is built and no refit of it is begun. Until then it takes no stock, fuel, light or
  /// blast; its leaves and valve still turn and what lies in it comes out.</summary>
  public bool IsWorking =>
    IsConstructed && Construction?.IsReadyToProduce != false;

  // Why the fire does not work; None while IsWorking.
  private Refusal NotWorking() =>
    !IsConstructed ? Refusal.Unbuilt
    : !IsWorking ? Refusal.Refitting
    : Refusal.None;

  /// <summary>Holds the work on a refit while the fire is lit or a piece lies in it; unlit fuel may lie.</summary>
  /// <inheritdoc/>
  public string? RefitHeldBy(ExRefit refit, ExConstructionStage stage) =>
    Lit ? Lang.Get(IiexLang.IngameerrorIiexHollowfireRefitlit)
    : HasStock ? Lang.Get(IiexLang.IngameerrorIiexHollowfireRefitstock)
    : null;

  /// <summary>Whether <paramref name="held"/> is the tool the next stage of a marked or begun refit is paid with; false
  /// for an empty hand and with no refit open.</summary>
  public bool IsRefitTool(ItemStack? held) =>
    held != null
    && IsConstructed
    && Construction is { OpenRefit: { } refit } construction
    && refit.Stages.ElementAtOrDefault(
      construction.RefitStagesBuilt(refit.Name)
    )
      is { Tool: { } tool }
    && WildcardUtil.Match(tool, held.Collectible.Code.ToString());

  /// <summary>The index of the last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the fire is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  /// <summary>The hover help of the click with a refit's diagram in <paramref name="player"/>'s hand; null for
  /// none.</summary>
  public WorldInteraction? DiagramHelp(IPlayer player) =>
    Construction?.GetDiagramInteractionHelp(player);

  #endregion

  #region Pose

  // 30 frames a second, over the 30 frames of a leaf's clip and the 11 of the valve's.
  private const float LeafSeconds = 29f / 30f;
  private const float CockSeconds = 10f / 30f;

  private BEBehaviorMotion? Motion => GetBehavior<BEBehaviorMotion>();

  // Hands `swing` the clip that holds each leaf, the valve and the cleaning door where its bit says, then the one of the other end.
  private void Swings(Action<string, string, float> swing) {
    swing(
      WestLifted ? "westopen" : BlockHollowFire.WestShutClip,
      WestLifted ? BlockHollowFire.WestShutClip : "westopen",
      LeafSeconds
    );
    swing(
      EastLifted ? "eastopen" : BlockHollowFire.EastShutClip,
      EastLifted ? BlockHollowFire.EastShutClip : "eastopen",
      LeafSeconds
    );
    swing(
      CockOpen ? "cockopen" : BlockHollowFire.CockShutClip,
      CockOpen ? BlockHollowFire.CockShutClip : "cockopen",
      CockSeconds
    );
    swing(
      StoppingOut ? "cleanopen" : BlockHollowFire.CleanShutClip,
      StoppingOut ? BlockHollowFire.CleanShutClip : "cleanopen",
      LeafSeconds
    );
  }

  #endregion

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!this.IsOverAir() && Motion is { } motion) {
      motion.Drive(
        new MotionSetup {
          Textures = () =>
            Api is ICoreClientAPI client && Construction is { } construction
              ? PartBrick.Worn(construction, client.Tesselator)
              : null,
        }
      );
      motion.WarmStages();
      Swings((clip, _, _) => motion.Play(clip, 0f));
    }
    if (api is ICoreClientAPI capi) {
      RefreshStock(capi);
      RegisterGameTickListener(
        _ => {
          RefreshStock(capi);
          EmitPuffs();
          _burnLoop.Update(capi, Pos, Lit);
        },
        LeakIntervalMs
      );
      return;
    }
    if (api.Side != EnumAppSide.Server)
      return;
    if (_lastHours <= 0.0)
      _lastHours = GameTime.NowHours(api.World);
    RegisterGameTickListener(OnServerTick, TickMs);
    _glow.Resume(this, RecheckGlow);
  }

  // Advances the fire by the calendar hours since its last tick. A span of over two ticks, a reload or a sleep, burns
  // all but its last tick at no main blast: the main was not drawn while it passed.
  private void OnServerTick(float dt) {
    if (IsPartlyUnloaded())
      return;
    double now = GameTime.NowHours(Api.World);
    double hours = Math.Max(0.0, now - _lastHours);
    _lastHours = now;
    double tick = TickMs / 1000.0 * GameSecondsPerRealSecond() / 3600.0;
    if (hours > 2.0 * tick) {
      MainBlast = 0f;
      Advance(hours - tick);
      hours = tick;
    }
    DrawMain(dt);
    AskStack();
    Advance(hours);
  }

  /// <summary>Reads the draught the stack at the end of the flue gives, server only. The last answer stands while the
  /// stack or a part of the run is not loaded.</summary>
  internal void AskStack() {
    if (!HasFlue) {
      bool had = _stackShare is not null;
      _stackShare = null;
      _run = null;
      if (had)
        MarkDirty();
      return;
    }
    if (Run(out FlueOpening? opening) is not { } run)
      return;
    IBlockAccessor blocks = Api.World.BlockAccessor;
    FlueOpening? chimney = run
      .Inlets.FirstOrDefault(w =>
        w.Cell.Equals(opening!.Cell) && w.Face == opening.Face
      )
      ?.Chimney;
    if (
      chimney is null
        ? run.Unread.Count > 0
        : !FlueOpenings.IsLoaded(blocks, chimney.Cell)
    )
      return;
    // A part of the run not read yet may hold the open end that kept the fire off the stack.
    if (_stackShare is null && run.Unread.Count > 0)
      return;
    float? share =
      chimney is null
      || BlockEntitySmokeStackIntake.Of(blocks, chimney)
        is not { Draws: true } stack
        ? null
        : stack.Draught?.ShareAt(opening!.Cell, opening.Face) ?? 0f;
    if (share == _stackShare)
      return;
    _stackShare = share;
    MarkDirty();
  }

  // The run behind the hood as it stands now, on either side; null without a finished flue.
  private FlueRun? Run(out FlueOpening? opening) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    Vec3i back = ExOrientation.RotateOffset(0, 0, -1, Angle);
    opening = (Block as BlockHollowFire)?.FlueOpeningAt(
      blocks,
      Pos,
      Cell(0, 2, 0),
      BlockFacing.FromVector(back.X, 0, back.Z)
    );
    if (opening is null)
      return null;
    if (_run?.Stands(blocks) != true)
      _run = FlueRun.From(blocks, opening, _run);
    return _run;
  }

  private BlockPos[]? _columns;

  // Whether a chunk column under the body or the port is unloaded; the fire then stands as in an unloaded chunk.
  private bool IsPartlyUnloaded() {
    if (Block is not BlockHollowFire block)
      return false;
    _columns ??=
    [
      .. StructureFillers
        .FootprintCells(block, Pos, block.StructureAngle)
        .Select(c => c.Pos)
        .Append(Pos)
        .Append(Cell(0, 0, -1))
        .Select(p => new BlockPos(p.X, Pos.Y, p.Z, Pos.dimension))
        .DistinctBy(p =>
          (p.X / GlobalConstants.ChunkSize, p.Z / GlobalConstants.ChunkSize)
        ),
    ];
    foreach (BlockPos at in _columns)
      if (Api.World.BlockAccessor.GetChunkAtBlockPos(at) == null)
        return true;
    return false;
  }

  // Game seconds one real second makes at the calendar's current speed; 30 at the default day, and the fallback where
  // the calendar reports none.
  private double GameSecondsPerRealSecond() {
    IGameCalendar? calendar = Api.World.Calendar;
    double speed = calendar is null
      ? 0.0
      : calendar.SpeedOfTime * calendar.CalendarSpeedMul;
    return speed > 0.0 ? speed : 30.0;
  }

  /// <summary>Settles the fire's air on the main at the port for a tick, server only. An air pipe joined to the
  /// back of the principal is a main: with the valve open the fire is one more resistance on it, <see cref="MainK"/>,
  /// drawn as a furnace's tuyere line is, and <see cref="MainBlast"/> is read off the flow it takes. With the valve
  /// shut, a refit begun, or no air in the pipe, the fire draws nothing and <see cref="MainBlast"/> is 0.</summary>
  /// <param name="dt">The tick's span, seconds.</param>
  public void DrawMain(float dt) {
    if (PortPipe() is not { } pipe) {
      if (_onMain) {
        _onMain = false;
        _air = null;
        MainBlast = 0f;
      }
      return;
    }
    _onMain = true;
    if (pipe.NetworkSystem?.GetNetworkAt(pipe.Pos) is not PipeNetwork) {
      MainBlast = 0f;
      return;
    }
    _air ??= new AirPort(this);
    BlockPos[] port = [pipe.Pos];
    bool open = IsWorking && CockOpen && pipe.Medium == "Air";
    // A resistance of 0 withdraws the fire from the main.
    _air.Read(
      pipe.NetworkSystem,
      port,
      open ? MainK : 0f,
      ExlibValues.AmbientTemperature
    );
    if (!open) {
      _air.Close();
      MainBlast = 0f;
      return;
    }
    float litres = _air.Draw(MainK, port.Length, dt).Litres;
    MainBlast = MainBlastOf(dt > 0f ? litres / dt / 1000f : 0f, MainNeedM3s);
  }

  // The pipe on the cell behind the principal when it has a joint toward the fire.
  private BlockEntityPipe? PortPipe() {
    BlockPos at = Cell(0, 0, -1);
    Vec3i toFire = ExOrientation.RotateOffset(
      0,
      0,
      1,
      (Block as BlockHollowFire)?.StructureAngle ?? 0
    );
    IBlockAccessor accessor = Api.World.BlockAccessor;
    return
      accessor.GetBlock(at) is BlockNetworkNode node
      && node.HasConnectorAt(
        accessor,
        at,
        BlockFacing.FromVector(toFire.X, 0, toFire.Z)
      )
      ? accessor.GetBlockEntity(at) as BlockEntityPipe
      : null;
  }

  /// <summary>Lifts the west leaf if it is shut and drops it if it is lifted; server only.</summary>
  public void ToggleWest() {
    if (!IsConstructed)
      return;
    WestLifted = !WestLifted;
    Changed();
  }

  /// <summary>Lifts the east leaf if it is shut and drops it if it is lifted; server only.</summary>
  public void ToggleEast() {
    if (!IsConstructed)
      return;
    EastLifted = !EastLifted;
    Changed();
  }

  /// <summary>Opens the blast valve if it is shut and shuts it if it is open; server only.</summary>
  public void ToggleCock() {
    if (!IsConstructed)
      return;
    CockOpen = !CockOpen;
    Changed();
  }

  /// <summary>Opens the door of the cleaning opening if it is shut and shuts it if it is open; server only. Nothing
  /// before the last stage. The open door changes the air of a fire with a finished flue alone.</summary>
  public void ToggleStopping() {
    if (!IsConstructed)
      return;
    _stoppingOut = !_stoppingOut;
    Changed();
  }

  private static string PlaceLang(Place place) =>
    place switch {
      Place.WestBack => IiexLang.HollowfirePlaceWestback,
      Place.WestFront => IiexLang.HollowfirePlaceWestfront,
      Place.EastBack => IiexLang.HollowfirePlaceEastback,
      Place.EastFront => IiexLang.HollowfirePlaceEastfront,
      Place.LongBack => IiexLang.HollowfirePlaceLongback,
      Place.LongFront => IiexLang.HollowfirePlaceLongfront,
      _ => IiexLang.HollowfirePlacePlate,
    };

  // The floor each piece in the hollow covers.
  private List<Floor> Floors() {
    var floors = new List<Floor>();
    for (int i = 0; i < Places; i++)
      if (
        _layers[i] is { Count: > 0 } lying
        && Classify(lying[0], out Heated box) == Refusal.None
      )
        foreach (int slot in _slots[i])
          floors.Add(FloorOf((Place)i, box, slot));
    return floors;
  }

  private bool Passes(Leaves needs) =>
    (!needs.HasFlag(Leaves.West) || WestLifted)
    && (!needs.HasFlag(Leaves.East) || EastLifted);

  // The client redraws itself when its mesh key moves and the motion layer draws the leaves and the valve; a redraw
  // packet is a same-id exchange that relights the cell.
  private void Changed() {
    RelightGlow();
    MarkDirty();
  }

  /// <summary>The stack the fire sees for <paramref name="offered"/>: itself when already a stock piece, else
  /// the stock item a feedstock enters as, at the same heat.</summary>
  private ItemStack Entered(ItemStack offered) {
    if (WorkPiece.FromStack(offered) != null)
      return offered;
    if (
      StockFormRegistry.Shared.EntersAs(offered.Collectible?.Code?.ToString())
        is not { } entersAs
      || Api.World.GetItem(new AssetLocation(entersAs)) is not { } item
    )
      return offered;
    var admitted = new ItemStack(item);
    admitted.Collectible.SetTemperature(
      Api.World,
      admitted,
      offered.Collectible!.GetTemperature(Api.World, offered)
    );
    Grades.Carry(offered, admitted);
    WorkPiece.CarryStrokes(offered, admitted);
    WorkPiece.MarkEntered(admitted);
    return admitted;
  }

  // The refusal naming the leaves of <paramref name="needs"/> that are shut, or None.
  private Refusal ShutLeaves(Leaves needs) {
    bool west = needs.HasFlag(Leaves.West) && !WestLifted;
    bool east = needs.HasFlag(Leaves.East) && !EastLifted;
    return west && east ? Refusal.BothLeavesShut
      : west ? Refusal.WestLeafShut
      : east ? Refusal.EastLeafShut
      : Refusal.None;
  }

  /// <summary>Lays one item from <paramref name="from"/> on the place the cursor is over; server only. Items equal to
  /// the stack lying on the place under the cursor join it while the place has a seat clear of the pieces beside it
  /// (<see cref="FreeSlot"/>); any other item takes an empty place with room for it (<see cref="Pick"/>).</summary>
  /// <param name="x">Hit point along the hollow, in principal voxels.</param>
  /// <param name="z">Hit point front to back, in principal voxels.</param>
  /// <returns><see cref="Refusal.None"/> when it is laid, else why not; the slot is untouched on a refusal.
  /// <see cref="Refusal.MixedPile"/> when the stack under the cursor has room and is not equal to the item;
  /// <see cref="Refusal.Full"/> only when no place of its kind takes it; a shut leaf the piece's seat lies behind is
  /// named by <see cref="Refusal.WestLeafShut"/>, <see cref="Refusal.EastLeafShut"/> or
  /// <see cref="Refusal.BothLeavesShut"/>.</returns>
  public Refusal TryLay(ItemSlot from, float x, float z) =>
    TryLay(from, x, z, out _);

  /// <summary><see cref="TryLay(ItemSlot, float, float)"/>, giving the stack that lies on the place under the cursor
  /// when the refusal is <see cref="Refusal.MixedPile"/>.</summary>
  /// <param name="lying">The pieces' stack on the place, else null.</param>
  public Refusal TryLay(ItemSlot from, float x, float z, out ItemStack? lying) {
    lying = null;
    if (NotWorking() is var idle and not Refusal.None)
      return idle;
    if (from.Itemstack is not { } held)
      return Refusal.NotStock;
    ItemStack entering = Entered(held);
    if (Classify(entering, out Heated heated) is var kept and not Refusal.None)
      return kept;
    if (Admit(heated) is var refusal and not Refusal.None)
      return refusal;
    Kind kind = KindOf(heated.Length, heated.Width);
    int capacity = GridOf(kind, heated).Capacity;
    List<Floor> floors = Floors();
    (Place Place, int Slot)? seat = null;
    Place under = Under(kind, x, z);
    if (_layers[(int)under] is { Count: > 0 } there && there.Count < capacity) {
      if (
        !there[0]
          .Equals(Api.World, entering, GlobalConstants.IgnoredStackAttributes)
      ) {
        lying = there[0];
        return Refusal.MixedPile;
      }
      if (FreeSlot(under, heated, _slots[(int)under], floors) is { } slot)
        seat = (under, slot);
    }
    seat ??= Pick(heated, x, z, floors);
    if (seat is not { } laid)
      return Refusal.Full;
    if (
      ShutLeaves(LeavesFor(laid.Place, heated, laid.Slot))
      is var shut
        and not Refusal.None
    )
      return shut;

    ItemStack taken = from.TakeOut(1);
    from.MarkDirty();
    List<int> slots = _slots[(int)laid.Place];
    int at = slots.FindIndex(s => s > laid.Slot);
    if (at < 0)
      at = slots.Count;
    _layers[(int)laid.Place]
      .Insert(at, ReferenceEquals(entering, held) ? taken : entering);
    slots.Insert(at, laid.Slot);
    Changed();
    return Refusal.None;
  }

  /// <summary>Takes the top piece of the place <see cref="TakeAt"/> names out of the hearth, at its own heat: the one in
  /// the highest seat of the pile the cursor is nearest, else of the last pile, so a piece with another resting on it is
  /// never taken first; server only.</summary>
  /// <param name="taken">The piece, or null when the hearth holds none.</param>
  /// <returns><see cref="Refusal.None"/>, or the shut leaf the piece must pass: <see cref="Refusal.WestLeafShut"/>,
  /// <see cref="Refusal.EastLeafShut"/> or <see cref="Refusal.BothLeavesShut"/>.</returns>
  public Refusal TryTake(float x, float z, out ItemStack? taken) {
    taken = null;
    if (TakeAt(x, z, Floors()) is not { } place)
      return Refusal.None;
    List<ItemStack> layers = _layers[(int)place];
    int top = layers.Count - 1;
    bool known = Classify(layers[top], out Heated heated) == Refusal.None;
    if (known) {
      int aimed = PileAt(place, heated, x);
      int found = _slots[(int)place]
        .FindLastIndex(s => PileOfSlot(heated, s) == aimed);
      if (found >= 0)
        top = found;
    }
    if (
      known
      && ShutLeaves(LeavesFor(place, heated, _slots[(int)place][top]))
        is var shut
          and not Refusal.None
    )
      return shut;
    taken = WorkPiece.Release(Api.World, layers[top]);
    layers.RemoveAt(top);
    _slots[(int)place].RemoveAt(top);
    Changed();
    return Refusal.None;
  }

  /// <summary>Whether any piece lies in the hearth.</summary>
  public bool HasStock => _layers.Any(lying => lying.Count > 0);

  /// <summary>Whether an empty place of its kind has room for <paramref name="held"/> beside what lies in the hollow.
  /// With nothing held, whether an empty stove place has room for a helved bloom; an item the fire refuses has none, nor
  /// has a piece a fastener bench has part worked.</summary>
  public bool HasFreePlaceFor(ItemStack? held) {
    if (BlockEntityFastenerBench.PartWorkedBench(held) is not null)
      return false;
    Heated heated = new(5f, 2f, 2f);
    if (
      held is not null
      && (
        Classify(Entered(held), out heated) != Refusal.None
        || Admit(heated) != Refusal.None
      )
    )
      return false;
    return Pick(heated, 0f, 0f, Floors()) is not null;
  }

  /// <summary>Whether a blast main is joined behind the fire while the valve is shut, so the fire draws nothing from it.</summary>
  public bool MainWaitsOnCock => !CockOpen && PortPipe() is not null;

  /// <summary>Adds one fuel from <paramref name="from"/> to the heap past either lifted leaf; server only. The slot
  /// holds a fuel the fire takes (<see cref="BlockEntityFireboxFurnace.TakesAsFuel"/>); an empty heap takes any such
  /// kind and a laid one only its own.</summary>
  public Refusal TryAddFuel(ItemSlot from) {
    if (NotWorking() is var idle and not Refusal.None)
      return idle;
    if (!WestLifted && !EastLifted)
      return Refusal.DoorShut;
    string? code = from.Itemstack?.Collectible?.Code?.ToString();
    if (code == null)
      return Refusal.NotStock;
    if (Coke > 1e-4f && code != FuelCode)
      return Refusal.WrongFuel;
    if (Coke + 1f > CokeCapacity + 1e-4f)
      return Refusal.CokeFull;
    from.TakeOut(1);
    from.MarkDirty();
    _fuel = code;
    Coke += 1f;
    Changed();
    return Refusal.None;
  }

  /// <summary>Whether a flame held at a leaf's opening can catch: working, unlit, with a leaf lifted.</summary>
  public bool CanIgnite => IsWorking && !Lit && (WestLifted || EastLifted);

  /// <summary>Whether the heap takes another unit of fuel: working, under <see cref="CokeCapacity"/>, with a leaf lifted.</summary>
  public bool TakesCoke =>
    IsWorking
    && (WestLifted || EastLifted)
    && Coke + 1f <= CokeCapacity + 1e-4f;

  /// <summary>What keeps a shovel from raking the heap: <see cref="Refusal.Unbuilt"/> before the last stage,
  /// <see cref="Refusal.DoorShut"/> with both leaves and the cleaning door shut,
  /// <see cref="Refusal.NoCoke"/> with an empty heap, else <see cref="Refusal.None"/>. A lit fire and one with a refit begun are raked.</summary>
  public Refusal RakeHeldBy() =>
    !IsConstructed ? Refusal.Unbuilt
    : LeavesShut && !StoppingOut ? Refusal.DoorShut
    : Coke <= 0f ? Refusal.NoCoke
    : Refusal.None;

  /// <summary>Rakes one fuel out of the heap; server only. What is left under one unit has burned: it goes with the
  /// last piece, and the fire is out.</summary>
  /// <param name="raked">The fuel that came out; null on a refusal, when only a burned rest lay in the heap and when
  /// the fuel's item is not in the game.</param>
  /// <returns><see cref="RakeHeldBy"/> before the rake.</returns>
  public Refusal TryRake(out ItemStack? raked) {
    raked = null;
    if (RakeHeldBy() is var held and not Refusal.None)
      return held;
    if (Coke >= 1f - 1e-4f && FuelItem() is { } item)
      raked = new ItemStack(item);
    Coke -= 1f;
    if (Coke < 1f - 1e-4f) {
      Coke = 0f;
      _fire.GoOut();
    }
    Changed();
    return Refusal.None;
  }

  /// <summary>Where raked fuel drops: the middle of the cell before the mouth.</summary>
  internal Vec3d RakedAt => Cell(0, 1, 2).ToVec3d().Add(0.5, 0.5, 0.5);

  /// <summary>Lights the coke; server only.</summary>
  /// <returns><see cref="Refusal.None"/> when it lights; <see cref="Refusal.Unbuilt"/> before the last stage,
  /// <see cref="Refusal.Refitting"/> while a refit is begun,
  /// <see cref="Refusal.DoorShut"/> with both leaves shut, <see cref="Refusal.NoCoke"/> with an empty heap.</returns>
  public Refusal TryLight() {
    if (NotWorking() is var idle and not Refusal.None)
      return idle;
    if (!WestLifted && !EastLifted)
      return Refusal.DoorShut;
    if (Coke <= 0f)
      return Refusal.NoCoke;
    _fire.TryLight();
    Changed();
    return Refusal.None;
  }

  /// <summary>Burns <paramref name="hours"/> game hours: while lit the fuel burns at <see cref="CokeBurnPerHour"/>
  /// of the air through it and the fuel's burn time, and the stock soaks toward the fire's temperature on that fuel, for the span
  /// the fuel lasts; the fire goes out at no fuel. The bellows' stroke dies away over the span.</summary>
  public void Advance(double hours) {
    bool active = Lit || Stroke > 0f;
    double left = hours;
    float burnTempC = FuelBurnTempC;
    float burnS = FuelBurnS;
    while (left > 0.0 && Lit) {
      float x = X;
      double step = Stroke > 0f ? Math.Min(left, StrokeStepHours) : left;
      float rate = CokeBurnPerHour(x, LeavesShut, burnS);
      double span = Math.Min(step, Coke / rate);
      Soak(FireTempC(x, LeavesShut, burnTempC), (float)span);
      Coke = Math.Max(0f, Coke - (float)(rate * span));
      if (Coke <= 1e-4f) {
        Coke = 0f;
        _fire.GoOut();
      }
      Stroke = Fade(Decayed(Stroke, step));
      left -= step;
    }
    if (left > 0.0)
      Stroke = Fade(Decayed(Stroke, left));
    if (active)
      Changed();
  }

  private static float Fade(float stroke) => stroke < 1e-3f ? 0f : stroke;

  private void Soak(float fireC, float hours) {
    if (hours <= 0f)
      return;
    for (int i = 0; i < Places; i++) {
      if (
        _layers[i] is not { Count: > 0 } lying
        || Classify(lying[0], out Heated box) != Refusal.None
      )
        continue;
      for (int k = 0; k < lying.Count; k++) {
        ItemStack stack = lying[k];
        if (stack.Collectible is not { } collectible)
          continue;
        float melting = StockHeat.MeltingPoint(Api.World, stack);
        float target = melting > 0f ? Math.Min(fireC, melting) : fireC;
        float was = collectible.GetTemperature(Api.World, stack);
        float now = SoakBed.Toward(
          was,
          target,
          IiexValues.ReheatRateKPerHour
            * RollingPass.AreaOverVolume(box.Width, box.Thickness)
            * SoakFactor(
              LeavesFor((Place)i, box, _slots[i][k]),
              WestLifted,
              EastLifted
            ),
          hours
        );
        if (now > was)
          collectible.SetTemperature(
            Api.World,
            stack,
            now,
            delayCooldown: false
          );
      }
    }
  }

  private BlockPos Cell(int x, int y, int z) =>
    ExOrientation.GlobalPos(
      Pos,
      x,
      y,
      z,
      (Block as BlockHollowFire)?.StructureAngle ?? 0
    );

  /// <summary>Takes one bellows stroke, <see cref="StrokeBlast"/>, held at <see cref="MaxBlast"/>: only from a vanilla
  /// bellows standing at the drawn seat and blowing toward the fire, and none while the fire is not working. The valve does not gate it.</summary>
  /// <param name="pos">The cell the bellows blows into.</param>
  /// <param name="direction">The way the bellows blows.</param>
  public void BlowAirInto(
    IWorldAccessor world,
    BlockPos pos,
    float amount,
    BlockFacing direction
  ) {
    var (sx, sy, sz) = BellowsSeat;
    BlockPos seat = Cell(sx, sy, sz);
    Vec3i inward = ExOrientation.RotateOffset(
      -1,
      0,
      0,
      (Block as BlockHollowFire)?.StructureAngle ?? 0
    );
    if (
      !IsWorking
      || !pos.Equals(Cell(sx - 1, sy, sz))
      || direction != BlockFacing.FromVector(inward.X, 0, inward.Z)
      || world.BlockAccessor.GetBlock(seat).Code?.Path.StartsWith("bellows")
        != true
    )
      return;
    Stroke = Stroked(Stroke);
    Changed();
  }

  /// <summary>Drops every piece at its heat and the fuel, as the reheat hearth drops its rows.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api?.Side == EnumAppSide.Server) {
      Vec3d at = Pos.ToVec3d().Add(0.5, 1.0, 0.5);
      for (int i = 0; i < Places; i++) {
        foreach (ItemStack stack in _layers[i])
          Api.World.SpawnItemEntity(WorkPiece.Release(Api.World, stack), at);
        _layers[i].Clear();
        _slots[i].Clear();
      }
      int coke = (int)Math.Floor(Coke + 1e-4f);
      if (coke > 0 && FuelItem() is { } item)
        Api.World.SpawnItemEntity(new ItemStack(item, coke), at);
      Coke = 0f;
    }
    base.OnBlockBroken(byPlayer);
  }

  protected override void DeclareState(ExBlockState state) {
    _fire.Declare(state, "lit");
    state.Tree(
      "stoppingOut",
      tree => {
        if (_stoppingOut)
          tree.SetBool("stoppingOut", true);
      },
      (tree, _) => _stoppingOut = tree.GetBool("stoppingOut")
    );
    state.Tree(
      "stackShare",
      tree => {
        if (_stackShare is { } share)
          tree.SetFloat("stackShare", share);
      },
      (tree, _) => _stackShare = tree.TryGetFloat("stackShare")
    );
    state.Tree(
      "stock",
      tree => {
        var stock = new TreeAttribute();
        stock.SetInt("v", SeatVersion);
        for (int i = 0; i < Places; i++) {
          var place = new TreeAttribute();
          place.SetInt("n", _layers[i].Count);
          for (int k = 0; k < _layers[i].Count; k++) {
            place.SetItemstack("s" + k, _layers[i][k].Clone());
            place.SetInt("c" + k, _slots[i][k]);
          }
          stock["p" + i] = place;
        }
        tree["stock"] = stock;
      },
      (tree, world) => {
        foreach (List<ItemStack> layers in _layers)
          layers.Clear();
        foreach (List<int> slots in _slots)
          slots.Clear();
        if (tree["stock"] is not ITreeAttribute stock)
          return;
        bool seated = stock.GetInt("v", 0) >= SeatVersion;
        for (int i = 0; i < Places; i++) {
          if (stock["p" + i] is not ITreeAttribute place)
            continue;
          var found = new List<(ItemStack Stack, int Seat)>();
          for (int k = 0; k < place.GetInt("n"); k++) {
            ItemStack? stack = place.GetItemstack("s" + k);
            if (stack == null)
              continue;
            stack.ResolveBlockOrItem(world);
            if (stack.Collectible == null)
              continue;
            found.Add((stack, place.GetInt("c" + k, k)));
          }
          found = [.. found.OrderBy(f => f.Seat)];
          for (int k = 0; k < found.Count; k++) {
            _layers[i].Add(found[k].Stack);
            _slots[i].Add(seated ? found[k].Seat : k);
          }
        }
      }
    );
  }

  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    foreach (List<ItemStack> layers in _layers)
      foreach (ItemStack stack in layers)
        stack.Collectible?.OnStoreCollectibleMappings(
          Api.World,
          new DummySlot(stack),
          blockIdMapping,
          itemIdMapping
        );
  }

  public override void OnLoadCollectibleMappings(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    int schematicSeed,
    bool resolveImports
  ) {
    base.OnLoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping,
      schematicSeed,
      resolveImports
    );
    for (int i = 0; i < Places; i++)
      for (int k = _layers[i].Count - 1; k >= 0; k--) {
        ItemStack stack = _layers[i][k];
        if (
          !stack.FixMapping(oldBlockIdMapping, oldItemIdMapping, worldForResolve)
        ) {
          _layers[i].RemoveAt(k);
          _slots[i].RemoveAt(k);
          continue;
        }
        stack.Collectible?.OnLoadCollectibleMappings(
          worldForResolve,
          new DummySlot(stack),
          oldBlockIdMapping,
          oldItemIdMapping,
          resolveImports
        );
      }
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    switch (ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id) {
      case WestDoorControl or WestLeverControl:
        dsc.AppendLine(
          Lang.Get(
            WestLifted
              ? IiexLang.HollowfireLeafLifted
              : IiexLang.HollowfireLeafShut
          )
        );
        return;
      case EastDoorControl or EastLeverControl:
        dsc.AppendLine(
          Lang.Get(
            EastLifted
              ? IiexLang.HollowfireLeafLifted
              : IiexLang.HollowfireLeafShut
          )
        );
        return;
      case CockControl:
        dsc.AppendLine(
          Lang.Get(
            CockOpen ? IiexLang.HollowfireCockOpen : IiexLang.HollowfireCockShut
          )
        );
        return;
      case StoppingControl or CleanLeafControl:
        dsc.AppendLine(
          Lang.Get(
            StoppingOut
              ? IiexLang.HollowfireStoppingOut
              : IiexLang.HollowfireStoppingIn
          )
        );
        return;
    }

    if (Lit)
      dsc.AppendLine(
        Lang.Get(
          IiexLang.HollowfireLit,
          FireC,
          (int)MathF.Round(Math.Clamp(Blast / MaxBlast, 0f, 1f) * 100f),
          Coke,
          CokeCapacity,
          FuelName
        )
      );
    else
      dsc.AppendLine(
        Lang.Get(
          IiexLang.HollowfireUnlit,
          Coke,
          CokeCapacity,
          FuelName,
          FireTempC(0f, false, FuelBurnTempC),
          FireTempC(MaxBlast, false, FuelBurnTempC)
        )
      );
    if (Lit && Damped(X, LeavesShut))
      dsc.AppendLine(Lang.Get(IiexLang.HollowfireDamped));
    if (MainWaitsOnCock)
      dsc.AppendLine(Lang.Get(IiexLang.HollowfireCockMain));
    if (
      Construction?.RefitStateOf(Flue)
      is not (ExRefitState.Marked or ExRefitState.Begun)
    )
      dsc.AppendLine(
        Lang.Get(
          MainBlast > 0f && MainBlast >= Stroke ? IiexLang.HollowfireSourceMain
          : Stroke > 0f ? IiexLang.HollowfireSourceBellows
          : IiexLang.HollowfireSourceNone
        )
      );
    if (HasFlue && !OnStack)
      dsc.AppendLine(
        Run(out _)?.OpenEnds.FirstOrDefault() is { Block: > 0 } end
          ? Lang.Get(
            IiexLang.HollowfireStackOpen,
            end.Block,
            Lang.Get("iiex:flue-openend-" + end.Face.Code)
          )
          : Lang.Get(IiexLang.HollowfireStackNone)
      );
    else if (HasFlue && !StoppingOut)
      dsc.AppendLine(Lang.Get(IiexLang.HollowfireStackStopped));
    else if (HasFlue && Lit)
      dsc.AppendLine(
        Lang.Get(
          IiexLang.HollowfireStackShare,
          (int)MathF.Round(StackShare * 100f)
        )
      );
    for (int i = 0; i < Places; i++) {
      if (_layers[i] is not { Count: > 0 } layers)
        continue;
      ItemStack stack = layers[^1];
      float temp = layers.Min(l => l.Collectible.GetTemperature(Api.World, l));
      dsc.AppendLine(
        Lang.Get(
          IiexLang.HollowfirePiece,
          Lang.Get(PlaceLang((Place)i)),
          layers.Count > 1
            ? Lang.Get(IiexLang.HollowfireLayers, layers.Count, stack.GetName())
            : stack.GetName(),
          temp
        )
      );
    }
  }

  #region Light

  private readonly GlowHold _glow = new();
  private byte _litGlow;

  /// <summary>The block light (0-24) the fire gives now: while lit with a leaf lifted, <see cref="HeatGlow.Light"/> of
  /// <see cref="FireC"/>; else 0.</summary>
  public byte GlowLightLevel =>
    Lit && (WestLifted || EastLifted)
      ? HeatGlow.Light(FireC, _litGlow)
      : (byte)0;

  /// <summary>The level the last relight published, the only one the lighting thread may read. A fall is held for
  /// <see cref="GlowHold.Hours"/>, so the blast dying between two bellows strokes relights nothing.</summary>
  public byte LitGlow => _litGlow;

  /// <summary>The cell that gives the light: the mouth over the fire.</summary>
  public BlockPos GlowCell => Cell(0, 1, 1);

  // Publishes the live level and relights the mouth when it moved; server only.
  private void RelightGlow() {
    if (Api?.Side != EnumAppSide.Server)
      return;
    byte before = _litGlow;
    _litGlow = _glow.Held(this, GlowLightLevel, before, RecheckGlow);
    GlowRelight.Apply(Api.World.BlockAccessor, before, _litGlow, GlowCell);
  }

  private void RecheckGlow() {
    byte before = _litGlow;
    RelightGlow();
    if (_litGlow != before)
      MarkDirty();
  }

  #endregion

  #region Render

  float? IGlowsWithHeat.HeatOf(string path) =>
    Lit && path.StartsWith("Coke/Lit", StringComparison.Ordinal)
      ? HeatGlow.Burning(FireC)
      : null;

  // The heap's face key for a fuel that is not coke; no block or shape texture holds it.
  private const string FuelCodeKey = "hearthfuel";

  private HeatShape? _cokeHeat;
  private MeshData? _stockMesh;
  private string _stockKey = "";

  // The heat band each piece was last drawn at.
  private Dictionary<(Place, string, Seat?), int> _shownBands = [];
  private MeshData? _cokeMesh;
  private string _cokeGroup = "";

  private int Angle => (Block as BlockHollowFire)?.StructureAngle ?? 0;

  private List<HollowFireMesh.Laid> Laid() {
    var laid = new List<HollowFireMesh.Laid>();
    for (int i = 0; i < Places; i++) {
      if (
        _layers[i] is not { Count: > 0 } lying
        || Classify(lying[0], out Heated box) != Refusal.None
      )
        continue;
      Kind kind = KindOf(box.Length, box.Width);
      for (int k = 0; k < lying.Count; k++)
        if (lying[k].Collectible is { } collectible)
          laid.Add(
            new HollowFireMesh.Laid(
              (Place)i,
              collectible.Code.ToString(),
              WorkPiece.FromStack(lying[k]),
              collectible.GetTemperature(Api.World, lying[k]),
              k,
              HandLaid(
                (Place)i,
                kind,
                box,
                _slots[i][k],
                SeatOf(kind, box, _slots[i][k])
              )
            )
          );
    }
    return laid;
  }

  // The pieces at the middle of the band each is drawn at, a falling band held as HeatGlow.Band holds it.
  private List<HollowFireMesh.Laid> Shown(List<HollowFireMesh.Laid> laid) {
    var shown = new List<HollowFireMesh.Laid>();
    var bands = new Dictionary<(Place, string, Seat?), int>();
    foreach (HollowFireMesh.Laid p in laid) {
      var at = (p.Place, p.Code, p.Seat);
      int band = HeatGlow.Band(p.TempC, _shownBands.GetValueOrDefault(at));
      bands[at] = band;
      shown.Add(band > 0 ? p with { TempC = HeatGlow.BandTemp(band) } : p);
    }
    _shownBands = bands;
    return shown;
  }

  // Meshes the stock on the main thread; the chunk worker only adds what is built here.
  private void RefreshStock(ICoreClientAPI capi) {
    if (Block == null)
      return;
    List<HollowFireMesh.Laid> laid = Shown(Laid());
    string fuelTexture = BlockFirebox.TextureKeyOf(FuelCode);
    string group = HollowFireMesh.CokeGroup(Coke, Lit);
    Shape? heap = ExMeshCache.SharedShape(Api, ExMeshCache.ShapePathOf(Block))
      is { } shape
      ? ExShapeElements.Pruned(shape, [group + "/*"])
      : null;
    _cokeHeat =
      heap == null ? null : HeatShape.Read(heap, Block, this, _cokeHeat);
    group += "|" + fuelTexture + "|" + _cokeHeat?.Key;
    string key = HollowFireMesh.Key(Coke, Lit, laid) + "|" + group;
    if (key == _stockKey)
      return;
    _stockKey = key;
    var stages = new Dictionary<string, MeshData?>();
    _stockMesh = HollowFireMesh.BuildTurned(
      Block,
      laid,
      p => {
        string stageKey = HollowFireMesh.StageKey(p);
        if (!stages.TryGetValue(stageKey, out MeshData? stage)) {
          ItemStack layer = _layers[(int)p.Place][p.Layer];
          CollectibleObject? item = layer.Collectible;
          stage =
            p.Piece != null
              ? (item as ItemStockPiece)?.ChunkMeshFor(capi, p.Piece, p.TempC)
            : item is Item plain ? Meshed(capi, plain, layer, p.TempC)
            : null;
          stages[stageKey] = stage;
        }
        return stage;
      }
    );
    if (group != _cokeGroup) {
      _cokeGroup = group;
      _cokeMesh =
        heap == null ? null : BuildCoke(capi, heap, fuelTexture, _cokeHeat!);
    }
    capi.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  private static MeshData? Meshed(
    ICoreClientAPI capi,
    Item item,
    ItemStack stack,
    float tempC
  ) {
    string first = item.FirstCodePart();
    bool drawn =
      item.Code.Path.StartsWith("shingleworkitem")
      || first == "workitem"
      || (first == "ironbloom" && stack.Attributes.HasAttribute("voxels"));
    MeshData? work = drawn
      ? ItemWorkItem.GenMesh(capi, stack, ItemWorkItem.GetVoxels(stack))
      : null;
    if (work != null)
      return work;
    return HeatTextures.MeshOf(capi, capi.Tesselator, item, tempC);
  }

  /// <summary>Drops the meshes built for the old facing and builds them for the new block's.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Motion?.Refresh();
    _stockKey = "";
    _stockMesh = null;
    _cokeGroup = "";
    _cokeMesh = null;
    _cokeHeat = null;
    if (Api is ICoreClientAPI capi)
      RefreshStock(capi);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte before = _litGlow;
    _glow.Load(tree, out _litGlow);
    if (Api is not ICoreClientAPI capi)
      return;
    GlowRelight.Follow(this, before, _litGlow, GlowCell);
    RefreshStock(capi);
    if (Motion is { } motion)
      Swings(motion.Throw);
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _litGlow);
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _litGlow, GlowCell);
    _burnLoop.Dispose();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _burnLoop.Dispose();
    base.OnBlockUnloaded();
  }

  /// <summary>Adds the coke heap, once the fire is constructed, and the stock to the chunk; the built stages' still
  /// body comes from the motion layer, so neither the block's own mesh nor the construction's goes in.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    bool skip = base.OnTesselation(mesher, tesselator);
    if (Api is not ICoreClientAPI)
      return skip;

    if (IsConstructed && _cokeMesh is { } coke)
      mesher.AddMeshData(coke);
    if (_stockMesh is { } stock)
      mesher.AddMeshData(stock);
    return skip;
  }

  // The shape draws the heap in the coke texture; another fuel's own block texture takes its place, which the block's
  // own source does not know.
  private MeshData BuildCoke(
    ICoreClientAPI capi,
    Shape heap,
    string fuelTexture,
    HeatShape heat
  ) {
    ITexPositionSource? own = capi.Tesselator.GetTextureSource(Block);
    if (fuelTexture != BlockFirebox.FuelTexture) {
      own = null;
      heap = ExShapeElements.Retextured(
        heap,
        BlockFirebox.FuelTexture,
        FuelCodeKey
      );
      heap.Textures = new Dictionary<string, AssetLocation>(
        heap.Textures ?? new Dictionary<string, AssetLocation>()
      ) {
        [FuelCodeKey] = new AssetLocation(
          fuelTexture.Contains(':')
            ? fuelTexture
            : "game:block/coal/" + fuelTexture
        ),
      };
    }
    capi.Tesselator.TesselateShape(
      "hollow fire heap",
      heat.Heated(heap),
      out MeshData mesh,
      HeatTextures.ForCollectible(capi, Block, heap, own)
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  // A lifted leaf's burst starts over the fire's centre and travels out by that leaf's opening; a shut leaf leaks smoke and tongues along its top. On a stack the flame goes up the mouth in the roof alone. The small sparks rise over the fuel surface once, and only while a leaf is lifted.
  private void EmitPuffs() {
    if (SmokesHere)
      SmokeOffFlue();
    foreach (
      HollowFireMesh.Puff puff in HollowFireMesh.Puffs(
        Lit,
        WestLifted,
        EastLifted,
        X,
        !SmokesHere
      )
    ) {
      Vec3d at = HollowFireMesh.WorldAt(Pos, puff.At, Angle);
      Vec3d out0 = HollowFireMesh.TurnDir(0, 0, 1, Angle);
      Vec3d along = HollowFireMesh.TurnDir(1, 0, 0, Angle);
      var blow = new Vec3f((float)out0.X, 0f, (float)out0.Z);
      if (puff.Door) {
        Vec3d to = HollowFireMesh.TurnDir(
          (puff.Via!.X - puff.At.X) / 16.0,
          (puff.Via.Y - puff.At.Y) / 16.0,
          (puff.Via.Z - puff.At.Z) / 16.0,
          Angle
        );
        double length = Math.Max(to.Length(), 1e-6);
        bool up = puff.Via == HollowFireMesh.FlueMouth;
        (float slow, float fast) = up
          ? HollowFireMesh.MouthSpeeds
          : (0.6f, 1.4f);
        Spawn(
          at.AddCopy(-0.25, -HollowFireMesh.BurstRise, -0.25),
          at.AddCopy(0.25, HollowFireMesh.BurstRise, 0.25),
          Vel(to, slow / length, 0.0),
          Vel(to, fast / length, 0.0),
          puff.Smoke,
          puff.Tongues,
          blow,
          up ? HollowFireMesh.MouthLife : 0.7f,
          up ? 0f : -0.02f
        );
        continue;
      }
      double reach = puff.Spread / 16.0;
      Spawn(
        at.AddCopy(-along.X * reach, 0, -along.Z * reach),
        at.AddCopy(along.X * reach, 0.05, along.Z * reach),
        Vel(out0, 0.0, 0.1),
        Vel(out0, 0.15, 0.4),
        puff.Smoke,
        puff.Tongues,
        blow
      );
    }
    if (Lit && (WestLifted || EastLifted))
      Sparks(HollowFireMesh.SparkLow, HollowFireMesh.SparkHigh);
    if (SparksInFront)
      Sparks(HollowFireMesh.OpeningLow, HollowFireMesh.OpeningHigh);
  }

  // The share of its smoke a damped fire makes.
  private const float DampedSmokeShare = 0.5f;

  /// <summary>Quads at most a call the fire sends up its flue by the blast on it, before <see cref="PlumeQuads.Cap"/>, for all
  /// ends of the flue together.</summary>
  internal float SmokeOfBlast =>
    PlumeQuads.ByBlast(Blast / HollowFireLayout.MaxBlast);

  // Smoke out of the open ends of the flue that let it out, the hood's own mouth while no flue stands on it; with none, up
  // the column of every chimney on it that does not draw.
  private void SmokeOffFlue() {
    if (Run(out _) is not { } run)
      return;
    IBlockAccessor blocks = Api.World.BlockAccessor;
    IReadOnlyList<FlueEnd> ends = run.SmokingEnds;
    List<BlockEntitySmokeStackIntake> columns =
      ends.Count > 0
        ? []
        :
        [
          .. run
            .Chimneys.Where(c => !c.Lit)
            .Select(c => BlockEntitySmokeStackIntake.Of(blocks, c))
            .OfType<BlockEntitySmokeStackIntake>()
            .Distinct(),
        ];
    int ways = ends.Count + columns.Count;
    if (ways == 0)
      return;
    float quantity =
      SmokeOfBlast * (Damped(X, LeavesShut) ? DampedSmokeShare : 1f) / ways;
    foreach (FlueEnd end in ends)
      PlumeQuads.EndSmoke(Api.World, end.Cell, end.Face, quantity);
    foreach (BlockEntitySmokeStackIntake column in columns)
      column.SmokeUp(quantity);
  }

  // Sparks at the fire's air in the box between two points in the principal's voxels.
  private void Sparks(Vec3f from, Vec3f to) {
    Vec3d low = HollowFireMesh.WorldAt(Pos, from, Angle);
    Vec3d high = HollowFireMesh.WorldAt(Pos, to, Angle);
    Vec3d out0 = HollowFireMesh.TurnDir(0, 0, 1, Angle);
    ExParticles.FireSparks(
      Api.World,
      new Vec3d(Math.Min(low.X, high.X), low.Y, Math.Min(low.Z, high.Z)),
      new Vec3d(Math.Max(low.X, high.X), high.Y, Math.Max(low.Z, high.Z)),
      Air,
      new Vec3f((float)out0.X, 0f, (float)out0.Z)
    );
  }

  private static Vec3f Vel(Vec3d dir, double speed, double up) =>
    new(
      (float)(dir.X * speed),
      (float)(dir.Y * speed + up),
      (float)(dir.Z * speed)
    );

  private void Spawn(
    Vec3d a,
    Vec3d b,
    Vec3f vmin,
    Vec3f vmax,
    int smoke,
    int tongues,
    Vec3f blow,
    float life = 0.7f,
    float gravity = -0.02f
  ) {
    var min = new Vec3d(
      Math.Min(a.X, b.X),
      Math.Min(a.Y, b.Y),
      Math.Min(a.Z, b.Z)
    );
    var max = new Vec3d(
      Math.Max(a.X, b.X),
      Math.Max(a.Y, b.Y),
      Math.Max(a.Z, b.Z)
    );
    var lo = new Vec3f(
      Math.Min(vmin.X, vmax.X),
      Math.Min(vmin.Y, vmax.Y),
      Math.Min(vmin.Z, vmax.Z)
    );
    var hi = new Vec3f(
      Math.Max(vmin.X, vmax.X),
      Math.Max(vmin.Y, vmax.Y),
      Math.Max(vmin.Z, vmax.Z)
    );
    float tongueMinQuantity = tongues;
    float tongueMaxQuantity = tongues;
    float tongueMinSize = 0.4f;
    float tongueMaxSize = 0.9f;
    PlumeQuads.Cap(
      ref tongueMinQuantity,
      ref tongueMaxQuantity,
      ref tongueMinSize,
      ref tongueMaxSize
    );
    if (tongues > 0)
      PlumeQuads.Spawn(
        Api.World,
        ExParticles.GlowSpark,
        min,
        max,
        lo,
        hi,
        tongueMinQuantity,
        tongueMaxQuantity,
        life,
        gravity,
        tongueMinSize,
        tongueMaxSize,
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, -200f),
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, 0.6f),
        (byte)128
      );
    for (int i = 0; i < smoke; i++)
      Smoke(min, max, Air, blow);
  }

  // Share of air above which a fire's smoke is the forge's quick puffs rather than the still pile's slow drift.
  private const float BlownAir = 0.15f;

  /// <summary>One call of smoke off the burning bed in the box from <paramref name="min"/> to <paramref name="max"/>:
  /// the game's coal smoke, a still fire's slow quarter quad rising for 2 s and a blown one's quick puff drifting along
  /// <paramref name="blow"/>, its quads capped at <see cref="ExParticles.MaxPlumeQuadSize"/>. Nothing while replaying.</summary>
  private void Smoke(Vec3d min, Vec3d max, float air, Vec3f blow) {
    if (FastForward.Replaying)
      return;
    float a = Math.Clamp(air, 0f, 1f);
    bool blown = a > BlownAir;
    float minQuantity = Math.Max(0.25f, a);
    float maxQuantity = minQuantity;
    float minSize = 0.2f;
    float maxSize = 1f;
    PlumeQuads.Cap(ref minQuantity, ref maxQuantity, ref minSize, ref maxSize);
    ExParticles.Quads(
      Api!.World,
      ExParticles.CoalSmoke,
      min,
      max,
      blown
        ? new Vec3f(
          -0.125f + (blow.X * 0.25f),
          0.25f,
          -0.125f + (blow.Z * 0.25f)
        )
        : new Vec3f(-1 / 32f, 0.1f, -1 / 32f),
      blown
        ? new Vec3f(0.125f + (blow.X * 0.75f), 0.75f, 0.125f + (blow.Z * 0.75f))
        : new Vec3f(1 / 32f, 0.1f, 1 / 32f),
      minQuantity,
      maxQuantity,
      blown ? 0.5f : 2f,
      -0.025f / 4,
      minSize,
      maxSize,
      EvolvingNatFloat.create(
        EnumTransformFunction.QUADRATIC,
        blown ? -16f : -15f
      ),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -0.25f),
      terrainCollision: false,
      selfPropelled: true
    );
  }

  #endregion

  /// <summary>A lifted leaf and the open cleaning door are open; every other control is shown, and the cleaning
  /// door's two are hidden before the last stage.</summary>
  /// <returns>Null for an id the hollow fire does not own.</returns>
  public ControlState? StateOf(string controlId) =>
    controlId switch {
      WestDoorControl => WestLifted ? ControlState.Open : ControlState.Shown,
      EastDoorControl => EastLifted ? ControlState.Open : ControlState.Shown,
      WestLeverControl or EastLeverControl or CockControl or FuelControl =>
        ControlState.Shown,
      StoppingControl or CleanLeafControl => !IsConstructed
        ? ControlState.Hidden
      : StoppingOut ? ControlState.Open
      : ControlState.Shown,
      _ => null,
    };
}
