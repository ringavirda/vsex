using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>The irons of two paid courses that a brick, a pipe passthrough or a furnace part makes one, and parts
/// again.</summary>
[Collection(ItemViewsCollection.Name)]
public class PaidIronTests : IClassFixture<SmokeStackSite.Loaded> {
  private const string Pass = "iiex:pipe-cast-passthrough-red-ns";
  private const string Intake = "iiex:smokestack-intake-red-n";
  private const string ColdBlast = "iiex:furnace-coldblasthearth-n";
  private const string Puddling = "iiex:furnace-puddlinghearth-n";
  private const string Cupola = "iiex:furnace-cupolahearth-n";

  // Two squares of four bricks, each with its own iron, and the two cells between them.
  private static (BlockPos[] Gap, List<BlockPos> Bricks) Squares(char iron) {
    BlockPos at = Origin();
    IEnumerable<BlockPos> Square(int x0) =>
      from x in new[] { x0, x0 + 1 }
      from z in new[] { 0, 1 }
      select at.AddCopy(x, 0, z);
    return ([at, at.AddCopy(0, 0, 1)], Paid(iron, Square(-2), Square(1)));
  }

  private static List<BlockPos> Paid(
    char iron,
    params IEnumerable<BlockPos>[] rows
  ) {
    foreach (BlockPos at in rows.SelectMany(r => r))
      Set(at, Red);
    foreach (IEnumerable<BlockPos> row in rows)
      Assert.Equal((true, 1), Spend(iron, row.First()));
    return [.. rows.SelectMany(r => r)];
  }

  // Bricks of one course of the part at pos, in two rows that touch nowhere.
  private static List<BlockPos> Parted(string part, BlockPos pos) {
    ((int x, int y, int z), int depth, int reach) = part switch {
      Intake => ((0, 4, 1), 1, 1),
      ColdBlast => ((0, 3, 0), 3, 3),
      Puddling => ((3, 4, -1), 1, 1),
      _ => ((0, 3, 0), 1, 1),
    };
    // The column of a stack is found from its floor.
    if (part == Intake)
      Set(pos.AddCopy(0, -1, 1), Red);
    IEnumerable<BlockPos> Row(int side) =>
      Enumerable
        .Range(-reach, 2 * reach + 1)
        .Select(i => pos.AddCopy(x + i, y, z + side * depth));
    return Paid('B', Row(-1), Row(1));
  }

  // Irons dropped while a player sets the block.
  private static int Placed(
    string part,
    BlockPos at,
    string code,
    EnumGameMode mode
  ) {
    TestPlayer player = World.Player();
    player.GameMode = mode;
    World.World.ClearReceivedCalls();
    Block block = Named(part);
    Assert.True(
      block.DoPlaceBlock(
        World.World,
        player.Player,
        new BlockSelection { Position = at, Face = BlockFacing.UP },
        new ItemStack(block)
      )
    );
    Assert.Equal(part, World.GetBlock(at).Code.ToString());
    World.NotifyNeighbours(at);
    return Spawned(code);
  }

  // Fails when bare bricks laid between two paid courses take an iron or lose one (mutant: Lay drops nothing).
  [Theory]
  [InlineData('B', "band")]
  [InlineData('H', "hoop")]
  public void An_iron_that_joins_two_paid_courses_gives_the_spare_one(
    char iron,
    string code
  ) {
    (BlockPos[] gap, List<BlockPos> bricks) = Squares(iron);
    foreach (BlockPos at in gap)
      Set(at, Red);
    World.World.ClearReceivedCalls();

    Assert.Equal((true, 0), Spend(iron, gap[0]));

    Assert.Equal(1, Spawned(code));
    Assert.Equal(1, IronBack(code, [.. bricks, .. gap]));
  }

  // Fails when a passthrough set between two paid courses loses an iron (mutant: Place settles nothing) or gives a
  // creative player one (mutant: Place drops always).
  [Theory]
  [InlineData('B', "band", EnumGameMode.Survival, 1)]
  [InlineData('H', "hoop", EnumGameMode.Survival, 1)]
  [InlineData('B', "band", EnumGameMode.Creative, 0)]
  public void A_passthrough_that_joins_two_paid_courses_gives_the_spare_iron(
    char iron,
    string code,
    EnumGameMode mode,
    int dropped
  ) {
    (BlockPos[] gap, List<BlockPos> bricks) = Squares(iron);

    Assert.Equal(dropped, Placed(Pass, gap[0], code, mode));

    Assert.Equal(1, IronBack(code, bricks));
  }

  // Fails when a passthrough broken or blown up leaves an iron on both pieces of its course (mutants: OnBlockRemoved
  // settles nothing; OnBlockExploded empty).
  [Theory]
  [InlineData('B', "band", false)]
  [InlineData('H', "hoop", false)]
  [InlineData('B', "band", true)]
  [InlineData('H', "hoop", true)]
  public void A_course_parted_at_its_passthrough_keeps_one_iron(
    char iron,
    string code,
    bool blast
  ) {
    (BlockPos[] gap, List<BlockPos> bricks) = Squares(iron);
    Placed(Pass, gap[0], code, EnumGameMode.Survival);

    Assert.Equal(
      0,
      blast
        ? Blown(code, gap[0])
        : IronDropped(code, EnumGameMode.Survival, gap[0])
    );

    Assert.Equal(1, IronBack(code, bricks));
  }

  // Fails when a passthrough taken off with the wrench leaves an iron on both pieces of its course, or comes back other
  // than once (mutant: HandAssemblyServer.TakeOff tells no behaviour of the break).
  [Theory]
  [InlineData('B', "band", EnumGameMode.Survival)]
  [InlineData('H', "hoop", EnumGameMode.Survival)]
  [InlineData('B', "band", EnumGameMode.Creative)]
  public void A_course_parted_with_the_wrench_keeps_one_iron(
    char iron,
    string code,
    EnumGameMode mode
  ) {
    (BlockPos[] gap, List<BlockPos> bricks) = Squares(iron);
    Placed(Pass, gap[0], code, EnumGameMode.Survival);
    BEBehaviorAssembled.At(World.Accessor, gap[0])!.Fixed = true;

    TestPlayer player = World.Player();
    player.GameMode = mode;
    player.Entity.Pos.SetPos(gap[0].X + 0.5, gap[0].Y, gap[0].Z + 2.5);
    player.Sneaking = true;
    player.Hold(new ItemStack(World.RegisterItem("game:wrench-iron")));
    World.World.ClearReceivedCalls();
    Assert.Null(
      HandAssemblyServer.TakeOff(
        World.World,
        player.Player,
        new AssemblyTakeOff {
          X = gap[0].X,
          Y = gap[0].Y,
          Z = gap[0].Z,
        }
      )
    );
    World.NotifyNeighbours(gap[0]);

    Assert.Equal(0, World.GetBlock(gap[0]).BlockId);
    Assert.Equal(0, Spawned(code));
    Assert.Equal(
      1,
      player
        .Hotbar.Where(s =>
          s.Itemstack?.Block is { } b
          && b.Code.Path.StartsWith("pipe-cast-passthrough")
        )
        .Sum(s => s.StackSize)
    );
    Assert.Equal(1, IronBack(code, bricks));
  }

  // Fails when a passthrough that stood up to a hit remembers its course, and drops the iron the crowbar already gave back
  // once something else removes it (mutant: OnBlockBroken registers no callback).
  [Fact]
  public void A_passthrough_that_stands_forgets_the_hit() {
    (BlockPos[] gap, List<BlockPos> bricks) = Squares('B');
    Placed(Pass, gap[0], "band", EnumGameMode.Survival);
    Block pass = World.GetBlock(gap[0]);
    BlockBehavior[] own = pass.BlockBehaviors;
    var refusal = new BreakRefusal(pass);
    pass.BlockBehaviors = [.. own, refusal];
    pass.CollectibleBehaviors = [.. pass.BlockBehaviors];
    TestPlayer player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    try {
      World.Accessor.BreakBlock(gap[0], player.Player);
    } finally {
      pass.BlockBehaviors = own;
      pass.CollectibleBehaviors = [.. pass.BlockBehaviors];
    }
    World.FireBlockEntityTicks(0.05f);
    Assert.Equal(1, refusal.Asked);
    Assert.Equal(1, IronBack("band", bricks));
    World.World.ClearReceivedCalls();

    pass.OnBlockRemoved(World.World, gap[0]);

    Assert.Equal(0, Spawned("band"));
  }

  // Fails when a part set at two paid pieces of its course loses an iron (mutant: Place without the round cells).
  [Theory]
  [InlineData(Intake)]
  [InlineData(ColdBlast)]
  [InlineData(Puddling)]
  [InlineData(Cupola)]
  public void A_part_that_joins_two_paid_courses_gives_the_spare_iron(
    string part
  ) {
    BlockPos at = Origin();
    List<BlockPos> bricks = Parted(part, at);

    Assert.Equal(1, Placed(part, at, "band", EnumGameMode.Survival));

    Assert.Equal(1, IronBack("band", bricks));
  }

  // Fails when a part broken or blown up leaves an iron on both pieces of a course over it (mutant: Break or Explode
  // without the round cells).
  [Theory]
  [InlineData(Intake, false)]
  [InlineData(ColdBlast, false)]
  [InlineData(Puddling, false)]
  [InlineData(Cupola, false)]
  [InlineData(Intake, true)]
  [InlineData(ColdBlast, true)]
  [InlineData(Puddling, true)]
  [InlineData(Cupola, true)]
  public void A_parted_course_keeps_one_iron_when_its_part_goes(
    string part,
    bool blast
  ) {
    BlockPos at = Origin();
    List<BlockPos> bricks = Parted(part, at);
    Placed(part, at, "band", EnumGameMode.Survival);

    Assert.Equal(
      0,
      blast ? Blown("band", at) : IronDropped("band", EnumGameMode.Survival, at)
    );

    Assert.Equal(1, IronBack("band", bricks));
  }

  private const string Trowelled = "iiex:bandedbrick-plain-red";

  // The corners of a lining course the hearth part at pos claims, each with its two sides toward the lining.
  private static List<(
    BlockPos At,
    BlockFacing First,
    BlockFacing Second
  )> Corners(BlockPos pos) {
    List<(BlockPos, BlockFacing, BlockFacing)> corners = [];
    for (int y = 0; y < 10; y++)
      for (int x = -5; x <= 5; x++)
        for (int z = -5; z <= 5; z++)
          if (
            LiningCourse.CornerAt(EnumAppSide.Server, pos.AddCopy(x, y, z))
            is var (first, second)
          )
            corners.Add((pos.AddCopy(x, y, z), first, second));
    Assert.NotEmpty(corners);
    return corners;
  }

  // A hearth part with common brick on one corner of its lining, closed as the trowel closes it.
  private static BlockPos Closed(string part, BlockPos hearth) {
    Placed(part, hearth, "band", EnumGameMode.Survival);
    (BlockPos corner, BlockFacing first, BlockFacing second) = Corners(hearth)[
      0
    ];
    foreach (BlockFacing side in new[] { first, second })
      Set(
        corner.AddCopy(side),
        $"iiex:bandedbrick-lined-red-{side.Opposite.Code[0]}"
      );
    Set(corner, Red);
    Assert.Equal(Trowelled, World.GetBlock(corner).Code.ToString());
    return corner;
  }

  // A free site for a cold blast hearth, its first lining corner and the way from that corner out of the lining.
  private static (
    BlockPos Hearth,
    BlockPos Corner,
    BlockFacing Outward
  ) Unclaimed() {
    BlockPos probe = Origin();
    Placed(ColdBlast, probe, "band", EnumGameMode.Survival);
    (BlockPos found, BlockFacing first, _) = Corners(probe)[0];
    BlockPos hearth = Origin();
    return (
      hearth,
      hearth.AddCopy(found.X - probe.X, found.Y - probe.Y, found.Z - probe.Z),
      first.Opposite
    );
  }

  private static void Gone(BlockPos hearth, string way) {
    switch (way) {
      case "broken":
        IronDropped("band", EnumGameMode.Survival, hearth);
        break;
      case "blown up":
        Blown("band", hearth);
        break;
      case "replaced":
        Set(hearth, Red);
        break;
      default:
        World.GetBlockEntity(hearth)!.OnBlockUnloaded();
        break;
    }
  }

  // Fails when the brick the trowel laid on a lining corner is worth a band once its hearth is gone or not yet loaded
  // (mutants: Held counts every plain brick as banded; Settle straps a plain brick of a course with no band).
  [Theory]
  [InlineData(ColdBlast, "broken")]
  [InlineData(ColdBlast, "blown up")]
  [InlineData(ColdBlast, "replaced")]
  [InlineData(ColdBlast, "unloaded")]
  [InlineData(Cupola, "broken")]
  [InlineData(Cupola, "blown up")]
  [InlineData(Cupola, "replaced")]
  [InlineData(Cupola, "unloaded")]
  [InlineData(Puddling, "broken")]
  [InlineData(Puddling, "blown up")]
  [InlineData(Puddling, "replaced")]
  [InlineData(Puddling, "unloaded")]
  public void A_trowelled_corner_gives_no_band_without_its_hearth(
    string part,
    string way
  ) {
    BlockPos hearth = Origin();
    BlockPos corner = Closed(part, hearth);

    Gone(hearth, way);
    Assert.Null(LiningCourse.CornerAt(EnumAppSide.Server, corner));
    Assert.Equal(0, IronDropped("band", EnumGameMode.Survival, corner));

    BlockPos other = Origin();
    corner = Closed(part, other);
    Gone(other, way);
    World.NotifyNeighbours(corner.UpCopy());
    Assert.Equal(0, IronBack("band", [corner]));
    Assert.Equal(0, IronDropped("band", EnumGameMode.Survival, corner));
  }

  // Fails when a trowelled corner takes over the iron of a paid course it stands in, or adds one to it (mutant: Held
  // counts every plain brick as banded).
  [Theory]
  [InlineData('B', "band")]
  [InlineData('H', "hoop")]
  public void A_paid_course_with_a_trowelled_corner_gives_its_one_iron(
    char iron,
    string code
  ) {
    (BlockPos hearth, BlockPos corner, BlockFacing outward) = Unclaimed();
    BlockPos beside = corner.AddCopy(outward);
    BlockPos last = beside.AddCopy(outward);
    // A hoop takes no row of two.
    BlockFacing aside = outward.GetCW();
    BlockPos[] bricks =
    [
      beside,
      last,
      beside.AddCopy(aside),
      last.AddCopy(aside),
    ];
    Paid(iron, bricks);
    Assert.Equal(corner, Closed(ColdBlast, hearth));
    Gone(hearth, "replaced");

    int dropped = IronDropped(code, EnumGameMode.Survival, [.. bricks, corner]);
    int others = Spawned("band") + Spawned("hoop") - dropped;
    // The bare lining beside the corner is ironed with the course and may be what is left of it.
    int left = IronBack(
      code,
      BlockFacing.HORIZONTALS.Select(f => corner.AddCopy(f))
    );
    Assert.True(
      (dropped + left, others) == (1, 0),
      $"{dropped} dropped, {left} taken off, {others} of another iron"
    );
  }

  // Fails when a band paid before the hearth was set is lost on its lining corner, or given twice.
  [Theory]
  [InlineData("broken")]
  [InlineData("blown up")]
  [InlineData("replaced")]
  [InlineData("unloaded")]
  [InlineData("standing")]
  public void A_band_paid_on_a_lining_corner_comes_back_once(string way) {
    (BlockPos hearth, BlockPos corner, BlockFacing outward) = Unclaimed();
    BlockPos beside = corner.AddCopy(outward);
    Paid(
      'B',
      [
        [corner, beside],
      ]
    );
    Placed(ColdBlast, hearth, "band", EnumGameMode.Survival);
    if (way != "standing")
      Gone(hearth, way);

    Assert.Equal(1, IronDropped("band", EnumGameMode.Survival, beside, corner));
  }

  // Fails when a course walled in on every side forgets its band (mutant: the last strap goes plain).
  [Fact]
  public void A_course_walled_in_keeps_its_band() {
    BlockPos at = Origin();
    List<BlockPos> bricks = Paid(
      'B',
      [
        [at, at.EastCopy()],
      ]
    );
    foreach (
      BlockPos wall in bricks
        .SelectMany(b => BlockFacing.HORIZONTALS.Select(f => b.AddCopy(f)))
        .Distinct()
        .Where(p => !bricks.Contains(p))
    )
      Set(wall, "game:rock-granite");

    Assert.Equal(1, IronBack("band", bricks));
  }

  // Fails when a covered brick loses the band with the last strap beside it (mutant: PaidIron.Settle straps nothing).
  [Fact]
  public void A_covered_brick_keeps_the_band_when_the_last_strap_is_broken() {
    BlockPos at = Origin();
    List<BlockPos> bricks = Paid(
      'B',
      [
        [at, at.EastCopy()],
      ]
    );
    foreach (
      BlockFacing side in BlockFacing.HORIZONTALS.Where(f =>
        f != BlockFacing.EAST
      )
    )
      Set(at.AddCopy(side), "game:rock-granite");
    Assert.Equal(Trowelled, World.GetBlock(at).Code.ToString());

    Assert.Equal(0, IronDropped("band", EnumGameMode.Survival, bricks[1]));
    Assert.Equal(1, IronDropped("band", EnumGameMode.Survival, at));
  }
}
