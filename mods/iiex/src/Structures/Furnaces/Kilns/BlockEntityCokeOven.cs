using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Kilns;

/// <summary>
/// The beehive coke oven: sealed chambers that bake bituminous coal into vanilla <c>game:coke</c> on a
/// timer, not the heat balance.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCokeOven : BlockEntityRetortFurnace {
  #region Geometry

  /// <summary>The core under the chamber's centre cell; a coke oven has no hearth or bed clear of a fire.</summary>
  protected override Vec3i ShaftCentre => new(0, 0, 0);

  /// <summary>
  /// The chambers, derived as connected groups of <c>FurnaceCellRoles.Chargeable</c> cells, ordered by
  /// lowest cell.
  /// </summary>
  public IReadOnlyList<IReadOnlyList<BlockPos>> Chambers {
    get {
      var remaining = new HashSet<BlockPos>(ChargeableCells);
      var chambers = new List<IReadOnlyList<BlockPos>>();

      while (remaining.Count > 0) {
        BlockPos seed = remaining.First();
        remaining.Remove(seed);
        var group = new List<BlockPos> { seed };

        // Face adjacency only: a diagonal step could bridge two chambers meeting at a corner.
        for (int i = 0; i < group.Count; i++)
          foreach (BlockFacing facing in BlockFacing.ALLFACES) {
            BlockPos next = group[i].AddCopy(facing);
            if (remaining.Remove(next))
              group.Add(next);
          }

        group.Sort(Compare);
        chambers.Add(group);
      }

      chambers.Sort((a, b) => Compare(a[0], b[0]));
      return chambers;
    }
  }

  private static int Compare(BlockPos a, BlockPos b) =>
    a.X != b.X ? a.X.CompareTo(b.X)
    : a.Y != b.Y ? a.Y.CompareTo(b.Y)
    : a.Z.CompareTo(b.Z);

  #endregion

  #region Closures

  /// <summary>The crown lids, in structure-local coordinates; hand-declared like <see cref="ShaftCentre"/>.</summary>
  protected virtual IReadOnlyList<Vec3i> LidCells => [new(0, 4, 0)];

  /// <summary>The drawing doors, at the centre column of layer 1's row 4.</summary>
  protected virtual IReadOnlyList<Vec3i> DoorCells => [new(0, 1, 2)];

  /// <summary>The lid and drawing door nearest <paramref name="chamber"/>.</summary>
  public (BlockEntityChargeDoor? Lid, BlockEntityChargeDoor? Door) ClosuresOf(
    IReadOnlyList<BlockPos> chamber
  ) => (Nearest(chamber, LidCells), Nearest(chamber, DoorCells));

  private BlockEntityChargeDoor? Nearest(
    IReadOnlyList<BlockPos> chamber,
    IReadOnlyList<Vec3i> candidates
  ) {
    BlockPos? best = null;
    int bestDistance = int.MaxValue;
    foreach (Vec3i local in candidates) {
      BlockPos world = GlobalOf(local);
      int distance = chamber.Min(cell =>
        Math.Abs(cell.X - world.X)
        + Math.Abs(cell.Y - world.Y)
        + Math.Abs(cell.Z - world.Z)
      );
      if (distance >= bestDistance)
        continue;
      bestDistance = distance;
      best = world;
    }
    return best == null
      ? null
      : Api?.World.BlockAccessor.GetBlockEntity(best) as BlockEntityChargeDoor;
  }

  /// <summary>Whether <paramref name="chamber"/> is shut on both openings; a missing lid or door reads as open.</summary>
  public bool Sealed(IReadOnlyList<BlockPos> chamber) {
    (BlockEntityChargeDoor? lid, BlockEntityChargeDoor? door) = ClosuresOf(
      chamber
    );
    return lid is { IsVenting: false } && door is { IsVenting: false };
  }

  #endregion

  #region Coking cycle

  /// <summary>Game hours each chamber has baked, by its index in <see cref="Chambers"/>.</summary>
  private float[] _baked = [];

  /// <summary>What the oven makes. Vanilla's own item: the mod adds no coke of its own.</summary>
  private const string CokeCode = "game:coke";

  /// <summary>Game hours <paramref name="chamber"/> has baked, for the readout.</summary>
  public float BakedHours(int chamber) =>
    chamber >= 0 && chamber < _baked.Length ? _baked[chamber] : 0f;

  /// <summary>One tick of the bake, per chamber; each chamber accrues <paramref name="dt"/> game hours and converts on its own clock.
  /// An oven with a wall cell open holds every clock where it stands.</summary>
  protected override void SmeltCycle(object chargeHandle, float dt) {
    if (Api is not { Side: EnumAppSide.Server } api || dt <= 0f)
      return;

    if (!StructureComplete)
      return;

    IReadOnlyList<IReadOnlyList<BlockPos>> chambers = Chambers;
    if (_baked.Length != chambers.Count)
      Array.Resize(ref _baked, chambers.Count);

    for (int i = 0; i < chambers.Count; i++) {
      if (ColumnsOfChamber(chambers[i]).All(column => !HasCokingCoal(column))) {
        _baked[i] = 0f;
        continue;
      }

      // Open chamber holds its clock, never losing it.
      if (!Sealed(chambers[i]))
        continue;

      // An out oven finishes a bake it began; a chamber at no clock never starts one from a spent fire.
      if (WorkingOut && _baked[i] <= 0f)
        continue;

      _baked[i] += dt;
      if (_baked[i] < IiexValues.CokeOvenBakeHours)
        continue;

      _baked[i] = 0f;
      Coke(api, chambers[i]);
    }
  }

  /// <summary>Turns one chamber's coal into coke; columns holding anything else are passed over.</summary>
  private void Coke(ICoreAPI api, IReadOnlyList<BlockPos> chamber) {
    if (api.World.GetItem(new AssetLocation(CokeCode)) == null) {
      api.Logger.Warning(
        "[iiex] Coke oven: \"{0}\" resolves to no item, so a finished bake has nothing to become.",
        CokeCode
      );
      return;
    }

    foreach (ChargeColumn column in ColumnsOfChamber(chamber))
      // Truncated like vanilla's own conversion: a column too thin to yield a whole unit loses that band.
      column.Rewrite(
        ChargeUnitsPerBlock,
        (segment, _) =>
          IsCokingCoal(segment.Material)
            ? segment with {
              Material = CokeCode,
              Units = (int)(segment.Units * IiexValues.CokeOvenYieldFrac),
            }
            : segment
      );

    SyncChargeBlocks();
    MarkDirty(true);
  }

  /// <summary>The columns standing under <paramref name="chamber"/>'s cells, one per cell since the
  /// chamber is one course deep.</summary>
  private IEnumerable<ChargeColumn> ColumnsOfChamber(
    IReadOnlyList<BlockPos> chamber
  ) =>
    chamber
      .Select(cell => {
        Vec3i local = LocalOf(cell);
        return ChargeColumnAt(local.X, local.Z);
      })
      .Where(column => column != null)
      .Select(column => column!);

  /// <summary>Whether any band standing in <paramref name="column"/> is coal this oven bakes.</summary>
  private static bool HasCokingCoal(ChargeColumn column) =>
    column.Segments.Any(segment => IsCokingCoal(segment.Material));

  /// <summary>Whether <paramref name="code"/> names a coal this oven bakes, by the config's fragments.
  /// Null - an empty column - is not coal.</summary>
  private static bool IsCokingCoal(string? code) =>
    code != null
    && IiexValues.CokeOvenCokingCoals.Any(fragment =>
      code.Contains(fragment, StringComparison.OrdinalIgnoreCase)
    );

  #endregion

  #region Charge

  /// <summary>Whether <paramref name="stack"/> is a coal this oven cokes; already-burned coal does not qualify.</summary>
  public override bool IsChargeItem(ItemStack? stack) =>
    IsCokingCoal(stack?.Collectible?.Code?.ToString());

  /// <inheritdoc cref="IsChargeItem"/>
  public override bool IsChargeCode(string? material) => IsCokingCoal(material);

  // The bake writes coke at one unit a piece, as the coal went in.
  protected override bool TakesFuelVolume(string? material) => false;

  /// <summary>
  /// Reads every band toward the total and the fill, coke and charcoal included; a band that is not
  /// coal is left alone and rejects nothing.
  /// </summary>
  protected override int ReadChargeMix(
    object chargeHandle,
    out bool isFull,
    out BurdenMix mix,
    out int rejectedCount
  ) {
    int total = ShaftColumns.Values.Sum(column => column.TotalUnits);
    mix = new BurdenMix(0f, 0f, total);
    isFull = total >= ChargeCapacityUnits;
    rejectedCount = 0;
    return total;
  }

  /// <summary>No-op: an unlit chamber keeps its charge exactly where it was.</summary>
  protected override void BurnOutCharge() { }

  #endregion

  #region Tunables

  /// <summary>True: a chamber part-baked when the fire goes out keeps baking while the chamber stays over <see cref="MeltingPoint"/>.</summary>
  protected override bool WorksWhileOut => true;

  /// <summary>The temperature the chamber must reach before <see cref="SmeltCycle"/> runs; ignition heat, not a process temperature.</summary>
  protected override float MeltingPoint => IiexValues.CokeOvenLightC;

  #endregion

  #region Persistence

  // Calls base.DeclareState first; it declares the core's internalTemp and heat-balance state.
  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Tree(
      "cokeChambers",
      tree => {
        tree.SetInt("cokeChambers", _baked.Length);
        for (int i = 0; i < _baked.Length; i++)
          tree.SetFloat("cokeBakedHours" + i, _baked[i]);
      },
      (tree, _) => {
        _baked = new float[Math.Max(0, tree.GetInt("cokeChambers"))];
        for (int i = 0; i < _baked.Length; i++)
          _baked[i] = tree.GetFloat("cokeBakedHours" + i);
      }
    );
  }

  #endregion

  #region HUD

  protected override void AppendReadyInfo(StringBuilder sb) =>
    sb.AppendLine(Lang.Get(IiexLang.CokeovenReady));

  /// <summary>A line per chamber: contents, bake progress, and whether it stands open.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) {
    base.AppendHeatExtras(sb);
    AppendChamberLines(sb);
  }

  /// <summary>An unfilled oven names its own fill rule; an out oven still baking a part-baked chamber shows that chamber's progress.</summary>
  protected override void AppendNotLitInfo(StringBuilder sb) {
    if (!IsChoked && !_cachedIsFull)
      sb.AppendLine(Lang.Get(IiexLang.CokeovenNeedsfull));
    else
      base.AppendNotLitInfo(sb);
    if (_baked.Any(hours => hours > 0f))
      AppendChamberLines(sb);
  }

  private void AppendChamberLines(StringBuilder sb) {
    IReadOnlyList<IReadOnlyList<BlockPos>> chambers = Chambers;
    for (int i = 0; i < chambers.Count; i++) {
      if (ColumnsOfChamber(chambers[i]).All(column => !HasCokingCoal(column))) {
        sb.AppendLine(Lang.Get(IiexLang.CokeovenChamberIdle));
        continue;
      }
      if (!Sealed(chambers[i])) {
        sb.AppendLine(Lang.Get(IiexLang.CokeovenChamberOpen));
        continue;
      }
      sb.AppendLine(
        Lang.Get(
          IiexLang.CokeovenChamberBaking,
          (int)(
            100f
            * GameMath.Clamp(
              BakedHours(i) / IiexValues.CokeOvenBakeHours,
              0f,
              1f
            )
          )
        )
      );
    }
  }

  #endregion
}
