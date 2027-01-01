using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A plain click with a block in hand through the opening of a finished furnace part, onto a face inside it,
/// ends there: nothing is laid, with its doors shut or open.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceOpeningClickTests {
  private static readonly Dictionary<
    string,
    System.Func<string, IEnumerable<ExBlockDef>>
  > Parts = new() {
    ["puddlingfirebox"] = BlockPuddlingFirebox.Definitions,
    ["puddlinghearth"] = BlockPuddlingHearth.Definitions,
    ["cupolahearth"] = BlockCupolaHearth.Definitions,
    ["cupolatop"] = BlockCupolaTop.Definitions,
    ["coldblasthearth"] = BlockColdBlastHearth.Definitions,
    ["coldblasttop"] = BlockColdBlastTop.Definitions,
  };

  // Fails when a face a cell does not list is counted as listed (mutant: BlockEntityStructureFiller.AttachesAt always
  // true).
  [Theory]
  [InlineData("puddlingfirebox")]
  [InlineData("puddlinghearth")]
  [InlineData("cupolahearth")]
  [InlineData("cupolatop")]
  [InlineData("coldblasthearth")]
  [InlineData("coldblasttop")]
  public void A_block_clicked_through_an_opening_is_not_placed(string part) {
    BreakReturnsTests.Register();
    ExBlockDef def = Parts[part]("iiex").Single();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      def,
      $"iiex:furnace-{part}-n",
      DefinitionStages.Last(Parts[part])
    );
    world.Air.SideSolid = new SmallBoolArray(0);
    player.GameMode = EnumGameMode.Survival;
    Block[] held =
    [
      TestBlocks.Configure(new Block(), "game:claybricks-good-fire", 903),
      TestBlocks.Configure(new Block(), "game:log-placed-oak-ud", 904),
      TestBlocks.Configure(new Block(), "game:coalpile", 905),
    ];
    foreach (Block block in held)
      world.Register(block);
    var host = (IFillerHost)world.GetBlock(pos);
    var cells = StructureFillers
      .FootprintCells(host, pos, host.StructureAngle)
      .Select(c => c.Pos)
      .Append(pos)
      .ToHashSet();
    var sight = new Sight(world);
    var passed = new SortedSet<string>();
    int inside = 0;

    foreach (bool open in new[] { false, true }) {
      if (open)
        OpenDoors(world, player, cells);
      foreach (BlockPos cell in cells)
        foreach (BlockFacing side in BlockFacing.ALLFACES) {
          if (side == BlockFacing.DOWN || cells.Contains(cell.AddCopy(side)))
            continue;
          foreach (Vec3d eye in Eyes(cell, side)) {
            Vec3d mid = Middle(cell, side);
            BlockSelection? aim = new AABBIntersectionTest(
              sight
            ).GetSelectedBlock(
              eye,
              eye.AddCopy(
                (mid.X - eye.X) * 3,
                (mid.Y - eye.Y) * 3,
                (mid.Z - eye.Z) * 3
              )
            );
            if (aim == null || !cells.Contains(aim.Position))
              continue;
            // The principal lists no face in C#, so it takes a block as any block does.
            if (
              aim.Position.Equals(pos)
              || !cells.Contains(aim.Position.AddCopy(aim.Face))
            )
              continue;
            inside++;
            player.Entity.Pos.SetPos(eye.X, eye.Y, eye.Z);
            foreach (Block block in held) {
              player.Hold(new ItemStack(block, 2));
              if (
                !player.Click(aim.Clone(), false, false, false, 0f, null)
                || player.ActiveSlot.StackSize != 2
              )
                passed.Add(
                  $"{(open ? "open" : "shut")} {aim.Position.SubCopy(pos)} {aim.Face.Code}"
                );
            }
          }
        }
    }

    Assert.True(passed.Count == 0, string.Join("; ", passed));
    Assert.True(inside > 0, "no look reached the inside of the part");
  }

  private static void OpenDoors(
    TestWorld world,
    TestPlayer player,
    IEnumerable<BlockPos> cells
  ) {
    player.Hold(null);
    var done = new HashSet<string>();
    // A door that opens may take another's boxes away, so they are read anew after each.
    foreach (BlockPos cell in cells)
      while (
        (world.GetBlock(cell).GetSelectionBoxes(world.Accessor, cell) ?? [])
          .OfType<CuboidfWithId>()
          .Select(b => b.Id)
          .FirstOrDefault(id => id?.Contains("door") == true && done.Add(id))
          is { } door
      )
        player.UseControl(cell, door);
  }

  private static Vec3d Middle(BlockPos cell, BlockFacing side) =>
    new(
      cell.X + 0.5 + 0.5 * side.Normali.X,
      cell.Y + 0.5 + 0.5 * side.Normali.Y,
      cell.Z + 0.5 + 0.5 * side.Normali.Z
    );

  // Eyes a block and a half off the middle of the side: straight before it, and off to four sides of it.
  private static IEnumerable<Vec3d> Eyes(BlockPos cell, BlockFacing side) {
    Vec3d before = Middle(cell, side)
      .Add(1.5 * side.Normali.X, 1.5 * side.Normali.Y, 1.5 * side.Normali.Z);
    yield return before;
    foreach (BlockFacing off in BlockFacing.ALLFACES)
      if (off.Axis != side.Axis)
        yield return before.AddCopy(
          0.7 * off.Normali.X,
          0.7 * off.Normali.Y,
          0.7 * off.Normali.Z
        );
  }

  private sealed class Sight(TestWorld world) : IWorldIntersectionSupplier {
    public IBlockAccessor blockAccessor => world.Accessor;

    public Vec3i MapSize => new(1 << 20, 1 << 10, 1 << 20);

    public Block GetBlock(BlockPos pos) => world.GetBlock(pos);

    public Cuboidf[]? GetBlockIntersectionBoxes(BlockPos pos) =>
      world.GetBlock(pos).GetSelectionBoxes(world.Accessor, pos);

    public Entity[] GetEntitiesAround(
      Vec3d position,
      float horRange,
      float vertRange,
      ActionConsumable<Entity>? matches = null
    ) => [];

    public bool IsValidPos(BlockPos pos) => pos.Y >= 0;
  }
}
