using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Networks.Energy.Belts;

/// <summary>
/// The pulley a cast main shaft cell can carry, size 1 or 2: fitted with the hammer, taken off with the crowbar,
/// its belt alone taken off by a sneaking empty-hand click. A size 2 pulley holds the eight cells round the axis
/// with fillers; the pulley holding a belt's link draws the strap, claims its path and drops the belt when blocked.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorPulley(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity),
    IBeltPathOwner {
  private const string SizeKey = "pulleySize";
  private const string BoreKey = "pulleyBore";
  private const string BrokenKey = "mpBeltBroken";
  private const string WearKey = "mpBeltWear";
  private const string SlippingKey = "pulleyBeltSlipping";
  private const string SlipMsKey = "pulleyBeltSlipMs";
  private const string LoadKey = "pulleyBeltLoadNm";
  private const string DragKey = "pulleyBeltDragNm";
  private const int WatchMs = 2000;
  private const float DragStepNm = 10f;

  /// <summary>Fraction of the faster end's speed the two ends may differ by and still read as holding: the
  /// run's own 1% test for a slipping joint.</summary>
  public const float SlipTolerance = 0.01f;

  /// <summary>The strap's texture: the leather of the belt item's shape.</summary>
  public static readonly AssetLocation StrapTexture = new(
    "game:block/leather/plain"
  );

  private static readonly AssetLocation BeltBreakSound = new(
    "game:sounds/block/leather"
  );

  private BeltRenderer? _strap;
  private float _watchedWear;
  private bool _slipping;
  private float _slipMs;

  // N*m at the holder's shaft the run asked of the belt when it slipped over its grip, whole; 0 while it holds.
  private float _loadNm;

  // N*m the belt puts on the line that drives it, to the nearest 10; 0 while it carries nothing.
  private float _dragNm;
  private BeltSlipEffects? _slipFx;
  private bool _slack;
  private ExSoundLoop? _run;

  /// <summary>The fitted pulley's size, 1 or 2; 0 when none is fitted.</summary>
  public int Size { get; private set; }

  /// <summary>The fitted pulley's bore; empty when none is fitted.</summary>
  public string Bore { get; private set; } = "";

  /// <summary>True when a pulley is fitted: <see cref="Size"/> is not 0.</summary>
  public bool Fitted => Size != 0;

  /// <summary>True while <see cref="OnBlockBroken"/> clears the ring, so the cell does not break a second time
  /// from the neighbour updates the clearing sets off.</summary>
  public bool Breaking { get; private set; }

  /// <summary>True when a belt rides the pulley, at either end of the pair: this cell's
  /// <see cref="BEBehaviorMpBelt"/> points to the other cell.</summary>
  public bool Belted => Belt?.FarCell != null;

  /// <summary>The pulley the belt starts at: this one when it holds the link, otherwise null.</summary>
  public BeltPulley? From => Holds ? Mine() : null;

  /// <summary>The pulley the belt ends at when this one holds the link, otherwise null. Built from the link's own
  /// record, so it stands while the far cell's chunk is not loaded; null for a slack belt
  /// (<see cref="BEBehaviorMpBelt.Slack"/>).</summary>
  public BeltPulley? To =>
    Holds
    && Belt is { FarCell: { } far, Slack: false } belt
    && Mine() is { } from
      ? new BeltPulley(far.Copy(), from.Axis, FarSize(belt, from.Size))
      : null;

  /// <summary>The ring cells of both pulleys of a belt this one holds, which the belt may claim; none otherwise.</summary>
  public IReadOnlyCollection<BlockPos> ClaimedCells =>
    Holds && To is { } to ? [.. HeldCells(), .. FarRing(to)] : [];

  private BEBehaviorMpBelt? Belt => Blockentity.GetBehavior<BEBehaviorMpBelt>();

  private bool Holds =>
    Belt is { FarCell: not null } belt && belt.From.Pos.Equals(Pos);

  /// <summary>The axis a shaft of the orientation turns on.</summary>
  /// <param name="orientation">The shaft's orientation, <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  public static EnumAxis AxisOf(string orientation) =>
    orientation switch {
      "we" => EnumAxis.X,
      "ud" => EnumAxis.Y,
      _ => EnumAxis.Z,
    };

  /// <summary>The cells this pulley holds besides its own: the ring of a size 2 pulley, none otherwise.</summary>
  public IEnumerable<BlockPos> HeldCells() =>
    Size == 2 && Orientation is { } orientation
      ? RingCells(Pos, orientation)
      : [];

  private string? Orientation =>
    (Blockentity.Block as BlockCastIronShaft)?.Orientation;

  private BeltPulley? Mine() =>
    Fitted && Orientation is { } orientation
      ? new BeltPulley(Pos.Copy(), AxisOf(orientation), Size)
      : null;

  private static int FarSize(BEBehaviorMpBelt belt, int size) =>
    (int)MathF.Round(belt.Ratio * MpBeltWear.PulleyDiameter(size));

  private IEnumerable<BlockPos> FarRing(BeltPulley to) =>
    to.Size == 2 && Orientation is { } orientation
      ? RingCells(to.Cell, orientation)
      : [];

  private BEBehaviorPulley? Far() =>
    Belt is { FarCell: { } far, Slack: false }
      ? Blockentity
        .Api?.World.BlockAccessor.GetBlockEntity(far)
        ?.GetBehavior<BEBehaviorPulley>()
      : null;

  /// <summary>Claims the path of a pasted belt: the end pasted first is slack until the other stands.</summary>
  public override void OnPlacementBySchematic(
    ICoreServerAPI api,
    IBlockAccessor blockAccessor,
    BlockPos pos,
    Dictionary<int, Dictionary<int, int>> replaceBlocks,
    int centerrockblockid,
    Block layerBlock,
    bool resolveImports
  ) {
    base.OnPlacementBySchematic(
      api,
      blockAccessor,
      pos,
      replaceBlocks,
      centerrockblockid,
      layerBlock,
      resolveImports
    );
    if (BeltPaths.Of(api) is not { } paths)
      return;
    paths.Claim(this);
    if (Far() is { } far)
      paths.Claim(far);
  }

  /// <summary>Called on the server when a block that meets the strap is placed in a cell the belt claims: the belt drops.</summary>
  /// <param name="pos">The cell the block was placed in.</param>
  public void PathBlocked(BlockPos pos) => DropBelt();

  /// <summary>The mesh of the strap this pulley draws: the two runs and the wraps of the belt it holds.</summary>
  /// <returns>Null when this pulley holds no belt or the other end is not fitted.</returns>
  public MeshData? StrapMesh() {
    if (From is not { } from || To is not { } to)
      return null;
    return BeltMesh.Build(
      from.Axis,
      Offset(from, to),
      PulleyItemDefinitions.DrawnRimRadius(from.Size),
      PulleyItemDefinitions.DrawnRimRadius(to.Size),
      Belt?.Sign < 0
    );
  }

  /// <summary>The strap's travel per radian the drawn shaft at <paramref name="from"/> turns: the shaft's turning
  /// part, as <see cref="ShaftEnds"/> lays it, turns right-handed about its shape's +z at the node's angle, and
  /// <paramref name="block"/>'s rotation sets which way that z faces along the belt's axis.</summary>
  /// <param name="block">The shaft block at <paramref name="from"/>, with its shape rotation.</param>
  /// <param name="from">The pulley the belt starts at, which draws the strap.</param>
  /// <param name="to">The pulley the belt ends at.</param>
  /// <param name="crossed">Whether the belt is strung crossed.</param>
  /// <returns>Texture lengths along the strap per radian of the node's angle; signed so the strap runs the way the
  /// drawn rim does.</returns>
  internal static float StrapTravelPerRad(
    Block block,
    BeltPulley from,
    BeltPulley to,
    bool crossed
  ) {
    Vec3i turnsAbout = ShaftEnds.NorthFace(block).Normali;
    int along = from.Axis switch {
      EnumAxis.X => turnsAbout.X,
      EnumAxis.Y => turnsAbout.Y,
      _ => turnsAbout.Z,
    };
    return along
      * BeltMesh.TravelPerRad(
        from.Axis,
        Offset(from, to),
        PulleyItemDefinitions.DrawnRimRadius(from.Size),
        PulleyItemDefinitions.DrawnRimRadius(to.Size),
        crossed
      );
  }

  private static Vec3i Offset(BeltPulley from, BeltPulley to) =>
    new(
      to.Cell.X - from.Cell.X,
      to.Cell.Y - from.Cell.Y,
      to.Cell.Z - from.Cell.Z
    );

  /// <summary>Takes the belt off either end of its pair and drops it as an item at the pulley that holds its
  /// link, keeping its wear, clearing the link and the claim on its path. At a slack end that does not hold the link
  /// (<see cref="BEBehaviorMpBelt.Slack"/>) the link is cleared and no item is made. Server side.</summary>
  /// <returns>True when the link was cleared; false with no belt on this pulley, or when the pulley that holds the link
  /// is not loaded: that one drops the belt, with its wear, when it is next clicked.</returns>
  /// <param name="spawn">False to clear the link and drop no item, as a creative break does.</param>
  public bool DropBelt(bool spawn = true) {
    if (
      Blockentity.Api is not { Side: EnumAppSide.Server } api
      || Belt is not { FarCell: not null } belt
    )
      return false;
    bool holds = belt.From.Pos.Equals(Pos);
    if (!holds && belt.Slack) {
      OpenLink(this, belt);
      return true;
    }
    float wear = belt.Wear;
    BEBehaviorPulley? holder = holds ? this : Far();
    if (holder == null)
      return false;
    OpenLink(holder, belt);
    if (
      spawn
      && api.World.GetItem(
        new AssetLocation("iiex:" + BeltItemDefinitions.Code)
      )
        is { } item
    ) {
      var stack = new ItemStack(item);
      if (wear > 0f)
        stack.Attributes.SetFloat(ItemBelt.WearKey, wear);
      api.World.SpawnItemEntity(stack, holder.Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    }
    return true;
  }

  private void OpenLink(BEBehaviorPulley? holder, BEBehaviorMpBelt belt) {
    holder?.ResetWatch();
    if (holder != null)
      BeltPaths.Of(Blockentity.Api!)?.Release(holder);
    belt.Disconnect();
    holder?.Blockentity.MarkDirty(true);
  }

  private void OnSnapped() {
    if (Blockentity.Api is not { Side: EnumAppSide.Server } api)
      return;
    ExSounds.PlayAt(api.World, Pos, BeltBreakSound);
    api.World.RegisterCallback(_ => Reset(), 0);
  }

  private void Reset() {
    if (Belt is not { } belt)
      return;
    OpenLink(this, belt);
    var tree = new TreeAttribute();
    belt.ToTreeAttributes(tree);
    tree.SetBool(BrokenKey, false);
    tree.SetFloat(WearKey, 0f);
    belt.FromTreeAttributes(tree, Blockentity.Api!.World);
  }

  // The far pulley can arrive or go after this one's tree was read.
  internal void WatchPartner() {
    if (Belt?.Slack == _slack)
      return;
    RefreshStrap();
    RefreshSlip();
  }

  private void RefreshStrap() {
    if (Blockentity.Api is not ICoreClientAPI capi)
      return;
    _slack = Belt?.Slack == true;
    if (StrapMesh() is not { } mesh) {
      _strap?.Dispose();
      _strap = null;
      return;
    }
    if (_strap == null) {
      _strap = new BeltRenderer(capi, Pos.Copy(), StrapTexture);
      capi.Event.RegisterRenderer(_strap, EnumRenderStage.Opaque);
    }
    _strap.SetMesh(mesh);
    if (
      Blockentity.GetBehavior<BEBehaviorTurningParts>() is { } turning
      && From is { } from
      && To is { } to
    )
      _strap.Drive(
        () =>
          turning.Parts is [var part, ..] ? turning.AngleRad(part.Slot) : 0f,
        StrapTravelPerRad(Blockentity.Block, from, to, Belt?.Sign < 0)
      );
  }

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    if (api.Side == EnumAppSide.Server && Belt is { } belt) {
      belt.Snapped += OnSnapped;
      _watchedWear = belt.Wear;
      Blockentity.RegisterGameTickListener(_ => WatchBelt(), WatchMs);
    }
    if (api.Side == EnumAppSide.Server)
      RefreshRing();
    RefreshStrap();
    RefreshSlip();
    if (api is ICoreClientAPI)
      Blockentity.RegisterGameTickListener(
        _ => {
          WatchPartner();
          HearBelt();
        },
        HearMs
      );
  }

  private const int HearMs = 50;

  // The belt running, heard from between its pulleys at the speed of the slower end, and silent while it slips: the
  // squeal of BeltSlipEffects takes its place.
  private void HearBelt() {
    if (!Holds || From is not { } from || To is not { } to)
      return;
    _run ??= LineSounds.BeltRun();
    _run.Follow(
      Blockentity.Api,
      new Vec3d(
        (from.Cell.X + to.Cell.X) / 2d + 0.5,
        (from.Cell.Y + to.Cell.Y) / 2d + 0.5,
        (from.Cell.Z + to.Cell.Z) / 2d + 0.5
      ),
      _slipMs > 0f || Far() is not { } far
        ? 0f
        : MathF.Min(
          MathF.Abs(TurningSpeed(this)),
          MathF.Abs(TurningSpeed(far) * Belt!.Ratio)
        ),
      LineSounds.NominalRadS
    );
  }

  private static float TurningSpeed(BEBehaviorPulley pulley) =>
    pulley.Blockentity.GetBehavior<BEBehaviorTurningParts>()
      is { Parts: [var part, ..] } turning
      ? turning.SpeedRadS(part.Slot)
      : 0f;

  /// <summary>Reads the two pulleys' speeds: the belt reads as slipping when the far end's speed times the belt's
  /// ratio departs from this end's by more than <see cref="SlipTolerance"/> of the faster, while either turns, and
  /// keeps the belt's speed over the rim to 0.1 m/s. Marks the block dirty when either, or the shown per cent,
  /// changes. Server side; does nothing at the end that does not hold the link or while the far pulley is not
  /// loaded.</summary>
  public void WatchBelt() {
    if (!Holds || Belt is not { } belt || Far() is not { } far)
      return;
    float near = SpeedOf(this);
    float driven = SpeedOf(far) * belt.Ratio;
    float scale = MathF.Max(MathF.Abs(near), MathF.Abs(driven));
    bool slipping =
      scale > 0f && MathF.Abs(near - driven) > SlipTolerance * scale;
    float slipMs =
      slipping && Size is 1 or 2
        ? MathF.Round(
          MathF.Abs(near - driven) * MpBeltWear.PulleyDiameter(Size) / 2f,
          1
        )
        : 0f;
    float loadNm = slipping
      ? MathF.Round(
        MpRun.DemandNm(
          (Blockentity as BlockEntityNetworkNode)?.NetworkSystem,
          Pos
        )
      )
      : 0f;
    float dragNm =
      MathF.Round(
        MpRun.DragNm(
          (Blockentity as BlockEntityNetworkNode)?.NetworkSystem,
          Pos
        ) / DragStepNm
      ) * DragStepNm;
    float wear = belt.Wear;
    bool changed =
      slipping != _slipping
      || slipMs != _slipMs
      || loadNm != _loadNm
      || dragNm != _dragNm
      || Percent(wear) != Percent(_watchedWear);
    _slipping = slipping;
    _slipMs = slipMs;
    _loadNm = loadNm;
    _dragNm = dragNm;
    _watchedWear = wear;
    if (changed)
      Blockentity.MarkDirty();
  }

  /// <summary>Whether the belt this pulley holds slips with a load of <paramref name="loadScale"/> times the demand
  /// that made it slip: in its catch, or over its grip. False at the end that does not hold the belt.</summary>
  /// <param name="loadScale">Above 0; 1 asks about the load as it is.</param>
  internal bool BeltSlips(float loadScale) =>
    Holds
    && _slipping
    && Belt is { } belt
    && (_loadNm <= 0f || _loadNm * loadScale > belt.CapNm);

  /// <summary>Forgets the slipping state and the last wear look, for a belt just strung or taken off.</summary>
  /// <param name="wear">The wear of the belt now on the pulley, 0 to 1; 0 when none.</param>
  public void ResetWatch(float wear = 0f) {
    _slipping = false;
    _slipMs = 0f;
    _loadNm = 0f;
    _dragNm = 0f;
    _watchedWear = wear;
  }

  /// <summary>The belt's speed over the rim while it slips, in metres per second to 0.1; 0 while it holds, while the
  /// line stands and at the end that does not hold the link.</summary>
  internal float SlipMs => _slipMs;

  /// <summary>The rims a belt this pulley holds slips on, while it slips: the pulley whose grip allows the less
  /// tension in the strap, which is the smaller one, or both when the two are alike.</summary>
  /// <returns>Empty while the belt holds or the line stands, at the end that does not hold the link, and for
  /// pulleys too close to wrap.</returns>
  internal IReadOnlyList<BeltSlipRim> SlipRims() {
    if (_slipMs <= 0f || From is not { } from || To is not { } to)
      return [];
    float rimFrom = PulleyItemDefinitions.DrawnRimRadius(from.Size);
    float rimTo = PulleyItemDefinitions.DrawnRimRadius(to.Size);
    (float du, float dv) = InPlane(from.Axis, Offset(from, to));
    float distance = MathF.Sqrt(du * du + dv * dv);
    if (distance <= rimFrom + rimTo)
      return [];
    (float wrapFrom, float wrapTo) = BeltMesh.WrapAngles(
      rimFrom,
      rimTo,
      distance,
      Belt?.Sign < 0
    );
    float heading = MathF.Atan2(dv, du);
    float holdFrom = TensionLimit(from.Size);
    float holdTo = TensionLimit(to.Size);
    List<BeltSlipRim> rims = [];
    if (holdFrom <= holdTo)
      rims.Add(Rim(from, rimFrom, heading + MathF.PI, wrapFrom));
    if (holdTo <= holdFrom)
      rims.Add(Rim(to, rimTo, heading, wrapTo));
    return rims;
  }

  private static float TensionLimit(int size) =>
    MpBeltWear.CapNm(size, size) / MpBeltWear.PulleyDiameter(size);

  private static BeltSlipRim Rim(
    BeltPulley pulley,
    float rim,
    float facing,
    float wrap
  ) =>
    new(
      pulley.Cell.ToVec3d().Add(0.5, 0.5, 0.5),
      pulley.Axis,
      rim,
      facing,
      wrap
    );

  private static (float, float) InPlane(EnumAxis axis, Vec3i offset) =>
    axis switch {
      EnumAxis.X => (offset.Y, offset.Z),
      EnumAxis.Y => (offset.X, offset.Z),
      _ => (offset.X, offset.Y),
    };

  private void RefreshSlip() {
    if (Blockentity.Api is not ICoreClientAPI capi)
      return;
    IReadOnlyList<BeltSlipRim> rims = SlipRims();
    if (_slipMs > 0f)
      capi.Logger.Debug(
        "[iiex] belt slip at {0}: {1} m/s, {2} rims, holds {3}, far {4}",
        Pos,
        _slipMs,
        rims.Count,
        Holds,
        Belt?.FarCell
      );
    if (rims.Count == 0 && _slipFx == null)
      return;
    _slipFx ??= new BeltSlipEffects(capi);
    _slipFx.Show(rims, _slipMs);
  }

  private static float SpeedOf(BEBehaviorPulley pulley) =>
    (pulley.Blockentity as BlockEntityNetworkNode)?.ReadRun().SpeedRadS ?? 0f;

  private static string Percent(float wear) => (wear * 100f).ToString("0");

  /// <summary>The cells a size 2 pulley holds: the eight round the axis, across it.</summary>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="orientation">The shaft's orientation, <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  public static IEnumerable<BlockPos> RingCells(
    BlockPos pos,
    string orientation
  ) {
    for (int a = -1; a <= 1; a++)
      for (int b = -1; b <= 1; b++) {
        if (a == 0 && b == 0)
          continue;
        yield return orientation switch {
          "ns" => pos.AddCopy(a, b, 0),
          "we" => pos.AddCopy(0, a, b),
          _ => pos.AddCopy(a, 0, b),
        };
      }
  }

  /// <summary>Handles a click on the cell: a pulley in the slot is fitted in creative and, in survival, answers that
  /// the hammer fits it; an empty slot while sneaking takes the belt off a belted pulley, and leaves an unbelted
  /// one fitted. The work is done on the server only.</summary>
  /// <param name="byPlayer">The player clicking.</param>
  /// <param name="slot">The player's active slot.</param>
  /// <returns>True when the click is the pulley's, whether or not it was allowed; false for any other click.</returns>
  public bool OnClick(IPlayer byPlayer, ItemSlot? slot) {
    bool fitting = PulleyItemDefinitions.TryRead(slot?.Itemstack, out _, out _);
    bool unbelting =
      Belted
      && slot?.Empty != false
      && byPlayer.Entity?.Controls.ShiftKey == true;
    if (!fitting && !unbelting)
      return false;
    if (Blockentity.Api?.Side == EnumAppSide.Server)
      if (fitting) {
        if (byPlayer.WorldData.CurrentGameMode == EnumGameMode.Creative)
          TryFit(byPlayer, slot!, spend: false);
        else
          BlockCastIronShaft.TellNeedsTool(byPlayer, Blockentity.Block);
      } else if (DropBelt())
        ExSounds.PlayAt(
          Blockentity.Api.World,
          Pos,
          IiexSounds.BeltFit,
          null,
          false,
          LineSounds.OneShotRange,
          LineSounds.BeltFitVolume
        );
    return true;
  }

  /// <summary>The placement failure code that bars a pulley of <paramref name="size"/> from this cell.</summary>
  /// <param name="size">The pulley's size, 1 or 2.</param>
  /// <param name="player">The player fitting, whom the land claims over a size 2 pulley's ring are asked for; null
  /// asks none.</param>
  /// <returns><c>iiex-pulley-fitted</c> when a pulley is fitted, <c>iiex-pulley-sheared</c> when the shaft has
  /// sheared, <c>exlib-handassembly-claimed</c> when a size 2 pulley's ring is in a claim, <c>iiex-pulley-ring</c> with the blocking block's name and side after <c>|</c> when a size 2 pulley's ring is not clear, <c>iiex-pulley-on-support</c> when the
  /// cell draws a support, <c>entityintersecting</c> when an entity stands in a size 2 pulley's ring, otherwise the <see cref="ShaftSupports.SpanRefusal"/> code
  /// (<c>iiex-pulley-supports</c>, <c>iiex-pulley-span</c> or <c>iiex-pulley-overhang</c>) with its counts after <c>|</c>;
  /// null when it fits.</returns>
  public string? FitRefusal(int size, IPlayer? player = null) {
    if (Fitted || Blockentity.Block is BlockCastIronLineGearShaft)
      return "iiex-pulley-fitted";
    if (Blockentity is BlockEntityCastIronShaft { Sheared: true })
      return "iiex-pulley-sheared";
    if (
      size == 2
      && Blockentity.Api != null
      && (Blockentity.Block as BlockCastIronShaft)?.Orientation is { } axis
      && StructureFillers
        .ClaimedCells(Blockentity.Api.World, Ring(axis), player)
        .Count > 0
    )
      return CellClaims.Code;
    if (
      size == 2
      && Blockentity.Api != null
      && (Blockentity.Block as BlockCastIronShaft)?.Orientation
        is { } orientation
      && StructureFillers.RefusingCells(
        Blockentity.Api.World,
        Ring(orientation)
      )
        is { Count: > 0 } blocked
    )
      return "iiex-pulley-ring|"
        + LineGearFit.Blocker(
          Blockentity.Api.World.BlockAccessor,
          Pos,
          blocked[0]
        );
    if (
      size == 2
      && Blockentity.Api != null
      && (Blockentity.Block as BlockCastIronShaft)?.Orientation is { } facing
      && StructureFillers.EntityInTheWay(
        Blockentity.Api.World,
        Blockentity.Block,
        Pos,
        Ring(facing)
      ) != null
    )
      return "entityintersecting";
    if (
      Blockentity.Api?.World is not { } world
      || Blockentity.Block is not BlockCastIronShaft shaft
    )
      return null;
    if (ShaftSupports.Drawn(world.BlockAccessor, Pos) != null)
      return "iiex-pulley-on-support";
    if (
      world.GetBlock(
        shaft.CodeWithPath($"mpenergy-shaft-pulley{size}-{shaft.Orientation}")
      )
      is not { } fitted
    )
      return null;
    return ShaftSupports.SpanRefusal(world.BlockAccessor, Pos, fitted);
  }

  /// <summary>Fits the pulley held in <paramref name="slot"/> to the cell, taking one from the stack. Server side.</summary>
  /// <param name="byPlayer">The player fitting; told why a fit is refused.</param>
  /// <param name="slot">The slot holding the pulley.</param>
  /// <param name="spend">False to leave the stack as it is, as a creative fit does.</param>
  /// <returns>True when it was fitted. False, with the player told why, when a pulley is fitted, the shaft has
  /// sheared, or a size 2 pulley's ring is claimed or not clear; false with no word when the stack is no pulley.</returns>
  public bool TryFit(IPlayer byPlayer, ItemSlot slot, bool spend = true) {
    if (Fit(slot, spend, out string? refusal, byPlayer))
      return true;
    return refusal != null
      && refusal != CellClaims.Code
      && Refuse(byPlayer, refusal);
  }

  /// <summary>Fits the pulley held in <paramref name="slot"/> to the cell as <see cref="TryFit"/> does. Tells
  /// the player the owner of a claimed ring; any other refusal the caller shows. Server side.</summary>
  /// <param name="slot">The slot holding the pulley.</param>
  /// <param name="spend">False to leave the stack as it is.</param>
  /// <param name="refusal">The code from <see cref="FitRefusal"/> when the fit is refused; null otherwise.</param>
  /// <param name="player">The player fitting; null for the server itself, which no claim binds.</param>
  /// <returns>True when it was fitted.</returns>
  public bool Fit(
    ItemSlot slot,
    bool spend,
    out string? refusal,
    IPlayer? player = null
  ) {
    refusal = null;
    if (
      Blockentity.Api is not { Side: EnumAppSide.Server }
      || Blockentity is not BlockEntityCastIronShaft shaft
      || shaft.Block is not BlockCastIronShaft block
      || block.Orientation is not { } orientation
      || !PulleyItemDefinitions.TryRead(
        slot.Itemstack,
        out int size,
        out string bore
      )
    )
      return false;
    List<FillerCell> ring = size == 2 ? Ring(orientation) : [];
    refusal = FitRefusal(size, player);
    if (refusal == CellClaims.Code)
      CellClaims.Refuse(Blockentity.Api.World, player, ring);
    if (refusal != null)
      return false;
    if (
      Blockentity.Api.World.GetBlock(
        block.CodeWithPath($"mpenergy-shaft-pulley{size}-{orientation}")
      )
      is not { } fitted
    )
      return false;

    Blockentity.Api.World.BlockAccessor.ExchangeBlock(fitted.BlockId, Pos);
    StructureFillers.PlaceFillers(Blockentity.Api.World, Pos, ring);
    if (spend) {
      slot.TakeOut(1);
      slot.MarkDirty();
    }
    Size = size;
    Bore = bore;
    Blockentity.MarkDirty(true);
    return true;
  }

  /// <summary>Takes the fitted pulley off and swaps the cell back to the bare shaft; a belt riding it drops first.
  /// Gives nothing, and takes the one key the pulley's fit added out of the shaft's joint record. Server side.</summary>
  /// <param name="keepJoint">True to leave the joint record whole, as after a creative fit that added no key.</param>
  /// <returns>True when the pulley came off. False with none fitted.</returns>
  internal bool TakeOff(bool keepJoint = false) {
    if (
      Blockentity.Api is not { Side: EnumAppSide.Server }
      || !Fitted
      || Blockentity.Block is not BlockCastIronShaft block
      || Blockentity.Api.World.GetBlock(
        block.CodeWithPath("mpenergy-shaft-main-" + (block.Orientation ?? "ns"))
      )
        is not { } bare
    )
      return false;

    DropBelt();
    ClearRing(Size);
    if (
      !keepJoint
      && Blockentity.GetBehavior<BEBehaviorAssembled>()
        is { Joint: { } joint } record
    ) {
      if (joint.StackSize > 1)
        joint.StackSize--;
      else
        record.Joint = null;
    }
    Blockentity.Api.World.BlockAccessor.ExchangeBlock(bare.BlockId, Pos);
    Size = 0;
    Bore = "";
    (Blockentity as BlockEntityCastIronShaft)?.SetSupport(
      BlockEntityCastIronShaft.Undecided
    );
    ShaftSupports.Refill(Blockentity.Api.World, Pos);
    Blockentity.MarkDirty(true);
    return true;
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    if (Blockentity.Api?.Side != EnumAppSide.Server || !Fitted)
      return;
    bool creative =
      byPlayer?.WorldData?.CurrentGameMode == EnumGameMode.Creative;
    DropBelt(!creative);
    if (!creative && PulleyStack() is { } pulley)
      Blockentity.Api.World.SpawnItemEntity(
        pulley,
        Pos.ToVec3d().Add(0.5, 0.5, 0.5)
      );
    int size = Size;
    Size = 0;
    Bore = "";
    Breaking = true;
    try {
      ClearRing(size);
    } finally {
      Breaking = false;
    }
  }

  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    _strap?.Dispose();
    _strap = null;
    _slipFx?.Dispose();
    _slipFx = null;
    _run?.Dispose();
    _run = null;
    if (Blockentity.Api?.Side != EnumAppSide.Server)
      return;
    // A removal that is no break, as a WorldEdit undo, gives no item.
    DropBelt(spawn: false);
    if (Fitted)
      ClearRing(Size);
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    _strap?.Dispose();
    _strap = null;
    _slipFx?.Dispose();
    _slipFx = null;
    _run?.Dispose();
    _run = null;
    if (Blockentity.Api?.Side == EnumAppSide.Server && Holds)
      BeltPaths.Of(Blockentity.Api)?.Release(this);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Fitted && Belted && (Holds ? this : Far()) is { Belt: { } belt } holder) {
      int otherSize = Holds ? Far()?.Size ?? Size : holder.Size;
      float gripNm = MpBeltWear.CapNm(Size, otherSize);
      if (belt.Slack) {
        dsc.AppendLine(Lang.Get("iiex:pulley-belt-slack"));
        return;
      }
      if (holder._slipping && holder._loadNm > 0f) {
        dsc.AppendLine(
          Lang.Get(
            "iiex:pulley-belt-overload",
            (holder._loadNm * gripNm / belt.CapNm).ToString("0"),
            gripNm.ToString("0"),
            Percent(belt.Wear)
          )
        );
        return;
      }
      if (holder._slipping) {
        dsc.AppendLine(
          Lang.Get(
            "iiex:pulley-belt-catch",
            gripNm.ToString("0"),
            Percent(belt.Wear)
          )
        );
        return;
      }
      dsc.AppendLine(
        Lang.Get(
          "iiex:pulley-belt",
          gripNm.ToString("0"),
          Lang.Get(
            holder._slipping
              ? "iiex:transmission-belt-slipping"
              : "iiex:transmission-belt-holding"
          ),
          Percent(belt.Wear)
        )
      );
      if (holder._dragNm > 0f)
        dsc.AppendLine(Lang.Get("iiex:pulley-belt-drag", holder._dragNm));
    }
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt(SizeKey, Size);
    tree.SetString(BoreKey, Bore);
    tree.SetBool(SlippingKey, _slipping);
    tree.SetFloat(SlipMsKey, _slipMs);
    tree.SetFloat(LoadKey, _loadNm);
    tree.SetFloat(DragKey, _dragNm);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldAccessForResolve
  ) {
    base.FromTreeAttributes(tree, worldAccessForResolve);
    Size = tree.GetInt(SizeKey);
    Bore = tree.GetString(BoreKey, "");
    _slipping = tree.GetBool(SlippingKey);
    _slipMs = tree.GetFloat(SlipMsKey);
    _loadNm = tree.GetFloat(LoadKey);
    _dragNm = tree.GetFloat(DragKey);
    Blockentity.Api?.Event.EnqueueMainThreadTask(RefreshStrap, "pulleystrap");
    Blockentity.Api?.Event.EnqueueMainThreadTask(RefreshSlip, "pulleyslip");
  }

  private bool Refuse(IPlayer byPlayer, string failure) {
    string[] parts = failure.Split('|');
    (byPlayer as IServerPlayer)?.SendIngameError(
      parts[0],
      Lang.Get("game:placefailure-" + parts[0], parts[1..])
    );
    return false;
  }

  /// <summary>The item of the fitted pulley; null when none is fitted or the item is unknown.</summary>
  public ItemStack? PulleyStack() =>
    Blockentity.Api?.World.GetItem(
      new AssetLocation("iiex:" + PulleyItemDefinitions.CodeOf(Size, Bore))
    )
      is { } item
      ? new ItemStack(item)
      : null;

  private List<FillerCell> Ring(string orientation) =>
    [
      .. RingCells(Pos, orientation)
        .Select(cell => new FillerCell(
          cell,
          false,
          ShaftFittings.Ring(
            "pulley2",
            orientation,
            new Vec3i(cell.X - Pos.X, cell.Y - Pos.Y, cell.Z - Pos.Z)
          )
        )),
    ];

  /// <summary>Gives each loaded ring filler of a fitted size 2 pulley the boxes <see cref="ShaftFittings.Ring"/> gives
  /// now, so a ring fitted under an older table answers the current one; marks only a filler whose boxes differ, and
  /// skips a cell that is not loaded or is not this pulley's filler.</summary>
  private void RefreshRing() {
    if (Size != 2 || Orientation is not { } orientation)
      return;
    IBlockAccessor blocks = Blockentity.Api!.World.BlockAccessor;
    foreach (FillerCell cell in Ring(orientation))
      if (
        blocks.GetBlockEntity(cell.Pos)
          is BlockEntityStructureFiller { Principal: { } principal } filler
        && principal.Equals(Pos)
        && !SameBoxes(filler.CollisionBoxes, cell.CollisionBoxes)
      ) {
        filler.CollisionBoxes = cell.CollisionBoxes;
        filler.MarkDirty(true);
      }
  }

  private static bool SameBoxes(Cuboidf[]? a, Cuboidf[]? b) {
    if (a == null || b == null)
      return a == b;
    if (a.Length != b.Length)
      return false;
    for (int i = 0; i < a.Length; i++)
      if (
        Math.Abs(a[i].X1 - b[i].X1) > 1e-4f
        || Math.Abs(a[i].Y1 - b[i].Y1) > 1e-4f
        || Math.Abs(a[i].Z1 - b[i].Z1) > 1e-4f
        || Math.Abs(a[i].X2 - b[i].X2) > 1e-4f
        || Math.Abs(a[i].Y2 - b[i].Y2) > 1e-4f
        || Math.Abs(a[i].Z2 - b[i].Z2) > 1e-4f
      )
        return false;
    return true;
  }

  private void ClearRing(int size) {
    if (
      size == 2
      && (Blockentity.Block as BlockCastIronShaft)?.Orientation
        is { } orientation
    )
      StructureFillers.RemoveFillers(
        Blockentity.Api!.World,
        Pos,
        Ring(orientation)
      );
  }
}
