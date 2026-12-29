using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Casting.BlockEntities;

/// <summary>
/// The 2x5 sand casting long flask, for billets, blooms, a slab, a shaft or chequer plates.
/// Differs from
/// <see cref="BlockEntitySandCastingCell"/> in the station it accepts, the cup of a carried pour and the state of its cope.
/// </summary>
[BlockEntityRegister]
public class BlockEntitySandCastingLongFlask
  : BlockEntitySandCastingCell,
    IControlStates {
  [Persist("cc_copefitted")]
  private bool _copeFitted;

  [Persist("cc_copeopen")]
  private bool _copeOpen;

  [Persist("cc_copesand")]
  private SandLevel _copeSand = SandLevel.Empty;

  [Persist("cc_wedged1")]
  private bool _wedged1;

  [Persist("cc_wedged2")]
  private bool _wedged2;

  [Persist("cc_runout")]
  private bool _runOut;

  /// <summary>Breaking the flask at its first stage returns the sand the click paid.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    FirstSand.Refund(this, BlockSandCastingLongFlask.BedSand, byPlayer);
    base.OnBlockBroken(byPlayer);
  }

  /// <summary>Height in voxels of the sand's top, the cope's over a closed pour, in the principal cell's frame.</summary>
  internal const float SandLine = LongFlaskLayout.Rim - 2f;

  /// <inheritdoc/>
  protected override float SandTop => SandLine;

  /// <summary>The tap every open filling of the long flask cuts at its south end, from its floor to the sand's top, in voxels of the principal cell's frame.</summary>
  internal static readonly Cuboidf TapCut = new(
    7f,
    SandLine - 2f,
    13.6f,
    9f,
    SandLine,
    15.6f
  );

  /// <summary>The filling the taps are read from: a closed pour's tap is cut in the cope, so its cope filling; the drag's otherwise.</summary>
  protected override string? FeedShapeRef =>
    base.FeedShapeRef is { } drag && ClosedWork
      ? CastingCellLogic.CopeFillingShape(drag)
      : base.FeedShapeRef;

  /// <inheritdoc/>
  protected override float TapRim => LongFlaskLayout.Rim;

  /// <inheritdoc/>
  protected override Cuboidf? CupBox => base.CupBox ?? TapCup(TapCut, TapRim);

  /// <summary>A closed pattern is in: its pour runs down a sprue from the south face, and its fillings draw no north end.</summary>
  private bool ClosedWork => Spec?.Mould == MouldKind.Closed;

  /// <summary>Height in voxels of the drag's top, where a closed mould parts, in the principal cell's frame.</summary>
  internal const float Parting = LongFlaskLayout.Rim - 8f;

  /// <inheritdoc/>
  protected override float? PartedAt => _copeOpen ? Parting : null;

  /// <inheritdoc/>
  public override IReadOnlyList<LaunderFace> LaunderFaces =>
    ClosedWork
      ? [.. base.LaunderFaces.Where(f => f.Side is not null)]
      : base.LaunderFaces;

  /// <inheritdoc/>
  protected override Vec3f? SecondCanalFace(Cuboidf cup) =>
    new Vec3f(
      (cup.X1 + cup.X2) / 2f,
      cup.Y2,
      -16f * (LongFlaskLayout.Rows - 1)
    );

  /// <summary>The cope's stage is paid.</summary>
  public bool CopeFitted => _copeFitted;

  /// <summary>The cope is thrown back; meaningful only once the cope is fitted.</summary>
  public bool CopeOpen => _copeOpen;

  /// <summary>The cope's sand level.</summary>
  public SandLevel CopeSand => _copeSand;

  /// <summary>Both cramps are driven.</summary>
  public bool Wedged => _wedged1 && _wedged2;

  /// <summary>A pour went in with the cope unwedged and ran out at the joint; its metal is all scrap.</summary>
  public bool RunOut => _runOut;

  private bool CopeClosed => _copeFitted && !_copeOpen;

  private BEBehaviorMotion? Motion => GetBehavior<BEBehaviorMotion>();

  private string Clip =>
    _copeOpen ? CastingCellLogic.CopeOpenClip : CastingCellLogic.CopeClosedClip;

  private string OtherClip =>
    _copeOpen ? CastingCellLogic.CopeClosedClip : CastingCellLogic.CopeOpenClip;

  // The clips are 30 frames at 30 a second.
  private const float CopeSeconds = 29f / 30f;

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (this.IsOverAir() || Motion is not { } motion)
      return;
    motion.Drive(
      new MotionSetup {
        Compose = elements =>
          CastingCellLogic.ComposeCopeGear(elements, _wedged1, _wedged2),
      }
    );
    motion.Play(Clip, 0f);
    motion.WarmStages();
  }

  /// <inheritdoc/>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Motion?.Refresh();
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor world
  ) {
    (bool drivenBefore1, bool drivenBefore2) = (_wedged1, _wedged2);
    bool fittedBefore = _copeFitted;
    base.FromTreeAttributes(tree, world);
    if ((drivenBefore1, drivenBefore2) != (_wedged1, _wedged2))
      Motion?.Refresh();
    PoseCope(hung: fittedBefore != _copeFitted);
  }

  // A cope just hung stands thrown back at once; one lowered or lifted swings.
  private void PoseCope(bool hung) =>
    Motion?.Throw(Clip, OtherClip, hung ? 0f : CopeSeconds);

  /// <inheritdoc/>
  protected override string DrawnState =>
    $"{base.DrawnState}|{_copeFitted}|{_copeOpen}|{_copeSand}";

  /// <summary>Draws the closed pour's cope sand, the pieces' upper half, over the drag. A cope thrown back holds no sand.</summary>
  protected override void AddOverlay(
    ICoreClientAPI capi,
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (
      !CopeClosed
      || _copeSand != SandLevel.Full
      || Spec is not { Mould: MouldKind.Closed } spec
    )
      return;
    string shapeRef = CastingCellLogic.CopeFillingShape(spec.Shape);
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        SandStationLogic.FillingMeshKey(shapeRef, Pressed),
        () =>
          BuildFillingMesh(
            capi,
            tesselator,
            shapeRef,
            shape => SandStationLogic.PrunedToPressed(shape, Pressed)
          )
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
  }

  /// <summary>A closed pattern draws only under a closed, rammed cope; an open one never under a closed cope.</summary>
  protected override bool IntakeAllowed() {
    if (!base.IntakeAllowed() || Spec is not { } spec)
      return false;
    if (spec.Mould == MouldKind.Closed)
      return CopeClosed && _copeSand == SandLevel.Full;
    return !CopeClosed;
  }

  /// <inheritdoc/>
  protected override void OnMetalMoved(
    int units,
    string metal,
    float temperatureC
  ) {
    base.OnMetalMoved(units, metal, temperatureC);
    if (Spec?.Mould != MouldKind.Closed || Wedged || _runOut)
      return;
    _runOut = true;
    MarkDirty();
  }

  /// <inheritdoc/>
  protected override bool PourIsScrap => _runOut;

  /// <inheritdoc/>
  protected override void OnShakenOut() {
    _copeSand = SandLevel.Empty;
    _runOut = false;
  }

  /// <inheritdoc/>
  public ControlState? StateOf(string controlId) =>
    controlId switch {
      BlockSandCastingLongFlask.CopeControl => !_copeFitted
        ? ControlState.Hidden
      : _copeOpen ? ControlState.Open
      : null,
      BlockSandCastingLongFlask.SandControl => CopeClosed
        ? ControlState.Hidden
        : null,
      _ => null,
    };

  /// <inheritdoc/>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!_copeFitted)
      return;

    if (_runOut) {
      dsc.AppendLine(Lang.Get("iiex:longflask-cope-runout"));
      return;
    }

    bool closedWork = Spec?.Mould == MouldKind.Closed;
    bool metal = GetBehavior<BEBehaviorMoltenCell>() is { CellAmount: > 0 };
    if (metal)
      return;
    if (_copeOpen) {
      dsc.AppendLine(
        closedWork && Spec is { } spec && Pressed > 0
          ? Lang.Get("iiex:longflask-cope-bedded", Pressed, spec.Pieces)
          : Lang.Get("iiex:longflask-cope-fitted")
      );
      return;
    }

    dsc.AppendLine(
      Lang.Get(
        _copeSand != SandLevel.Full ? "iiex:longflask-cope-unrammed"
        : Wedged ? "iiex:longflask-cope-ready"
        : "iiex:longflask-cope-wedge"
      )
    );
  }

  /// <summary>Whether the cope's stage is the last one paid.</summary>
  internal bool CopeStagePaid =>
    GetBehavior<ExRightClickConstructable>() is { IsComplete: true };

  /// <summary>Whether the cope's castings are still unpaid.</summary>
  internal bool CopeCastingsNext =>
    !StructureStanding
      .Of(this)
      .Reached(BlockSandCastingLongFlask.CopeCastingsStage);

  /// <summary>Whether the next payment is the one that hangs the cope.</summary>
  internal bool CopeStageNext =>
    !_copeFitted
    && StructureStanding.Of(this) is var standing
    && standing.Reached(BlockSandCastingLongFlask.CopeCastingsStage)
    && !standing.Reached(BlockSandCastingLongFlask.CopeStage);

  /// <summary>Marks the cope hung and thrown back, after the cope's stage is paid. Runs on the client that clicked as
  /// well as on the server, so the sync that follows changes nothing there.</summary>
  internal void FitCope() {
    _copeFitted = true;
    _copeOpen = true;
    PoseCope(hung: true);
    MarkDirty();
  }

  private CopeState CopeStateFor(bool cellsFree, int cramp = 0) {
    BEBehaviorMoltenCell? cell = GetBehavior<BEBehaviorMoltenCell>();
    return new CopeState(
      Sand switch {
        SandStationLevel.Full => SandLevel.Full,
        SandStationLevel.Half => SandLevel.Half,
        _ => SandLevel.Empty,
      },
      !HasImpression ? ImpressionKind.None
        : Spec?.Mould == MouldKind.Closed ? ImpressionKind.Closed
        : ImpressionKind.Open,
      Pressed,
      _copeFitted,
      _copeOpen,
      _copeSand,
      Wedged,
      cell == null || cell.CellAmount <= 0 ? MetalState.None
        : cell.IsHardened ? MetalState.Hardened
        : MetalState.Liquid,
      cellsFree,
      cramp == 1 ? _wedged1 : cramp == 2 && _wedged2
    );
  }

  /// <summary>The state a click is judged against, for the help lines.</summary>
  /// <param name="cramp">1 or 2 for the cramp looked at, 0 for any other box.</param>
  internal CopeState HelpState(int cramp = 0) =>
    CopeStateFor(cellsFree: true, cramp);

  private HeldKind HeldKindOf(ItemStack? held) {
    if (held == null)
      return HeldKind.Empty;
    if (Kind?.Matches(held.Collectible?.Code?.ToString()) == true)
      return HeldKind.Sand;
    if (
      CopeCastItemDefinitions.IsCopePart(
        Block.Code.Domain,
        held.Collectible.Code
      )
    )
      return HeldKind.CopeParts;
    if (held.Collectible?.Tool == EnumTool.Hammer)
      return HeldKind.Hammer;
    if (!CastingPatterns.IsPattern(held.Collectible))
      return HeldKind.Other;
    return
      Kind is { } kind
      && CastingWork.For(held.Collectible, kind) is { Mould: MouldKind.Closed }
      ? HeldKind.ClosedPattern
      : HeldKind.OpenPattern;
  }

  private const string CoreUnderCope = "iiex-longflask-coreclosed";

  private bool Refuse(IPlayer byPlayer, CopeAction action) {
    if (Api.Side == EnumAppSide.Server)
      (byPlayer as IServerPlayer)?.SendIngameError(
        CopeLogic.RefusalCode(action)
      );
    return true;
  }

  /// <summary>
  /// Seats a held core in the open drag, refuses a pattern with no entry for the flask, then what the cope forbids at the drag (a shake-out with the cope closed, a pattern under a closed
  /// cope or a closed pattern with none fitted); every other verb falls through to the shared ones.
  /// </summary>
  protected override bool OnStationInteract(IPlayer byPlayer, ItemStack? held) {
    if (
      SeatHeldCore(byPlayer, held, CopeClosed ? CoreUnderCope : null)
      || base.OnStationInteract(byPlayer, held)
    )
      return true;
    CopeAction action = CopeLogic.Decide(
      CopeStateFor(cellsFree: true),
      HeldKindOf(held),
      CopeBox.Cell
    );
    return action
        is CopeAction.LiftFirst
          or CopeAction.NeedsCope
          or CopeAction.CopeClosed
      && Refuse(byPlayer, action);
  }

  /// <summary>Refuses paying the cope's stage while a cell it claims is taken.</summary>
  /// <param name="byPlayer">The paying player.</param>
  /// <param name="cellsFree">All 15 cope cells are free to place.</param>
  /// <returns>True when the fit was refused and the player told.</returns>
  internal bool RefusesFit(IPlayer byPlayer, bool cellsFree) =>
    CopeLogic.Decide(CopeStateFor(cellsFree), HeldKind.CopeParts, CopeBox.Body)
      is CopeAction.CopeBlocked
    && Refuse(byPlayer, CopeAction.CopeBlocked);

  // The sand falls out of a lifted cope; before the pour it goes back to the player who rammed it.
  private void DropCopeSand(IPlayer byPlayer) {
    if (_copeSand != SandLevel.Full)
      return;
    _copeSand = SandLevel.Empty;
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.5f);
    if (
      GetBehavior<BEBehaviorMoltenCell>() is { CellAmount: > 0 }
      || byPlayer.WorldData?.CurrentGameMode == EnumGameMode.Creative
      || Api.World.GetItem(
        new AssetLocation(Block.Code.Domain, GreenSandItemDefinitions.Code)
      )
        is not { } sand
    )
      return;
    var stack = new ItemStack(sand);
    Api.World.GiveOrDrop(byPlayer, stack, Pos.ToVec3d().Add(0.5, 1.0, 0.5));
  }

  private void SetDriven(int cramp, bool driven) {
    if (cramp == 1)
      _wedged1 = driven;
    else
      _wedged2 = driven;
  }

  /// <summary>Whether the given cramp's wedge is driven.</summary>
  /// <param name="cramp">1 for the north cramp, 2 for the south.</param>
  public bool CrampDriven(int cramp) => cramp == 1 ? _wedged1 : _wedged2;

  /// <summary>
  /// Works the cope or a cramp: refusing a core at the closed cope, closing, lifting, ramming the cope, driving and knocking out the wedges.
  /// </summary>
  /// <param name="byPlayer">The clicking player.</param>
  /// <param name="held">The active hotbar stack, or null for an empty hand.</param>
  /// <param name="box">The cope box or a cramp box.</param>
  /// <param name="cramp">1 or 2 for the cramp a <see cref="CopeBox.Cramp"/> click lands on; ignored otherwise.</param>
  /// <returns>True when the click was handled, a refusal included.</returns>
  internal bool OnCopeInteract(
    IPlayer byPlayer,
    ItemStack? held,
    CopeBox box,
    int cramp = 0
  ) {
    if (
      box == CopeBox.Cope
      && CopeClosed
      && SeatHeldCore(byPlayer, held, CoreUnderCope)
    )
      return true;
    CopeAction action = CopeLogic.Decide(
      CopeStateFor(cellsFree: true, cramp),
      HeldKindOf(held),
      box
    );
    if (CopeLogic.RefusalCode(action) != null)
      return Refuse(byPlayer, action);
    if (action == CopeAction.None)
      return false;
    if (action != CopeAction.RamCope)
      ControlPress.Take(byPlayer, Pos);
    if (Api.Side != EnumAppSide.Server)
      return true;

    switch (action) {
      case CopeAction.Close:
        _copeOpen = false;
        break;
      case CopeAction.Lift:
        _copeOpen = true;
        DropCopeSand(byPlayer);
        break;
      case CopeAction.RamCope:
        _copeSand = SandLevel.Full;
        if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
          byPlayer.InventoryManager.ActiveHotbarSlot.TakeOut(1);
        byPlayer.InventoryManager.ActiveHotbarSlot.MarkDirty();
        break;
      case CopeAction.Wedge:
        SetDriven(cramp, true);
        break;
      case CopeAction.Unwedge:
        SetDriven(cramp, false);
        break;
    }
    MarkDirty();
    return true;
  }
}
