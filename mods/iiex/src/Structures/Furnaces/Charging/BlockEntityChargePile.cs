using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>Block entity behind <see cref="BlockChargePile"/>: a 16-band window onto one
/// <see cref="ChargeColumn"/> of the furnace whose shaft it stands in. Bands, fill height and takes are read live
/// off the owning core's column; it stores only the glow level it last lit at.</summary>
[BlockEntityRegister]
public class BlockEntityChargePile : BlockEntityFurnacePart {
  // Main-thread reads go live to the column; OnTesselation runs off-thread, where walking the world throws.
  // The mesh reads only the snapshot kept for render.

  #region Reading the column

  /// <summary>The column this pile draws and which of its blocks this one is, or <c>(null, -1)</c> for an
  /// orphan.</summary>
  public (ChargeColumn? column, int blockIndex) Window => WindowOn(Core);

  private (ChargeColumn? column, int blockIndex) WindowOn(
    BlockEntityFurnaceCore? core
  ) {
    // Core is null on the client until the anchor scan resolves, or on a pile whose furnace was broken.
    if (core == null)
      return (null, -1);
    ChargeColumn? column = core.ChargeColumnAt(Pos, out int blockIndex);
    return column == null ? (null, -1) : (column, blockIndex);
  }

  /// <summary>Ore-charge units per block, used as the quantum when no core is resolved yet. Must stay above
  /// 0.</summary>
  private static int OreUnitsPerBlock =>
    IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock;

  /// <summary>Whether this pile is a live window onto a furnace's column.</summary>
  public bool BelongsToFurnace => Window.column != null;

  /// <summary>The bands this block draws, raceway end first, run-length encoded: bands
  /// <c>blockIndex*16 .. (blockIndex+1)*16</c> of its column. Empty for an orphan.</summary>
  public IReadOnlyList<ChargeBandRun> Bands {
    get {
      var (column, blockIndex) = Window;
      return column == null
        ? []
        : column.BandsAt(
          blockIndex,
          Core?.ChargeUnitsPerBlock ?? OreUnitsPerBlock
        );
    }
  }

  /// <summary>How far up the block the charge stands, 0..1. The collision and selection boxes follow
  /// it.</summary>
  public float FillHeight => BlockChargePile.HeightOf(Bands);

  /// <summary>Block-light value (0-24) from the hottest band this block draws
  /// (<see cref="ChargeColumn.PeakTemperature"/>). Taken in <see cref="HeatGlow.Light"/>'s steps.</summary>
  public byte GlowLightLevel => GlowLightOn(Core);

  private byte GlowLightOn(BlockEntityFurnaceCore? core) {
    var (column, blockIndex) = WindowOn(core);
    if (column == null)
      return 0;
    int perBlock = Math.Max(1, core?.ChargeUnitsPerBlock ?? OreUnitsPerBlock);
    return HeatGlow.Light(
      column.PeakTemperature(blockIndex * perBlock, perBlock),
      _lastGlow
    );
  }

  #endregion

  #region Digging

  /// <summary>Digs one band out of the column at this block's height and returns it as a plain
  /// stack of whole items, at least one, or null when this block holds nothing, its material resolves to no item or
  /// what was taken is worth none (see <see cref="DigBand"/>). The band is the top one this block draws; what stood
  /// above settles onto the gap. The lowest pile of a calcining kiln's column is drawn instead through
  /// its eye: the bottom band, its heat lost, and null while the eye is shut.</summary>
  public ItemStack? TryDig() => TryDig(out _);

  /// <summary><see cref="TryDig()"/>, with the point the stack is to drop at: the pile's middle, or the
  /// kiln column's eye for a draw.</summary>
  /// <param name="at">World position of the drop; set even when nothing is dug.</param>
  public ItemStack? TryDig(out Vec3d at) {
    at = Pos.ToVec3d().Add(0.5, 0.5, 0.5);
    var (column, blockIndex) = Window;
    if (column == null || blockIndex < 0)
      return null;

    if (Core is BlockEntityCalciningKiln kiln && blockIndex == 0) {
      (int X, int Z) key = kiln.ColumnOfCell(Pos);
      if (!kiln.ColumnOpen(key))
        return null;
      at = kiln.EyeDropAt(key);
      return kiln.DrawBand(key);
    }

    if (Api?.World is not { } world)
      return null;
    ItemStack? stack = DigBand(world, Core, column, blockIndex, out bool taken);
    if (!taken)
      return null;

    OnColumnChanged();
    Core?.MarkDirty(true); // the shaft total moved and the hopper reads it off the core
    // The caller resyncs the charge wall only for a stack it was handed.
    if (stack == null)
      Core?.SyncChargeBlocks();
    return stack;
  }

  /// <summary>Takes the top band the block <paramref name="blockIndex"/> of <paramref name="column"/> draws out
  /// of the column as whole items at the units <paramref name="core"/> counts one in at, at least one; what stood
  /// above settles onto the gap. A material holding less than one item where it was struck is taken whole and comes
  /// out as its metal's bits, one a 5 units; fuel and burden that short come out as nothing. Redraws nothing: the
  /// caller does.</summary>
  /// <param name="world">The world the item resolves in.</param>
  /// <param name="core">The furnace owning the column, or null for the ore quantum at one unit an item.</param>
  /// <param name="column">The column to take from.</param>
  /// <param name="blockIndex">Which block of the column, 0 at the shaft floor.</param>
  /// <param name="taken">Whether units left the column, which they can with a null return.</param>
  /// <returns>The items or bits as a plain stack, or null when the block holds nothing, its material resolves to no
  /// item or what was taken is worth none.</returns>
  public static ItemStack? DigBand(
    IWorldAccessor world,
    BlockEntityFurnaceCore? core,
    ChargeColumn column,
    int blockIndex,
    out bool taken
  ) {
    int perBlock = Math.Max(1, core?.ChargeUnitsPerBlock ?? OreUnitsPerBlock);
    int windowStart = blockIndex * perBlock;
    return TakeItems(
      world,
      core,
      column,
      windowStart,
      Math.Min(column.TotalUnits, windowStart + perBlock),
      Math.Max(1, perBlock / ChargeColumn.BandsPerBlock),
      fromBottom: false,
      out taken
    );
  }

  /// <summary><see cref="DigBand"/> over the units from <paramref name="floor"/> to <paramref name="ceiling"/> of
  /// <paramref name="column"/>: up to <paramref name="band"/> units, from the bottom end or the top, never fewer than
  /// one item's.</summary>
  internal static ItemStack? TakeItems(
    IWorldAccessor world,
    BlockEntityFurnaceCore? core,
    ChargeColumn column,
    int floor,
    int ceiling,
    int band,
    bool fromBottom,
    out bool taken
  ) {
    taken = false;
    if (ceiling <= floor)
      return null;

    IReadOnlyList<ChargeSegment> segments = column.Segments;
    int struckUnit = fromBottom ? floor : ceiling - 1;
    int at = 0;
    int start = 0;
    while (start + segments[at].Units <= struckUnit)
      start += segments[at++].Units;
    ChargeSegment struck = segments[at];
    if (StackOf(world, struck, 1) is not { } one)
      return null;

    // The unit span around the struck segment that `alike` holds over.
    (int From, int To) Stretch(System.Func<ChargeSegment, bool> alike) {
      int from = start;
      for (int i = at - 1; i >= 0 && alike(segments[i]); i--)
        from -= segments[i].Units;
      int to = start + struck.Units;
      for (int i = at + 1; i < segments.Count && alike(segments[i]); i++)
        to += segments[i].Units;
      return (from, to);
    }

    var material = Stretch(s =>
      s.Material == struck.Material && s.Ore == struck.Ore
    );
    var grade = Stretch(s =>
      s.Material == struck.Material
      && s.Ore == struck.Ore
      && s.Mix == struck.Mix
    );
    int per = Math.Max(1, core?.ChargeUnitsOf(one) ?? 1);
    int wanted = Math.Min(
      band,
      fromBottom
        ? Math.Min(grade.To, ceiling) - floor
        : ceiling - Math.Max(grade.From, floor)
    );
    int items = Math.Min(
      Math.Max(1, wanted / per),
      (material.To - material.From) / per
    );

    taken = true;
    if (items == 0) {
      int rest = material.To - material.From;
      column.TakeSpan(material.From, rest);
      return BitsOf(world, struck.Material, rest);
    }

    int units = items * per;
    column.TakeSpan(
      fromBottom
        ? Math.Min(floor, material.To - units)
        : Math.Max(material.From, ceiling - units),
      units
    );
    one.StackSize = items;
    return one;
  }

  /// <summary>What the whole of <paramref name="segments"/>, one column bottom first, is worth: of each material the
  /// whole items its units sum to, then its rest as bits (see <see cref="DigBand"/>).</summary>
  /// <returns>Each stack with the unit offset its material and grade first lies at; a stack may pass its item's
  /// stack size.</returns>
  internal static List<(ItemStack Stack, int Offset)> WholeItems(
    IWorldAccessor world,
    BlockEntityFurnaceCore core,
    IReadOnlyList<ChargeSegment> segments
  ) {
    var grades = new List<(ChargeSegment First, int Offset, int Units)>();
    int offset = 0;
    foreach (ChargeSegment segment in segments) {
      int at = grades.FindIndex(g =>
        g.First.Material == segment.Material
        && g.First.Ore == segment.Ore
        && g.First.Mix == segment.Mix
      );
      if (at < 0)
        grades.Add((segment, offset, segment.Units));
      else
        grades[at] = grades[at] with {
          Units = grades[at].Units + segment.Units,
        };
      offset += segment.Units;
    }

    var whole = new List<(ItemStack, int)>();
    foreach (
      var material in grades.GroupBy(g => (g.First.Material, g.First.Ore))
    ) {
      if (StackOf(world, material.First().First, 1) is not { } one)
        continue;
      int per = Math.Max(1, core.ChargeUnitsOf(one));
      int rest = material.Sum(g => g.Units % per);
      // The grades' rests make up further items, each in the grade with most left over.
      int extra = rest / per;
      foreach (var grade in material.OrderByDescending(g => g.Units % per)) {
        int items = (grade.Units / per) + (extra-- > 0 ? 1 : 0);
        if (items > 0 && StackOf(world, grade.First, items) is { } stack)
          whole.Add((stack, grade.Offset));
      }
      if (BitsOf(world, material.Key.Material, rest % per) is { } bits)
        whole.Add((bits, material.First().Offset));
    }
    return whole;
  }

  /// <summary>Units of metal in one bit.</summary>
  private const int UnitsPerBit = 5;

  // Scrap and cast iron parts are the only charge that is metal; anything else short of an item is gone.
  private static ItemStack? BitsOf(
    IWorldAccessor world,
    string material,
    int units
  ) {
    var code = new AssetLocation(material);
    if (
      units < UnitsPerBit
      || !(
        CastIronParts.UnitsOf(material) > 0
        || MaterialRoleRegistry.IsRole(Roles.Scrap, code)
      )
      || world.GetItem(
        CastIronParts.UnitsOf(material) > 0
          ? new AssetLocation("iiex", "metalbit-castiron")
          : BitCodeOf(code.Path)
      )
        is not { } bit
    )
      return null;
    return new ItemStack(bit, units / UnitsPerBit);
  }

  private static AssetLocation BitCodeOf(string path) {
    string metal =
      path == "pig" || path.EndsWith("-pigiron") ? "pigiron"
      : path.EndsWith("-meteoriciron") ? "meteoriciron"
      : path.EndsWith("-cruciblesteel") ? "cruciblesteel"
      : path.EndsWith("-steel") ? "steel"
      : path.EndsWith("-iron") || path == AnvilFace.KeyCode ? "iron"
      : "castiron";
    string domain = metal is "pigiron" or "castiron" or "cruciblesteel"
      ? "iiex"
      : "game";
    return new AssetLocation(domain, "metalbit-" + metal);
  }

  /// <summary>Asks this pile's furnace to re-materialise its charge wall. Must run after the broken block
  /// is gone.</summary>
  public void ResyncOwner() => Core?.SyncChargeBlocks();

  /// <summary>The stack of <paramref name="items"/> items of <paramref name="segment"/>: its material
  /// resolved to an item before a block, with no heat; burden carries the segment's mix, kiln charge its
  /// fuel and ore. Null when the material resolves to nothing.</summary>
  public static ItemStack? StackOf(
    IWorldAccessor world,
    ChargeSegment segment,
    int items
  ) {
    if (string.IsNullOrEmpty(segment.Material))
      return null;

    var code = new AssetLocation(segment.Material);
    ItemStack? stack =
      world.GetItem(code) is { } item ? new ItemStack(item, items)
      : world.GetBlock(code) is { } block ? new ItemStack(block, items)
      : null;
    if (stack == null)
      return null;

    if (KilnCharge.Is(stack) && segment.Ore.Length > 0)
      KilnCharge.Write(stack, segment.Mix.Fuel, segment.Ore);
    else if (Burden.Is(stack) && segment.Mix.HasContent)
      Burden.Write(stack, segment.Mix);
    return stack;
  }

  #endregion

  #region Render snapshot

  // Delay, in milliseconds, before the client re-reads its column once at load. Not config.
  private const int LoadSettleMs = 500;

  private BlockChargePile.ChargeBandSlab[] _renderSlabs = [];

  /// <summary>How far up the block the last snapshot stands, 0..1: what the boxes answer when the live read throws,
  /// since the box paths run off the main thread while it shrinks or refills the column. 0 before the first
  /// snapshot.</summary>
  public float DrawnHeight => _renderSlabs is [.., var top] ? top.ToY : 0f;

  /// <summary>The stripes the mesh draws: an immutable snapshot of the column as of the last main-thread
  /// report, the only state <see cref="OnTesselation"/> may read.</summary>
  public IReadOnlyList<BlockChargePile.ChargeBandSlab> RenderSlabs =>
    _renderSlabs;

  /// <summary>Re-reads the column and republishes what the mesh may see. Main thread only. Assigned whole:
  /// a tesselation in flight sees one complete snapshot or the other.</summary>
  private void SnapshotBands() => SnapshotBands(Core);

  private void SnapshotBands(BlockEntityFurnaceCore? core) {
    var (column, blockIndex) = WindowOn(core);
    bool banked = core is BlockEntityShaftFurnace { EmbersBanked: true };
    _renderSlabs =
    [
      .. BlockChargePile
        .GlowingSlabsOf(
          column,
          blockIndex,
          Math.Max(1, core?.ChargeUnitsPerBlock ?? OreUnitsPerBlock)
        )
        .Select(slab =>
          banked && BlockEntityFurnaceCore.IsFuelCode(slab.Material)
            ? slab with
            {
              Band = 0,
            }
            : slab
        ),
    ];
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _hold.Resume(this, OnColumnChanged);
    // Only the client draws.
    if (api.Side != EnumAppSide.Client)
      return;
    SnapshotBands();
    // Fires once. See LoadSettleMs.
    RegisterDelayedCallback(_ => RefreshIfChanged(), LoadSettleMs);
  }

  /// <inheritdoc/>
  protected override void ReadFurnace() => RefreshIfChanged();

  /// <summary>Re-snapshots and redraws only when the result changed.</summary>
  private void RefreshIfChanged() {
    BlockChargePile.ChargeBandSlab[] before = _renderSlabs;
    SnapshotBands();
    if (!before.AsSpan().SequenceEqual(_renderSlabs))
      Api?.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  #endregion

  #region Redraw

  /// <summary>Called by the furnace when it has changed this pile's column. Republishes the snapshot the
  /// mesh reads and syncs the block entity without a redraw packet: the client redraws itself in
  /// <see cref="FromTreeAttributes"/>. A no-op when neither the stripes nor the glow level changed. On the
  /// server a falling glow is held by <see cref="GlowHold"/> before it is taken.</summary>
  public void OnColumnChanged() {
    BlockChargePile.ChargeBandSlab[] before = _renderSlabs;
    byte glowBefore = _lastGlow;
    BlockEntityFurnaceCore? core = Core;
    SnapshotBands(core);
    _lastGlow = _hold.Held(
      this,
      GlowLightOn(core),
      glowBefore,
      OnColumnChanged
    );

    if (glowBefore == _lastGlow && before.AsSpan().SequenceEqual(_renderSlabs))
      return;

    if (Api != null)
      GlowRelight.Apply(Api.World.BlockAccessor, glowBefore, _lastGlow, Pos);
    MarkDirty();
    if (Api?.Side == EnumAppSide.Client)
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  private readonly GlowHold _hold = new();

  private bool _glowSaved;

  /// <summary>Glow level the last relight published. Saved and synced with the block entity: the client takes
  /// the server's, held level.</summary>
  private byte _lastGlow;

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _hold.Save(tree, _lastGlow);
  }

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _hold, ref _lastGlow, Pos);
    base.OnBlockRemoved();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte glowBefore = _lastGlow;
    if (_hold.Load(tree, out byte saved)) {
      _lastGlow = saved;
      _glowSaved = true;
    }
    // The packet only tells the client its column moved. Api is null at chunk load; this covers live sync.
    // The client takes the glow and redraws only when the stripes changed.
    if (Api?.Side != EnumAppSide.Client)
      return;
    GlowRelight.Follow(this, glowBefore, _lastGlow, Pos);
    BlockChargePile.ChargeBandSlab[] before = _renderSlabs;
    SnapshotBands();
    if (!before.AsSpan().SequenceEqual(_renderSlabs))
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  #endregion

  #region Render

  /// <summary>Draws the bands as stacked slabs: one tesselation of the shape's per-material element per
  /// run, cut to the run's height. Reads only <see cref="RenderSlabs"/>. Always returns
  /// <c>true</c>.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return true;

    // Read once into a local: the main thread can replace the field mid-draw.
    BlockChargePile.ChargeBandSlab[] slabs = _renderSlabs;
    if (slabs.Length == 0)
      return true;

    foreach (BlockChargePile.ChargeBandSlab slab in slabs) {
      float height = slab.ToY - slab.FromY;
      if (height <= 0f)
        continue;

      // The element name and the heat's key are the whole cache key: the drawn shape is a function of them alone.
      string element = BlockChargePile.ElementOf(slab.Material);
      HeatShape heat = BlockChargePile.HeatOfSlab(slab);
      MeshData? unscaled = ExMeshCache.GetOrCreate(
        capi,
        Block,
        element + "#" + heat.Key,
        () => {
          Shape? shape = ExMeshCache.LoadShape(
            capi,
            ExMeshCache.ShapePathOf(Block)
          );
          if (shape == null)
            return null;
          Shape drawn = heat.Heated(ExShapeElements.Pruned(shape, [element]));
          tesselator.TesselateShape(
            "chargepile",
            drawn,
            out MeshData built,
            HeatTextures.For(capi, Block, drawn, tesselator)
          );
          return built;
        }
      );
      if (unscaled == null)
        continue;

      // Clone before shaping it: the cached mesh is shared by every pile in the world.
      MeshData mesh = unscaled.Clone();
      StripeMesh.Cut(mesh, slab.FromY, slab.ToY);
      mesher.AddMeshData(mesh);
    }
    return true;
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!BelongsToFurnace)
      dsc.AppendLine(Lang.Get("iiex:furnacepart-nofurnace"));
    else
      Core?.AppendShaftChargeInfo(dsc);
  }

  #endregion
}
