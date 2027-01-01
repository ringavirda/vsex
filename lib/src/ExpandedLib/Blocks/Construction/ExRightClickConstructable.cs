// exlib-owned right-click construction behavior under the JSON behavior name
// "ExRightClickConstructable".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Migrations;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace ExpandedLib.Blocks;

[BlockEntityBehaviorRegister("ExRightClickConstructable", PrefixModId = false)]
public class ExRightClickConstructable
  : BlockEntityBehavior,
    IInteractableWithHelp,
    ILongInteractable,
    IProductionReadiness,
    IControlStates,
    IStoredCodeHolder {
  /// <summary>The element selectors the construction stages of <paramref name="block"/> add up to, through the last one
  /// that is not optional.</summary>
  /// <param name="block">The block, its blocktype resolved.</param>
  /// <returns>Null for a block without construction stages.</returns>
  public static string[]? Staged(Block block) =>
    BlockLayouts.FillStages(
      block,
      block
        .BlockEntityBehaviors?.FirstOrDefault(b =>
          b.Name == nameof(ExRightClickConstructable)
        )
        ?.properties?["stages"].AsObject<ExConstructionStage[]>(null)
    )
      is { Length: > 0 } stages
      ? ExRightClickConstruction.ShapeElementsThrough(
        stages,
        stages.Length - (stages[^1].Optional ? 2 : 1)
      )
      : null;

  private readonly ExRightClickConstruction rcc = new();
  private readonly RefitBuilds refits = new();
  private float brokenDropsRatio = 1f;
  private string[]? brokenDropsLost;
  private IReadOnlyDictionary<string, string> paidBindings =
    new Dictionary<string, string>();
  private PaidTextures paid = PaidTextures.None;

  /// <summary>The block's shape with the elements of the stages built so far selected.</summary>
  public CompositeShape shape { get; protected set; }

  /// <summary>Whether every stage of the base build is built; no refit counts.</summary>
  public bool IsComplete => rcc.CurrentCompletedStage == rcc.Stages.Length - 1;

  /// <summary>Whether no stage past the placed one is built; true too where the placed one is the only
  /// stage.</summary>
  internal bool IsAsPlaced => rcc.CurrentCompletedStage == 0;

  /// <summary>Whether no stage is left but an optional one or one past the host's
  /// <see cref="ClickPipeline.WorksFrom"/> stage: the machine works,
  /// and a click is no longer the construction's.</summary>
  internal bool IsFinished =>
    rcc.CurrentCompletedStage >= rcc.Stages.Length - 1
    || rcc.Stages[rcc.CurrentCompletedStage + 1].Optional
    || (
      Block is IClickPipelineHost { Clicks.BuiltStage: { } built }
      && StructureStanding.Of(Blockentity).Reached(built)
    );

  /// <summary>Set by <see cref="ClickPipeline.Construct"/> while it offers the click, so a finished host's
  /// optional stage takes it.</summary>
  internal bool TakingStage { get; set; }

  /// <summary>The number of stages after placing, so a finished part reads
  /// <see cref="CurrentCompletedStage"/> equal to this.</summary>
  public int StageCount => rcc.Stages.Length - 1;

  /// <summary>The index of the last stage built, 0 before any is paid.</summary>
  public int CurrentCompletedStage => rcc.CurrentCompletedStage;

  /// <summary>The construction state behind this behavior: its stages and stored variants.</summary>
  internal ExRightClickConstruction Construction => rcc;

  /// <inheritdoc/>
  int IStoredCodeHolder.RelocateStored(
    System.Func<string, string?> code,
    System.Func<ItemStack, ItemStack?> stack
  ) =>
    rcc.RelocateStored(code)
    + refits.All.Sum(b => b.Construction.RelocateStored(code));

  /// <summary>The variant stored under <paramref name="key"/>, by a paid stage's wildcard or by
  /// <see cref="StoreVariant"/>.</summary>
  /// <param name="key">The stored name, as a stage's <c>storeAs</c> or <c>storeWildCard</c>.</param>
  /// <returns>Null when nothing is stored under <paramref name="key"/>.</returns>
  public string? StoredVariant(string key) =>
    rcc.StoredWildCards.GetValueOrDefault(key);

  /// <summary>Stores <paramref name="value"/> under <paramref name="key"/> as a paid stage's wildcard
  /// would: later stages' <c>{key}</c> placeholders, the refund and the paid textures read it. Replaces
  /// any value stored before. The caller marks the block entity dirty.</summary>
  /// <param name="key">The stored name, as a stage's <c>storeAs</c> or <c>storeWildCard</c>.</param>
  /// <param name="value">The variant, e.g. a brick colour.</param>
  public void StoreVariant(string key, string value) {
    rcc.StoredWildCards[key] = value;
    RefreshPaidTextures();
  }

  /// <summary>Raised with the new <see cref="shape"/> whenever a stage changes the set of built
  /// elements. Saving the state raises nothing.</summary>
  public event Action<CompositeShape>? OnShapeChanged;

  /// <summary>Whether one of the next stage's materials takes <paramref name="held"/>, whether or not
  /// the stage also names a tool, or on a finished machine one of the open refit's next stage that names no
  /// tool.</summary>
  /// <param name="held">The stack in the player's active hotbar slot.</param>
  /// <returns>False when neither the build nor an open refit has a next stage with such a material.</returns>
  public bool NextStageTakesBlock(ItemStack held) =>
    rcc.NextStageTakes(held)
    || (
      IsFinished
      && refits.Open is { Next.Tool: null } open
      && open.Construction.NextStageTakes(held)
    );

  /// <summary>Whether a click by <paramref name="player"/> would find the next stage's materials: their
  /// hotbar covers it, or they are creative and hold Ctrl. Takes nothing and shows nothing; the stage's
  /// tools and <see cref="OnAttemptConstruct"/> are not asked.</summary>
  /// <param name="player">The player who would pay.</param>
  /// <returns>False when the materials are short or every stage is built.</returns>
  public bool HotbarPaysNextStage(IPlayer player) =>
    Billing(player, () => rcc.HotbarPaysNextStage(player));

  /// <summary>Whether a click by <paramref name="player"/> on an unfinished structure is meant for its next
  /// stage: the hand holds the tool the stage names, or the player is creative and holds Ctrl. The materials are
  /// not asked.</summary>
  /// <param name="player">The clicking player.</param>
  /// <returns>False when no required stage is left, or the stage names no tool.</returns>
  internal bool PaysByHand(IPlayer player) =>
    !IsFinished
    && (
      HoldsCreativeCtrl(player)
      || (
        rcc.Stages[rcc.CurrentCompletedStage + 1].Tool is { } tool
        && player.InventoryManager?.ActiveHotbarSlot?.Itemstack is { } held
        && WildcardUtil.Match(tool, held.Collectible.Code.ToString())
      )
    );

  /// <summary>Set by a block entity that draws the built elements in its own
  /// <c>OnTesselation</c>, so this behavior adds no mesh of its own.</summary>
  public bool EntityDrawsShape { get; set; }

  /// <summary>Asked before a stage is paid; a false answer refuses the click, which pays nothing and
  /// goes no further. The default refuses a stage paid with one stored wildcard key in two variants,
  /// except for a creative player holding Ctrl. A null hook refuses nothing, and the payment still takes a
  /// stored key in one variant only.</summary>
  public System.Func<IPlayer, BlockSelection, bool>? OnAttemptConstruct;

  #region Refits

  /// <summary>The refits the block declares, in order; empty for a machine with none.</summary>
  public IReadOnlyList<ExRefit> Refits => [.. refits.All.Select(b => b.Refit)];

  /// <summary>The refit marked or begun, at most one; null for none.</summary>
  public ExRefit? OpenRefit => refits.Open?.Refit;

  /// <summary>How far the refit <paramref name="name"/> is built; <see cref="ExRefitState.None"/> for any name
  /// until the block entity is initialised, a tree read before that included.</summary>
  /// <param name="name">An <see cref="ExRefit.Name"/> of <see cref="Refits"/>.</param>
  /// <exception cref="ArgumentException">The block declares no such refit.</exception>
  public ExRefitState RefitStateOf(string name) => refits.StateOf(name);

  /// <summary>The payments of the refit <paramref name="name"/>: its stage 1 is stage 1 here and stage 0 is empty.</summary>
  /// <exception cref="ArgumentException">The block declares no such refit.</exception>
  internal ExRightClickConstruction RefitConstruction(string name) =>
    refits.Of(name).Construction;

  internal IReadOnlyDictionary<string, ExRefitState> RefitStates =>
    refits.All.ToDictionary(b => b.Refit.Name, b => b.State);

  /// <summary>The built stages of the base and of every refit; <see cref="CurrentCompletedStage"/> while no
  /// refit is begun.</summary>
  internal int BuiltKey => refits.KeyOver(rcc.CurrentCompletedStage);

  /// <summary>The number of stages of the refit <paramref name="name"/> that are paid, 0 when it is only
  /// marked or not marked.</summary>
  /// <param name="name">An <see cref="ExRefit.Name"/> of <see cref="Refits"/>.</param>
  /// <exception cref="ArgumentException">The block declares no such refit.</exception>
  public int RefitStagesBuilt(string name) =>
    refits.Of(name).Construction.CurrentCompletedStage;

  /// <summary>Why the refit <paramref name="name"/> cannot be marked now: the machine unfinished or broken
  /// down, another refit open, its slot taken, its need missing, a cell it adds not free, or the machine or
  /// such a cell in a claim <paramref name="player"/> may not build in.</summary>
  /// <param name="name">An <see cref="ExRefit.Name"/> of <see cref="Refits"/>.</param>
  /// <param name="player">The player who would mark it; null asks no claim.</param>
  /// <returns><see cref="ClickAnswer.Refused"/>, its argument the <see cref="ExRefit"/> that stands against it
  /// where the line names one; <see cref="ClickAnswer.Pass"/> when it can be marked.</returns>
  /// <exception cref="ArgumentException">The block declares no such refit.</exception>
  public ClickAnswer RefitRefusal(string name, IPlayer? player = null) {
    ExRefit wanted = refits.Of(name).Refit;
    if (!IsFinished)
      return ClickAnswer.Refused("exlib-refit-unfinished");
    if (NeedsMending)
      return ClickAnswer.Refused("exlib-refit-broken");
    if (refits.Open is { } open)
      return ClickAnswer.Refused("exlib-refit-open", open.Refit);
    if (
      refits
        .All.FirstOrDefault(b => b.Marked && b.Refit.Slot == wanted.Slot)
        ?.Refit is { } held
    )
      return held.ComesOff && held != wanted
        ? ClickAnswer.Refused("exlib-refit-slot", held)
        : ClickAnswer.Refused("exlib-refit-has", held);
    if (
      wanted.Need != null
      && refits.Of(wanted.Need) is { State: not ExRefitState.Complete } need
    )
      return ClickAnswer.Refused("exlib-refit-need", need.Refit);
    if (
      RefitAdds(name) is { Count: > 0 } added
      && StructureFillers.RefusingCells(Api.World, added).Count > 0
    )
      return ClickAnswer.Refused("exlib-refit-room");
    return player != null && RefitClaimedAgainst(player, name)
      ? ClickAnswer.Refused("exlib-refit-claimed")
      : ClickAnswer.Pass;
  }

  /// <summary>The cells the refit <paramref name="name"/> adds that no other refit holds.</summary>
  internal List<FillerCell> RefitAdds(string name) =>
    RefitCells.Wanted(Block, this, Pos, name);

  private bool NeedsMending =>
    Blockentity is IRefitHost { RefitNeedsMending: true };

  private bool RefitClaimedAgainst(IPlayer player, string name) =>
    RefitAdds(name)
      .Select(c => c.Pos)
      .Prepend(Pos)
      .Any(cell =>
        Api.World.Claims.TestAccess(
          player,
          cell,
          EnumBlockAccessFlags.BuildOrBreak
        ) != EnumWorldAccessResponse.Granted
      );

  /// <summary>Marks the refit <paramref name="name"/> when <see cref="RefitRefusal"/> has nothing against
  /// it, and marks the block entity dirty. The machine goes on working until the first stage is
  /// paid.</summary>
  /// <param name="name">An <see cref="ExRefit.Name"/> of <see cref="Refits"/>.</param>
  /// <param name="player">The player who marks it; null asks no claim.</param>
  /// <returns>The refusal, nothing changed; <see cref="ClickAnswer.Taken"/> when marked.</returns>
  /// <exception cref="ArgumentException">The block declares no such refit.</exception>
  public ClickAnswer MarkRefit(string name, IPlayer? player = null) {
    if (RefitRefusal(name, player) is { Handled: true } refusal)
      return refusal;
    refits.Of(name).Marked = true;
    Blockentity.MarkDirty(true);
    return ClickAnswer.Taken;
  }

  /// <summary>Takes the mark off the refit <paramref name="name"/> and marks the block entity
  /// dirty.</summary>
  /// <param name="name">An <see cref="ExRefit.Name"/> of <see cref="Refits"/>.</param>
  /// <returns>False, nothing changed, when it is not marked or a stage of it is paid.</returns>
  /// <exception cref="ArgumentException">The block declares no such refit.</exception>
  public bool UnmarkRefit(string name) {
    RefitBuild build = refits.Of(name);
    if (build.State != ExRefitState.Marked)
      return false;
    build.Marked = false;
    Blockentity.MarkDirty(true);
    return true;
  }

  /// <summary>The refit <paramref name="held"/> is the diagram of; null for none.</summary>
  internal ExRefit? RefitOfDiagram(CollectibleObject? held) =>
    held?.Code?.ToString() is { } code
      ? refits.All.FirstOrDefault(b => b.Refit.Diagram == code)?.Refit
      : null;

  /// <summary>Whether <paramref name="refit"/> is shown on the machine while its diagram is held: the machine
  /// finished and no stage of the refit paid.</summary>
  internal bool ShowsRefit(ExRefit refit) =>
    IsFinished
    && RefitStateOf(refit.Name) is ExRefitState.None or ExRefitState.Marked;

  /// <summary>The elements the stages of <paramref name="refit"/> leave added, as the machine draws them;
  /// null when it adds none. The same instance is returned until the paid textures change.</summary>
  internal MeshData? RefitMesh(ICoreClientAPI capi, ExRefit refit) {
    string[] added = ExRightClickConstruction.ShapeElementsThrough(
      refit.Stages,
      refit.Stages.Length
    );
    PaidTextures now = paid;
    return added.Length == 0
      ? null
      : ExMeshCache.GetOrCreate(
        capi,
        Block,
        $"refit|{refit.Name}|{now.Key}",
        () => BuildShape(capi.Tesselator, added, now)
      );
  }

  private static CollectibleObject? HeldBy(IPlayer? player) =>
    player?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible;

  /// <summary>Marks <paramref name="refit"/> or takes its mark off, on the server only; the client gives the
  /// same answer and changes nothing.</summary>
  /// <returns><see cref="ClickAnswer.Pass"/> once a stage of it is paid and it is not complete, and for a creative
  /// player who holds Ctrl to pay the marked refit.</returns>
  internal ClickAnswer ClickDiagram(ExRefit refit, IPlayer player) {
    ExRefitState state = RefitStateOf(refit.Name);
    if (
      state == ExRefitState.Begun
      || (state == ExRefitState.Marked && HoldsCreativeCtrl(player))
    )
      return ClickAnswer.Pass;
    ClickAnswer refusal =
      state != ExRefitState.Marked ? RefitRefusal(refit.Name, player)
      : RefitClaimedAgainst(player, refit.Name)
        ? ClickAnswer.Refused("exlib-refit-claimed")
      : ClickAnswer.Pass;
    if (refusal.Handled)
      return refusal;
    if (Api.Side == EnumAppSide.Server) {
      if (state == ExRefitState.Marked)
        UnmarkRefit(refit.Name);
      else
        MarkRefit(refit.Name, player);
    }
    return ClickAnswer.Taken;
  }

  /// <summary>Whether a click by <paramref name="player"/> is the open refit's: the hand holds the tool
  /// its next stage names, or a material of a stage that names none, or the player is creative and holds Ctrl. Any other click stays the machine's.</summary>
  internal bool RefitTakesClick(IPlayer player) {
    if (!IsFinished || refits.Open is not { } open)
      return false;
    if (HoldsCreativeCtrl(player))
      return true;
    ItemStack? held = player.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    ExConstructionStage next = open.Next;
    return next.Tool != null
      ? held != null
        && WildcardUtil.Match(next.Tool, held.Collectible.Code.ToString())
      : held != null && open.Construction.NextStageTakes(held);
  }

  /// <summary>Whether the machine's controls and rules are asked before the open refit about a click
  /// <see cref="RefitTakesClick"/> gives it: the host holds the work, or the refit is only marked and
  /// <paramref name="player"/> cannot pay its first stage.</summary>
  internal bool RefitStandsBack(IPlayer player) =>
    refits.Open is { } open
    && (
      HeldBy(open, open.Next) != null
      || (
        open.State == ExRefitState.Marked
        && !open.Construction.HandsPayNextStage(player)
      )
    );

  private string? HeldBy(RefitBuild build, ExConstructionStage stage) =>
    NeedsMending
      ? Lang.Get(ExlibLang.IngameerrorExlibRefitBroken)
      : (Blockentity as IRefitHost)?.RefitHeldBy(build.Refit, stage);

  // The refit a sneaking click with the player's hand is about: the one begun, else the complete one it
  // takes off, else one that names the tool and says why not. None while a refit is only marked.
  private RefitBuild? ComingOff(IPlayer player) {
    if (!IsFinished)
      return null;
    ItemStack? held = player.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    bool Matches(string? tool) =>
      tool == null
        ? held == null
        : held != null
          && WildcardUtil.Match(tool, held.Collectible.Code.ToString());
    bool Named(RefitBuild build) =>
      Matches(build.Last.Tool)
      || (
        build.Last.Tool != null
        && held != null
        && build.Refit.Stages.Any(s => s.Tool != null && Matches(s.Tool))
      );
    if (refits.Open is { } open)
      return open.State == ExRefitState.Begun && Named(open) ? open : null;
    return refits
      .All.Reverse()
      .Where(b =>
        b.State == ExRefitState.Complete
        && (b.Refit.ComesOff ? Named(b) : held != null && Matches(b.Last.Tool))
      )
      .OrderBy(b => !Matches(b.Last.Tool))
      .ThenBy(b => !b.Refit.ComesOff)
      .ThenBy(b => NeededBy(b) != null)
      .FirstOrDefault();
  }

  private ExRefit? NeededBy(RefitBuild build) =>
    refits
      .All.FirstOrDefault(b => b.Marked && b.Refit.Need == build.Refit.Name)
      ?.Refit;

  private ClickAnswer TakeBackRefusal(RefitBuild build, IPlayer player) {
    if (build.State == ExRefitState.Complete && !build.Refit.ComesOff)
      return ClickAnswer.Refused("exlib-refit-stays", build.Refit);
    if (NeededBy(build) is { } by)
      return ClickAnswer.Refused(
        by.ComesOff ? "exlib-refit-slot" : "exlib-refit-stays",
        by
      );
    return RefitClaimedAgainst(player, build.Refit.Name)
      ? ClickAnswer.Refused("exlib-refit-claimed")
      : ClickAnswer.Pass;
  }

  /// <summary>Whether a sneaking click by <paramref name="player"/> is about taking a refit's stage back,
  /// refused or not, and so pays none.</summary>
  internal bool TakesBack(IPlayer player) => ComingOff(player) != null;

  /// <summary>Whether <see cref="TakeBack"/> is asked before the machine's controls and rules: a refit is
  /// begun and the host does not hold the work.</summary>
  internal bool TakesBackFirst(IPlayer player) =>
    ComingOff(player) is { State: ExRefitState.Begun } build
    && HeldBy(build, build.Last) == null;

  /// <summary>Takes the last paid stage of a refit back for a sneaking click with the tool it was paid with, an
  /// empty hand for a stage that names none: of the refit begun, or of a complete one that comes off. The
  /// state changes on the server only; the client gives the same answer.</summary>
  /// <returns><see cref="ClickAnswer.Pass"/> when the hand holds no tool of such a refit. A refusal of the host
  /// or for a missing tool is <see cref="ClickAnswer.Taken"/>, its line shown by the client.</returns>
  internal ClickAnswer TakeBack(IPlayer player) {
    if (ComingOff(player) is not { } build)
      return ClickAnswer.Pass;
    if (TakeBackRefusal(build, player) is { Handled: true } refusal)
      return refusal;
    if (HeldBy(build, build.Last) is { } held) {
      (Api as ICoreClientAPI)?.TriggerIngameError(this, "refitheld", held);
      return ClickAnswer.Taken;
    }
    if (
      !build.Construction.HoldsTools(
        build.Last,
        player.Entity,
        player.Entity.RightHandItemSlot
      )
    )
      return ClickAnswer.Taken;
    bool wasWhole = build.State == ExRefitState.Complete;
    build.Construction.TakeLastStage(player);
    if (Api.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    build.Marked = build.Construction.CurrentCompletedStage > 0;
    StageChanged(player, wasWhole);
    return ClickAnswer.Taken;
  }

  private void PayRefit(IPlayer byPlayer) {
    RefitBuild open = refits.Open!;
    if (HeldBy(open, open.Next) is { } held) {
      (Api as ICoreClientAPI)?.TriggerIngameError(this, "refitheld", held);
      return;
    }
    if (RefitClaimedAgainst(byPlayer, open.Refit.Name)) {
      (Api as ICoreClientAPI)?.TriggerIngameError(
        this,
        "refitclaimed",
        Lang.Get(ExlibLang.IngameerrorExlibRefitClaimed)
      );
      return;
    }
    int paidStages = open.Construction.CurrentCompletedStage;
    if (
      paidStages == 0
      && RefitAdds(open.Refit.Name) is { Count: > 0 } wanted
      && !StructureFillers.CanPlace(Api.World, wanted, byPlayer)
    ) {
      (Api as ICoreClientAPI)?.TriggerIngameError(
        this,
        "refitroom",
        Lang.Get(ExlibLang.IngameerrorExlibRefitRoom)
      );
      return;
    }
    int from = BuiltKey;
    int to = StagePoint.With(
      from,
      System.Array.IndexOf(refits.All, open),
      paidStages + 1
    );
    if (
      EntityInTheWay(from, to)
      || !AdmitsOneMaterial(open.Construction, byPlayer)
      || !open.Construction.OnInteract(
        byPlayer.Entity,
        byPlayer.Entity.RightHandItemSlot
      )
    )
      return;
    StageChanged(byPlayer, open.State == ExRefitState.Complete);
  }

  // After every stage of a refit `player` paid or took back; `turned` when that made the refit complete or undid it.
  private void StageChanged(IPlayer player, bool turned) {
    UpdateShape();
    RefitCells.Lay(Api.World, Block, Pos, player);
    if (turned)
      RefitCells.Tell(Api.World, Block, Pos);
    Blockentity.MarkDirty(true);
  }

  /// <summary>What stands at each stage of each refit over the finished base build, in the order of
  /// <see cref="BuiltElements"/>, for the meshes made ahead. The refits it needs stand with it, and those complete now
  /// in other slots.</summary>
  internal IEnumerable<ExConstructionStage[]> RefittedStages() {
    foreach (RefitBuild build in refits.All) {
      var needed = new HashSet<string>();
      string? need = build.Refit.Need;
      while (need != null && needed.Add(need))
        need = refits.Of(need).Refit.Need;
      for (int count = 1; count <= build.Refit.Stages.Length; count++)
        yield return
        [
          .. rcc.Stages,
          .. refits.All.SelectMany(b =>
            b == build ? b.Refit.Stages.Take(count)
            : needed.Contains(b.Refit.Name)
            || (
              b.State == ExRefitState.Complete
              && b.Refit.Slot != build.Refit.Slot
            )
              ? b.Refit.Stages
            : []
          ),
        ];
    }
  }

  // Base first, then the refits as declared: a later one may remove what an earlier one added.
  private string[] BuiltElements() {
    ExConstructionStage[] built =
    [
      .. rcc.Stages.Take(rcc.CurrentCompletedStage + 1),
      .. refits.All.SelectMany(b => b.Built),
    ];
    return ExRightClickConstruction.ShapeElementsThrough(built, built.Length);
  }

  #endregion

  /// <summary>Whether construction gates production, read from the <c>gatesProduction</c> JSON
  /// property (default true).</summary>
  public bool GatesProduction { get; private set; } = true;

  /// <summary>Ready once construction is complete, or always when <see cref="GatesProduction"/>
  /// opts out; never while a refit is begun and not complete.</summary>
  public bool IsReadyToProduce =>
    (!GatesProduction || IsComplete) && !refits.Begun;

  /// <summary>Stops the production tick while unfinished, unless <see cref="GatesProduction"/>
  /// opts out, and always while a refit is begun and not complete.</summary>
  public bool StopsProductionWhenNotReady => GatesProduction || refits.Begun;

  /// <summary>Hidden for a control in the block's <c>controls</c> table whose <c>Stage</c>, of the base
  /// or of a refit, is not built; null for every other id.</summary>
  public ControlState? StateOf(string controlId) =>
    BlockControls.Find(Blockentity.Block, controlId) is { } control
    && !StagePoint.Reached(control.Stage, BuiltKey)
      ? ControlState.Hidden
      : null;

  public ExRightClickConstructable(BlockEntity blockentity)
    : base(blockentity) {
    shape = blockentity.Block.Shape;
    OnAttemptConstruct = AdmitsOneMaterial;
  }

  /// <summary>Reads <c>brokenDropsRatio</c>, <c>brokenDropsLost</c>, <c>gatesProduction</c>,
  /// <c>paidTextures</c>, <c>stages</c> and <c>refits</c> from
  /// <paramref name="properties"/>.</summary>
  /// <exception cref="InvalidOperationException">The stages or the refits break a rule of
  /// theirs.</exception>
  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    brokenDropsRatio = properties["brokenDropsRatio"].AsFloat(1f);
    brokenDropsLost = properties["brokenDropsLost"].Exists
      ? properties["brokenDropsLost"].AsArray<string>([])
      : null;
    GatesProduction = properties["gatesProduction"].AsBool(true);
    paidBindings =
      properties["paidTextures"].AsObject<Dictionary<string, string>>(null)
      ?? [];
    var stages = BlockLayouts.FillStages(
      Block,
      properties["stages"].AsObject<ExConstructionStage[]>(null)
    );
    rcc.LateInit(
      stages,
      api,
      () => Pos.ToVec3d().Add(0.5, 0.5, 0.5),
      "Block " + Block.Code
    );
    rcc.ExtraStacks = KeyStacks;
    refits.Bind(
      BlockLayouts.FillRefits(
        Block,
        properties["refits"].AsObject<ExRefit[]>(null) ?? []
      ),
      api,
      () => Pos.ToVec3d().Add(0.5, 0.5, 0.5),
      "Block " + Block.Code
    );
    RefreshPaidTextures();
    UpdateShape();
  }

  private IPlayer? billed;

  private T Billing<T>(IPlayer? player, System.Func<T> read) {
    billed = player;
    try {
      return read();
    } finally {
      billed = null;
    }
  }

  // The fastener stacks a stage that opens ports bills for the shaft ends its ports meet; the
  // paying player is the clicking one, else the one looking (a client), and a creative one pays none.
  private ExConstructionIngredient[] KeyStacks(ExConstructionStage stage) {
    if (
      !stage.OpensPorts
      || (billed ?? (Api as ICoreClientAPI)?.World.Player) is not { } player
      || HandAssemblyGate.IsCreative(player)
    )
      return [];
    var perFastener = new Dictionary<string, int>();
    foreach (
      HandAssemblyMachineKeys.OwedJoint joint in HandAssemblyMachineKeys.OwedAt(
        Api.World,
        Pos
      )
    )
      perFastener[joint.Spec.Fastener] =
        perFastener.GetValueOrDefault(joint.Spec.Fastener)
        + joint.Spec.PerJoint;
    var stacks = new List<ExConstructionIngredient>();
    foreach ((string fastener, int count) in perFastener) {
      var ingredient = new ExConstructionIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation(fastener),
        Quantity = count,
        Name = HandAssemblyServer.FastenerName(Api.World, fastener, count),
      };
      ingredient.Resolve(Api.World, "key of " + Block.Code);
      stacks.Add(ingredient);
    }
    return [.. stacks];
  }

  private void RecordKeys(
    IPlayer player,
    List<HandAssemblyMachineKeys.OwedJoint> owed
  ) {
    bool creative = HandAssemblyGate.IsCreative(player);
    foreach (HandAssemblyMachineKeys.OwedJoint joint in owed) {
      if (
        BEBehaviorAssembled.At(Api.World.BlockAccessor, joint.ShaftPos)
        is not { } record
      )
        continue;
      if (creative)
        record.SetFree(joint.End, true);
      else if (TakeKey(rcc.PaidExtras, joint.Spec) is { } key)
        record.SetFastener(joint.End, key);
      record.Blockentity.MarkDirty();
    }
  }

  // One joint's fasteners out of what the stage was paid with, of one kind where one covers the joint.
  private static ItemStack? TakeKey(List<ItemStack> paid, HandAssemblySpec spec) {
    List<ItemStack> fitting =
    [
      .. paid.Where(s =>
        WildcardUtil.Match(spec.Fastener, s.Collectible.Code.ToString())
      ),
    ];
    if (
      (
        fitting.Find(s => s.StackSize >= spec.PerJoint)
        ?? fitting.FirstOrDefault()
      )
      is not { } first
    )
      return null;
    ItemStack key = first.Clone();
    key.StackSize = spec.PerJoint;
    int left = spec.PerJoint;
    foreach (ItemStack stack in fitting.OrderBy(s => s == first ? 0 : 1)) {
      int part = System.Math.Min(left, stack.StackSize);
      stack.StackSize -= part;
      left -= part;
    }
    paid.RemoveAll(s => s.StackSize <= 0);
    return key;
  }

  private void RefreshPaidTextures() =>
    paid =
      paidBindings.Count == 0
        ? PaidTextures.None
        : PaidTextures.Of(paidBindings, StoredByAll(), Block);

  // The base build's own first, then each refit's as declared, for the keys not stored before it.
  private Dictionary<string, string> StoredByAll() {
    var all = new Dictionary<string, string>(rcc.StoredWildCards);
    foreach (RefitBuild build in refits.All)
      foreach ((string key, string value) in build.Construction.StoredWildCards)
        all.TryAdd(key, value);
    return all;
  }

  private static bool HoldsCreativeCtrl(IPlayer player) =>
    player.WorldData.CurrentGameMode == EnumGameMode.Creative
    && player.Entity.Controls.CtrlKey;

  private bool AdmitsOneMaterial(IPlayer byPlayer, BlockSelection blockSel) =>
    AdmitsOneMaterial(rcc, byPlayer);

  private bool AdmitsOneMaterial(
    ExRightClickConstruction paidInto,
    IPlayer byPlayer
  ) {
    if (paidInto.CurrentCompletedStage >= paidInto.Stages.Length - 1)
      return true;
    if (HoldsCreativeCtrl(byPlayer))
      return true;
    ExConstructionIngredient[]? required = paidInto
      .Stages[paidInto.CurrentCompletedStage + 1]
      .RequireStacks;
    if (required == null)
      return true;
    var ingredients = new List<ExConstructionIngredient>();
    foreach (ExConstructionIngredient ingredient in required) {
      ExConstructionIngredient filled = paidInto.Filled(ingredient);
      filled.Resolve(Api.World, "construction stage of " + Block.Code);
      ingredients.Add(filled);
    }
    if (
      ConstructionPayment.MixedVariant(
        ingredients,
        ConstructionPayment.PayingOrder(
          byPlayer.InventoryManager.GetHotbarInventory(),
          byPlayer.Entity.RightHandItemSlot
        )
      )
      is not { } mixed
    )
      return true;
    ConstructionPayment.Refuse(Api, this, mixed);
    return false;
  }

  /// <summary>Pays the next stage from the player's hotbar when <see cref="OnAttemptConstruct"/> admits it, then
  /// updates <see cref="shape"/> and marks the block entity dirty. A stage that names a tool is paid by the click
  /// with the tool in hand (<see cref="ExRightClickConstruction.OnInteract"/>). Prevents the default handling,
  /// except where the click passes: on a finished <see cref="IClickPipelineHost"/> or for <see cref="BlockLock.HoldsProtection"/>.</summary>
  /// <remarks>A click the open refit takes pays that refit's next stage instead. A stage with <see cref="ExConstructionStage.OpensPorts"/> also takes one key per
  /// unkeyed fixed shaft end its latched ports meet, and a stage that cannot pay them is not built.
  /// On the server a built stage records each key on its shaft end, or a free mark for a creative
  /// player, who is billed nothing.</remarks>
  /// <param name="world">The world the block is in; unused.</param>
  /// <param name="byPlayer">The player who clicked; pays from their hotbar.</param>
  /// <param name="blockSel">The clicked cell, passed to <see cref="OnAttemptConstruct"/>.</param>
  /// <param name="handling">Set to <see cref="EnumHandling.PreventDefault"/> unless the click passes.</param>
  /// <returns>True, built or not, so a refused click never reaches the held item; false when it passes, as for a
  /// held hand-assembled part the next stage does not take.
  /// A refusal by <see cref="OnAttemptConstruct"/>, or an interactable entity in the stage's new
  /// collision boxes (vanilla's <c>entityintersecting</c>, shown to a client player), builds nothing.</returns>
  public bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling
  ) {
    if (IsFinished && BlockLock.HoldsProtection(byPlayer))
      return false;
    if (RefitTakesClick(byPlayer)) {
      handling = EnumHandling.PreventDefault;
      PayRefit(byPlayer);
      return true;
    }
    if (
      (IsComplete || (IsFinished && !TakingStage))
      && Block is IClickPipelineHost
    )
      return false;
    if (
      byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack
        is { Block: { } part } held
      && HandAssemblySpec.Of(part) != null
      && !rcc.NextStageTakes(held)
    )
      return false;
    handling = EnumHandling.PreventDefault;
    if (OnAttemptConstruct != null && !OnAttemptConstruct(byPlayer, blockSel))
      return true;
    if (!IsComplete && EntityInTheWay(BuiltKey, BuiltKey + 1))
      return true;
    bool opens = rcc.NextStageOpensPorts && Api.Side == EnumAppSide.Server;
    List<HandAssemblyMachineKeys.OwedJoint> owed = opens
      ? HandAssemblyMachineKeys.OwedAt(world, Pos)
      : [];
    if (
      Billing(
        byPlayer,
        () => rcc.OnInteract(byPlayer.Entity, byPlayer.Entity.RightHandItemSlot)
      )
    ) {
      if (opens)
        RecordKeys(byPlayer, owed);
      UpdateShape();
      Blockentity.MarkDirty(true);
    }
    return true;
  }

  private bool EntityInTheWay(int from, int to) {
    foreach (
      (BlockPos cell, Cuboidf[] boxes) in ControlBoxes.ArrivingCollision(
        Blockentity.Block,
        Pos,
        from,
        to
      )
    ) {
      if (
        Api.World.GetIntersectingEntities(
          cell,
          boxes,
          e => e.IsInteractable
        ).Length == 0
      )
        continue;
      if (Api is ICoreClientAPI capi)
        capi.TriggerIngameError(
          this,
          "entityintersecting",
          Lang.Get("placefailure-entityintersecting")
        );
      return true;
    }
    return false;
  }

  /// <summary>Ends the interaction after the click: no stage is paid over time.</summary>
  /// <param name="secondsUsed">Seconds since the click began; unused.</param>
  /// <param name="world">The world the block is in; unused.</param>
  /// <param name="byPlayer">The player; unused.</param>
  /// <param name="blockSel">The clicked cell; unused.</param>
  /// <param name="handling">Left as it came.</param>
  /// <returns>False.</returns>
  public bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling
  ) => false;

  /// <summary>Does nothing; the click paid the stage.</summary>
  public void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling
  ) { }

  /// <summary>Does nothing; the click paid the stage.</summary>
  /// <returns>True.</returns>
  public bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling
  ) => true;

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor world
  ) {
    StagesGone.Rewrite(tree, properties);
    base.FromTreeAttributes(tree, world);
    rcc.FromTreeAttributes(tree);
    refits.Read(tree);
    RefreshPaidTextures();
    if (
      world.Side == EnumAppSide.Client
      && Api != null
      && !(shape.SelectiveElements ?? []).ToHashSet().SetEquals(BuiltElements())
    )
      UpdateShape();
    if (IsFinished && world.Side == EnumAppSide.Client)
      BlockBehaviorMultiblockStructure.DropPartOutline(world, Pos);
  }

  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    if (Api?.Side == EnumAppSide.Client)
      BlockBehaviorMultiblockStructure.DropPartOutline(Api.World, Pos);
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    if (Api?.Side == EnumAppSide.Client)
      BlockBehaviorMultiblockStructure.DropPartOutline(Api.World, Pos);
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    rcc.ToTreeAttributes(tree);
    refits.Write(tree);
    RefreshPaidTextures();
    base.ToTreeAttributes(tree);
    if (Api?.Side != EnumAppSide.Client)
      UpdateShape();
  }

  /// <summary>Adds the mesh of the block's shape with the built stages' elements to the chunk, skipping the block's own
  /// mesh. Adds nothing, the own mesh still skipped, while <see cref="OnShapeChanged"/> has a subscriber (an animator
  /// draws the shape), <see cref="EntityDrawsShape"/> is set or the entity's <see cref="BEBehaviorMotion"/> draws it.
  /// Codes bound in <c>paidTextures</c> draw in the paid variant (see <see cref="PaidTextureSource"/>). Always returns
  /// true.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tessThreadTesselator
  ) {
    if (
      OnShapeChanged != null
      || EntityDrawsShape
      || Blockentity.GetBehavior<BEBehaviorMotion>() is { Draws: true }
      || Api is not ICoreClientAPI capi
    )
      return true;
    string[]? built = shape.SelectiveElements;
    PaidTextures now = paid;
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        "construction|"
          + string.Join(",", built ?? [])
          + (now.Key.Length == 0 ? "" : "|" + now.Key),
        () => BuildShape(tessThreadTesselator, built, now)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
    return true;
  }

  /// <summary>The texture source that draws this construction's shape with its paid faces, for an
  /// entity that draws the shape itself (<see cref="EntityDrawsShape"/>). Call on the client, from
  /// tesselation or the main thread.</summary>
  /// <remarks>Each code named in the behaviour's <c>paidTextures</c> answers as its template filled
  /// from <see cref="ExRightClickConstruction.StoredWildCards"/>, when that filled name is a texture
  /// of the block; every other code answers as the block's own source.</remarks>
  /// <param name="tesselator">The tesselator the shape is drawn with; its source for the block is
  /// the one wrapped.</param>
  /// <param name="paidKey">Appended to a mesh cache key so two parts drawn in different variants
  /// do not share a mesh: empty when no code is bound now, else <c>code=texture</c> pairs ordered by
  /// code, comma-joined. Taken from the same state as the returned source.</param>
  /// <returns>The block's own source from <paramref name="tesselator"/> when no code is bound
  /// now, else a source over it.</returns>
  public ITexPositionSource PaidTextureSource(
    ITesselatorAPI tesselator,
    out string paidKey
  ) {
    PaidTextures now = paid;
    paidKey = now.Key;
    ITexPositionSource own = tesselator.GetTextureSource(Block);
    return now.Key.Length == 0
      ? own
      : new PaidTextureSourceOver(own, now.Drawn);
  }

  private MeshData? BuildShape(
    ITesselatorAPI tesselator,
    string[]? built,
    PaidTextures now
  ) {
    if (
      ExMeshCache.LoadShape(Api, ExMeshCache.ShapePathOf(Block))
      is not { } loaded
    )
      return null;
    Shape pruned =
      built == null ? loaded : ExShapeElements.Pruned(loaded, built);
    MeshData mesh;
    if (now.Key.Length == 0)
      tesselator.TesselateShape(Block, pruned, out mesh);
    else
      tesselator.TesselateShape(
        "block shape",
        pruned,
        out mesh,
        new PaidTextureSourceOver(tesselator.GetTextureSource(Block), now.Drawn)
      );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  public override void GetBlockInfo(
    IPlayer forPlayer,
    System.Text.StringBuilder dsc
  ) {
    base.GetBlockInfo(forPlayer, dsc);
    Billing(
      forPlayer,
      () => {
        rcc.AppendStageInfo(Api.World, dsc);
        if (refits.Open is { } open) {
          dsc.AppendLine(
            open.State == ExRefitState.Marked
              ? Lang.Get(ExlibLang.RefitInfoMarked, open.Refit.DisplayName)
              : Lang.Get(
                ExlibLang.RefitInfoBegun,
                open.Refit.DisplayName,
                open.Construction.CurrentCompletedStage,
                open.Refit.Stages.Length
              )
          );
          open.Construction.AppendNextStage(Api.World, dsc);
        } else if (
            RefitOfDiagram(HeldBy(forPlayer)) is { } refit
            && ShowsRefit(refit)
          ) {
          dsc.AppendLine(
            Lang.Get(ExlibLang.RefitInfoOffered, refit.DisplayName)
          );
          refits.Of(refit.Name).Construction.AppendBill(Api.World, dsc);
        }
        return 0;
      }
    );
  }

  // The salvage fraction, from the owning mod's config when it registered one, else JSON/default.
  internal float EffectiveBrokenDropsRatio =>
    ExRccSettings.BrokenDropsRatio(Block.Code.Domain) ?? brokenDropsRatio;

  // The codes lost at the salvage ratio: the owning mod's registered list, else the JSON list.
  internal IReadOnlyList<string>? EffectiveBrokenDropsLost =>
    ExRccSettings.BrokenDropsLost(Block.Code.Domain) ?? brokenDropsLost;

  internal bool IsBrokenDropLost(string code) {
    if (EffectiveBrokenDropsLost is not { } list)
      return true;
    foreach (string entry in list)
      if (WildcardUtil.Match(entry, code))
        return true;
    return false;
  }

  /// <summary>Scatters the materials of every completed stage, the listed expendables at the
  /// configured salvage fraction and the rest whole; nothing for a creative player.</summary>
  /// <param name="byPlayer">Who broke the block; may be null.</param>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (byPlayer?.WorldData.CurrentGameMode == EnumGameMode.Creative)
      return;
    foreach (
      var drop in GetConstructionDrops(
        EffectiveBrokenDropsRatio,
        Api.World.Rand
      )
    )
      Api.World.SpawnItemEntity(drop, Pos, null);
  }

  /// <summary>The materials this block would scatter when broken, across every completed stage of the
  /// base build and then of each refit.</summary>
  /// <remarks>With no list (neither <see cref="ExRccSettings.BrokenDropsLost"/> nor the block's
  /// <c>brokenDropsLost</c>) every stack is at <paramref name="ratio"/> of the consumed size; with an
  /// empty list every stack is whole; with a list a stack whose code it lists is at
  /// <paramref name="ratio"/> and every other stack whole.</remarks>
  /// <param name="ratio">The fraction of a lost stack returned, 0..1.</param>
  /// <param name="rand">The rounding source.</param>
  /// <returns>The stacks, empty below completed stage 1.</returns>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public ItemStack[] GetConstructionDrops(float ratio, Random rand) =>
    DropsLosing(
      ratio,
      rand,
      EffectiveBrokenDropsLost == null ? null : IsBrokenDropLost
    );

  private ItemStack[] DropsLosing(
    float ratio,
    Random rand,
    System.Func<string, bool>? lost
  ) =>
    [
      .. rcc.GetDropsLosing(ratio, rand, lost),
      .. refits.All.SelectMany(b =>
        b.Construction.GetDropsLosing(ratio, rand, lost)
      ),
    ];

  /// <summary>The materials of a block destroyed rather than taken apart (a burst), across every
  /// completed stage, the refits' included, every stack at <paramref name="ratio"/> (0..1) of the consumed size whether
  /// listed as lost or not.</summary>
  /// <param name="ratio">The fraction of each stack returned, 0..1.</param>
  /// <param name="rand">The rounding source.</param>
  /// <returns>The stacks, empty below completed stage 1.</returns>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public ItemStack[] GetWreckDrops(float ratio, Random rand) =>
    DropsLosing(ratio, rand, null);

  /// <summary>The next-stage build-material hover help.</summary>
  /// <returns>Null when construction is complete or only an optional stage is left. A stage that
  /// requires nothing answers one stack-less interaction. The interactions are shared; callers do not
  /// mutate them.</returns>
  public WorldInteraction[]? GetConstructionInteractionHelp() =>
    rcc.GetInteractionHelp();

  /// <summary>The hover help of a placed block: the next construction stage's materials.</summary>
  /// <param name="world">The world the block is in; unused.</param>
  /// <param name="selection">The looked-at cell; unused.</param>
  /// <param name="forPlayer">The looking player; a creative one is shown no key.</param>
  /// <param name="handling">Left as it came.</param>
  /// <returns>The open refit's next stage once the base build has none to show, null with no refit open; a stage that
  /// requires nothing answers one stack-less interaction. With the diagram of a refit in the player's hand that a
  /// click would mark or unmark, that click first; so too the sneaking click that would take a refit's stage
  /// back.</returns>
  public WorldInteraction[]? GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer,
    ref EnumHandling handling
  ) {
    WorldInteraction[]? stage =
      Billing(forPlayer, rcc.GetInteractionHelp)
      ?? refits.Open?.Construction.GetInteractionHelp();
    return
      (GetDiagramInteractionHelp(forPlayer) ?? TakeBackHelp(forPlayer))
        is { } first
      ? [first, .. stage ?? []]
      : stage;
  }

  private WorldInteraction? TakeBackHelp(IPlayer player) =>
    ComingOff(player) is { } build
    && !TakeBackRefusal(build, player).Handled
    && HeldBy(build, build.Last) == null
    && build.Construction.HoldsTools(
      build.Last,
      player.Entity,
      player.Entity.RightHandItemSlot,
      false
    )
      ? new WorldInteraction {
        ActionLangCode = "exlib:blockhelp-refit-takeback",
        HotKeyCode = "shift",
        MouseButton = EnumMouseButton.Right,
        Itemstacks = HeldBy(player) is { } held ? [new ItemStack(held)] : null,
      }
      : null;

  /// <summary>The hover help of the click that marks or unmarks the refit whose diagram
  /// <paramref name="player"/> holds, for a host that answers a control's help without
  /// <see cref="GetPlacedBlockInteractionHelp"/>.</summary>
  /// <param name="player">The looking player.</param>
  /// <returns>Null when the held item is no diagram of a refit of this machine, the machine is unfinished, a stage of
  /// the refit is paid, or the mark would be refused.</returns>
  public WorldInteraction? GetDiagramInteractionHelp(IPlayer player) {
    if (
      HeldBy(player) is not { } held
      || RefitOfDiagram(held) is not { } refit
      || !ShowsRefit(refit)
    )
      return null;
    bool marked = RefitStateOf(refit.Name) == ExRefitState.Marked;
    return !marked && RefitRefusal(refit.Name, player).Handled
      ? null
      : new WorldInteraction {
        ActionLangCode = marked
          ? "exlib:blockhelp-refit-unmark"
          : "exlib:blockhelp-refit-mark",
        MouseButton = EnumMouseButton.Right,
        Itemstacks = [new ItemStack(held)],
      };
  }

  private void UpdateShape() {
    string[] elements = BuiltElements();
    bool unchanged = (shape.SelectiveElements ?? [])
      .ToHashSet()
      .SetEquals(elements);
    shape = new CompositeShape {
      Base = Block.Shape.Base,
      rotateY = Block.Shape.rotateY,
      SelectiveElements = elements,
    };
    if (!unchanged) {
      OnShapeChanged?.Invoke(shape);
      if (Api != null)
        FreeCellReach.Refresh(Api.World.BlockAccessor, Pos);
    }
  }
}
