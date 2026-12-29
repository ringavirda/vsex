using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A look through the puddling hearth's door as a player has it: a ray from the eye at the bed, over the
/// finished hearth's cells in the box sheet's door states, picks the control that works the bed through the open
/// main door and the door itself while it is shut.</summary>
public class PuddlingDoorSightTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  // Eye height (blocks) of a player standing at the principal's level.
  private const double EyeHeight = 1.62;

  // Blocks between the door plate's face and the player.
  private const double Standoff = 1.75;

  private sealed class Sight(
    IReadOnlyDictionary<(int X, int Y, int Z), Cuboidf[]> cells
  ) : IWorldIntersectionSupplier {
    public IBlockAccessor blockAccessor { get; } = Accessor();

    public Vec3i MapSize => new(1 << 20, 1 << 10, 1 << 20);

    public Block GetBlock(BlockPos pos) => blockAccessor.GetBlock(pos);

    public Cuboidf[]? GetBlockIntersectionBoxes(BlockPos pos) =>
      cells.GetValueOrDefault((pos.X, pos.Y, pos.Z));

    public Entity[] GetEntitiesAround(
      Vec3d position,
      float horRange,
      float vertRange,
      ActionConsumable<Entity>? matches = null
    ) => [];

    public bool IsValidPos(BlockPos pos) => pos.Y >= 0;

    private static IBlockAccessor Accessor() {
      var block = new Block { BlockId = 1 };
      var accessor = Substitute.For<IBlockAccessor>();
      accessor.GetBlock(Arg.Any<BlockPos>()).Returns(block);
      accessor
        .GetBlock(Arg.Any<BlockPos>(), Arg.Any<int>())
        .Returns(new Block { SideSolid = new SmallBoolArray(0) });
      return accessor;
    }
  }

  // The finished hearth's selection boxes by cell, in the north frame at Origin, with the doors in `open` open.
  private static Dictionary<(int X, int Y, int Z), Cuboidf[]> Finished(
    params string[] open
  ) {
    BoxSheets.Row row = BoxSheets.Rows.Single(r => r.Code == "puddlinghearth");
    JToken sample = JObject.Parse(BoxSheets.Text(row))["samples"]!.Single(s =>
      (int)s["stage"]! == row.FinishedStage
      && s["open"]!.Select(o => (string)o!).SequenceEqual(open)
    );
    return sample["cells"]!.ToDictionary(
      c =>
        (
          Origin.X + (int)c["at"]![0]!,
          Origin.Y + (int)c["at"]![1]!,
          Origin.Z + (int)c["at"]![2]!
        ),
      c =>
        c["selection"]!
          .Select(s => {
            JArray b = (JArray)s["box"]!;
            return (Cuboidf)
              new CuboidfWithId(
                (float)b[0]!,
                (float)b[1]!,
                (float)b[2]!,
                (float)b[3]!,
                (float)b[4]!,
                (float)b[5]!
              ) {
                Id = (string?)s["id"],
              };
          })
          .ToArray()
    );
  }

  // What a player at the door's centre selects looking at the top of the bed's front.
  private static BlockSelection? LookAtBed(
    Dictionary<(int X, int Y, int Z), Cuboidf[]> cells
  ) {
    var eye = new Vec3d(
      Origin.X + 0.5,
      Origin.Y + EyeHeight,
      Origin.Z + 1.25 + Standoff
    );
    var bed = new Vec3d(Origin.X + 0.5, Origin.Y + 1.15, Origin.Z - 0.5);
    return new AABBIntersectionTest(new Sight(cells)).GetSelectedBlock(
      eye,
      bed.Clone().Add(bed.SubCopy(eye).Mul(0.5))
    );
  }

  // Fails when the open middle of the door cell is filled again (a full body box in the cell): the ray then lands on
  // that body with no id, and the click never reaches the bed.
  [Fact]
  public void A_look_at_the_bed_through_the_open_main_door_picks_the_bed_control() {
    BlockSelection? selection = LookAtBed(
      Finished(BlockPuddlingHearth.MainDoorControl)
    );

    Assert.NotNull(selection);
    Assert.Equal(Origin.AddCopy(0, 1, -1), selection.Position);
    Assert.Equal(BlockPuddlingHearth.BedControl, selection.SelectionBoxId);
  }

  // Fails when the shut door's leaves are dropped from the door cell: the same look then passes through the open
  // middle and picks the bed behind the shut door.
  [Fact]
  public void The_same_look_with_the_doors_shut_picks_the_small_door_in_front_of_the_bed() {
    BlockSelection? selection = LookAtBed(Finished());

    Assert.NotNull(selection);
    Assert.Equal(Origin.AddCopy(0, 1, 0), selection.Position);
    Assert.Equal(
      BlockPuddlingHearth.SmallDoorControl,
      selection.SelectionBoxId
    );
  }
}
