using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace ExpandedLib.Structures;

/// <summary>The layout check of a multiblock structure: keeps the layout turned to the structure's angle,
/// runs the monitor tick that detects completion or breakage, saves the answer under
/// <c>structureComplete</c>, and shows the build outline and the missing-block report.
/// </summary>
/// <remarks><see cref="BlockEntityMultiblockStructure"/> adds it itself and answers for it. Declared in a block
/// definition on any other block entity, it turns the layout to the block's <c>side</c> variant, else
/// <c>orientation</c>, ticks the check itself every 3 s, reports with the
/// <c>{domain}:multiblock-{code}-incomplete</c> and <c>-complete</c> lang keys, else exlib's, and
/// answers readiness with the check.</remarks>
[BlockEntityBehaviorRegister("ExMultiblockLayout", PrefixModId = false)]
public class BEBehaviorMultiblockLayout
  : BlockEntityBehavior,
    IProductionReadiness {
  internal const int DefaultCompletionTickMs = 3000;

  // In blocks from the structure's principal cell.
  private const int CompleteLineReach = 32;

  // A structure complete again within this time of its loss tells nothing.
  private const long CompleteLineQuietMs = 10000;

  /// <summary>The highlight slot of the outline's wrong cells. The game draws no face between two cells of one
  /// slot, so a wrong block under cells still to build shows only in a slot of its own.</summary>
  internal static readonly int RefusedSlotId = ExHighlightSlots.Reserve(
    "exlib:outline-refused"
  );

  /// <summary>Creates the check for <paramref name="blockentity"/>; nothing is read or registered until
  /// the entity loads.</summary>
  /// <param name="blockentity">The structure's block entity.</param>
  public BEBehaviorMultiblockLayout(BlockEntity blockentity)
    : base(blockentity) { }

  private IMultiblockLayoutOwner? Owner =>
    Blockentity as IMultiblockLayoutOwner;

  // With an owner the entity is the publisher and this one is not listed.
  internal bool HasOwner => Owner != null;

  /// <summary>Whether the machine may run production: on a
  /// <see cref="BlockEntityMultiblockStructure"/> that entity's own answer, else whether the layout
  /// is complete.</summary>
  public bool IsReadyToProduce => Owner?.CanRunProduction ?? Complete;

  private MultiblockStructure? _structure;

  // What was read from the layout before goes with it.
  internal MultiblockStructure? Structure {
    get => _structure;
    set {
      _structure = value;
      _codeByNumber = null;
      _wantedByNumber.Clear();
      _indexOfAuthored = null;
      _cellsAccepting = null;
      _cellsWithRole = null;
      _ownedOffsets = null;
    }
  }

  internal MultiblockStructure? HighlightedStructure;

  private int _ownAngle = -1;

  // With an owner its field is the only store.
  internal ref int CurrentAngle {
    get {
      if (Owner is { } owner)
        return ref owner.CurrentAngle;
      return ref _ownAngle;
    }
  }

  internal bool Complete { get; set; }

  /// <summary>The angle handed to <c>InitForUse</c> (<c>CurrentAngle + initAngleOffset</c>).</summary>
  private int _initAngle;
  private MultiblockFacings _facings = MultiblockFacings.None;
  private MultiblockCellRoles _roles = MultiblockCellRoles.None;
  private MultiblockConnectors _connectors = MultiblockConnectors.None;
  private MultiblockFreeTurns _freeTurns = MultiblockFreeTurns.None;
  private long _completionTickId;

  // The client's clock when it saw the structure lost; null before the first loss.
  private long? _lostAtMs;

  // A tree was read after Initialize, as a schematic paste or a WorldEdit undo reads one.
  private bool _readWhileStanding;

  internal MultiblockConnectors Connectors => _connectors;

  internal int LayoutAngle {
    get {
      EnsureStructureLoaded();
      return _initAngle;
    }
  }

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    if (api.Side == EnumAppSide.Server) {
      // Must run before any tick reads the angle; CurrentAngle starts at -1.
      UpdateRotation();
      // FromTreeAttributes may have loaded the structure while Api was still null.
      MarkNoSnowCells();
      // An owner starts the monitor itself, behind every behaviour's own listeners.
      if (Owner == null)
        StartMonitorTick();
    }
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    StopStructureTick();
    if (Blockentity.Api?.Side == EnumAppSide.Server)
      NoSnowCells.Unmark(Pos);
    if (Blockentity.Api is ICoreClientAPI capi)
      ClearOutline(capi.World, capi.World.Player);
  }

  /// <summary>Chunk unload: stops the check's listeners and clears its client-side build outline.
  /// Its <see cref="NoSnowCells"/> marks stay until the structure is removed.</summary>
  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    StopStructureTick();
    if (Blockentity.Api is ICoreClientAPI capi)
      ClearOutline(capi.World, capi.World.Player);
  }

  /// <inheritdoc/>
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetBool("structureComplete", Complete);
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    bool wasComplete = Complete;
    Complete = tree.GetBool("structureComplete");
    _readWhileStanding |= Blockentity.Api?.Side == EnumAppSide.Server;

    // Auto-hides the build projection once the structure completes.
    if (
      !wasComplete
      && Complete
      && Blockentity.Api is ICoreClientAPI capi
      && HighlightedStructure != null
    ) {
      ClearOutline(capi.World, capi.World.Player);
      HighlightedStructure = null;
    }

    // A chunk load reads the tree before the entity has its api.
    NoteLoss(wasComplete);
    if (!wasComplete && Complete && !LostJustNow() && IsPlayerNear())
      TellComplete();
  }

  private void NoteLoss(bool wasComplete) {
    if (wasComplete && !Complete && Blockentity.Api is ICoreClientAPI capi)
      _lostAtMs = capi.World.ElapsedMilliseconds;
  }

  private bool LostJustNow() =>
    _lostAtMs is { } at
    && Blockentity.Api is ICoreClientAPI capi
    && capi.World.ElapsedMilliseconds - at < CompleteLineQuietMs;

  private bool IsPlayerNear() =>
    (Blockentity.Api as ICoreClientAPI)?.World.Player?.Entity?.Pos is { } at
    && at.SquareDistanceTo(Pos.X + 0.5, Pos.Y + 0.5, Pos.Z + 0.5)
      <= CompleteLineReach * CompleteLineReach;

  /// <summary>Shows the structure's complete line on this client; nothing on the server.</summary>
  internal void TellComplete() {
    if (Blockentity.Api is ICoreClientAPI capi)
      ExNotice.Show(
        capi,
        "complete",
        Owner?.GetCompleteMessage() ?? CompleteMessage(Blockentity.Block)
      );
  }

  private void ClearOutline(IWorldAccessor world, IPlayer player) {
    if (HighlightedStructure == null)
      return;
    HighlightedStructure.ClearHighlights(world, player);
    world.HighlightBlocks(player, RefusedSlotId, [], []);
  }

  /// <summary>Starts both the completion monitor and the production tick.</summary>
  internal void StartStructureTick() {
    StartMonitorTick();
    ProductionProcess.Start(Blockentity);
  }

  internal void StartMonitorTick() {
    if (_completionTickId == 0 && Blockentity.Api.Side == EnumAppSide.Server)
      _completionTickId = Blockentity.RegisterGameTickListener(
        MonitorTick,
        Owner?.CompletionTickMs ?? DefaultCompletionTickMs
      );
  }

  internal void StopStructureTick() {
    ProductionProcess.Stop(Blockentity);
    if (_completionTickId != 0) {
      Blockentity.UnregisterGameTickListener(_completionTickId);
      _completionTickId = 0;
    }
  }

  internal void MonitorTick(float dt) {
    UpdateRotation();
    if (Structure == null)
      return;

    if (_readWhileStanding) {
      _readWhileStanding = false;
      Owner?.OnReadWhileStanding();
      foreach (var process in ProductionProcess.ProcessesOn(Blockentity))
        process.StartIfAutomatic();
    }

    bool nowComplete = IncompleteBlockCount() == 0;
    if (nowComplete == Complete || (!nowComplete && AnyCellUnloaded()))
      return;

    Complete = nowComplete;
    if (nowComplete) {
      Owner?.OnStructureCompleted();
      ProductionProcess.Start(Blockentity);
    } else {
      Owner?.OnStructureLost();
      if (ProductionReadiness.StopsProductionWhenNotReady(Blockentity))
        ProductionProcess.Stop(Blockentity);
    }
    Blockentity.MarkDirty(true);
  }

  internal void SetStructureAngle(int angle, int initAngleOffset = 0) {
    if (Structure != null && CurrentAngle == angle)
      return;

    Structure = Block.Attributes?[
      "multiblockStructure"
    ]?.AsObject<MultiblockStructure>();
    Structure?.InitForUse(angle + initAngleOffset);
    CurrentAngle = angle;
    _initAngle = angle + initAngleOffset;
    _facings = MultiblockFacings.FromAttributes(Block.Attributes);
    _roles = MultiblockCellRoles.FromAttributes(Block.Attributes);
    _connectors = MultiblockConnectors.FromAttributes(Block.Attributes);
    _freeTurns = MultiblockFreeTurns.FromAttributes(Block.Attributes);
    MarkNoSnowCells();

    if (Blockentity.Api is ICoreClientAPI capi && HighlightedStructure != null) {
      ClearOutline(Blockentity.Api.World, capi.World.Player);
      HighlightedStructure = null;
    }
  }

  private void MarkNoSnowCells() {
    if (Blockentity.Api?.Side == EnumAppSide.Server && Pos != null)
      NoSnowCells.Mark(
        Pos,
        Structure == null
          ? _noCells
          :
          [
            .. CellsWithRole(CellRoles.NoSnow),
            .. Owner?.NoSnowBeyondLayout() ?? [],
          ]
      );
  }

  internal void EnsureStructureLoaded() {
    if (Structure == null)
      UpdateRotation();
  }

  private void UpdateRotation() {
    if (Owner is { } owner)
      owner.UpdateStructureRotation();
    else if (Blockentity.Block is { } block)
      SetStructureAngle(SideAngle(block));
  }

  /// <summary>The angle of <paramref name="block"/>'s <c>side</c> variant, else its
  /// <c>orientation</c>; 0 with neither.</summary>
  internal static int SideAngle(Block block) =>
    ExOrientation.AngleFromSide(
      block.Variant?["side"] ?? block.Variant?["orientation"]
    );

  internal static string IncompleteMessage(Block block, int missingCount) =>
    Lang.GetWithFallback(
      DomainKey(block, "incomplete"),
      FallbackKey("incomplete"),
      missingCount
    );

  internal static string CompleteMessage(Block block) =>
    Lang.GetWithFallback(DomainKey(block, "complete"), FallbackKey("complete"));

  // The domain's own override key for the given suffix.
  private static string DomainKey(Block block, string suffix) =>
    $"{block.Code.Domain}:multiblock-{block.Code.Path}-{suffix}";

  // The exlib default key for the given suffix.
  private static string FallbackKey(string suffix) =>
    $"exlib:multiblock-{suffix}";

  private HashSet<(int X, int Y, int Z)>? _ownedOffsets;

  // A cell in an unloaded chunk reads as air, so the check cannot tell it from a missing block.
  internal bool AnyCellUnloaded() =>
    Structure?.TransformedOffsets.Any(o =>
      Blockentity.Api.World.BlockAccessor.GetChunkAtBlockPos(
        Pos.AddCopy(o.X, o.Y, o.Z)
      ) == null
    ) == true;

  internal bool OwnsCell(BlockPos worldCell) {
    EnsureStructureLoaded();
    if (Structure?.TransformedOffsets is not { } offsets)
      return false;
    HashSet<(int X, int Y, int Z)> owned = _ownedOffsets ??= [
      .. offsets.Select(o => (o.X, o.Y, o.Z)),
    ];
    return owned.Contains(
        (worldCell.X - Pos.X, worldCell.Y - Pos.Y, worldCell.Z - Pos.Z)
      ) || (Owner?.OwnsBeyondLayout(worldCell) ?? false);
  }

  private static readonly BlockPos[] _noCells = [];

  private Dictionary<AssetLocation, BlockPos[]>? _cellsAccepting;

  internal IReadOnlyList<BlockPos> CellsAccepting(AssetLocation blockCode) {
    EnsureStructureLoaded();
    if (Structure?.TransformedOffsets is not { } offsets)
      return _noCells;

    _cellsAccepting ??= [];
    if (_cellsAccepting.TryGetValue(blockCode, out BlockPos[]? cached))
      return cached;

    var cells = new List<BlockPos>();
    foreach (BlockOffsetAndNumber offset in offsets)
      if (
        WantedCodeAt(offset) is AssetLocation wanted
        && WildcardUtil.Match(wanted, blockCode)
      )
        cells.Add(Pos.AddCopy(offset.X, offset.Y, offset.Z));

    BlockPos[] result = [.. cells];
    _cellsAccepting[blockCode] = result;
    return result;
  }

  private Dictionary<CellRole, BlockPos[]>? _cellsWithRole;

  internal IReadOnlyList<BlockPos> CellsWithRole(CellRole role) {
    EnsureStructureLoaded();
    if (Structure?.TransformedOffsets is not { } transformed)
      return _noCells;
    List<BlockOffsetAndNumber> authored = Structure.Offsets;

    _cellsWithRole ??= [];
    if (_cellsWithRole.TryGetValue(role, out BlockPos[]? cached))
      return cached;

    IReadOnlySet<(int X, int Y, int Z)> wanted = _roles.CellsOf(role);
    var cells = new List<BlockPos>();
    // Bounded on both lists: a hand-edited structure may have them mismatched in length.
    for (int i = 0; i < authored.Count && i < transformed.Count; i++)
      if (wanted.Contains((authored[i].X, authored[i].Y, authored[i].Z)))
        cells.Add(
          Pos.AddCopy(transformed[i].X, transformed[i].Y, transformed[i].Z)
        );

    BlockPos[] result = [.. cells];
    _cellsWithRole[role] = result;
    return result;
  }

  internal IReadOnlyList<BlockFacing> ConnectorFacesAt(BlockPos worldCell) {
    EnsureStructureLoaded();
    if (_connectors.IsEmpty || Structure?.TransformedOffsets is not { } turned)
      return _noFaces;

    List<BlockOffsetAndNumber> authored = Structure.Offsets;
    for (int i = 0; i < turned.Count && i < authored.Count; i++) {
      if (
        Pos.X + turned[i].X != worldCell.X
        || Pos.InternalY + turned[i].Y != worldCell.Y
        || Pos.Z + turned[i].Z != worldCell.Z
      )
        continue;

      return
      [
        .. _connectors
          .OutwardFacesAt((authored[i].X, authored[i].Y, authored[i].Z))
          .Select(ExOrientation.FacingFromSide)
          .Where(f => f != null)
          .Select(f => ExOrientation.RotateFacing(f!, _initAngle)),
      ];
    }
    return _noFaces;
  }

  private static readonly BlockFacing[] _noFaces = [];

  internal IReadOnlySet<(int X, int Y, int Z)> LocalCellsWithRole(CellRole role) {
    EnsureStructureLoaded();
    return _roles.CellsOf(role);
  }

  internal void Interact(IPlayer byPlayer) {
    UpdateRotation();
    if (Structure == null)
      return;

    BlockEntityMultiblockStructure.MissingTally tally = TallyMissing(
      out int incomplete
    );
    // The reported count is the list the player reads; fillers and air-satisfied cells are in `incomplete` only.
    int missingCount = tally.Count;
    bool wasComplete = Complete;
    Complete = incomplete == 0;
    NoteLoss(wasComplete);

    if (Blockentity.Api.Side == EnumAppSide.Server) {
      if (Complete && !wasComplete) {
        Owner?.OnStructureCompleted();
        StartStructureTick();
        Blockentity.MarkDirty(true);
      } else if (!Complete && wasComplete) {
        Owner?.OnStructureLost();
        if (ProductionReadiness.StopsProductionWhenNotReady(Blockentity))
          ProductionProcess.Stop(Blockentity);
        Blockentity.MarkDirty(true);
      }
    }

    if (Blockentity.Api is ICoreClientAPI clientApi) {
      if (incomplete > 0) {
        ShowMissingBlocksReport(clientApi, tally);
        HighlightedStructure = Structure;
        clientApi.TriggerIngameError(
          Blockentity,
          "incomplete",
          Owner?.GetIncompleteMessage(missingCount)
            ?? IncompleteMessage(Blockentity.Block, missingCount)
        );
        HighlightIncompleteSafe(byPlayer);
      } else {
        TellComplete();
        ClearOutline(Blockentity.Api.World, byPlayer);
        HighlightedStructure = null;
      }
    }
  }

  internal BlockEntityMultiblockStructure.MissingTally TallyMissing(
    out int incomplete
  ) {
    var tally = new BlockEntityMultiblockStructure.MissingTally();
    incomplete = IncompleteBlockCount(cell => {
      if (cell.Reason != null) {
        tally.Reasoned.Add(cell);
        return;
      }
      if (cell.Unfinished) {
        tally.Unfinished.Add(cell);
        return;
      }
      if (cell.OutwardFace != null) {
        tally.Misfacing.Add(cell);
        return;
      }
      if (cell.TurnedTo != null) {
        tally.Turned.Add(cell);
        return;
      }
      // Air-satisfied or filler slots are not player-gathered.
      if (IsAutoFilled(cell))
        return;
      if (WildcardUtil.Match(cell.Wanted, AirCode)) {
        tally.InTheWay.Add(cell);
        return;
      }
      tally.ByCode.TryGetValue(cell.Wanted, out int count);
      tally.ByCode[cell.Wanted] = count + 1;
    });
    return tally;
  }

  internal int IncompleteBlockCount(
    Action<BlockEntityMultiblockStructure.MissingCell>? onMissing = null
  ) {
    EnsureStructureLoaded();
    if (Structure?.TransformedOffsets is not { } transformed)
      return 0;

    List<BlockOffsetAndNumber> authored = Structure.Offsets;
    int missing = 0;
    Dictionary<int, BlockPos> turnedAt = FreeTurnsHeld(
      authored,
      out HashSet<int> grouped
    );

    // Indexed: the connector demand is authored in the north frame at the same index InitForUse rotated it from.
    for (int i = 0; i < transformed.Count; i++) {
      BlockOffsetAndNumber offset = transformed[i];
      if (WantedCodeAt(offset) is not AssetLocation wanted)
        continue;

      if (grouped.Contains(i)) {
        if (
          turnedAt.TryGetValue(i, out BlockPos? held)
          && (
            UnfinishedPart(held) != null
            || Owner?.UnfinishedReason(held) != null
          )
        ) {
          missing++;
          onMissing?.Invoke(
            new BlockEntityMultiblockStructure.MissingCell(
              Blockentity.Api.World.BlockAccessor.GetBlockRaw(
                held.X,
                held.Y,
                held.Z
              ),
              wanted,
              held,
              null
            ) {
              Unfinished = true,
            }
          );
        }
        continue;
      }

      var at = new BlockPos(
        Pos.X + offset.X,
        Pos.InternalY + offset.Y,
        Pos.Z + offset.Z,
        Pos.dimension
      );
      Block actual = Blockentity.Api.World.BlockAccessor.GetBlockRaw(
        at.X,
        at.Y,
        at.Z
      );

      if (!WildcardUtil.Match(wanted, actual.Code)) {
        missing++;
        bool step = Owner?.UnfinishedReason(at) != null;
        onMissing?.Invoke(
          new BlockEntityMultiblockStructure.MissingCell(
            actual,
            wanted,
            at,
            null
          ) {
            TurnedTo = step ? null : TurnedSide(authored, i, actual),
            Unfinished = step,
          }
        );
        continue;
      }

      if (
        i < authored.Count
        && UnopenedFace(authored[i], at, actual) is string face
      ) {
        missing++;
        onMissing?.Invoke(
          new BlockEntityMultiblockStructure.MissingCell(
            actual,
            wanted,
            at,
            face
          )
        );
        continue;
      }

      if (UnfinishedPart(at) != null || Owner?.UnfinishedReason(at) != null) {
        missing++;
        onMissing?.Invoke(
          new BlockEntityMultiblockStructure.MissingCell(
            actual,
            wanted,
            at,
            null
          ) {
            Unfinished = true,
          }
        );
      }
    }
    if (Owner != null)
      foreach (var cell in Owner.MissingBeyondLayout()) {
        missing++;
        onMissing?.Invoke(cell);
      }
    return missing;
  }

  /// <summary>The side letter the wanted block of authored cell <paramref name="i"/> must face when
  /// <paramref name="actual"/> is that block at another side, else null.</summary>
  private string? TurnedSide(
    List<BlockOffsetAndNumber> authored,
    int i,
    Block actual
  ) {
    if (
      i >= authored.Count
      || actual.Id == 0
      || _codeByNumber == null
      || !_codeByNumber.TryGetValue(authored[i].W, out AssetLocation? code)
      || !_facings.IsTurned(code, _initAngle, actual.Code)
    )
      return null;
    return _facings.SideOf(code, _initAngle);
  }

  /// <summary>Resolves each free-turn part: the world cell holding it at one of its four turns, keyed by the
  /// index of its authored cell, and every index of the four cells it may stand on.</summary>
  /// <param name="grouped">Indices the check skips: a part found at a turn clears all four of its cells, and
  /// one not found clears none, so its authored cell reads missing.</param>
  private Dictionary<int, BlockPos> FreeTurnsHeld(
    List<BlockOffsetAndNumber> authored,
    out HashSet<int> grouped
  ) {
    var held = new Dictionary<int, BlockPos>();
    grouped = [];
    if (_freeTurns.IsEmpty)
      return held;

    _codeByNumber ??= BuildCodeByNumber(Structure!);
    Dictionary<(int, int, int), int>? indexOf = _indexOfAuthored;
    if (indexOf == null) {
      indexOf = _indexOfAuthored = [];
      for (int i = 0; i < authored.Count; i++)
        indexOf[(authored[i].X, authored[i].Y, authored[i].Z)] = i;
    }

    foreach (MultiblockFreeTurns.Turn turn in _freeTurns.Turns) {
      (int x, int y, int z) = turn.Cell;
      if (
        !indexOf.TryGetValue(turn.Cell, out int principal)
        || !_codeByNumber.TryGetValue(authored[principal].W, out var code)
      )
        continue;

      var group = new List<int>(4);
      for (int quarter = 0; quarter < 4; quarter++) {
        Vec3i around = ExOrientation.RotateOffset(
          x - turn.About.X,
          0,
          z - turn.About.Z,
          quarter * 90
        );
        (int, int, int) cell = (
          turn.About.X + around.X,
          y,
          turn.About.Z + around.Z
        );
        if (indexOf.TryGetValue(cell, out int index))
          group.Add(index);

        Vec3i placed = ExOrientation.RotateOffset(
          cell.Item1,
          y,
          cell.Item3,
          _initAngle
        );
        var at = new BlockPos(
          Pos.X + placed.X,
          Pos.InternalY + placed.Y,
          Pos.Z + placed.Z,
          Pos.dimension
        );
        AssetLocation turned = _facings.Rotate(code, _initAngle + quarter * 90);
        if (
          !held.ContainsKey(principal)
          && WildcardUtil.Match(
            turned,
            Blockentity
              .Api.World.BlockAccessor.GetBlockRaw(at.X, at.Y, at.Z)
              .Code
          )
        )
          held[principal] = at;
      }

      if (held.ContainsKey(principal))
        grouped.UnionWith(group);
    }
    return held;
  }

  /// <summary>The construction behaviour at <paramref name="at"/> when it has stages left to build, else null.</summary>
  private ExRightClickConstructable? UnfinishedPart(BlockPos at) =>
    Blockentity
      .Api.World.BlockAccessor.GetBlockEntity(at)
      ?.GetBehavior<ExRightClickConstructable>()
      is { IsComplete: false } part
      ? part
      : null;

  /// <summary>The first outward face a connector cell demands that its occupant does not answer, or null.</summary>
  private string? UnopenedFace(
    BlockOffsetAndNumber authored,
    BlockPos at,
    Block actual
  ) {
    if (_connectors.IsEmpty)
      return null;

    foreach (
      string letter in _connectors.OutwardFacesAt(
        (authored.X, authored.Y, authored.Z)
      )
    ) {
      if (ExOrientation.FacingFromSide(letter) is not BlockFacing authoredFace)
        continue;

      BlockFacing face = ExOrientation.RotateFacing(authoredFace, _initAngle);
      if (
        actual is INetworkMember member
        && member.HasConnectorAt(Blockentity.Api.World.BlockAccessor, at, face)
      )
        continue;

      return ExOrientation.TokenOf(face, asLetter: true);
    }
    return null;
  }

  /// <summary>The rotation-resolved code a transformed offset requires, or null.</summary>
  private AssetLocation? WantedCodeAt(BlockOffsetAndNumber offset) {
    if (Structure == null)
      return null;

    if (_wantedByNumber.TryGetValue(offset.W, out AssetLocation? turned))
      return turned;
    _codeByNumber ??= BuildCodeByNumber(Structure);
    return _codeByNumber.TryGetValue(offset.W, out AssetLocation? wanted)
      ? _wantedByNumber[offset.W] = _facings.Rotate(wanted, _initAngle)
      : null;
  }

  // Rotated to _initAngle; shared by every cell of one block number.
  private readonly Dictionary<int, AssetLocation> _wantedByNumber = [];
  private Dictionary<(int, int, int), int>? _indexOfAuthored;

  private Dictionary<int, AssetLocation>? _codeByNumber;

  private static Dictionary<int, AssetLocation> BuildCodeByNumber(
    MultiblockStructure structure
  ) {
    var map = new Dictionary<int, AssetLocation>();
    foreach (var kv in structure.BlockNumbers)
      map[kv.Value] = kv.Key;
    return map;
  }

  /// <summary>Tints every cell <see cref="IncompleteOutline"/> names for <paramref name="player"/>.</summary>
  private void HighlightIncompleteSafe(IPlayer player) =>
    HighlightOutline(Blockentity.Api.World, player, IncompleteOutline());

  /// <summary>Draws <paramref name="outline"/> for <paramref name="player"/> into
  /// <see cref="MultiblockStructure.HighlightSlotId"/>, its wrong cells into a slot of their own
  /// (<see cref="RefusedSlotId"/>), a part's principal cell at the stronger alpha; an
  /// empty outline clears both slots, and either resets <see cref="BlockBehaviorMultiblockStructure.ShownPart"/>.
  /// Client side only.</summary>
  /// <param name="outline">World positions, ARGB tints and whether the cell is a part's principal.</param>
  internal static void HighlightOutline(
    IWorldAccessor world,
    IPlayer player,
    List<(BlockPos At, int Color, bool Principal)> outline
  ) {
    BlockBehaviorMultiblockStructure.ShownPart = null;
    ILookup<bool, (BlockPos At, int Color, bool Principal)> refused =
      outline.ToLookup(c => IsRefused(c.Color));
    Highlight(world, player, RefusedSlotId, refused[true]);
    Highlight(
      world,
      player,
      MultiblockStructure.HighlightSlotId,
      refused[false]
    );
  }

  private static void Highlight(
    IWorldAccessor world,
    IPlayer player,
    int slotId,
    IEnumerable<(BlockPos At, int Color, bool Principal)> cells
  ) =>
    world.HighlightBlocks(
      player,
      slotId,
      [.. cells.Select(c => c.At)],
      [
        .. cells.Select(c =>
          c.Principal ? ProjectionColors.Marked(c.Color) : c.Color
        ),
      ]
    );

  private static bool IsRefused(int color) => color == ProjectionColors.Refused;

  /// <summary>The build outline: every cell <see cref="IncompleteBlockCount"/> names with its tint, a missing
  /// megablock part drawn as its whole footprint with the principal cell flagged. A wrong cell inside a footprint
  /// keeps the wrong tint.</summary>
  /// <returns>World positions, ARGB tints and whether the cell is a part's principal; empty when the structure
  /// is complete or not loaded.</returns>
  internal List<(BlockPos At, int Color, bool Principal)> IncompleteOutline() {
    var missing = new List<BlockEntityMultiblockStructure.MissingCell>();
    IncompleteBlockCount(missing.Add);

    var parts = new List<(BlockPos At, int Color, bool Principal)>();
    var singles = new List<(BlockPos At, int Color, bool Principal)>();
    foreach (BlockEntityMultiblockStructure.MissingCell cell in missing) {
      int color = cell.Unfinished ? ProjectionColors.Open : OutlineColor(cell);
      if (PartHostOf(cell) is not { } host) {
        singles.Add((cell.At, color, false));
        continue;
      }
      int angle =
        cell.Unfinished && host is BlockFilledMegastructure standing
          ? standing.StructureAngle
          : _initAngle;
      parts.AddRange(
        StructureFillers.PartOutline(
          Blockentity.Api,
          host,
          cell.At,
          angle,
          color
        )
      );
    }

    var outline = new List<(BlockPos At, int Color, bool Principal)>(parts);
    foreach (var single in singles) {
      int under = outline.FindIndex(p => p.At.Equals(single.At));
      if (under < 0)
        outline.Add(single);
      else if (IsRefused(single.Color))
        outline[under] = (single.At, single.Color, outline[under].Principal);
    }
    return outline;
  }

  /// <summary>The megablock part a missing cell stands for, or null when the cell is no part: the standing block
  /// of an unfinished cell, else the block the layout wants there, when it is a
  /// <see cref="BlockFilledMegastructure"/> with filler cells.</summary>
  private IFillerHost? PartHostOf(
    BlockEntityMultiblockStructure.MissingCell cell
  ) {
    if (cell.OutwardFace != null)
      return null;

    Block? block = cell.Unfinished ? cell.Actual : null;
    if (block == null) {
      Block[] matches = Blockentity.Api.World.SearchBlocks(cell.Wanted);
      if (matches.Length == 0)
        return null;
      block = matches[0];
    }
    return
      block is BlockFilledMegastructure host
      && StructureFillers.Offsets(host.FillerOffsets).Count > 0
      ? host
      : null;
  }

  private int OutlineColor(BlockEntityMultiblockStructure.MissingCell cell) {
    if (cell.Actual.Id != 0)
      return ProjectionColors.Refused;

    Block[] matches = Blockentity.Api.World.SearchBlocks(ShownAs(cell.Wanted));
    if (matches.Length == 0)
      return ProjectionColors.Unknown;

    Block shown = matches[0];
    if (LaidVariant() is { } laid)
      shown =
        matches.FirstOrDefault(m => m.Code.Path.Split('-').Contains(laid))
        ?? shown;

    return
      ForeignAsk.Color(shown, Blockentity.Api as ICoreClientAPI, Pos)
        is { } color
      ? ProjectionColors.Of(color)
      : ProjectionColors.Unknown;
  }

  // The anchor's "multiblockOutlineVariant": "key" names a stored value or a variant, "bare" stands in while
  // neither is set. Its last dash word picks the block an empty cell is tinted as.
  private string? LaidVariant() {
    JsonObject? rule = Blockentity
      .Block
      ?.Attributes
      ?["multiblockOutlineVariant"];
    if (rule?["key"].AsString() is not { } key)
      return null;
    string? laid =
      Blockentity.GetBehavior<ExRightClickConstructable>()?.StoredVariant(key)
      ?? Blockentity.Block!.Variant?[key]
      ?? rule["bare"].AsString();
    return laid?.Split('-')[^1];
  }

  // The anchor's "multiblockOutlineAs" attribute maps a wanted code to the block whose colour an empty cell takes.
  private AssetLocation ShownAs(AssetLocation wanted) =>
    Blockentity.Block?.Attributes?["multiblockOutlineAs"]?[
      wanted.ToString()
    ]?.AsString()
      is { } shown
      ? new AssetLocation(shown)
      : wanted;

  private static readonly AssetLocation AirCode = new("game:air");

  /// <summary>True when a slot is satisfied without the player gathering a block: a filler cell, or an air cell
  /// that holds air. A solid block in an air cell is not, nor a cell that takes a filler or another block, written
  /// as an <c>@</c> alternation.</summary>
  internal static bool IsAutoFilled(
    BlockEntityMultiblockStructure.MissingCell cell
  ) =>
    (
      !cell.Wanted.Path.StartsWith('@')
      && WildcardUtil.Match(cell.Wanted, StructureFillers.FillerCode)
    ) || (WildcardUtil.Match(cell.Wanted, AirCode) && cell.Actual.Id == 0);

  /// <summary>Shows the player a chat breakdown of every block still missing and how many of each.</summary>
  private void ShowMissingBlocksReport(
    ICoreClientAPI clientApi,
    BlockEntityMultiblockStructure.MissingTally tally
  ) {
    Dictionary<AssetLocation, int> missingByCode = tally.ByCode;
    IReadOnlyList<BlockEntityMultiblockStructure.MissingCell> misfacing =
      tally.Misfacing;
    IReadOnlyList<BlockEntityMultiblockStructure.MissingCell> unfinished =
      tally.Unfinished;
    if (tally.Count == 0)
      return;

    // Strings come from exlib's own domain via the generated ExlibLang accessors.
    var sb = new StringBuilder();
    sb.Append(
      Lang.Get(
        missingByCode.Count > 0
        || unfinished.Count > 0
        || tally.Reasoned.Count > 0
          ? ExlibLang.StructureMissingHeader
        : tally.InTheWay.Count > 0 ? ExlibLang.StructureInthewayHeader
        : tally.Turned.Count > 0 ? ExlibLang.StructureTurnedHeader
        : ExlibLang.StructureMisfacingHeader
      )
    );

    // Codes that read alike are one line.
    foreach (
      (string name, int count) in missingByCode
        .GroupBy(e => ResolveBlockName(e.Key), e => e.Value)
        .Select(g => (g.Key, g.Sum()))
        .OrderByDescending(e => e.Item2)
        .ThenBy(e => e.Key)
    ) {
      sb.Append('\n');
      sb.Append(Lang.Get(ExlibLang.StructureMissingLine, count, name));
    }

    var reasons = new HashSet<string>();
    foreach (BlockEntityMultiblockStructure.MissingCell cell in tally.Reasoned)
      if (reasons.Add(cell.Reason!)) {
        sb.Append('\n');
        sb.Append(cell.Reason);
      }

    // One line per unfinished part, naming its stage; each of the block entity's reasons once.
    foreach (BlockEntityMultiblockStructure.MissingCell cell in unfinished) {
      if (UnfinishedPart(cell.At) is { } part) {
        sb.Append('\n');
        sb.Append(
          Lang.Get(
            ExlibLang.StructureMissingStage,
            ForeignAsk.NameOf(cell.Actual),
            part.CurrentCompletedStage,
            part.StageCount
          )
        );
      } else if (
          Owner?.UnfinishedReason(cell.At) is { } reason
          && reasons.Add(reason)
        ) {
        sb.Append('\n');
        sb.Append(reason);
      }
    }

    foreach (
      IGrouping<
        string,
        BlockEntityMultiblockStructure.MissingCell
      > stray in tally
        .InTheWay.GroupBy(StandingName)
        .OrderByDescending(g => g.Count())
        .ThenBy(g => g.Key)
    ) {
      sb.Append('\n');
      sb.Append(
        Lang.Get(ExlibLang.StructureInthewayLine, stray.Count(), stray.Key)
      );
    }

    // One line per name and side.
    foreach (
      string line in misfacing
        .Select(cell =>
          Lang.Get(
            ExlibLang.StructureMisfacingLine,
            ResolveBlockName(cell.Wanted),
            FaceName(cell.OutwardFace)
          )
        )
        .Concat(
          tally.Turned.Select(cell =>
            Lang.Get(
              ExlibLang.StructureTurnedLine,
              ResolveBlockName(cell.Wanted),
              FaceName(cell.TurnedTo)
            )
          )
        )
        .Distinct()
    ) {
      sb.Append('\n');
      sb.Append(line);
    }

    clientApi.ShowChatMessage(sb.ToString());
  }

  private string StandingName(
    BlockEntityMultiblockStructure.MissingCell cell
  ) => ForeignAsk.NameAt(Blockentity.Api.World, cell.Actual, cell.At);

  /// <summary>The player-facing name of an outward face letter.</summary>
  private static string FaceName(string? letter) =>
    Lang.Get(
      letter switch {
        "n" => ExlibLang.FacingN,
        "e" => ExlibLang.FacingE,
        "s" => ExlibLang.FacingS,
        "w" => ExlibLang.FacingW,
        "u" => ExlibLang.FacingU,
        _ => ExlibLang.FacingD,
      }
    );

  // A pattern code is named by its legend's lang key in this block's domain when one exists, else by
  // the first block it matches, else "unknown".
  private string ResolveBlockName(AssetLocation wantBlockCode) {
    if (Blockentity.Api.World.GetBlock(wantBlockCode) is { } exact)
      return ForeignAsk.NameOf(exact);
    string key = LegendLangKey(Block.Code.Domain, wantBlockCode);
    if (Lang.HasTranslation(key))
      return Lang.Get(key);
    return LegendBlock(Blockentity.Api.World, wantBlockCode) is { } block
      ? ForeignAsk.NameOf(block)
      : Lang.GetWithFallback(key, "unknown");
  }

  /// <summary>The block a legend code is named after: the block of that exact code, else the first
  /// registered block other than air that a regex code's earliest matching alternative, or a glob
  /// code, matches, under the code's domain (<c>*</c> is any); null when none does. A filler
  /// names the code only when nothing else matches.</summary>
  internal static Block? LegendBlock(IWorldAccessor world, AssetLocation wanted) {
    if (world.GetBlock(wanted) is { } exact)
      return exact;

    IEnumerable<string> paths = wanted.Path.StartsWith('@')
      ? ExWildcards.Alternatives(wanted.Path[1..]).Select(p => "@" + p)
      : [wanted.Path];
    Block? filler = null;
    foreach (string path in paths) {
      var needle = new AssetLocation(wanted.Domain, path);
      foreach (Block block in world.Blocks)
        if (
          block is { Id: > 0, Code: not null, IsMissing: false }
          && WildcardUtil.Match(needle, block.Code)
        ) {
          if (!block.Code.Equals(StructureFillers.FillerCode))
            return block;
          filler ??= block;
        }
    }
    return filler;
  }

  /// <summary>The lang key naming a legend code that matches no block:
  /// <c>{domain}:structure-legend-{code path, each run outside a-z and 0-9 read as -}</c>.</summary>
  internal static string LegendLangKey(string domain, AssetLocation wanted) =>
    $"{domain}:structure-legend-"
    + Regex.Replace(wanted.Path, "[^a-z0-9]+", "-").Trim('-');

  internal IReadOnlyList<BlockEntityMultiblockStructure.LayoutCell> LayoutCells {
    get {
      EnsureStructureLoaded();
      if (Structure?.TransformedOffsets is not { } turned)
        return [];
      List<BlockOffsetAndNumber> authored = Structure.Offsets;
      var cells = new List<BlockEntityMultiblockStructure.LayoutCell>();
      for (int i = 0; i < turned.Count && i < authored.Count; i++)
        if (WantedCodeAt(turned[i]) is AssetLocation wanted)
          cells.Add(
            new BlockEntityMultiblockStructure.LayoutCell(
              (authored[i].X, authored[i].Y, authored[i].Z),
              Pos.AddCopy(turned[i].X, turned[i].Y, turned[i].Z),
              wanted
            )
          );
      return cells;
    }
  }
}
