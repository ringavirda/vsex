using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Casting;

/// <summary>
/// A one-cell sand station: ram it with the station's moulding sand, impress a pattern and bed more pieces,
/// fill it from a launder or a carried pour, and shake out the casting once it is hardened.
/// </summary>
/// <remarks>The block names its station in <c>attributes.sandStation.station</c>, optionally the pour cup in
/// <c>attributes.sandStation.cup</c> as <c>[x1, y1, z1, x2, y2, z2]</c> in voxels, drawn facing north and turned
/// by the block's <c>side</c> variant, and declares a <see cref="BEBehaviorMoltenCell"/>. Every refusal and
/// info line is exlib's (<c>exlib-sandstation-*</c>, <c>exlib:sandstation-*</c>). Server-side state only;
/// a derived class widens the behaviour through the protected internal members.</remarks>
[BlockEntityRegister]
public class BlockEntitySandStation : ExBlockEntity, ILiquidMetalSink {
  private const int PullRatePerTick = 100;

  [Persist("cc_sand")]
  private SandStationLevel _sand = SandStationLevel.Empty;

  [Persist("cc_pattern")]
  private string? _patternCode;

  [Persist("cc_pressed")]
  private int _pressed;

  [Persist("cc_cores")]
  private int _cores;

  [Persist("cc_coldbatches")]
  private int _coldBatches;

  [Persist("cc_feedgap")]
  private float _feedGap;

  [Persist("cc_feedside")]
  private FeedSide _feedSide;

  // Set by a load that dropped the impression; the server empties the cell's pour once it has an Api.
  private bool _pourOrphaned;
  private bool _fedThisTick;
  private float? _fillTemperature;
  private int _joinedFaces;

  // Bit per launder face a canal has fed since the cavity was last empty.
  private int _fedFaces;
  private bool _pourAccepted;
  private MoldSpec? _spec;
  private readonly List<MoltenSurfaceRenderer> _pieceRenderers = [];
  private readonly List<(
    int Face,
    MoltenSurfaceRenderer Surface
  )> _feedRenderers = [];
  private readonly List<(
    int Feed,
    Cuboidf Box,
    MoltenSurfaceRenderer Surface
  )> _cutRenderers = [];

  private BEBehaviorMoltenCell? Cell => GetBehavior<BEBehaviorMoltenCell>();

  /// <summary>Creates the station and registers its one-second tick with the fast-forward group.</summary>
  public BlockEntitySandStation() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, 1000));
  }

  #region State

  /// <summary>The code of the <see cref="CastingStationKind"/> this block is: the block's <c>sandStation.station</c> attribute; null when it declares none.</summary>
  protected virtual string? StationCode =>
    Block?.Attributes?["sandStation"]?["station"]?.AsString();

  /// <summary>The station's kind from <see cref="CastingWork.TryStation"/>, or null when the block names none or an unregistered one.</summary>
  public CastingStationKind? Kind =>
    CastingWork.TryStation(StationCode, out CastingStationKind? kind)
      ? kind
      : null;

  /// <summary>The station's current sand level.</summary>
  public SandStationLevel Sand => _sand;

  /// <summary>Whether a pattern has been rammed into the sand.</summary>
  public bool HasImpression => _patternCode != null;

  /// <summary>Pieces bedded into the impression so far; 0 when there is none.</summary>
  public int Pressed => _patternCode == null ? 0 : _pressed;

  /// <summary>The spec of the impressed pattern at this station, or null when there is no impression.</summary>
  public MoldSpec? Spec {
    get {
      if (_patternCode == null)
        return null;
      _spec ??= ResolveSpec(_patternCode);
      return _spec;
    }
  }

  /// <summary>What a right-click resolves to in the flask's present state with the moulding sand, a mold pattern or an empty hand held. A click on an unbuilt flask is construction's and not covered.</summary>
  /// <param name="holdingSand">The hand holds the station's moulding sand.</param>
  /// <param name="holdingPattern">The hand holds a mold pattern; both false is an empty hand.</param>
  /// <returns><see cref="SandStationAction.None"/> when the click does nothing, a refusal action when it only refuses.</returns>
  public SandStationAction ActionFor(bool holdingSand, bool holdingPattern) =>
    GetBehavior<BEBehaviorMoltenCell>() is not { } cell
      ? SandStationAction.None
      : SandStationLogic.Decide(
        holdingSand,
        holdingPattern,
        emptyHand: !holdingSand && !holdingPattern,
        Sand,
        HasImpression,
        hasMetal: cell.CellAmount > 0,
        isHardened: cell.IsHardened,
        closedImpression: Spec?.Mould == MouldKind.Closed
      );

  /// <summary>Pieces whose core is seated, in pressing order; 0 when the impression's spec names no core.</summary>
  public int Cores =>
    Spec is { Core: not null } ? Math.Min(_cores, Pressed) : 0;

  /// <summary>Seats the core of the first bedded piece that has none.</summary>
  /// <returns>True when a core was seated. False on a client, with no impression, when its spec names no core, or when every bedded piece is cored.</returns>
  protected internal bool SeatCore() {
    if (
      Api?.Side != EnumAppSide.Server
      || Spec is not { Core: not null }
      || _cores >= Pressed
    )
      return false;
    _cores++;
    MarkDirty(true);
    return true;
  }

  // The first piece index past the cored ones; no limit when the spec names no core.
  private int CoredLimit => Spec is { Core: not null } ? _cores : int.MaxValue;

  private bool ClosedImpression => Spec?.Mould == MouldKind.Closed;

  private int PressedCapacity =>
    Spec is { } spec ? Pressed * spec.UnitsPerPiece + spec.Share : 0;

  private void ApplyToCell() {
    if (Cell is not { } cell)
      return;
    cell.SetCapacity(PressedCapacity);
    cell.SetExposure(Spec?.Exposure ?? 0f, CoolingContact.Sand);
  }

  private MoldSpec? ResolveSpec(string patternCode) {
    Item? pattern = Api?.World.GetItem(new AssetLocation(patternCode));
    return Kind is { } kind
      ? CastingWork.For(pattern, kind)?.ForSide(_feedSide)
      : null;
  }

  private string PatternName {
    get {
      if (_patternCode == null)
        return "";
      AssetLocation loc = new(_patternCode);
      string key = $"{loc.Domain}:item-{loc.Path}";
      string name = Lang.GetMatching(key);
      return name == key ? _patternCode : name;
    }
  }

  #endregion

  #region Dry cores

  /// <summary>The item code of the dry core the first bedded piece without one waits for; null when no bedded piece waits, for a pattern that names no core and once metal is in the cavity.</summary>
  public string? CoreWanted =>
    Spec is { Core: { } core }
    && Cores < Pressed
    && Cell is not { CellAmount: > 0 }
      ? core
      : null;

  // The item attribute that makes an item a sand core: "dry" or "green".
  private const string CoreAttribute = "sandcore";

  /// <summary>Seats a held dry core in the first bedded piece without one and takes it from the hand; a creative player keeps it. A core is an item with the attribute <c>sandcore</c>, <c>"dry"</c> or <c>"green"</c>. Refuses with the <see cref="CoreRefusalCode"/> of <c>coreseat</c> when no bedded piece waits for a core, <paramref name="shutCode"/> when the mould is shut over it, that of <c>greencore</c> for a green core and that of <c>wrongcore</c> for a core of another kind than the pattern's.</summary>
  /// <param name="byPlayer">The clicking player.</param>
  /// <param name="held">The active hotbar stack, or null for an empty hand.</param>
  /// <param name="shutCode">The refusal's code while the mould is shut; null while it is open.</param>
  /// <returns>True when a core was held, seated or refused; false for anything else.</returns>
  protected internal bool SeatHeldCore(
    IPlayer byPlayer,
    ItemStack? held,
    string? shutCode = null
  ) => Told(AnswerHeldCore(byPlayer, held, shutCode), byPlayer);

  private ClickAnswer AnswerHeldCore(
    IPlayer byPlayer,
    ItemStack? held,
    string? shutCode
  ) {
    string? state = held?.Collectible?.Attributes?[CoreAttribute]?.AsString();
    if (state is not ("dry" or "green"))
      return ClickAnswer.Pass;
    if (Api.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;

    if (CoreWanted is not { } core)
      return ClickAnswer.Refused(
        CoreRefusalCode("coreseat"),
        Kind is { } kind ? Lang.Get(kind.Name) : ""
      );
    if (shutCode != null)
      return ClickAnswer.Refused(shutCode);
    if (state == "green")
      return ClickAnswer.Refused(CoreRefusalCode("greencore"));
    if (held!.Collectible.Code.ToString() != core)
      return ClickAnswer.Refused(CoreRefusalCode("wrongcore"), CoreName(core));

    SeatCore();
    if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
      byPlayer.InventoryManager.ActiveHotbarSlot.TakeOut(1);
    byPlayer.InventoryManager.ActiveHotbarSlot.MarkDirty();
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.4f);
    return ClickAnswer.Taken;
  }

  /// <summary>The ingame error code of a refused core; <c>exlib-sandstation-</c> and the reason by default.</summary>
  /// <param name="reason"><c>coreseat</c>, <c>greencore</c> or <c>wrongcore</c>.</param>
  protected internal virtual string CoreRefusalCode(string reason) =>
    "exlib-sandstation-" + reason;

  private string CoreName(string code) =>
    Api.World.GetItem(new AssetLocation(code)) is { } item
      ? ForeignAsk.NameOf(item)
      : code;

  #endregion

  #region Seams

  /// <summary>Whether the station may draw metal from its feed this tick; <see cref="SandStationLogic.CanIntake"/> unless a station narrows it.</summary>
  protected internal virtual bool IntakeAllowed() =>
    Cell is { } cell
    && SandStationLogic.CanIntake(
      HasImpression,
      cavityFull: cell.CellAmount >= cell.MaxUnitCapacity,
      solidified: cell.Solidified
    );

  /// <summary>Lets a station resolve its own verbs before the shared casting verbs.</summary>
  /// <param name="byPlayer">The clicking player.</param>
  /// <param name="held">The active hotbar stack, or null for an empty hand.</param>
  /// <returns>True when the click was handled; the base station handles none.</returns>
  protected internal virtual bool OnStationInteract(
    IPlayer byPlayer,
    ItemStack? held
  ) => false;

  /// <summary>Called with the units drawn from the launder each time a tick pulls metal.</summary>
  /// <param name="accepted">Units this pull put in the cavity; above 0.</param>
  protected internal virtual void OnPulled(int accepted) { }

  /// <summary>Whether the cast in the cavity is all scrap whatever it holds; false for the base station.</summary>
  protected internal virtual bool PourIsScrap => false;

  /// <summary>Called once the cavity is emptied by a shake-out, after the station is rammed full again.</summary>
  protected internal virtual void OnShakenOut() { }

  /// <summary>Called after each launder pull or carried pour put metal in the cavity.</summary>
  /// <param name="units">Units that entered the cavity; above 0.</param>
  /// <param name="metal">Item code of the metal.</param>
  /// <param name="temperatureC">Temperature of the cavity's metal in degrees Celsius.</param>
  protected internal virtual void OnMetalMoved(
    int units,
    string metal,
    float temperatureC
  ) { }

  /// <summary>Called after a pull from the canal across a launder face put metal in the cavity, beside <see cref="OnMetalMoved"/>; not for a carried pour.</summary>
  /// <param name="face">Index in <see cref="LaunderFaces"/> of the face pulled from.</param>
  /// <param name="units">Units this pull put in the cavity; above 0.</param>
  protected internal virtual void OnFaceFed(int face, int units) { }

  /// <summary>Called at the end of each one-second server tick.</summary>
  /// <param name="dt">Seconds since the previous tick.</param>
  protected internal virtual void OnStationTick(float dt) { }

  /// <summary>The box a carried pour lands in, over any pressed piece of an open mould or here, in block units (0 to 1) facing north, or null when any hit on the block opens the pour; by default the block's <c>sandStation.cup</c> attribute, given in voxels, and without one the first of <see cref="TapCups"/> at face 0.</summary>
  protected internal virtual Cuboidf? CupBox =>
    DeclaredCup ?? (TapCups(0) is [var cup, ..] ? cup : null);

  /// <summary>The boxes beside <see cref="CupBox"/> a carried pour may also land in, in block units facing north: every other of <see cref="TapCups"/> over the <see cref="LaunderFaces"/>, none for a block that declares <c>sandStation.cup</c>. Read only while <see cref="CupBox"/> is set.</summary>
  protected internal virtual IReadOnlyList<Cuboidf> ExtraCupBoxes =>
    DeclaredCup != null
      ? []
      :
      [
        .. TapCups(0).Skip(1),
        .. Enumerable.Range(0, LaunderFaces.Count).Skip(1).SelectMany(TapCups),
      ];

  private Cuboidf? DeclaredCup =>
    Block?.Attributes?["sandStation"]?["cup"]?.AsArray<float>()
      is { Length: 6 } c
      ? new Cuboidf(
        c[0] / 16f,
        c[1] / 16f,
        c[2] / 16f,
        c[3] / 16f,
        c[4] / 16f,
        c[5] / 16f
      )
      : null;

  /// <summary>Height of the station's rim in voxels of the principal cell's frame, the top of every tap's cup; 16 by default.</summary>
  protected internal virtual float TapRim => 16f;

  /// <summary>The feed surfaces of the tap at <paramref name="face"/> in the filling drawn now: its <c>Tap</c> elements for face 0 and its <c>Tap2</c> elements for face 1, in voxels.</summary>
  /// <param name="face">Index in <see cref="LaunderFaces"/>.</param>
  /// <returns>The tap's boxes as the filling of the recorded feed side draws them (the <c>-right</c> filling on the right); empty for a face the filling gives no tap.</returns>
  protected internal IReadOnlyList<Cuboidf> TapSurfaces(int face) =>
    face switch {
      0 => FillingBoxes("Tap", except: "Tap2"),
      1 => FillingBoxes("Tap2"),
      _ => [],
    };

  /// <summary>The boxes a carried pour may land in at the tap of <paramref name="face"/>, one per tap element as <see cref="TapCup"/> has it under <see cref="TapRim"/>; empty for a face the filling gives no tap.</summary>
  /// <param name="face">Index in <see cref="LaunderFaces"/>.</param>
  protected internal IReadOnlyList<Cuboidf> TapCups(int face) =>
    [.. TapSurfaces(face).Select(tap => TapCup(tap, TapRim))];

  /// <summary>The box a carried pour may land in at a tap: the tap's footprint from its foot up to the rim, in block units.</summary>
  /// <param name="tap">The tap in voxels of the principal cell's frame.</param>
  /// <param name="rim">Height of the station's rim in the same voxels.</param>
  protected internal static Cuboidf TapCup(Cuboidf tap, float rim) =>
    new(
      tap.X1 / 16f,
      tap.Y1 / 16f,
      tap.Z1 / 16f,
      tap.X2 / 16f,
      rim / 16f,
      tap.Z2 / 16f
    );

  /// <summary>Whether <paramref name="hitPosition"/>, in block units, lies in one of the cups turned to this block's facing.</summary>
  internal bool InCup(Vec3d hitPosition) =>
    CupBox is not { } cup || Hits([cup, .. ExtraCupBoxes], hitPosition);

  private bool OverPiece(Vec3d hitPosition) =>
    Spec is { Mould: MouldKind.Open } spec
    && Hits(
      [.. spec.PressedBoxes(_pressed).Select(box => TapCup(box, TapRim))],
      hitPosition
    );

  // The boxes are in block units facing north.
  private bool Hits(Cuboidf[] boxes, Vec3d hitPosition) =>
    ExOrientation
      .RotateBoxes(boxes, ExOrientation.AngleFromSide(Block.Variant["side"]))
      .Any(b => b.Contains(hitPosition.X, hitPosition.Y, hitPosition.Z));

  #endregion

  #region Lifecycle

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (Spec != null)
      ApplyToCell();
    if (api.Side == EnumAppSide.Server)
      EmptyOrphanedPour();
    _glow.Resume(this, RelightGlow);

    if (api is ICoreClientAPI capi) {
      _drawnState = DrawnState;
      RebuildRenderer(capi);
      RebuildFeedRenderer(capi);
      RegisterGameTickListener(
        _ => {
          UpdateRenderer();
          UpdateFeedRenderer();
        },
        1000
      );
    }
  }

  /// <summary>Redraws the metal and feed renderers on the client for the exchanged block's facing; the server keeps its state.</summary>
  /// <param name="block">The block now at this position.</param>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    if (Api is ICoreClientAPI capi) {
      RebuildRenderer(capi);
      RebuildFeedRenderer(capi);
    }
  }

  /// <summary>Breaking a station with a <c>pit</c>, or blowing it up, returns the sand <see cref="FirstSand"/>
  /// recorded on it.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (
      Api.Side == EnumAppSide.Server
      && Block is BlockSandStation { Pit: { } pit }
    )
      FirstSand.Refund(this, pit["sand"].AsInt(), byPlayer);
    base.OnBlockBroken(byPlayer);
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    DisposeRenderers();
    base.OnBlockRemoved();
  }

  /// <inheritdoc/>
  public override void OnBlockUnloaded() {
    DisposeRenderers();
    base.OnBlockUnloaded();
  }

  private void DisposeRenderers() {
    DisposePieceRenderers();
    DisposeFeedRenderers();
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _spec = null;
    if (
      _patternCode != null
      && worldForResolving != null
      && _patternCode.ResolvedCodeOrDropped(
        worldForResolving,
        $"{Block?.Code} at {Pos} cc_pattern"
      ) == null
    )
      DropImpression();
    if (Api is ICoreClientAPI capi) {
      RedrawIfChanged();
      RebuildRenderer(capi);
      if (FillingShapeRef == _feedShapeRef)
        UpdateFeedRenderer();
      else
        RebuildFeedRenderer(capi);
    }
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved))
      _lastGlow = saved;
    GlowRelight.Follow(this, before, _lastGlow, Pos);
  }

  /// <inheritdoc/>
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  private string? _drawnState;

  /// <summary>Everything the station's part of the chunk mesh is drawn from: the filling, its pressed and cored pieces, the joined taps and the construction stages built. A sync redraws the chunk only when it changed, so a derived class that draws more through <see cref="AddOverlay"/> adds what that depends on. The metal's amount and temperature are drawn by renderers and are no part of it.</summary>
  protected internal virtual string DrawnState =>
    $"{FillingShapeRef}|{Pressed}|{CoredLimit}|{_joinedFaces}|"
    + string.Join(
      ",",
      GetBehavior<ExRightClickConstructable>()?.shape?.SelectiveElements ?? []
    );

  private void RedrawIfChanged() {
    string state = DrawnState;
    if (state == _drawnState)
      return;
    _drawnState = state;
    MarkDirty(true);
  }

  // The impression of a pattern that no longer resolves cannot be pressed, poured or shaken out: the station
  // goes back to rammed sand and the pour in it, with no casting to become, is emptied.
  private void DropImpression() {
    _patternCode = null;
    _pressed = 0;
    _cores = 0;
    _coldBatches = 0;
    _feedGap = 0f;
    _fillTemperature = null;
    _fedFaces = 0;
    _sand = SandStationLogic.AfterShakeOut;
    _pourOrphaned = true;
    if (Api?.Side == EnumAppSide.Server)
      EmptyOrphanedPour();
  }

  private void EmptyOrphanedPour() {
    if (!_pourOrphaned || Cell is not { } cell)
      return;
    _pourOrphaned = false;
    cell.ClearContents();
    cell.ClearCapacity();
    cell.SetExposure(0f, CoolingContact.Sand);
  }

  /// <inheritdoc/>
  protected override void DeclareState(ExBlockState state) {
    state.Int("cc_joined", () => _joinedFaces, v => _joinedFaces = v);
    state.Tree(
      "cc_filltemp",
      tree => {
        if (_fillTemperature is { } fillTemperature)
          tree.SetFloat("cc_filltemp", fillTemperature);
        else
          tree.RemoveAttribute("cc_filltemp");
      },
      (tree, world) =>
        _fillTemperature = tree.HasAttribute("cc_filltemp")
          ? tree.GetFloat("cc_filltemp")
          : null
    );
    // A tree without the key reads every canal then at a tap as having fed the pour.
    state.Tree(
      "cc_fedfaces",
      tree => tree.SetInt("cc_fedfaces", _fedFaces),
      (tree, world) =>
        _fedFaces = tree.HasAttribute("cc_fedfaces")
          ? tree.GetInt("cc_fedfaces")
          : tree.GetInt("cc_joined")
    );
  }

  #endregion

  #region Server tick: pull from the launder, cool

  private void OnServerTick(float dt) {
    RefreshJoinedFaces();
    if (Cell is not { } cell)
      return;

    if (IntakeAllowed())
      PullFromLaunder(cell);

    TimeFeed(cell, dt);
    cell.EnsureMetalStack(Api.World);
    cell.UpdateThermal(Api.World);
    OnStationTick(dt);
    RelightGlow();
  }

  private IReadOnlyList<int[]> Batches(MoldSpec spec) =>
    SandStationLogic.FillBatches(spec.Fill, spec.Pieces, _pressed);

  private void TimeFeed(BEBehaviorMoltenCell cell, float dt) {
    if (!_fedThisTick && cell.CellAmount > 0)
      _feedGap += dt;
    _fedThisTick = false;
  }

  private void NoteFeed(int amountBefore) {
    if (Spec is { } spec)
      _coldBatches = SandStationLogic.ColdShut(
        _coldBatches,
        _feedGap,
        amountBefore,
        spec.UnitsPerPiece,
        Batches(spec)
      );
    _feedGap = 0f;
    _fedThisTick = true;
    if (amountBefore <= 0)
      _fedFaces = 0;
  }

  private bool FaceJoined(LaunderFace face) =>
    this.BlockEntityAt<BlockEntity>(
      Pos.AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z).Add(face.Facing)
    ) is IMoltenCell;

  private void RefreshJoinedFaces() {
    int joined = 0;
    int index = 0;
    foreach (LaunderFace face in LaunderFaces) {
      if (FaceJoined(face))
        joined |= 1 << index;
      index++;
    }
    if (joined == _joinedFaces)
      return;
    _joinedFaces = joined;
    MarkDirty(true);
  }

  private void PullFromLaunder(BEBehaviorMoltenCell cell) {
    int index = 0;
    foreach (LaunderFace face in LaunderFaces) {
      int accepted = PullFromFace(cell, face);
      if (accepted > 0) {
        _fedFaces |= 1 << index;
        OnFaceFed(index, accepted);
      }
      index++;
    }
  }

  private IMoltenCell? CellBeside(LaunderFace face) =>
    this.BlockEntityAt<BlockEntity>(
      Pos.AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z).Add(face.Facing)
    ) as IMoltenCell;

  private int PullFromFace(BEBehaviorMoltenCell cell, LaunderFace face) {
    if (
      CellBeside(face) is not { } src
      || src.Solidified
      || src.Sealed
      || src.CellAmount <= 0
      || src.IsPlatedAt(face.Facing.Opposite)
    )
      return 0;

    int want = Math.Min(PullRatePerTick, src.CellAmount);
    int before = cell.CellAmount;
    int accepted = cell.PushMetalRaw(
      want,
      src.CellMetalType,
      src.CellTemperature,
      Api.World
    );
    if (accepted <= 0)
      return 0;
    src.DrainMetal(accepted);
    NoteFeed(before);
    _fillTemperature = cell.CellTemperature;
    WarnOfScrap(before, cell.CellMetalType);
    OnMetalMoved(accepted, cell.CellMetalType, cell.CellTemperature);
    OnPulled(accepted);
    return accepted;
  }

  /// <summary>The launder faces of this placement, drained in this order each tick; empty when the block has no <c>side</c> variant and takes no launder feed. On a block with <c>feedSides</c> only the face of the recorded <see cref="FeedSide"/> is listed.</summary>
  public virtual IReadOnlyList<LaunderFace> LaunderFaces =>
    [
      .. LaunderFacesOf(Block)
        .Where(f => f.Side is null || f.Side == _feedSide),
    ];

  /// <summary>Whether the block takes its canal at either of two cells of its first face: <c>attributes.sandStation.feedSides</c>.</summary>
  private bool HasFeedSides =>
    Block?.Attributes?["sandStation"]?["feedSides"]?.AsBool() == true;

  /// <summary>The cell the canal fed from when the pattern was rammed, seen from the canal; <see cref="Casting.FeedSide.Left"/> on a block without <c>feedSides</c> and until a pattern is rammed.</summary>
  public FeedSide FeedSide => _feedSide;

  // The right when a canal stands only at the right cell; the left with none or both.
  private FeedSide SideOfCanal() =>
    HasFeedSides && SidedCanals() is (false, true)
      ? FeedSide.Right
      : FeedSide.Left;

  private (bool Left, bool Right) SidedCanals() {
    bool left = false;
    bool right = false;
    foreach (LaunderFace face in LaunderFacesOf(Block)) {
      if (face.Side is not { } side || CellBeside(face) == null)
        continue;
      if (side == FeedSide.Left)
        left = true;
      else
        right = true;
    }
    return (left, right);
  }

  /// <summary>The launder faces of a station block as placed. The first is the principal's own, on its <c>side</c> variant's facing turned around. Each entry of <c>attributes.sandStation.launderFaces</c> adds one more: <c>x</c>, <c>y</c>, <c>z</c> the footprint cell in the block's north frame (offset from the principal, 0 when absent) and <c>turns</c> the quarter turns clockwise from above that the facing is from the first face. Offsets are in the frame of the footprint offsets and turned as <see cref="StructureFillers"/> turns them, by <see cref="IFillerHost.StructureAngle"/> or, for a block that hosts no fillers, by the <c>side</c> variant. <c>attributes.sandStation.launderCourse</c> moves every face that many courses from the principal's (0 when absent). With <c>attributes.sandStation.feedSides</c> the first face is followed by its twin on the cell to the right of it seen from the canal, and the two carry <see cref="FeedSide.Left"/> and <see cref="FeedSide.Right"/>.</summary>
  /// <param name="block">A station block.</param>
  /// <returns>The faces with offsets in world terms for this placement, every side of a face included; empty when the block has no <c>side</c> variant.</returns>
  public static IReadOnlyList<LaunderFace> LaunderFacesOf(Block block) {
    if (
      ExOrientation.FacingFromSide(block.Variant["side"])?.Opposite
      is not { } first
    )
      return [];

    int angle = block is IFillerHost host
      ? host.StructureAngle
      : ExOrientation.AngleFromSide(block.Variant["side"]);
    JsonObject? station = block.Attributes?["sandStation"];
    int course = station?["launderCourse"]?.AsInt() ?? 0;
    bool sided = station?["feedSides"]?.AsBool() == true;

    Vec3i origin = new(0, course, 0);
    List<LaunderFace> faces =
    [
      new(origin, first, sided ? FeedSide.Left : null),
    ];
    if (sided) {
      Vec3i right = first.GetCCW().Normali;
      faces.Add(
        new LaunderFace(
          new Vec3i(origin.X + right.X, origin.Y, origin.Z + right.Z),
          first,
          FeedSide.Right
        )
      );
    }
    foreach (JsonObject entry in station?["launderFaces"]?.AsArray() ?? []) {
      Vec3i offset = ExOrientation.RotateOffset(
        entry["x"].AsInt(),
        entry["y"].AsInt() + course,
        entry["z"].AsInt(),
        angle
      );
      BlockFacing facing = Enumerable
        .Range(0, entry["turns"].AsInt() & 3)
        .Aggregate(first, (f, _) => f.GetCW());
      faces.Add(new LaunderFace(offset, facing));
    }
    return faces;
  }

  /// <summary>The facings a launder can sit on at one cell of a station's footprint.</summary>
  /// <param name="block">The station block, as placed.</param>
  /// <param name="principal">The principal's position.</param>
  /// <param name="cell">A world cell; one outside the footprint takes none.</param>
  /// <returns>The facings of the faces declared on <paramref name="cell"/>, in declaration order.</returns>
  public static IReadOnlyList<BlockFacing> LaunderFacingsAt(
    Block block,
    BlockPos principal,
    BlockPos cell
  ) =>
    [
      .. LaunderFacesOf(block)
        .Where(f =>
          f.Offset.X == cell.X - principal.X
          && f.Offset.Y == cell.Y - principal.Y
          && f.Offset.Z == cell.Z - principal.Z
        )
        .Select(f => f.Facing),
    ];

  #endregion

  #region Pour-in (ILiquidMetalSink)

  /// <inheritdoc/>
  public bool CanReceiveAny => IntakeAllowed();

  /// <inheritdoc/>
  public bool CanReceive(ItemStack metal) =>
    CanReceiveAny
    && Cell is { } cell
    && (
      cell.CellAmount <= 0
      || cell.CellMetalType == metal.Collectible.Code.ToString()
    );

  /// <inheritdoc/>
  public void BeginFill(Vec3d hitPosition) =>
    _pourAccepted = InCup(hitPosition) || OverPiece(hitPosition);

  /// <inheritdoc/>
  /// <remarks>Takes nothing when the pour began outside the cup and, on an open mould, off every pressed piece; the pour temperature is kept for the misrun check.</remarks>
  public void ReceiveLiquidMetal(
    ItemStack metal,
    ref int amount,
    float temperature
  ) {
    if (!_pourAccepted || !CanReceive(metal) || Cell is not { } cell)
      return;
    string code = metal.Collectible.Code.ToString();
    int before = cell.CellAmount;
    int accepted = cell.PushMetalRaw(amount, code, temperature, Api.World);
    if (accepted <= 0)
      return;
    amount -= accepted;
    NoteFeed(before);
    _fillTemperature = cell.CellTemperature;
    WarnOfScrap(before, code);
    OnMetalMoved(accepted, code, cell.CellTemperature);
  }

  /// <inheritdoc/>
  public void OnPourOver() => _pourAccepted = false;

  // In blocks, each way from the station.
  private const float ScrapWarningRange = 8f;

  // A launder feed has no pouring player, so everyone near is told, once, as the first metal enters.
  private void WarnOfScrap(int amountBefore, string metal) {
    if (
      amountBefore > 0
      || Api.Side != EnumAppSide.Server
      || Spec is not { } spec
      || spec.Takes(metal)
    )
      return;
    foreach (
      IPlayer player in Api.World.GetPlayersAround(
        Pos.ToVec3d().Add(0.5, 0.5, 0.5),
        ScrapWarningRange,
        ScrapWarningRange
      )
    )
      (player as IServerPlayer)?.SendIngameError(
        "exlib-sandstation-wrongmetal"
      );
  }

  #endregion

  #region Interactions (ram / imprint / shake-out)

  /// <summary>Routes a right-click to the one action it resolves to.</summary>
  /// <param name="byPlayer">The clicking player.</param>
  /// <returns>True when the click was handled; false lets the block's default interaction run.</returns>
  public bool OnInteract(IPlayer byPlayer) => Told(Answer(byPlayer), byPlayer);

  /// <summary><see cref="OnInteract"/> without sending the line of a refusal the station itself owns; a
  /// derived station's <see cref="OnStationInteract"/> sends its own and answers taken.</summary>
  internal ClickAnswer Answer(IPlayer byPlayer) {
    if (Cell is not { } cell || Kind is not { } kind)
      return ClickAnswer.Pass;

    ItemStack? held = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    bool holdingSand = kind.Matches(held?.Collectible?.Code?.ToString());
    bool holdingPattern = CastingPatterns.IsPattern(held?.Collectible);

    if (OnStationInteract(byPlayer, held))
      return ClickAnswer.Taken;
    if (AnswerHeldCore(byPlayer, held, null) is { Handled: true } core)
      return core;

    SandStationAction action = SandStationLogic.Decide(
      holdingSand,
      holdingPattern,
      emptyHand: held == null,
      _sand,
      HasImpression,
      hasMetal: cell.CellAmount > 0,
      isHardened: MoltenCooling.ShakeoutReady(
        cell.CellMetalType,
        cell.CellTemperature,
        cell.IsHardened
      ),
      closedImpression: ClosedImpression
    );

    switch (action) {
      case SandStationAction.RamSand:
        return RamSand(byPlayer);
      case SandStationAction.Imprint:
        return Imprint(byPlayer, held!);
      case SandStationAction.Press:
        return Press(byPlayer, held!);
      case SandStationAction.Harvest:
        return Harvest(byPlayer, cell);
      case SandStationAction.Bedded:
        return ClickAnswer.Refused("exlib-sandstation-bedded");
      case SandStationAction.TooHot:
        return ClickAnswer.Refused(
          "exlib-sandstation-toohot",
          ExMeasure.Temperature(ShakeoutTemperatureOf(cell))
        );
      case SandStationAction.HandFull:
        return ClickAnswer.Refused("exlib-sandstation-handfull");
      default:
        if (
          holdingPattern
          && cell.CellAmount <= 0
          && !HasImpression
          && _sand != SandStationLevel.Full
        )
          return ClickAnswer.Refused("exlib-sandstation-ramfirst");
        return ClickAnswer.Pass;
    }
  }

  // The temperature a shake-out of this metal waits for, deg C.
  private float ShakeoutTemperatureOf(BEBehaviorMoltenCell cell) {
    var metal = new AssetLocation(cell.CellMetalType);
    if (
      MetalRegistry.ShakeoutAtGateOf(metal)
      || Api.World.GetItem(metal) is not { } item
    )
      return IndustryValues.SandShakeoutTemperature;
    return MetalRegistry.HardenedThresholdOf(metal)
      * MoltenMetal.MeltingPointOf(Api.World, new ItemStack(item));
  }

  private bool Told(ClickAnswer answer, IPlayer byPlayer) {
    answer.Tell(Api.World, byPlayer);
    return answer.Handled;
  }

  private ClickAnswer RamSand(IPlayer byPlayer) {
    ControlPress.Take(byPlayer, Pos);
    if (Api.Side == EnumAppSide.Server) {
      _sand = SandStationLevel.Full;
      if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        byPlayer.InventoryManager.ActiveHotbarSlot.TakeOut(1);
      byPlayer.InventoryManager.ActiveHotbarSlot.MarkDirty();
      ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.5f);
      MarkDirty(true);
    }
    return ClickAnswer.Taken;
  }

  private ClickAnswer Imprint(IPlayer byPlayer, ItemStack pattern) {
    ControlPress.Take(byPlayer, Pos);
    if (CastingWork.SpecsOf(pattern.Collectible).Count == 0)
      return ClickAnswer.Refused("exlib-sandstation-badpattern");

    if (
      Kind is not { } kind
      || CastingWork.For(pattern.Collectible, kind) is not { } spec
    )
      return ClickAnswer.Refused(
        "exlib-sandstation-wrongstation",
        ForeignAsk.NameAt(Api.World, Block, Pos)
      );

    if (Api.Side == EnumAppSide.Server) {
      _patternCode = pattern.Collectible.Code.ToString();
      _pressed = 1;
      _feedSide = SideOfCanal();
      _spec = spec.ForSide(_feedSide);
      _sand = SandStationLogic.SandAfterImprint(
        _sand,
        spec.Mould == MouldKind.Closed
      );
      ApplyToCell();
      WearPattern(byPlayer, pattern);
      ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.6f);
      MarkDirty(true);
    }
    return ClickAnswer.Taken;
  }

  private ClickAnswer Press(IPlayer byPlayer, ItemStack pattern) {
    ControlPress.Take(byPlayer, Pos);
    if (Api.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (Spec is not { } spec || _patternCode == null)
      return ClickAnswer.Pass;

    SandStationPressOutcome outcome = SandStationLogic.Press(
      _patternCode,
      pattern.Collectible.Code.ToString(),
      _pressed,
      spec.Pieces
    );
    if (outcome == SandStationPressOutcome.Full)
      return ClickAnswer.Refused("exlib-sandstation-pressfull");
    if (outcome != SandStationPressOutcome.Bed)
      return ClickAnswer.Refused(
        "exlib-sandstation-pressotherpattern",
        PatternName
      );

    _pressed++;
    ApplyToCell();
    WearPattern(byPlayer, pattern);
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.6f);
    MarkDirty(true);
    return ClickAnswer.Taken;
  }

  private void WearPattern(IPlayer byPlayer, ItemStack pattern) {
    if (byPlayer.WorldData?.CurrentGameMode == EnumGameMode.Creative)
      return;
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    MachineToolWear.Apply(slot, 1);
    if (!slot.Empty)
      return;
    ExSounds.PlayAt(
      Api.World,
      byPlayer.Entity.Pos.AsBlockPos,
      HeldSounds.ToolBreak
    );
    Api.World.SpawnCubeParticles(
      byPlayer.Entity.Pos.XYZ.Add(0, byPlayer.Entity.SelectionBox.Y2 / 2, 0),
      pattern,
      0.25f,
      30
    );
  }

  /// <summary>Spawns what a shake-out of the set casting gives and empties the cell; nothing while the metal is liquid or the cell is empty. Server only.</summary>
  public void ShakeOutOnBreak() {
    if (BreakHarvest() is not { Length: > 0 } castings)
      return;
    foreach (ItemStack stack in castings)
      Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 0.6, 0.5));
    Cell?.ClearContents();
  }

  /// <summary>What a shake-out of the set casting gives, the cell left as it is: a break reads it before the block goes and spawns it after.</summary>
  /// <returns>Fresh stacks; empty while the metal is liquid, for an empty cell and on the client.</returns>
  public ItemStack[] BreakHarvest() =>
    Api?.Side == EnumAppSide.Server
    && Spec is { } spec
    && Cell is { Solidified: true, CellAmount: > 0 } cell
      ?
      [
        .. BuildHarvest(
          spec,
          cell,
          SandStationLogic.IsMisrun(_fillTemperature, spec.MinPourTemp)
        ),
      ]
      : [];

  private ClickAnswer Harvest(IPlayer byPlayer, BEBehaviorMoltenCell cell) {
    ControlPress.Take(byPlayer, Pos);
    if (Api.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;
    if (Spec is not { } spec)
      return ClickAnswer.Pass;

    bool misrun = SandStationLogic.IsMisrun(_fillTemperature, spec.MinPourTemp);
    foreach (ItemStack stack in BuildHarvest(spec, cell, misrun))
      Api.World.GiveOrDrop(byPlayer, stack, Pos.ToVec3d().Add(0.5, 0.6, 0.5));

    cell.ClearContents();
    cell.ClearCapacity();
    cell.SetExposure(0f, CoolingContact.Sand);
    _patternCode = null;
    _spec = null;
    _pressed = 0;
    _cores = 0;
    _coldBatches = 0;
    _feedGap = 0f;
    _fillTemperature = null;
    _fedFaces = 0;
    _sand = SandStationLogic.AfterShakeOut;
    OnShakenOut();
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.7f);
    MarkDirty(true);
    return ClickAnswer.Taken;
  }

  private IEnumerable<ItemStack> BuildHarvest(
    MoldSpec spec,
    BEBehaviorMoltenCell cell,
    bool misrun
  ) {
    SandStationYield yield = SandStationLogic.YieldOf(
      misrun || PourIsScrap || !spec.Takes(cell.CellMetalType),
      cell.CellAmount,
      spec.UnitsPerPiece,
      Batches(spec),
      _coldBatches,
      CoredLimit
    );

    if (yield.Parts > 0) {
      spec.Output.Resolve(Api.World, "sand station output for " + Block.Code);
      if (spec.Output.ResolvedItemstack?.Clone() is { } part) {
        part.StackSize = yield.Parts;
        yield return part;
      }
    }

    if (yield.ScrapUnits > 0) {
      ItemStack? scrap = MoltenChisel.BuildRecovery(
        Api.World,
        new AssetLocation(cell.CellMetalType),
        cell.CellTemperature,
        yield.ScrapUnits
      );
      if (scrap != null)
        yield return scrap;
    }
  }

  #endregion

  #region Incandescent block light

  /// <summary>Block-light value (0-24) the station gives from its liquid metal, in
  /// <see cref="HeatGlow.Light"/>'s steps; 0 while the cavity is empty or set.</summary>
  public byte GlowLightLevel =>
    GetBehavior<BEBehaviorMoltenCell>()
      is { CellAmount: > 0, Solidified: false } cell
      ? HeatGlow.Light(cell.CellTemperature, _lastGlow)
      : (byte)0;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  /// <summary>The light of the cell at <paramref name="pos"/> when a station stands there.</summary>
  /// <returns>The glow's HSV; null when no station stands at <paramref name="pos"/> or it is dark.</returns>
  public static byte[]? GlowHsv(IBlockAccessor blockAccessor, BlockPos? pos) =>
    pos != null
    && blockAccessor.GetBlockEntity(pos)
      is BlockEntitySandStation { LitGlow: > 0 and var glow }
      ? [8, 7, glow]
      : null;

  private readonly GlowHold _glow = new();
  private byte _lastGlow;

  private void RelightGlow() {
    byte before = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, before, RelightGlow);
    if (_lastGlow == before)
      return;
    GlowRelight.Apply(Api.World.BlockAccessor, before, _lastGlow, Pos);
    MarkDirty();
  }

  #endregion

  #region Rendering

  /// <summary>The shape asset of the sand drawn now, or null when none is. An impression's filling on the right <see cref="FeedSide"/> is the shape's <c>-right</c> twin.</summary>
  internal string? FillingShapeRef {
    get {
      if (Kind is not { } kind)
        return null;
      string? shape = SandStationLogic.FillingShape(
        kind,
        _sand,
        HasImpression,
        Spec?.Shape,
        ClosedImpression
      );
      return shape != null && HasImpression && shape == Spec?.Shape
        ? SidedShape(shape)
        : shape;
    }
  }

  /// <summary>The filling of an impression's shape on the recorded <see cref="FeedSide"/>: the shape itself on the left, its <c>-right</c> twin on the right. A twin that is not an asset falls back to the shape, with a warning logged once.</summary>
  /// <param name="shapeRef">The impression's filling shape asset.</param>
  private string SidedShape(string shapeRef) =>
    !HasFeedSides
      ? shapeRef
      : SandStationLogic.SidedFilling(
        shapeRef,
        _feedSide,
        twin => {
          AssetLocation loc = new(twin);
          return Api.Assets.Exists(
            new AssetLocation(loc.Domain, "shapes/" + loc.Path + ".json")
          );
        },
        missing => {
          if (MissingTwins.TryAdd(missing, 0))
            Api.Logger.Warning(
              "Sand station filling {0} not found; drawing the left filling for the right feed side.",
              missing
            );
        }
      );

  private static readonly ConcurrentDictionary<string, byte> MissingTwins =
    new();

  /// <summary>Lets every missing filling be logged again; run when a world starts loading.</summary>
  internal static void ResetForWorld() => MissingTwins.Clear();

  /// <summary>The filling's top-level element-name prefix of the tap that the launder face at <paramref name="face"/> (its index in <see cref="LaunderFaces"/>) feeds. The elements are drawn only while a molten cell stands across that face; null draws the face's tap always. By default <c>Tap2</c> for face 1 and null for every other.</summary>
  /// <param name="face">Index in <see cref="LaunderFaces"/>.</param>
  protected internal virtual string? TapPrefix(int face) =>
    face == 1 ? "Tap2" : null;

  private string[] UnjoinedTapPrefixes() {
    List<string> prefixes = [];
    for (int i = 0; i < LaunderFaces.Count; i++)
      if ((_joinedFaces & (1 << i)) == 0 && TapPrefix(i) is { } prefix)
        prefixes.Add(prefix);
    return [.. prefixes];
  }

  /// <summary>The surfaces of the feed in the shape's frame, in voxels, <c>Y1</c> the sand floor under the metal and <c>Y2</c> the top of its bed; by default <see cref="TapSurfaces"/> of every launder face, empty where the filling draws no tap.</summary>
  protected internal virtual IReadOnlyList<Cuboidf> FeedSurfaces =>
    [.. Enumerable.Range(0, LaunderFaces.Count).SelectMany(TapSurfaces)];

  /// <summary>The feed surfaces of the tap the launder face at <paramref name="face"/> feeds, in the order the metal runs over them. Drawn only while that tap is. By default <see cref="FeedSurfaces"/> as face 0 of a station with one launder face, else <see cref="TapSurfaces"/>.</summary>
  /// <param name="face">Index in <see cref="LaunderFaces"/>.</param>
  protected internal virtual IReadOnlyList<Cuboidf> FeedSurfacesOf(int face) {
    int faces = LaunderFaces.Count;
    if (face == 0 && faces < 2)
      return FeedSurfaces;
    return face < faces ? TapSurfaces(face) : [];
  }

  /// <summary>The shape whose taps the station is fed at, without <c>shapes/</c> and <c>.json</c>: the filling drawn now by default. A station whose closed pour carries its tap in the cope's filling names that one. Null while no filling is drawn.</summary>
  protected internal virtual string? FeedShapeRef => FillingShapeRef;

  /// <summary>The boxes of the top-level elements of <see cref="FeedShapeRef"/> whose names start with <paramref name="prefix"/>, in voxels of the shape's frame facing north.</summary>
  /// <param name="prefix">Start of the element names to take.</param>
  /// <param name="except">Start of element names to leave out of those <paramref name="prefix"/> matches; null leaves none out.</param>
  /// <returns>One box per element in the shape's order; empty when no filling is drawn, its shape is missing, or no element matches.</returns>
  protected internal IReadOnlyList<Cuboidf> FillingBoxes(
    string prefix,
    string? except = null
  ) {
    if (FeedShapeRef is not { } shapeRef)
      return [];
    var loc = new AssetLocation(shapeRef);
    if (
      ExMeshCache.LoadShape(
        Api,
        new AssetLocation(loc.Domain, "shapes/" + loc.Path + ".json")
      )
      is not { Elements: { } elements }
    )
      return [];
    return
    [
      .. elements
        .Where(e =>
          e.Name is { } name
          && name.StartsWith(prefix)
          && (except is null || !name.StartsWith(except))
        )
        .Select(e => new Cuboidf(
          (float)e.From[0],
          (float)e.From[1],
          (float)e.From[2],
          (float)e.To[0],
          (float)e.To[1],
          (float)e.To[2]
        )),
    ];
  }

  private bool TapDrawn(int face) =>
    TapPrefix(face) is null || (_joinedFaces & (1 << face)) != 0;

  /// <summary>Adds the meshes a station draws over its filling; none by default.</summary>
  protected internal virtual void AddOverlay(
    ICoreClientAPI capi,
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) { }

  /// <summary>The height in voxels the mould is parted at now, so that no sand stands over it and the metal is drawn cut off there; null, the default, while the sand is whole.</summary>
  protected internal virtual float? PartedAt => null;

  private float RotationY => (Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;

  private void RebuildRenderer(ICoreClientAPI capi) {
    DisposePieceRenderers();
    if (Spec is not { } spec || spec.Cavity.Length == 0)
      return;

    foreach (Cuboidf[] boxes in spec.BoxesPerPiece.Take(Math.Max(1, _pressed))) {
      MoltenSurfaceRenderer renderer = BuildImpressionRenderer(
        capi,
        Pos,
        RotationY,
        boxes,
        spec.Cavity[0].Y1 / 16f,
        DrawnTop(spec) - spec.Cavity[0].Y1
      );
      capi.Event.RegisterRenderer(renderer, EnumRenderStage.Opaque);
      _pieceRenderers.Add(renderer);
    }
    UpdateRenderer();
  }

  // An open pour's head stands over its pieces up to the sand's top; under a cope it stands in the sprue and risers.
  private static float DrawnTop(MoldSpec spec) =>
    spec.Mould == MouldKind.Open ? MoldFeedRun.Top(spec) : spec.Cavity[0].Y2;

  /// <summary>Creates the renderer of one pressed piece's metal: every box of the piece is drawn at once as one surface.</summary>
  internal static MoltenSurfaceRenderer BuildImpressionRenderer(
    ICoreClientAPI capi,
    BlockPos pos,
    float rotY,
    Cuboidf[] boxes,
    float floorY,
    float height
  ) => new(pos, capi, boxes, rotY, floorY, height, combine: true);

  private void DisposePieceRenderers() {
    foreach (MoltenSurfaceRenderer renderer in _pieceRenderers)
      renderer.Dispose();
    _pieceRenderers.Clear();
  }

  private void DisposeFeedRenderers() {
    foreach ((_, MoltenSurfaceRenderer surface) in _feedRenderers)
      surface.Dispose();
    _feedRenderers.Clear();
    foreach ((_, _, MoltenSurfaceRenderer surface) in _cutRenderers)
      surface.Dispose();
    _cutRenderers.Clear();
  }

  private string? _feedShapeRef;

  private void RebuildFeedRenderer(ICoreClientAPI capi) {
    DisposeFeedRenderers();
    _feedShapeRef = FillingShapeRef;
    if (Spec is { Feeds.Count: > 0 } spec) {
      BuildCutRenderers(capi, spec);
      UpdateFeedRenderer();
      return;
    }
    for (int face = 0; face < Math.Max(1, LaunderFaces.Count); face++)
      foreach (Cuboidf surface in FeedSurfacesOf(face)) {
        MoltenSurfaceRenderer renderer = BuildFeedRenderer(
          capi,
          Pos,
          RotationY,
          [surface]
        );
        capi.Event.RegisterRenderer(renderer, EnumRenderStage.Opaque);
        _feedRenderers.Add((face, renderer));
      }
    UpdateFeedRenderer();
  }

  private void BuildCutRenderers(ICoreClientAPI capi, MoldSpec spec) {
    for (int i = 0; i < spec.Feeds.Count; i++)
      foreach (Cuboidf box in spec.Feeds[i].Boxes) {
        MoltenSurfaceRenderer renderer = BuildFeedRenderer(
          capi,
          Pos,
          RotationY,
          [box]
        );
        capi.Event.RegisterRenderer(renderer, EnumRenderStage.Opaque);
        _cutRenderers.Add((i, box, renderer));
      }
  }

  private int FirstFace(int faces) =>
    Enumerable
      .Range(0, LaunderFaces.Count)
      .FirstOrDefault(face => (faces & (1 << face)) != 0);

  private bool Fed(int face) => (_fedFaces & (1 << face)) != 0;

  private void UpdateCutRenderers(MoldSpec spec) {
    int amount = Cell?.CellAmount ?? 0;
    bool closed = spec.Mould == MouldKind.Closed;
    float?[] levels = MoldFeedRun.Levels(
      spec,
      _pressed,
      amount,
      FirstFace(closed ? _joinedFaces : _fedFaces)
    );
    float? parted = closed ? PartedAt : null;
    ItemStack? metal = CellMetal();
    foreach (
      (int feed, Cuboidf box, MoltenSurfaceRenderer surface) in _cutRenderers
    ) {
      float? level = levels[feed];
      if (parted is { } cut)
        level = box.Y1 < cut && level is { } high ? Math.Min(high, cut) : null;
      else if (
        closed
        && spec.Feeds[feed].Kind
          is not (MoldFeedKind.Tap or MoldFeedKind.Sprue or MoldFeedKind.Riser)
      )
        level = null;
      else if (
        !closed
        && (
          _fedFaces == 0
          || spec.Feeds[feed].Kind == MoldFeedKind.Tap
            && !Fed(
              spec.Feeds.Take(feed).Count(f => f.Kind == MoldFeedKind.Tap)
            )
        )
      )
        level = null;
      ShowFeed(
        surface,
        level is { } stands
          ? GameMath.Clamp(
            (
              FillingSurfaces.Stand(FillingSurfaces.Feed, stands, Kind?.Surface)
              - box.Y1
            ) / (box.Y2 - box.Y1),
            0f,
            1f
          )
          : 0f,
        metal,
        Cell?.CellTemperature ?? 0f
      );
    }
  }

  /// <summary>Creates the renderer that draws <paramref name="surfaces"/> as one metal surface, all at the height of the first.</summary>
  internal static MoltenSurfaceRenderer BuildFeedRenderer(
    ICoreClientAPI capi,
    BlockPos pos,
    float rotY,
    IReadOnlyList<Cuboidf> surfaces
  ) =>
    new(
      pos,
      capi,
      [.. surfaces],
      rotY,
      surfaces[0].Y1 / 16f,
      surfaces[0].Y2 - surfaces[0].Y1,
      combine: true
    );

  private ItemStack? MetalStack(string? code) =>
    !string.IsNullOrEmpty(code)
    && Api.World.GetItem(new AssetLocation(code)) is { } item
      ? new ItemStack(item)
      : null;

  private ItemStack? CellMetal() => MetalStack(Cell?.CellMetalType);

  /// <summary>Whether the pour's metal surface is drawn; while the pour fills the pressed pieces by default, and not once they are full. On an open mould it is drawn only at the taps of faces a canal has fed in this pour. When it is not, a tap draws the metal standing in the molten cell across its launder face, at that cell's temperature.</summary>
  protected internal virtual bool FeedShown =>
    SandStationLogic.FeedFilling(Spec, Pressed, Cell?.CellAmount ?? 0);

  /// <summary>How far the metal has run along each tap's feed surfaces, 0 to 1: the surfaces fill one after another in <see cref="FeedSurfacesOf"/> order. 1 while <see cref="FeedShown"/> and 0 otherwise by default.</summary>
  protected internal virtual float FeedFill => FeedShown ? 1f : 0f;

  /// <summary>Item code of the metal the feed surface draws; the cell's metal by default, null or empty draws none.</summary>
  protected internal virtual string? FeedMetalCode => Cell?.CellMetalType;

  /// <summary>Temperature in degrees Celsius the feed surface glows at; the cell's by default.</summary>
  protected internal virtual float FeedTemperature =>
    Cell?.CellTemperature ?? 0f;

  private void UpdateFeedRenderer() {
    if (_cutRenderers.Count > 0) {
      if (Spec is { } laid)
        UpdateCutRenderers(laid);
      return;
    }
    bool pouring = FeedShown;
    ItemStack? poured = MetalStack(FeedMetalCode);
    float pouredFill = FeedFill;
    float pouredTemperature = FeedTemperature;
    bool open = Spec?.Mould == MouldKind.Open;
    foreach (int face in _feedRenderers.Select(f => f.Face).Distinct()) {
      var surfaces = _feedRenderers.Where(f => f.Face == face).ToList();
      IMoltenCell? standing = pouring ? null : StandingAcross(face);
      float faceFill =
        !TapDrawn(face) ? 0f
        : standing != null ? 1f
        : open && !Fed(face) ? 0f
        : pouredFill;
      ItemStack? metal =
        standing != null ? MetalStack(standing.CellMetalType) : poured;
      float temperature = standing?.CellTemperature ?? pouredTemperature;
      for (int k = 0; k < surfaces.Count; k++)
        ShowFeed(
          surfaces[k].Surface,
          GameMath.Clamp(faceFill * surfaces.Count - k, 0f, 1f),
          metal,
          temperature
        );
    }
  }

  private IMoltenCell? StandingAcross(int face) =>
    face < LaunderFaces.Count
    && this.BlockEntityAt<BlockEntity>(
      Pos.AddCopy(
          LaunderFaces[face].Offset.X,
          LaunderFaces[face].Offset.Y,
          LaunderFaces[face].Offset.Z
        )
        .Add(LaunderFaces[face].Facing)
    )
      is IMoltenCell { CellAmount: > 0 } across
    && !across.IsPlatedAt(LaunderFaces[face].Facing.Opposite)
      ? across
      : null;

  /// <summary>Draws the feed's metal surface while <paramref name="shown"/> and hides it otherwise.</summary>
  internal static void ShowFeed(
    MoltenSurfaceRenderer feed,
    bool shown,
    ItemStack? metal,
    float temperature
  ) => ShowFeed(feed, shown ? 1f : 0f, metal, temperature);

  /// <summary>Draws the feed's metal surface filled to <paramref name="fill"/> (0 to 1); 0 or no metal hides it.</summary>
  internal static void ShowFeed(
    MoltenSurfaceRenderer feed,
    float fill,
    ItemStack? metal,
    float temperature
  ) {
    bool shown = fill > 0f && metal != null;
    feed.FillRatio = shown ? fill : 0f;
    feed.MetalStack = shown ? metal : null;
    feed.Temperature = temperature;
  }

  private void UpdateRenderer() {
    if (
      _pieceRenderers.Count == 0
      || Spec is not { } spec
      || Cell is not { } cell
    )
      return;
    int[] fills = SandStationLogic.PieceFills(
      cell.CellAmount,
      spec.UnitsPerPiece,
      SandStationLogic.FillBatches(
        spec.Fill,
        spec.Pieces,
        Math.Max(1, _pressed)
      )
    );
    ItemStack? metal = CellMetal();
    int pressed = Math.Max(1, _pressed);
    bool headed = cell.CellAmount > pressed * spec.UnitsPerPiece;
    float floor = spec.Cavity[0].Y1;
    float top = DrawnTop(spec);
    for (int i = 0; i < _pieceRenderers.Count; i++) {
      MoltenSurfaceRenderer renderer = _pieceRenderers[i];
      float level =
        headed ? MoldFeedRun.Level(spec, pressed, cell.CellAmount, fills)
        : i < fills.Length ? MoldFeedRun.PieceLevel(spec, fills[i])
        : floor;
      if (spec.Mould == MouldKind.Closed && PartedAt is { } parted)
        level = Math.Min(level, parted);
      renderer.FillRatio = GameMath.Clamp(
        (
          FillingSurfaces.Stand(FillingSurfaces.Piece, level, Kind?.Surface)
          - floor
        ) / (top - floor),
        0f,
        1f
      );
      renderer.Temperature = cell.CellTemperature;
      renderer.MetalStack = metal;
    }
  }

  /// <inheritdoc/>
  /// <remarks>Filling shapes key their sand texture as <c>andesite</c>, bound to the block's own texture of that name.</remarks>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is ICoreClientAPI capi) {
      if (
        FillingShapeRef is { } shapeRef
        && ExMeshCache.GetOrCreate(
          capi,
          Block,
          SandStationLogic.FillingMeshKey(shapeRef, Pressed, CoredLimit)
            + "|"
            + string.Join(",", UnjoinedTapPrefixes()),
          () => BuildFillingMesh(capi, tesselator, shapeRef)
        )
          is { } mesh
      )
        mesher.AddMeshData(mesh);
      AddOverlay(capi, mesher, tesselator);
    }

    return base.OnTesselation(mesher, tesselator);
  }

  /// <summary>Tesselates a filling shape in the block's frame.</summary>
  /// <param name="shapeRef">The filling shape asset.</param>
  /// <param name="prune">Narrows the loaded shape; null prunes it to the pressed pieces.</param>
  /// <param name="place">Moves the finished mesh while it is still in the north frame; null leaves it.</param>
  /// <returns>The mesh, or null when the shape is not found.</returns>
  protected MeshData? BuildFillingMesh(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    string shapeRef,
    System.Func<Shape, Shape>? prune = null,
    System.Action<MeshData>? place = null
  ) {
    var loc = new AssetLocation(shapeRef);
    if (
      ExMeshCache.LoadShape(
        Api,
        new AssetLocation(loc.Domain, "shapes/" + loc.Path + ".json")
      )
      is not { } shape
    )
      return null;

    if ((shape.Elements ?? []).Any(e => e.Name == FillingShape.MetalGroup))
      shape = ExShapeElements.Without(shape, [FillingShape.MetalGroup]);
    Shape drawn =
      prune?.Invoke(shape)
      ?? SandStationLogic.PrunedToPressed(shape, Pressed, CoredLimit);
    string[] unjoined = UnjoinedTapPrefixes();
    if (unjoined.Length > 0)
      drawn = ExShapeElements.Without(
        drawn,
        [
          .. (drawn.Elements ?? [])
            .Select(e => e.Name ?? "")
            .Where(n => unjoined.Any(n.StartsWith)),
        ]
      );
    tesselator.TesselateShape(
      "sandstation-filling",
      drawn,
      out MeshData mesh,
      capi.Tesselator.GetTextureSource(Block)
    );
    place?.Invoke(mesh);
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  #endregion

  #region Block info

  /// <inheritdoc/>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Cell is not { } cell)
      return;

    if (!HasImpression) {
      dsc.AppendLine(
        Lang.Get(
          _sand == SandStationLevel.Full
            ? "exlib:sandstation-needspattern"
            : "exlib:sandstation-needssand"
        )
      );
      return;
    }

    if (HasFeedSides)
      AppendFeedSide(dsc);

    if (cell.CellAmount <= 0) {
      dsc.AppendLine(
        Spec is { Pieces: > 1 } spec
          ? Lang.Get(
            "exlib:sandstation-readypieces",
            PatternName,
            _pressed,
            spec.Pieces,
            PressedCapacity
          )
          : Lang.Get("exlib:sandstation-ready", PatternName, PressedCapacity)
      );
      if (Spec is { MinPourTemp: > 0f } poured)
        dsc.AppendLine(
          Lang.Get(
            ExlibLang.SandstationMinpour,
            ExMeasure.Temperature(poured.MinPourTemp)
          )
        );
      AppendCoreInfo(dsc, poured: false);
      return;
    }

    dsc.AppendLine(
      Lang.Get(
        "exlib:sandstation-casting",
        cell.CellAmount,
        cell.MaxUnitCapacity,
        Lang.Get(
          SandStationLogic.MetalStateKey(
            cell.CellTemperature,
            MetalStack(cell.CellMetalType) is { } stack
              ? MoltenMetal.MeltingPointOf(Api.World, stack)
              : 0f,
            cell.IsHardened,
            MoltenCooling.ShakeoutReady(
              cell.CellMetalType,
              cell.CellTemperature,
              cell.IsHardened
            )
          )
        ),
        MoltenMetal.FormatTemperature(cell.CellTemperature)
      )
    );
    AppendPourInfo(dsc);
    if (Spec is { } cast && !cast.Takes(cell.CellMetalType))
      dsc.AppendLine(Lang.Get("exlib:sandstation-wrongmetal"));
    if (_coldBatches != 0)
      dsc.AppendLine(Lang.Get("exlib:sandstation-coldshut"));
    AppendCoreInfo(dsc, poured: true);
  }

  private void AppendFeedSide(StringBuilder dsc) {
    bool right = _feedSide == FeedSide.Right;
    dsc.AppendLine(
      Lang.Get(
        right ? "exlib:sandstation-feedright" : "exlib:sandstation-feedleft"
      )
    );
    (bool left, bool rightCanal) = SidedCanals();
    if (right ? left : rightCanal)
      dsc.AppendLine(
        Lang.Get(
          right
            ? "exlib:sandstation-leftunjoined"
            : "exlib:sandstation-rightunjoined"
        )
      );
  }

  /// <summary>Names the temperature the metal came in at against the pattern's minimum, and a misrun when it came in
  /// below. Nothing before a pour or for a pattern with no minimum.</summary>
  private void AppendPourInfo(StringBuilder dsc) {
    if (
      _fillTemperature is not { } poured
      || Spec is not { MinPourTemp: > 0f } spec
    )
      return;
    dsc.AppendLine(
      Lang.Get(
        SandStationLogic.IsMisrun(poured, spec.MinPourTemp)
          ? ExlibLang.SandstationMisrun
          : ExlibLang.SandstationPoured,
        ExMeasure.Temperature(poured),
        ExMeasure.Temperature(spec.MinPourTemp)
      )
    );
  }

  /// <summary>One line for a cored pattern's cores: before the pour, while bedded pieces have none, the core to set
  /// and how many are set; otherwise the count alone. Nothing for an uncored pattern or before a press.</summary>
  private void AppendCoreInfo(StringBuilder dsc, bool poured) {
    if (Spec is not { Core: { } core } || Pressed == 0)
      return;
    if (poured || Cores >= Pressed) {
      dsc.AppendLine(Lang.Get("exlib:sandstation-cored", Cores, Pressed));
      return;
    }
    dsc.AppendLine(
      Lang.Get(
        "exlib:sandstation-core",
        Api?.World.GetItem(new AssetLocation(core)) is { } item
          ? ForeignAsk.NameOf(item)
          : core,
        Cores,
        Pressed
      )
    );
  }

  #endregion
}

/// <summary>Which of the two cells of a station's face a canal feeds it at, seen from the canal.</summary>
public enum FeedSide {
  /// <summary>The principal's cell.</summary>
  Left,

  /// <summary>The cell beside the principal's, to the right of it seen from the canal.</summary>
  Right,
}

/// <summary>A cell of a sand station's footprint and the horizontal facing a launder feeds it from there.</summary>
/// <param name="Offset">The cell's offset from the principal, in world terms for the placement.</param>
/// <param name="Facing">The side of that cell the launder sits on.</param>
/// <param name="Side">The side of the station's first face this cell is, or null for a face that has no second cell to take its canal at.</param>
public readonly record struct LaunderFace(
  Vec3i Offset,
  BlockFacing Facing,
  FeedSide? Side = null
);
