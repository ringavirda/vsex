using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace ExpandedLib.Structures;

/// <summary>
/// Base block entity for a multiblock machine. Runs a monitor tick that detects completion or
/// breakage and publishes the pattern as readiness for a hosted production process.
/// </summary>
public abstract class BlockEntityMultiblockStructure
  : BlockEntity,
    IProductionReadiness,
    IMultiblockLayoutOwner {
  private readonly BEBehaviorMultiblockLayout _layout;
  private ExBlockState? _state;

  /// <summary>Adds the layout check, ahead of any behaviour a subclass or the block adds.</summary>
  protected BlockEntityMultiblockStructure() {
    // Must run before FromTreeAttributes and Initialize read it.
    _layout = new BEBehaviorMultiblockLayout(this);
    Behaviors.Add(_layout);
  }

  /// <summary>The loaded layout, turned to <see cref="_currentAngle"/>; null before it loads.</summary>
  protected MultiblockStructure? _structure {
    get => _layout.Structure;
    set => _layout.Structure = value;
  }

  /// <summary>The layout whose build outline this client shows; null when none is shown.</summary>
  protected MultiblockStructure? _highlightedStructure {
    get => _layout.HighlightedStructure;
    set => _layout.HighlightedStructure = value;
  }

  /// <summary>The angle, in degrees, last given to <see cref="SetStructureAngle"/>; -1 before the first
  /// call. The layout check keeps its angle here, so writing it changes what the check holds without
  /// turning <see cref="_structure"/>.</summary>
  protected int _currentAngle = -1;

  /// <summary>This structure's declared fields, built on first use.</summary>
  protected ExBlockState Persisted =>
    BlockEntityStateHost.GetOrCreate(this, ref _state, DeclareState);

  /// <summary>Declares the fields this structure persists. Called once, lazily. Default: nothing.</summary>
  protected virtual void DeclareState(ExBlockState state) { }

  /// <summary>The layout's connector demands as last loaded, authored in the north frame;
  /// <see cref="MultiblockConnectors.None"/> before the structure loads.</summary>
  internal MultiblockConnectors Connectors => _layout.Connectors;

  /// <summary>The angle, in degrees, the layout is turned to (<c>InitForUse</c>'s argument),
  /// loading the structure first when it is not loaded.</summary>
  internal int LayoutAngle => _layout.LayoutAngle;

  /// <summary>Whether every block of the multiblock structure is currently in place.</summary>
  public bool StructureComplete {
    get => _layout.Complete;
    protected set => _layout.Complete = value;
  }

  /// <summary>Interval (ms) of the structure-completion monitor tick.</summary>
  protected internal virtual int CompletionTickMs =>
    BEBehaviorMultiblockLayout.DefaultCompletionTickMs;

  /// <summary>Whether the machine may run production this tick.</summary>
  protected virtual bool CanRunProduction => StructureComplete;

  /// <summary>This form's readiness answer, for a hosted process and anything else that asks.</summary>
  public bool IsReadyToProduce => CanRunProduction;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // Must run after base: the monitor tick is registered behind the behaviours' own listeners.
    if (api.Side == EnumAppSide.Server)
      _layout.StartMonitorTick();
  }

  /// <summary>Starts both the completion monitor and the production tick.</summary>
  protected void StartStructureTick() => _layout.StartStructureTick();

  protected void StartMonitorTick() => _layout.StartMonitorTick();

  /// <summary>Stops both ticks (used on block removal).</summary>
  protected void StopStructureTick() => _layout.StopStructureTick();

  /// <summary>Called when a previously complete structure becomes incomplete. Default: no-op.</summary>
  protected virtual void OnStructureLost() { }

  /// <summary>One unsatisfied footprint cell: what stands there, the wanted code, and the position.</summary>
  public readonly record struct MissingCell(
    Block Actual,
    AssetLocation Wanted,
    BlockPos At,
    string? OutwardFace
  ) {
    /// <summary>True when the cell is a step short of done: the wanted block stands but its
    /// <see cref="ExRightClickConstructable"/> has stages left to build, or
    /// <see cref="UnfinishedReason"/> names a reason for what stands there; <see cref="OutwardFace"/> is then null.
    /// False by default.</summary>
    public bool Unfinished { get; init; }

    /// <summary>The side letter (<c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>) the wanted block must face when the cell
    /// holds that block at another side; null otherwise.</summary>
    public string? TurnedTo { get; init; }

    /// <summary>A finished player-facing sentence the missing-blocks report shows as this cell's whole line, in
    /// place of the block's name and count; null names the cell by its block.</summary>
    public string? Reason { get; init; }
  }

  /// <summary>The unsatisfied cells sorted by what the player must do about them.</summary>
  internal sealed class MissingTally {
    /// <summary>Cells to gather, by wanted code; fillers and air-satisfied cells are not listed.</summary>
    public Dictionary<AssetLocation, int> ByCode { get; } = [];

    /// <summary>Cells that must be empty, or may be, and hold a block the layout does not take.</summary>
    public List<MissingCell> InTheWay { get; } = [];

    /// <summary>Connector cells whose block does not open the way the layout says.</summary>
    public List<MissingCell> Misfacing { get; } = [];

    /// <summary>Cells holding the wanted block at another side.</summary>
    public List<MissingCell> Turned { get; } = [];

    /// <summary>Cells with <see cref="MissingCell.Unfinished"/> set.</summary>
    public List<MissingCell> Unfinished { get; } = [];

    /// <summary>Cells with a <see cref="MissingCell.Reason"/>, whatever else is wrong with them.</summary>
    public List<MissingCell> Reasoned { get; } = [];

    /// <summary>The number of cells the player reads in the report.</summary>
    public int Count =>
      ByCode.Values.Sum()
      + InTheWay.Count
      + Misfacing.Count
      + Turned.Count
      + Unfinished.Count
      + Reasoned.Count;
  }

  /// <summary>Whether losing the structure also unregisters the production tick. True by default.</summary>
  protected virtual bool StopsProductionOnStructureLost => true;

  /// <summary>Published readiness answer, mirroring <see cref="StopsProductionOnStructureLost"/>.</summary>
  public bool StopsProductionWhenNotReady => StopsProductionOnStructureLost;

  /// <summary>Recomputes the structure's rotation/angle from the block orientation.</summary>
  protected abstract void UpdateStructureRotation();

  /// <summary>Reloads the structure layout for <paramref name="angle"/>, marks its <see cref="CellRoles.NoSnow"/> cells on the server and clears any stale build projection.</summary>
  protected void SetStructureAngle(int angle, int initAngleOffset = 0) =>
    _layout.SetStructureAngle(angle, initAngleOffset);

  /// <summary>Converts a structure-local offset into a world position for the current rotation.</summary>
  protected virtual BlockPos GetGlobalPos(int localX, int localY, int localZ) =>
    ExOrientation.GlobalPos(Pos, localX, localY, localZ, _currentAngle);

  /// <summary>Ensures <see cref="_structure"/> and <see cref="_currentAngle"/> are populated.</summary>
  protected void EnsureStructureLoaded() => _layout.EnsureStructureLoaded();

  /// <summary>
  /// Whether any cell of the layout lies in a chunk that is not loaded, where every block reads as
  /// air. False while no layout has resolved. A machine that must not run on such a reading returns
  /// this from <see cref="BlockEntityMultiblockMachine.StandsStill"/>.
  /// </summary>
  /// <returns>True when at least one cell is out of the loaded world.</returns>
  protected bool AnyCellUnloaded() {
    EnsureStructureLoaded();
    return _layout.AnyCellUnloaded();
  }

  /// <summary>Whether <paramref name="worldCell"/> is one of the cells this structure occupies at its placed rotation,
  /// its layout's or one <see cref="OwnsBeyondLayout"/> claims. False while no layout is loaded.</summary>
  public bool OwnsCell(BlockPos worldCell) => _layout.OwnsCell(worldCell);

  /// <summary>The world cells of this footprint whose layout slot would accept <paramref name="blockCode"/> at the placed facing.</summary>
  /// <param name="blockCode">Concrete code of the block that would be placed, never a wildcard.</param>
  public IReadOnlyList<BlockPos> CellsAccepting(AssetLocation blockCode) =>
    _layout.CellsAccepting(blockCode);

  /// <summary>The world cells this structure's layout marks with <paramref name="role"/>, rotation-correct for the placed facing.</summary>
  public IReadOnlyList<BlockPos> CellsWithRole(CellRole role) =>
    _layout.CellsWithRole(role);

  /// <summary>The outward faces this layout demands a network connector on at <paramref name="worldCell"/>.</summary>
  public IReadOnlyList<BlockFacing> ConnectorFacesAt(BlockPos worldCell) =>
    _layout.ConnectorFacesAt(worldCell);

  /// <summary>The authored (north-frame) offsets this layout marks with <paramref name="role"/>.</summary>
  public IReadOnlySet<(int X, int Y, int Z)> LocalCellsWithRole(
    CellRole role
  ) => _layout.LocalCellsWithRole(role);

  /// <summary>Scans a box around <paramref name="componentPos"/> for a <typeparamref name="T"/> anchor whose structure <see cref="OwnsCell">owns</see> that cell.</summary>
  /// <param name="horizontal">Box reach out from the component on each horizontal axis, in cells.</param>
  /// <param name="below">Box reach below the component, in cells.</param>
  /// <param name="above">Box reach above the component, in cells.</param>
  public static T? FindAnchorOwning<T>(
    IWorldAccessor world,
    BlockPos componentPos,
    int horizontal,
    int below,
    int above
  )
    where T : BlockEntityMultiblockStructure {
    for (int dy = -below; dy <= above; dy++)
      for (int dx = -horizontal; dx <= horizontal; dx++)
        for (int dz = -horizontal; dz <= horizontal; dz++) {
          BlockPos at = new(
            componentPos.X + dx,
            componentPos.Y + dy,
            componentPos.Z + dz,
            componentPos.dimension
          );
          if (
            world.BlockAccessor.GetBlockEntity(at) is T anchor
            && anchor.OwnsCell(componentPos)
          )
            return anchor;
        }
    return null;
  }

  /// <summary>Re-checks completeness, fires the completed/lost callbacks, and shows or clears the build outline.</summary>
  public virtual void Interact(IPlayer byPlayer) => _layout.Interact(byPlayer);

  /// <summary>Re-checks completeness at once instead of at the next <see cref="CompletionTickMs"/>, firing the
  /// completed or lost callback on a change. Server only; does nothing on the client.</summary>
  public void CheckStructure() {
    if (Api?.Side == EnumAppSide.Server)
      _layout.MonitorTick(0f);
  }

  internal void TellComplete() => _layout.TellComplete();

  /// <summary>Sorts every unsatisfied cell, by the first that fits: a cell with a <see cref="MissingCell.Reason"/>,
  /// a block with stages left, a connector turned out of its mark, a wanted block at another side, else a block to
  /// gather. A filler cell, or an air cell that holds air, that fits none of these is left out.</summary>
  /// <param name="incomplete">The count <see cref="IncompleteBlockCount"/> returns, fillers and air-satisfied cells
  /// included.</param>
  internal MissingTally TallyMissing(out int incomplete) =>
    _layout.TallyMissing(out incomplete);

  /// <summary>Number of structure cells not yet satisfied: a wrong or missing block, a misfaced connector, or a
  /// right block whose <see cref="ExRightClickConstructable"/> is not complete (reported once, with
  /// <see cref="MissingCell.Unfinished"/> set; the anchor's own cell included), and every cell
  /// <see cref="MissingBeyondLayout"/> yields.</summary>
  /// <param name="onMissing">Called per unsatisfied cell, with the wanted code already rotated.</param>
  /// <returns>The count of unsatisfied cells, or 0 when the structure is not loaded.</returns>
  protected internal int IncompleteBlockCount(
    Action<MissingCell>? onMissing = null
  ) => _layout.IncompleteBlockCount(onMissing);

  /// <summary>A line naming why the cell at <paramref name="at"/> is unfinished: the wanted block stands there with
  /// every construction stage built and still wants something, or the block there is not one the layout takes but is
  /// a step on the way to one. The cell then counts as unsatisfied, with <see cref="MissingCell.Unfinished"/> set.
  /// The report writes each distinct line once. Default: null.</summary>
  /// <param name="at">A cell of the structure, whatever stands in it.</param>
  /// <returns>The player-facing reason; null for a finished part, and for a block that is simply wrong or
  /// missing.</returns>
  protected virtual string? UnfinishedReason(BlockPos at) => null;

  /// <summary>The unsatisfied cells of the parts this structure needs outside its layout. Each counts against
  /// completion and is outlined and listed with the layout's own. Asked on both sides, on every completion check,
  /// while the layout is loaded. Default: none.</summary>
  /// <returns>One entry per unsatisfied cell, at a world position, with the wanted code already turned; empty
  /// when those parts stand.</returns>
  protected virtual IEnumerable<MissingCell> MissingBeyondLayout() => [];

  /// <summary>Cells outside the layout that take no weather snow while the layout is loaded, marked in
  /// <see cref="NoSnowCells"/> with the layout's own <see cref="CellRoles.NoSnow"/> cells. Asked on the server,
  /// each time the layout is loaded or turned. Default: none.</summary>
  /// <returns>World positions, dimension included, already turned.</returns>
  protected virtual IEnumerable<BlockPos> NoSnowBeyondLayout() => [];

  /// <summary>Whether <paramref name="worldCell"/>, outside the layout, holds a part of this structure, so that
  /// <see cref="OwnsCell"/> and <see cref="FindAnchorOwning"/> answer for it. Default: false.</summary>
  /// <param name="worldCell">A world position the layout does not cover.</param>
  /// <returns>True when the cell is this structure's.</returns>
  protected virtual bool OwnsBeyondLayout(BlockPos worldCell) => false;

  /// <summary>Draws <paramref name="outline"/> for <paramref name="player"/> into
  /// <see cref="MultiblockStructure.HighlightSlotId"/>, its wrong cells into a slot of their own
  /// (<see cref="BEBehaviorMultiblockLayout.RefusedSlotId"/>), a part's principal cell at the stronger alpha; an
  /// empty outline clears both slots, and either resets <see cref="BlockBehaviorMultiblockStructure.ShownPart"/>.
  /// Client side only.</summary>
  /// <param name="outline">World positions, ARGB tints and whether the cell is a part's principal.</param>
  internal static void HighlightOutline(
    IWorldAccessor world,
    IPlayer player,
    List<(BlockPos At, int Color, bool Principal)> outline
  ) => BEBehaviorMultiblockLayout.HighlightOutline(world, player, outline);

  /// <summary>The build outline: every cell <see cref="IncompleteBlockCount"/> names with its tint, a missing
  /// megablock part drawn as its whole footprint with the principal cell flagged.</summary>
  /// <returns>World positions, ARGB tints and whether the cell is a part's principal; empty when the structure
  /// is complete or not loaded.</returns>
  internal List<(BlockPos At, int Color, bool Principal)> IncompleteOutline() =>
    _layout.IncompleteOutline();

  /// <summary>True when a slot is satisfied without the player gathering a block: a filler cell, or an air cell
  /// that holds air. A solid block in an air cell is not.</summary>
  internal static bool IsAutoFilled(MissingCell cell) =>
    BEBehaviorMultiblockLayout.IsAutoFilled(cell);

  /// <summary>The block a legend code is named after: the block of that exact code, else the first
  /// registered block other than air that a regex code's earliest matching alternative, or a glob
  /// code, matches, under the code's domain (<c>*</c> is any); null when none does. A filler
  /// names the code only when nothing else matches.</summary>
  internal static Block? LegendBlock(
    IWorldAccessor world,
    AssetLocation wanted
  ) => BEBehaviorMultiblockLayout.LegendBlock(world, wanted);

  /// <summary>The lang key naming a legend code that matches no block:
  /// <c>{domain}:structure-legend-{code path, each run outside a-z and 0-9 read as -}</c>.</summary>
  internal static string LegendLangKey(string domain, AssetLocation wanted) =>
    BEBehaviorMultiblockLayout.LegendLangKey(domain, wanted);

  /// <summary>Called when the structure transitions to complete. Default: no-op.</summary>
  protected virtual void OnStructureCompleted() { }

  /// <summary>Called on the server by the first layout check after a tree was read into the structure
  /// while it stood, as a schematic paste does: what <see cref="Initialize"/> read from saved state is read
  /// again here. No completion transition is implied. Default: no-op.</summary>
  protected virtual void OnReadWhileStanding() { }

  /// <summary>Returns the ingame-error message shown when the structure is missing <paramref name="missingCount"/> blocks.</summary>
  protected abstract string GetIncompleteMessage(int missingCount);

  /// <summary>Returns the ingame-error message shown when the structure is complete.</summary>
  protected abstract string GetCompleteMessage();

  public override void OnBlockRemoved() => base.OnBlockRemoved();

  /// <summary>Chunk unload: the layout check stops this instance's listeners and clears its client-side
  /// build outline. Its <see cref="NoSnowCells"/> marks stay until the structure is removed.</summary>
  public override void OnBlockUnloaded() => base.OnBlockUnloaded();

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    Persisted.ToTree(tree);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    Persisted.FromTree(tree, worldForResolving);
  }

  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    Persisted.StoreCollectibleMappings(
      Api.World,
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
    Persisted.LoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping
    );
  }

  /// <summary>One layout cell at the placed facing.</summary>
  /// <param name="Local">The authored offset, north frame.</param>
  /// <param name="At">The world cell the completion check reads for it.</param>
  /// <param name="Wanted">The code the cell wants there, oriented parts turned.</param>
  internal readonly record struct LayoutCell(
    (int X, int Y, int Z) Local,
    BlockPos At,
    AssetLocation Wanted
  );

  /// <summary>Every layout cell whose block number the layout names, in authored order, loading
  /// the structure first; empty without a layout.</summary>
  internal IReadOnlyList<LayoutCell> LayoutCells => _layout.LayoutCells;

  /// <summary>The world cell this structure reads a peripheral at the authored offset from
  /// (<see cref="GetGlobalPos"/>), loading the structure first.</summary>
  internal BlockPos PeripheralCell(int localX, int localY, int localZ) {
    EnsureStructureLoaded();
    return GetGlobalPos(localX, localY, localZ);
  }

  /// <summary>Runs one monitor tick, as the registered listener would.</summary>
  internal void DriveMonitorTick() => _layout.MonitorTick(0f);

  /// <summary>Recomputes this structure's rotation, optionally after setting the orientation variant.</summary>
  internal void ApplyStructureRotation(string? orientationOrSide = null) {
    if (orientationOrSide != null && Block != null) {
      if (Block.Variant.ContainsKey("side"))
        Block.Variant["side"] = orientationOrSide;
      else if (Block.Variant.ContainsKey("orientation"))
        Block.Variant["orientation"] = orientationOrSide;
    }
    UpdateStructureRotation();
  }

  ref int IMultiblockLayoutOwner.CurrentAngle => ref _currentAngle;

  int IMultiblockLayoutOwner.CompletionTickMs => CompletionTickMs;

  bool IMultiblockLayoutOwner.CanRunProduction => CanRunProduction;

  void IMultiblockLayoutOwner.UpdateStructureRotation() =>
    UpdateStructureRotation();

  string? IMultiblockLayoutOwner.UnfinishedReason(BlockPos at) =>
    UnfinishedReason(at);

  IEnumerable<MissingCell> IMultiblockLayoutOwner.MissingBeyondLayout() =>
    MissingBeyondLayout();

  IEnumerable<BlockPos> IMultiblockLayoutOwner.NoSnowBeyondLayout() =>
    NoSnowBeyondLayout();

  bool IMultiblockLayoutOwner.OwnsBeyondLayout(BlockPos worldCell) =>
    OwnsBeyondLayout(worldCell);

  void IMultiblockLayoutOwner.OnStructureCompleted() => OnStructureCompleted();

  void IMultiblockLayoutOwner.OnStructureLost() => OnStructureLost();

  void IMultiblockLayoutOwner.OnReadWhileStanding() => OnReadWhileStanding();

  string IMultiblockLayoutOwner.GetIncompleteMessage(int missingCount) =>
    GetIncompleteMessage(missingCount);

  string IMultiblockLayoutOwner.GetCompleteMessage() => GetCompleteMessage();
}
