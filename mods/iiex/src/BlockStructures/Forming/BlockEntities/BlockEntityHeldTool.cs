using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// Block entity of a held-feed machine tool on a structure: one piece mounted by a click, a cutter or bit fitted in the
/// tool slot, chips collected from the chips slot, and a cut that runs while the drive turns: on a held kind only while a
/// player holds the feed control, on a self-fed kind from the mounting of the piece. The entity stands on the principal cell; its drive is the node <see cref="DriveOffset"/> cells from it.
/// </summary>
public abstract class BlockEntityHeldTool : BlockEntityMachineTool, IRenderer {
  private readonly BEBehaviorTurningParts _turning;
  private static readonly string[] ChipPiles =
  [
    "ChipPile1",
    "ChipPile2",
    "ChipPile3",
  ];

  private readonly FeedCarry _carry = new();
  private string? _carriedFor;
  private string _drawnKey = "";

  protected BlockEntityHeldTool() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    Layer = new BEBehaviorMotion(this);
    Behaviors.Add(Layer);
  }

  /// <summary>The drive cell in the footprint's north frame, from the principal cell.</summary>
  protected abstract (int X, int Y, int Z) DriveOffset { get; }

  /// <summary>The drive cell: <see cref="DriveOffset"/> turned into the placed orientation.</summary>
  protected override BlockPos DriveCell {
    get {
      (int x, int y, int z) = DriveOffset;
      return ExOrientation.GlobalPos(
        Pos,
        x,
        y,
        z,
        (Block as BlockFilledMegastructure)?.StructureAngle ?? 0
      );
    }
  }

  /// <summary>The drive node's signed, unwrapped angle in radians, read from the principal's turning parts.</summary>
  protected double DriveAngleRad => _turning.NodeAngleRad(0);

  /// <summary>The drive node's signed speed in rad/s as drawn, read from the principal's turning parts.</summary>
  protected float DriveSpeedRadS {
    get { return _turning.SpeedRadS(0); }
  }

  /// <summary>True when the machine has no construction stages or the player has paid the last one. A machine short of
  /// it takes no piece.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  protected override bool IsBuilt => IsConstructed;

  public double RenderOrder => 0.0;

  public int RenderRange => 24;

  /// <summary>The progress of the mounted job's clip to draw this frame, carried forward from the last sync at its rate so
  /// the clip moves every frame and not once a cut tick. Client side, called once each render frame.</summary>
  /// <param name="dt">Seconds since the last frame, 0 or more.</param>
  /// <param name="lowering">True to run the clip back to its first frame over <see cref="HeldToolPose.RaiseSeconds"/>
  /// instead of carrying it forward.</param>
  /// <returns>0 to 1; never back while carried forward, until the synced progress restarts.</returns>
  protected float FeedFraction(float dt, bool lowering = false) {
    _carry.Tick(dt);
    return _fed = lowering
      ? _carry.Lower(dt, HeldToolPose.RaiseSeconds)
      : _carry.Advance();
  }

  private float _fed;

  /// <summary>The value the last <see cref="FeedFraction"/> returned.</summary>
  internal float FedFraction => _fed;

  /// <summary>True on a client; a test machine that plays the client's part overrides it.</summary>
  protected virtual bool OnClient => Api?.Side == EnumAppSide.Client;

  /// <summary>Carries the machine's own state on by one render frame; the base carries nothing.</summary>
  public virtual void OnRenderFrame(float deltaTime, EnumRenderStage stage) { }

  private long _cutSoundMs;

  /// <summary>Sounds the cut while the machine cuts; called each client frame.</summary>
  protected void SoundCut() => CutSounds.Play(this, ref _cutSoundMs);

  /// <summary>True while the chips slot holds chips.</summary>
  public bool HasChips => Inventory[ChipsSlot].Itemstack is not null;

  /// <summary>The step of the chip heap drawn on the foot: 0 with no chips, then 1 to 3 as the count passes a third and
  /// two thirds of the chips' stack size.</summary>
  internal int PileStep =>
    Inventory[ChipsSlot].Itemstack is { } chips
      ? PileStepOf(chips.StackSize, chips.Collectible.MaxStackSize)
      : 0;

  /// <summary>The heap step of <paramref name="count"/> chips against a stack of <paramref name="maxStack"/>.</summary>
  /// <returns>0 for no chips, 1 up to a third of the stack, 2 up to two thirds, 3 above.</returns>
  internal static int PileStepOf(int count, int maxStack) =>
    count <= 0 ? 0
    : count * 3 <= maxStack ? 1
    : count * 3 <= maxStack * 2 ? 2
    : 3;

  /// <summary>The shape elements of the kind's tool, drawn only while the tool slot holds one. Empty by default.</summary>
  protected virtual string[] ToolElements => [];

  /// <summary>The shape elements the current job leaves out whatever the tool slot holds. Empty by default.</summary>
  protected virtual string[] JobHiddenElements => [];

  /// <summary>The shape elements the seat of the mounted piece hides, its <see cref="JobSeat.Hides"/>; empty with no
  /// piece mounted.</summary>
  protected string[] SeatHiddenElements =>
    SeatNamed(SeatOf(Inventory[WorkSlot].Itemstack))?.Hides ?? [];

  /// <summary>The textures the machine is drawn with, null for the block's own.</summary>
  protected virtual MotionTextures? DrawnTextures() => null;

  /// <summary>A string that changes whenever what the machine draws does; the client rebuilds when it differs from the
  /// one it drew.</summary>
  protected virtual string DrawKey =>
    $"{string.Join(',', HiddenElements() ?? [])}|{PieceKey}";

  /// <summary>The behaviour that draws the machine.</summary>
  protected BEBehaviorMotion Layer { get; }

  protected override bool PieceByMotion => true;

  /// <summary>The clips the machine draws now; rest by default.</summary>
  protected virtual MotionState DrawnMotion() => new([]);

  /// <summary>The shape elements left undrawn: the heaps above the current step, the tool's elements while
  /// the tool slot is empty, the taken seat's and the current job's.</summary>
  /// <returns>Null when nothing is left out.</returns>
  internal string[]? HiddenElements() {
    IEnumerable<string> hidden = ChipPiles.Skip(PileStep);
    hidden = hidden.Concat(Tooling.HiddenUnlessFitted(Inventory, ToolElements));
    string[] left =
    [
      .. hidden.Concat(SeatHiddenElements).Concat(JobHiddenElements).Distinct(),
    ];
    return left.Length == 0 ? null : left;
  }

  /// <summary>The elements drawn: the built stages' groups and the three chip heaps, which no stage
  /// adds; <see cref="HiddenElements"/> cuts the heaps above the current step.</summary>
  /// <param name="built">The construction's selective list, or null for the whole shape.</param>
  /// <returns>Null when <paramref name="built"/> is null; otherwise the list with each heap's group.</returns>
  internal static string[]? Drawn(string[]? built) =>
    built is null ? null : [.. built, .. ChipPiles.Select(p => p + "/*")];

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (this.IsOverAir())
      return;
    Layer.Drive(
      new MotionSetup {
        State = DrawnMotion,
        Compose = Drawn,
        Hidden = HiddenElements,
        Attachments = PieceAttachments,
        Textures = DrawnTextures,
      }
    );
    Layer.WarmStages();
    _drawnKey = DrawKey;
    (api as ICoreClientAPI)?.Event.RegisterRenderer(
      this,
      EnumRenderStage.Before,
      "held-tool-pose"
    );
  }

  /// <summary>Puts one of <paramref name="from"/> in the work slot. Server side.</summary>
  /// <param name="from">The player's slot.</param>
  /// <returns><see cref="HeldToolRefusal.None"/> once mounted, a self-fed machine then engaged; otherwise the reason, with nothing moved:
  /// <see cref="HeldToolRefusal.Unbuilt"/> before the last construction stage, <see cref="HeldToolRefusal.Occupied"/>
  /// while a piece is mounted, <see cref="HeldToolRefusal.NoJob"/> for an empty slot or a piece no job here takes.</returns>
  public HeldToolRefusal Mount(ItemSlot from) {
    if (!IsConstructed)
      return HeldToolRefusal.Unbuilt;
    ItemSlot target = Inventory[WorkSlot];
    if (target.Itemstack is not null)
      return HeldToolRefusal.Occupied;
    if (!Takes(from.Itemstack))
      return HeldToolRefusal.NoJob;
    ItemStack one = from.TakeOut(1);
    from.MarkDirty();
    target.Itemstack = one;
    target.MarkDirty();
    TryStart();
    return HeldToolRefusal.None;
  }

  /// <summary>True when some job here takes <paramref name="stack"/> as its input.</summary>
  /// <param name="stack">The piece, or null.</param>
  public bool Takes(ItemStack? stack) => TakenAsInput(stack);

  /// <summary>Takes the piece out of the work slot, a part cut one with its progress on it
  /// (<see cref="BlockEntityMachineTool.TakeWork"/>); a self-fed machine disengages. Server side.</summary>
  /// <returns>The piece, or null when the work slot is empty.</returns>
  public virtual ItemStack? TakePiece() {
    ItemStack? piece = TakeWork();
    if (piece is not null)
      Stop();
    return piece;
  }

  /// <summary>Takes every chip. Server side.</summary>
  /// <returns>The chips, or null when none lie there.</returns>
  public ItemStack? TakeChips() => Empty(ChipsSlot);

  private ItemStack? Empty(int index) {
    ItemSlot slot = Inventory[index];
    if (slot.Itemstack is not { } stack)
      return null;
    slot.Itemstack = null;
    slot.MarkDirty();
    return stack;
  }

  /// <summary>Fits <paramref name="tool"/> in the tool slot and sends the slot. Server side.</summary>
  /// <param name="tool">The cutter or bit, one item; null empties the slot.</param>
  /// <param name="previous">What the slot held, or null.</param>
  public void FitTool(ItemStack? tool, out ItemStack? previous) {
    previous = Inventory[ToolSlot].Itemstack;
    Inventory[ToolSlot].Itemstack = tool;
    Inventory[ToolSlot].MarkDirty();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    if (OnClient) {
      string? piece = Inventory[WorkSlot]
        .Itemstack?.Collectible?.Code?.ToString();
      if (piece != _carriedFor) {
        _carry.Reset();
        _carriedFor = piece;
      }
      _carry.Synced(MountClip?.Fraction ?? 0f, ClipRate);
    }
    if (Api is not { Side: EnumAppSide.Client } || DrawKey == _drawnKey)
      return;
    _drawnKey = DrawKey;
    Layer.Refresh();
  }

  public void Dispose() { }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Layer.Refresh();
  }

  public override void OnBlockRemoved() {
    Unregister();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Unregister();
    base.OnBlockUnloaded();
  }

  private void Unregister() =>
    (Api as ICoreClientAPI)?.Event.UnregisterRenderer(
      this,
      EnumRenderStage.Before
    );
}
