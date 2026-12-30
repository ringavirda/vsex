using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>Which blocks of the loaded mods may give selection boxes reaching past their cell, and the
/// indexing of those blocks into <see cref="FreeCellReach"/> where no block entity initialises to do it:
/// when one is placed, removed, changed or loads in a chunk. Blocks of the game's own domain are never
/// judged.</summary>
/// <remarks>A structure's principal and fillers, and a block whose entity is an <see cref="IControlBoxSource"/>,
/// are indexed at once, but for one without an entity in a loading chunk. Any other block runs its own mod's code
/// to give its boxes, which may need an entity that has finished initialising, so it is asked by a main thread task
/// queued then.</remarks>
internal static class CellSplitBlocks {
  private const string GameDomain = "game";
  private const float Margin = 1e-4f;

  private static readonly ConditionalWeakTable<Block, object> Judged = new();
  private static readonly ConditionalWeakTable<IWorldAccessor, int[]> Ids =
    new();

  // The positions one queued task of each side will ask.
  private static readonly ConditionalWeakTable<
    ICoreAPI,
    HashSet<BlockPos>
  > Waiting = new();
  private static readonly object Yes = new();
  private static readonly object No = new();

  /// <summary>Whether <paramref name="block"/> is of a mod's domain and either has a static selection box
  /// over a cell it does not stand in or overrides <c>GetSelectionBoxes</c>. Decided once per block.</summary>
  internal static bool Gives(Block block) {
    if (block.Id == 0 || block.Code == null || block.Code.Domain == GameDomain)
      return false;
    if (Judged.TryGetValue(block, out object? known))
      return known == Yes;
    bool gives =
      Overhangs(block.SelectionBoxes)
      || OverridesBoxes(block)
      || block is IFillerHost;
    Judged.AddOrUpdate(block, gives ? Yes : No);
    return gives;
  }

  internal static bool Overhangs(Cuboidf[]? boxes) {
    foreach (Cuboidf box in boxes ?? [])
      foreach (Vec3i cell in Covered(box))
        if (cell.X != 0 || cell.Y != 0 || cell.Z != 0)
          return true;
    return false;
  }

  /// <summary>The cells <paramref name="box"/>, in blocks from its own cell's min corner, covers beyond a margin of
  /// 1e-4 block at each face, so a box that meets a face to within float error stays in its cell.</summary>
  /// <returns>Offsets from the box's own cell; empty for a box thinner than the margin, and for one
  /// <see cref="ControlBoxes.CellsOf"/> finds too large.</returns>
  internal static IEnumerable<Vec3i> Covered(Cuboidf box) =>
    ControlBoxes.CellsOf(
      new Cuboidf(
        box.X1 + Margin,
        box.Y1 + Margin,
        box.Z1 + Margin,
        box.X2 - Margin,
        box.Y2 - Margin,
        box.Z2 - Margin
      )
    );

  // The parameters are not read: an overload may take a type of an absent assembly.
  private static bool OverridesBoxes(Block block) =>
    block
      .GetType()
      .GetMethods(BindingFlags.Public | BindingFlags.Instance)
      .Any(m =>
        m.Name == nameof(Block.GetSelectionBoxes)
        && m.DeclaringType != typeof(Block)
        && m.GetBaseDefinition().DeclaringType == typeof(Block)
      );

  /// <summary>Indexes the block at <paramref name="pos"/> again, its filler cells included, after a structure
  /// placed them: <see cref="FreeCellReach.Refresh"/> for a block that <see cref="Gives"/> boxes, else
  /// <see cref="FreeCellReach.Track"/>.</summary>
  internal static void Restand(IBlockAccessor accessor, BlockPos pos) {
    if (Gives(accessor.GetBlock(pos)))
      FreeCellReach.Refresh(accessor, pos);
    else
      FreeCellReach.Track(accessor, pos);
  }

  /// <summary>Indexes <paramref name="pos"/> when the block there <see cref="Gives"/> boxes, and drops its index
  /// when the cell is empty.</summary>
  internal static void Track(ICoreAPI api, BlockPos pos) {
    IBlockAccessor accessor = api.World.BlockAccessor;
    Block block = accessor.GetBlock(pos);
    if (Gives(block))
      Index(api, pos, block, accessor.GetBlockEntity(pos));
    else if (block.Id == 0)
      FreeCellReach.Forget(pos);
  }

  /// <summary>Indexes <paramref name="block"/> at <paramref name="pos"/>: at once, or by a queued task for a
  /// block that runs its own mod's code. A position waiting already is not queued twice.</summary>
  /// <param name="api">The side the block stands on.</param>
  /// <param name="pos">The block's position, dimension included; copied when it waits.</param>
  /// <param name="block">The block standing there.</param>
  /// <param name="entity">Its block entity, or null.</param>
  internal static void Index(
    ICoreAPI api,
    BlockPos pos,
    Block block,
    BlockEntity? entity
  ) {
    if (
      !Gives(block)
      || block is IFillerHost or BlockStructureFiller
      || ControlBoxes.HasExtras(entity)
    ) {
      FreeCellReach.Track(api.World.BlockAccessor, pos);
      return;
    }
    Wait(api, pos);
  }

  private static void Wait(ICoreAPI api, BlockPos pos) {
    HashSet<BlockPos> waiting = Waiting.GetOrCreateValue(api);
    lock (waiting) {
      bool queued = waiting.Count > 0;
      waiting.Add(pos.Copy());
      if (queued)
        return;
    }
    api.Event.EnqueueMainThreadTask(
      () => AskWaiting(api, waiting),
      "exlib-cellsplit"
    );
  }

  private static void AskWaiting(ICoreAPI api, HashSet<BlockPos> waiting) {
    BlockPos[] due;
    lock (waiting) {
      due = [.. waiting];
      waiting.Clear();
    }
    foreach (BlockPos pos in due)
      FreeCellReach.Track(api.World.BlockAccessor, pos);
  }

  /// <summary>Indexes every block in <paramref name="chunk"/> that <see cref="Gives"/> boxes and has no
  /// block entity, whose initialisation would index it, by a queued task: the server names a chunk before its
  /// block accessor reads it.</summary>
  /// <param name="world">Reads the registry and the blocks.</param>
  /// <param name="chunkX">The chunk's x index.</param>
  /// <param name="chunkY">The chunk's y index, dimension included.</param>
  /// <param name="chunkZ">The chunk's z index.</param>
  /// <param name="chunk">The loaded chunk.</param>
  /// <returns>How many blocks wait to be indexed.</returns>
  internal static int Scan(
    IWorldAccessor world,
    int chunkX,
    int chunkY,
    int chunkZ,
    IWorldChunk? chunk
  ) {
    int[] ids = IdsOf(world);
    if (ids.Length == 0 || chunk?.Data == null)
      return 0;
    HashSet<int> present = [.. ids.Where(chunk.Data.ContainsBlock)];
    if (present.Count == 0)
      return 0;
    int size = GlobalConstants.ChunkSize;
    int found = 0;
    for (int i = 0; i < size * size * size; i++) {
      if (!present.Contains(chunk.Data[i]))
        continue;
      int y = chunkY * size + i / (size * size);
      var pos = new BlockPos(
        chunkX * size + i % size,
        y % BlockPos.DimensionBoundary,
        chunkZ * size + i / size % size,
        y / BlockPos.DimensionBoundary
      );
      Wait(world.Api, pos);
      found++;
    }
    return found;
  }

  private static int[] IdsOf(IWorldAccessor world) =>
    Ids.GetValue(
      world,
      w =>
        [
          .. w
            .Blocks.Where(b => b != null && b.EntityClass == null && Gives(b))
            .Select(b => b.Id),
        ]
    );
}
