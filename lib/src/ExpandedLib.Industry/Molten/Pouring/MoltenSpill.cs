using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Molten;

/// <summary>What a spill lands on, and with it the share of the charge broken out of the puddle gives back.</summary>
public enum SpillFloor {
  /// <summary>Air, a liquid, a replaceable block or one with no solid top: a spill over it is lost.</summary>
  None,

  /// <summary>A cast floor, which a block is only by its <c>spillFloor</c> attribute.</summary>
  Cast,

  /// <summary>Sand.</summary>
  Sand,

  /// <summary>Gravel.</summary>
  Gravel,

  /// <summary>Stone or ore.</summary>
  Stone,

  /// <summary>Brick, ceramic or a block of iron: a hard dry floor.</summary>
  Brick,

  /// <summary>Wood, cloth or plant: the spill sets it alight.</summary>
  Burnt,

  /// <summary>Soil and every other solid block.</summary>
  Soil,
}

/// <summary>
/// Where liquid metal and slag that leave their holder land: a puddle, or a heap for slag, on any solid floor, and
/// nowhere over air or water. The puddle and the heap are the loaded world's first <see cref="IMoltenPuddleBlock"/>
/// of each; with none loaded every spill is lost.
/// </summary>
public static class MoltenSpill {
  /// <summary>Most floor cells one spill visits while it spreads; a cell filled by a solid block is not counted.</summary>
  public const int MaxCells = 16;

  /// <summary>Most cells a stream falls through air before it must land.</summary>
  public const int MaxFall = 8;

  private const int ReplaceableBelow = 6000;

  /// <summary>The block attribute that names the <see cref="SpillFloor"/> a block makes, in any case.</summary>
  public const string FloorAttribute = "spillFloor";

  private static readonly AssetLocation FireCode = new("game", "fire");

  // The puddle and the heap of a world, each held once found.
  private static readonly ConditionalWeakTable<
    IWorldAccessor,
    Block?[]
  > Puddles = new();

  /// <summary>The kind of floor <paramref name="block"/> makes under a spill: none for a block with no solid top, else
  /// its <see cref="FloorAttribute"/>, else what its material makes. An attribute that names no kind is not read.</summary>
  public static SpillFloor FloorOf(Block? block) {
    if (block == null || block.Id == 0)
      return SpillFloor.None;
    if (
      block.IsLiquid()
      || block.Replaceable >= ReplaceableBelow
      || !block.SideSolid[BlockFacing.UP.Index]
    )
      return SpillFloor.None;
    if (
      block.Attributes?[FloorAttribute].AsString() is { } named
      && Enum.TryParse(named, ignoreCase: true, out SpillFloor floor)
    )
      return floor;
    return block.BlockMaterial switch {
      EnumBlockMaterial.Sand => SpillFloor.Sand,
      EnumBlockMaterial.Gravel => SpillFloor.Gravel,
      EnumBlockMaterial.Stone or EnumBlockMaterial.Ore => SpillFloor.Stone,
      EnumBlockMaterial.Ceramic
      or EnumBlockMaterial.Brick
      or EnumBlockMaterial.Metal => SpillFloor.Brick,
      EnumBlockMaterial.Wood
      or EnumBlockMaterial.Cloth
      or EnumBlockMaterial.Plant
      or EnumBlockMaterial.Leaves => SpillFloor.Burnt,
      _ => SpillFloor.Soil,
    };
  }

  /// <summary>Whether a spill over <paramref name="block"/> lands rather than being lost.</summary>
  public static bool IsCatchingFloor(Block? block) =>
    FloorOf(block) != SpillFloor.None;

  /// <summary>The share of a charge, 0 to 1, that breaking a puddle or heap on <paramref name="floor"/> gives back; 0 for none.</summary>
  public static float YieldOf(SpillFloor floor) =>
    floor switch {
      SpillFloor.Cast => IndustryValues.MoltenSpillYieldCast,
      SpillFloor.Sand => IndustryValues.MoltenSpillYieldSand,
      SpillFloor.Gravel => IndustryValues.MoltenSpillYieldGravel,
      SpillFloor.Stone or SpillFloor.Brick => IndustryValues.MoltenSpillYield,
      SpillFloor.Burnt => IndustryValues.MoltenSpillYieldBurnt,
      SpillFloor.Soil => IndustryValues.MoltenSpillYieldSoil,
      _ => 0f,
    };

  /// <summary>Whether a stream or spill can enter <paramref name="block"/>: air, or a replaceable block that is not liquid.</summary>
  private static bool IsOpen(Block block) =>
    block.Id == 0
    || (block.Replaceable >= ReplaceableBelow && !block.IsLiquid());

  /// <summary>
  /// The cell a stream that enters <paramref name="from"/> lands in: it falls through open cells, at most
  /// <see cref="MaxFall"/>, to the last one, or stops at a puddle or heap it meets.
  /// </summary>
  /// <returns>Null when <paramref name="from"/> is neither open nor a puddle or heap.</returns>
  public static BlockPos? FallCell(IBlockAccessor blocks, BlockPos from) {
    Block here = blocks.GetBlock(from);
    if (here is not IMoltenPuddleBlock && !IsOpen(here))
      return null;
    BlockPos cell = from.Copy();
    for (int i = 0; i < MaxFall && here is not IMoltenPuddleBlock; i++) {
      BlockPos below = cell.DownCopy();
      here = blocks.GetBlock(below);
      if (here is not IMoltenPuddleBlock && !IsOpen(here))
        break;
      cell = below;
    }
    return cell;
  }

  /// <summary>The cell a stream that enters <paramref name="from"/> lands in by <see cref="FallCell"/>, when the floor
  /// under it catches a spill (<see cref="IsCatchingFloor"/>).</summary>
  /// <returns>Null when <paramref name="from"/> is neither open nor a puddle or heap, or the floor it falls to loses
  /// the metal.</returns>
  public static BlockPos? CatchCell(IBlockAccessor blocks, BlockPos from) =>
    FallCell(blocks, from) is { } cell
    && IsCatchingFloor(blocks.GetBlock(cell.DownCopy()))
      ? cell
      : null;

  /// <summary>Lands <paramref name="units"/> of a stream that fell from <paramref name="source"/> at
  /// <paramref name="cell"/> by <see cref="Land(IWorldAccessor, BlockPos, string, float, int)"/>, the land claims asked
  /// from <paramref name="source"/>, and, when any landed, plays the pour's sound there.</summary>
  /// <param name="lastSoundMs">The caller's clock of the last sound, which throttles the next one.</param>
  /// <returns>The units that landed in puddles.</returns>
  public static int Pour(
    ICoreAPI api,
    BlockPos source,
    BlockPos cell,
    string metalType,
    float temperature,
    int units,
    ref long lastSoundMs
  ) =>
    Pour(api, source, cell, metalType, temperature, units, ref lastSoundMs, "");

  /// <summary><see cref="Pour(ICoreAPI, BlockPos, BlockPos, string, float, int, ref long)"/> of a stream a player
  /// opened.</summary>
  /// <param name="startedByUid">The player a fire is laid to, see <see cref="Ignite(IWorldAccessor, List{BlockPos}, string)"/>.</param>
  /// <returns>The units that landed in puddles.</returns>
  public static int Pour(
    ICoreAPI api,
    BlockPos source,
    BlockPos cell,
    string metalType,
    float temperature,
    int units,
    ref long lastSoundMs,
    string startedByUid
  ) {
    int landed = Land(
      api.World,
      cell,
      metalType,
      temperature,
      units,
      startedByUid,
      source
    );
    if (landed <= 0)
      return 0;
    ExSounds.PlayThrottled(
      api,
      source,
      ExSounds.MoltenMetal,
      ref lastSoundMs,
      ExSounds.ClipLengthMs(ExSounds.MoltenMetal),
      0.5f
    );
    return landed;
  }

  /// <summary>The liquid metal one cell holds when its holder breaks: item code, degrees Celsius and units.</summary>
  public readonly record struct Charge(
    string Metal,
    float Temperature,
    int Units
  );

  /// <summary>
  /// The liquid charges the molten cells at <paramref name="cells"/> hold, the block entity's own and every hosted one, read before their holders break; empty off the
  /// server. A solidified or empty cell, or a position with no molten cell, gives none.
  /// </summary>
  public static List<(BlockPos Pos, Charge Charge)> LiquidAt(
    IWorldAccessor world,
    IEnumerable<BlockPos> cells
  ) {
    var charges = new List<(BlockPos, Charge)>();
    if (world.Side != EnumAppSide.Server)
      return charges;
    foreach (BlockPos pos in cells) {
      BlockEntity? be = world.BlockAccessor.GetBlockEntity(pos);
      IEnumerable<IMoltenCell> held = be.MoltenCells();
      if (be is IMoltenCell own)
        held = held.Prepend(own);
      foreach (
        IMoltenCell cell in held.Where(c =>
          c is { Solidified: false, CellAmount: > 0 }
        )
      ) {
        charges.Add(
          (
            pos.Copy(),
            new Charge(
              cell.CellMetalType,
              cell.CellTemperature,
              cell.CellAmount
            )
          )
        );
        if (cell is BEBehaviorMoltenCell { SlagAmount: > 0 } bath)
          charges.Add(
            (
              pos.Copy(),
              new Charge(
                MetalRegistry.MoltenItemOf("slag").ToString(),
                cell.CellTemperature,
                bath.SlagAmount
              )
            )
          );
      }
    }
    return charges;
  }

  /// <summary>Lands each of <paramref name="spills"/> at its own cell by <see cref="Land(IWorldAccessor, BlockPos, string, float, int)"/>.</summary>
  /// <returns>The units that landed in puddles.</returns>
  public static int Land(
    IWorldAccessor world,
    IEnumerable<(BlockPos Pos, Charge Charge)> spills
  ) => Land(world, spills, "");

  /// <summary>Lands each of <paramref name="spills"/> at its own cell by <see cref="Land(IWorldAccessor, BlockPos, string, float, int, string)"/>.</summary>
  /// <param name="startedByUid">The player a fire is laid to, see <see cref="Ignite(IWorldAccessor, List{BlockPos}, string)"/>.</param>
  /// <returns>The units that landed in puddles.</returns>
  public static int Land(
    IWorldAccessor world,
    IEnumerable<(BlockPos Pos, Charge Charge)> spills,
    string startedByUid
  ) =>
    spills.Sum(s =>
      Land(
        world,
        s.Pos,
        s.Charge.Metal,
        s.Charge.Temperature,
        s.Charge.Units,
        startedByUid
      )
    );

  /// <summary>The cell a player's feet stand in, one up when the position rounds into the floor itself.</summary>
  public static BlockPos FeetCell(IWorldAccessor world, EntityPos pos) {
    BlockPos cell = pos.AsBlockPos;
    if (IsCatchingFloor(world.BlockAccessor.GetBlock(cell)))
      cell.Y++;
    return cell;
  }

  /// <summary>Puddles <paramref name="units"/> of liquid metal at <paramref name="at"/> over a floor: that cell to capacity, the
  /// rest over at most <see cref="MaxCells"/> nearby floor cells, slag as the <see cref="IMoltenPuddleBlock"/> that
  /// takes it. A cell not air or holding another metal takes none, what has no room is lost, a burning floor is lit.
  /// A cell in a land claim foreign to the spill point (<see cref="LandClaims.AnyForeign"/>) takes and burns nothing.</summary>
  /// <param name="world">The world; nothing happens off the server.</param>
  /// <param name="at">The spill point: the cell above the floor.</param>
  /// <param name="metalType">Item code of the molten metal.</param>
  /// <param name="temperature">Metal temperature in degrees Celsius.</param>
  /// <param name="units">Metal units spilled.</param>
  /// <returns>The units that landed in puddles.</returns>
  public static int Land(
    IWorldAccessor world,
    BlockPos at,
    string metalType,
    float temperature,
    int units
  ) => Land(world, at, metalType, temperature, units, "");

  /// <summary><see cref="Land(IWorldAccessor, BlockPos, string, float, int)"/> of metal a player let go.</summary>
  /// <param name="startedByUid">The player a fire is laid to, see <see cref="Ignite(IWorldAccessor, List{BlockPos}, string)"/>.</param>
  /// <returns>The units that landed in puddles.</returns>
  public static int Land(
    IWorldAccessor world,
    BlockPos at,
    string metalType,
    float temperature,
    int units,
    string startedByUid
  ) => Land(world, at, metalType, temperature, units, startedByUid, at);

  // The claims are asked from source, where the metal left its holder.
  private static int Land(
    IWorldAccessor world,
    BlockPos at,
    string metalType,
    float temperature,
    int units,
    string startedByUid,
    BlockPos source
  ) {
    if (
      world.Side != EnumAppSide.Server
      || units <= 0
      || metalType.Length == 0
      || PuddleOf(
        world,
        metalType == MetalRegistry.MoltenItemOf("slag").ToString()
          || MoltenMetal.IsSeparateSlag(metalType)
      )
        is not { } puddle
    )
      return 0;

    IBlockAccessor blocks = world.BlockAccessor;
    int left = units;
    int visited = 0;
    var filled = new List<BlockPos>();
    var burning = new List<BlockPos>();
    var seen = new HashSet<BlockPos> { at.Copy() };
    var queue = new Queue<BlockPos>();
    queue.Enqueue(at.Copy());

    while (queue.Count > 0 && left > 0 && visited < MaxCells) {
      BlockPos pos = queue.Dequeue();
      SpillFloor floor = FloorOf(blocks.GetBlock(pos.DownCopy()));
      if (floor == SpillFloor.None)
        continue;
      if (LandClaims.AnyForeign(world, source, [pos]))
        continue;
      Block here = blocks.GetBlock(pos);
      if (here is not IMoltenPuddleBlock && !IsOpen(here))
        continue;
      visited++;

      bool placed = here.Id != puddle.Id;
      if (placed) {
        if (!IsOpen(here)) {
          Spread(pos, seen, queue);
          continue;
        }
        blocks.SetBlock(puddle.Id, pos);
      }
      int taken = 0;
      if (blocks.GetBlockEntity(pos) is IMoltenPuddle be) {
        if (placed)
          be.Yield = YieldOf(floor);
        if (be.Cell is { } cell)
          taken = cell.PushMetalRaw(left, metalType, temperature, world);
      }
      left -= taken;
      filled.Add(pos.Copy());
      if (floor == SpillFloor.Burnt && (placed || taken > 0))
        burning.Add(pos.Copy());

      Spread(pos, seen, queue);
    }
    foreach (BlockPos pos in filled) {
      RefreshMask(blocks, pos, puddle);
      foreach (BlockFacing face in BlockFacing.HORIZONTALS)
        RefreshMask(blocks, pos.AddCopy(face), puddle);
    }
    Ignite(world, burning, startedByUid);
    return units - left;
  }

  private static Block? PuddleOf(IWorldAccessor world, bool slag) =>
    Puddles.GetValue(world, _ => new Block?[2])[slag ? 1 : 0] ??=
      world.Blocks.FirstOrDefault(b =>
        b is IMoltenPuddleBlock puddle && puddle.TakesSlag == slag
      );

  private static void Spread(
    BlockPos pos,
    HashSet<BlockPos> seen,
    Queue<BlockPos> queue
  ) {
    foreach (BlockFacing face in BlockFacing.HORIZONTALS) {
      BlockPos next = pos.AddCopy(face);
      if (seen.Add(next))
        queue.Enqueue(next);
    }
  }

  /// <summary>Sets one fire in the first air cell beside one of <paramref name="floorCells"/> whose own floor burns;
  /// vanilla's fire spreads from there. A cell in any land claim is passed over, for nobody is known to have lit
  /// it.</summary>
  /// <param name="world">The world; call it on the server.</param>
  /// <param name="floorCells">The cells above the burning floor; with none nothing is lit.</param>
  public static void Ignite(IWorldAccessor world, List<BlockPos> floorCells) =>
    Ignite(world, floorCells, "");

  /// <summary>Sets one fire in the first air cell beside one of <paramref name="floorCells"/> whose own floor burns, a
  /// cell in a land claim foreign to its floor cell passed over. Vanilla's fire spreads from there, into a claim only
  /// where the claim lets that player build.</summary>
  /// <param name="world">The world; call it on the server.</param>
  /// <param name="floorCells">The cells above the burning floor; with none nothing is lit.</param>
  /// <param name="startedByUid">The uid of the player the fire is laid to; empty for nobody known, whose fire is
  /// never set inside a land claim but spreads into one.</param>
  public static void Ignite(
    IWorldAccessor world,
    List<BlockPos> floorCells,
    string startedByUid
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    if (floorCells.Count == 0 || world.GetBlock(FireCode) is not { } fire)
      return;
    foreach (BlockPos pos in floorCells)
      foreach (BlockFacing face in BlockFacing.HORIZONTALS) {
        BlockPos next = pos.AddCopy(face);
        if (
          blocks.GetBlock(next).Id != 0
          || FloorOf(blocks.GetBlock(next.DownCopy())) != SpillFloor.Burnt
          || LandClaims.AnyForeign(world, pos, [next])
          || (
            startedByUid.Length == 0 && world.Claims?.Get(next) is { Length: > 0 }
          )
        )
          continue;
        blocks.SetBlock(fire.Id, next);
        blocks
          .GetBlockEntity(next)
          ?.GetBehavior<BEBehaviorBurning>()
          ?.OnFirePlaced(BlockFacing.UP, startedByUid);
        return;
      }
  }

  private static void RefreshMask(
    IBlockAccessor blocks,
    BlockPos pos,
    Block puddle
  ) {
    if (
      blocks.GetBlock(pos).Id == puddle.Id
      && blocks.GetBlockEntity(pos) is IMoltenPuddle be
    )
      be.OnNeighbourChanged();
  }
}
