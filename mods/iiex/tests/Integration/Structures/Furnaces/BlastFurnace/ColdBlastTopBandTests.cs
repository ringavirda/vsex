using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The irons of the cold blast furnace's top part: a band on each course by click, taken off by the crowbar
/// or by breaking the part.</summary>
[Collection("RccSettings")]
public class ColdBlastTopBandTests {
  private const string Wide = "iiex:band";
  private const string Small = "iiex:band-thin";

  private sealed record Top(
    TestWorld World,
    TestPlayer Player,
    BlockEntityTunnelDoor Door
  ) {
    public BlockPos Throat {
      get {
        Vec3i off = ExpandedLib.Helpers.ExOrientation.RotateOffset(
          1,
          0,
          0,
          ExpandedLib.Helpers.ExOrientation.AngleFromSide(
            Door.Block.Variant["side"]
          )
        );
        return Door.Pos.AddCopy(off.X, 0, off.Z);
      }
    }

    /// <summary>A filler cell of the course.</summary>
    public BlockPos Cell(int course) => Throat.AddCopy(0, course, -1);

    public void Click(int course, string iron, int count = 2) =>
      Player.Interact(
        Cell(course),
        new ItemStack(World.World.GetItem(new AssetLocation(iron)), count)
      );

    public int Held(string code) =>
      Player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);

    public string[] Refusals() =>
      [
        .. Player
          .ServerPlayer!.ReceivedCalls()
          .Where(c => c.GetMethodInfo().Name == "SendIngameError")
          .Select(c => (string)c.GetArguments()[0]!),
      ];
  }

  private static Top Stand(int completed = 4, bool hammer = true) {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastTop.Definitions("iiex").Single(),
      "iiex:furnace-coldblasttop-n",
      completed,
      register: w => {
        foreach (
          ExBlockDef bricks in BandedBrickDefinitions.Definitions("iiex")
        )
          foreach (
            DefinitionCodes.Registered variant in DefinitionCodes.Expand(bricks)
          )
            w.DefineBlock(bricks, variant);
        foreach (ExBlockDef hoops in HoopedBrickDefinitions.Definitions("iiex"))
          foreach (
            DefinitionCodes.Registered variant in DefinitionCodes.Expand(hoops)
          )
            w.DefineBlock(hoops, variant);
        w.Register(TestBlocks.Configure(new Block(), Vanilla, 9500));
      }
    );
    world.World.Side.Returns(EnumAppSide.Server);
    foreach (
      Block brick in world
        .World.Blocks.Where(b =>
          b?.Code?.Path.StartsWith("bandedbrick") == true
        )
        .ToList()
    )
      brick.OnLoadedNative(world.Api);
    int id = 9001;
    foreach (string code in new[] { Wide, Small })
      world.Register(
        new ItemBand { Code = new AssetLocation(code), ItemId = id++ }
      );
    if (hammer) {
      Item held = world.RegisterItem("game:hammer-iron");
      held.Tool = EnumTool.Hammer;
      held.StorageFlags |= EnumItemStorageFlags.Offhand;
      player.HoldOffHand(new ItemStack(held));
    }
    return new Top(
      world,
      player,
      (BlockEntityTunnelDoor)world.GetBlockEntity(pos)!
    );
  }

  private static string IronOf(int course) => course < 2 ? Wide : Small;

  private const string Faced = "iiex:bandedbrick-face-red-n";
  private const string Vanilla = "game:brickcourse-four-running-red";

  /// <summary>A wall of two bricks running north off the north cell of the course.</summary>
  private static BlockPos[] Wall(Top top, int course, string code) {
    BlockPos[] wall =
    [
      top.Cell(course).AddCopy(0, 0, -1),
      top.Cell(course).AddCopy(0, 0, -2),
    ];
    Block brick = top.World.World.GetBlock(new AssetLocation(code));
    foreach (BlockPos at in wall)
      top.World.Accessor.SetBlock(brick.BlockId, at);
    return wall;
  }

  private static string CodeAt(Top top, BlockPos at) =>
    top.World.Accessor.GetBlock(at).Code.ToString();

  private static void RegisterHoop(Top top, string code) =>
    top.World.Register(
      new ItemHoop { Code = new AssetLocation(code), ItemId = 9100 }
    );

  // Fails when a hoop on the top gets no line (mutant: PartIronClick passes a hoop on a part that is no cupola's),
  // the line of a band (mutant: Takes refuses a hoop as NothingToBandCode), or is spent.
  [Theory]
  [InlineData(0, "iiex:hoop", "iiex-courseband")]
  [InlineData(1, "iiex:hoop-thin", "iiex-courseband")]
  [InlineData(2, "iiex:hoop", "iiex-coursesmallband")]
  [InlineData(4, "iiex:hoop-thin", "iiex-coursesmallband")]
  public void A_hoop_on_the_top_is_told_the_band_of_its_course(
    int course,
    string hoop,
    string line
  ) {
    Top top = Stand();
    RegisterHoop(top, hoop);

    top.Click(course, hoop);

    Assert.Equal([line], top.Refusals());
    Assert.Equal(2, top.Held(hoop));
    Assert.Equal(0, top.Door.BandMask);
    Assert.Equal(0, top.Door.HoopMask);
  }

  // Fails when a hoop is told the band ahead of the part being unbuilt or the course banded (mutant: Takes answers a
  // hoop before those two).
  [Theory]
  [InlineData(3, false, "iiex-bandunbuilt")]
  [InlineData(4, true, "iiex-bandalready")]
  public void A_hoop_keeps_the_lines_of_an_unbuilt_part_and_a_banded_course(
    int completed,
    bool banded,
    string line
  ) {
    Top top = Stand(completed);
    RegisterHoop(top, "iiex:hoop");
    if (banded)
      top.Door.Set(top.Cell(0), CourseIron.Band);

    top.Click(0, "iiex:hoop");

    Assert.Equal([line], top.Refusals());
    Assert.Equal(2, top.Held("iiex:hoop"));
    Assert.Equal(0, top.Door.HoopMask);
  }

  // Fails when the crowbar on a course of the top also strips the brick beside it (mutant: BrickUnhoop.Cells
  // searches from a top cell by its neighbours).
  [Theory]
  [InlineData(0)]
  [InlineData(3)]
  public void The_crowbar_on_the_top_leaves_the_wall_beside_it(int course) {
    Top top = Stand();
    FurnaceLayoutRig.BandTop(top.Door);
    BlockPos[] wall = Wall(top, course, Faced);

    top.Player.Interact(
      top.Cell(course),
      CrowbarTool.In(top.World),
      seconds: 1f
    );

    Assert.Equal(31 & ~(1 << course), top.Door.BandMask);
    Assert.All(wall, at => Assert.Equal(Faced, CodeAt(top, at)));
    Assert.Equal(1, top.Held(IronOf(course)));
  }

  // Fails when the crowbar on a brick beside the top strips the top's course (mutant: IsFittingCell takes a top
  // cell).
  [Theory]
  [InlineData(0)]
  [InlineData(3)]
  public void The_crowbar_on_the_wall_leaves_the_top_banded(int course) {
    Top top = Stand();
    FurnaceLayoutRig.BandTop(top.Door);
    BlockPos[] wall = Wall(top, course, Faced);

    top.Player.Interact(wall[0], CrowbarTool.In(top.World), seconds: 1f);

    Assert.Equal(31, top.Door.BandMask);
    Assert.All(wall, at => Assert.Equal(Vanilla, CodeAt(top, at)));
    Assert.Equal(1, top.Held(Wide));
    Assert.Equal(0, top.Held(Small));
  }

  // Fails when a band laid on the wall also bands the top's course (mutant: ItemBand.InCourse takes a top cell).
  [Fact]
  public void A_band_on_the_wall_leaves_the_top_bare() {
    Top top = Stand();
    BlockPos[] wall = Wall(top, 0, Vanilla);

    top.Player.UseHeld(
      wall[0],
      new ItemStack(top.World.World.GetItem(new AssetLocation(Wide)), 2),
      null,
      BlockFacing.UP,
      false,
      false,
      0f
    );

    Assert.Equal(0, top.Door.BandMask);
    Assert.NotEqual(Vanilla, CodeAt(top, wall[1]));
    Assert.Equal(1, top.Held(Wide));
  }

  // Fails when a hoop takes the top's cells into the outline of a wall beside it, so a wall of 2 x 2 is no
  // rectangle (mutant: IsFittingCell takes a top cell).
  [Fact]
  public void A_hoop_reads_the_wall_beside_the_top_alone() {
    Top top = Stand();
    BlockPos[] wall = Wall(top, 0, Vanilla);
    Block brick = top.World.Accessor.GetBlock(wall[0]);
    List<BlockPos> square = [.. wall, .. wall.Select(p => p.EastCopy())];
    foreach (BlockPos at in square)
      top.World.Accessor.SetBlock(brick.BlockId, at);

    var (change, _) = ItemHoop.Preview(top.World.World, wall[0], false);

    Assert.Equal(square.Count, change.Count);
    Assert.All(change, at => Assert.Contains(at, square));
  }

  // Fails when the band highlight on a top cell shows nothing or reaches past the course (mutant: ItemBand.Plot
  // searches from a top cell by its neighbours).
  [Fact]
  public void The_band_highlight_on_the_top_is_its_course() {
    Top top = Stand();
    Wall(top, 0, Vanilla);

    var (change, _) = ItemBand.Preview(top.World.World, top.Cell(0));

    Assert.Equal(8, change.Count);
    Assert.All(change, at => Assert.Contains(at, top.Door.Course(top.Cell(0))));
  }

  // Fails when a course takes the other band (mutant: Takes ignores the iron wanted), when an iron marks another
  // course than the clicked one, or the band is not spent (mutant: TakeOut dropped).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  public void A_course_takes_its_iron_and_no_other(int course) {
    Top top = Stand();
    string other = course < 2 ? Small : Wide;

    top.Click(course, other);

    Assert.Equal(0, top.Door.BandMask);
    Assert.Equal(2, top.Held(other));
    Assert.Equal(
      [course < 2 ? "iiex-courseband" : "iiex-coursesmallband"],
      top.Refusals()
    );

    top.Player.Hold(null);
    top.Click(course, IronOf(course));

    Assert.Equal(1 << course, top.Door.BandMask);
    Assert.Equal(1, top.Held(IronOf(course)));
  }

  // Fails when a part with stages left takes a band (mutant: the IsConstructed test dropped from Takes).
  [Fact]
  public void An_unbuilt_part_takes_no_band() {
    Top top = Stand(completed: 3);

    top.Click(0, Wide);

    Assert.Equal(0, top.Door.BandMask);
    Assert.Equal(2, top.Held(Wide));
    Assert.Equal(["iiex-bandunbuilt"], top.Refusals());
  }

  // Fails when a banded course takes a second band (mutant: the banded test dropped from Takes).
  [Fact]
  public void A_banded_course_takes_no_second_band() {
    Top top = Stand();
    top.Click(3, Small);

    top.Click(3, Small, count: 1);

    Assert.Equal(1 << 3, top.Door.BandMask);
    Assert.Equal(1, top.Held(Small));
    Assert.Equal(["iiex-bandalready"], top.Refusals());
  }

  // Fails when a band goes on with no hammer in the off hand (mutant: the hammer test dropped from Band).
  [Fact]
  public void Banding_takes_a_hammer() {
    Top top = Stand(hammer: false);

    top.Click(0, Wide);

    Assert.Equal(0, top.Door.BandMask);
    Assert.Equal(2, top.Held(Wide));
    Assert.Equal([ItemBand.NoHammerCode], top.Refusals());
  }

  // Fails when the crowbar gives back another iron than was put on (mutant: IronReturns answers Band for every
  // course) or leaves the course marked.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  public void The_crowbar_gives_back_the_iron_of_its_course(int course) {
    Top top = Stand();
    FurnaceLayoutRig.BandTop(top.Door);

    top.Player.Interact(
      top.Cell(course),
      CrowbarTool.In(top.World),
      seconds: 1f
    );

    Assert.Equal(31 & ~(1 << course), top.Door.BandMask);
    Assert.Equal(1, top.Held(IronOf(course)));
    Assert.Equal(0, top.Held(course < 2 ? Small : Wide));
  }

  // Fails when a broken part keeps its irons or gives back others (mutant: IronReturns answers None).
  [Fact]
  public void Breaking_gives_back_the_irons_put_on() {
    Top top = Stand();
    foreach (int course in new[] { 0, 2, 4 })
      top.Door.Set(
        top.Cell(course),
        course < 2 ? CourseIron.Band : CourseIron.SmallBand
      );

    BreakReturnsTests.RegisterPaid(
      top.World,
      BlockColdBlastTop.Definitions("iiex").Single(),
      4,
      null
    );

    top.World.Accessor.BreakBlock(top.Door.Pos, top.Player.Player);

    int Dropped(string code) =>
      top
        .World.Drops.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    Assert.Equal(1, Dropped(Wide));
    Assert.Equal(2, Dropped(Small));
  }

  // Fails when a band is drawn on a bare course or left off a banded one (mutant: HiddenGroups flipped), or the info
  // line counts the wrong courses.
  [Fact]
  public void The_drawn_bands_and_the_info_line_follow_the_irons() {
    Top top = Stand();
    var block = (BlockColdBlastTop)top.Door.Block;
    top.Door.Set(top.Cell(0), CourseIron.Band);
    top.Door.Set(top.Cell(3), CourseIron.SmallBand);

    Assert.Equal(
      ["OldY12Brick", "OldY12Band", "Band1", "Band2", "Band4"],
      top.Door.FrameSetup().Hidden!()
    );
    Assert.Equal(
      Lang.Get(IiexLang.TunneldoorBare, 1, 2),
      block.IronInfo(top.Door)
    );

    FurnaceLayoutRig.BandTop(top.Door);

    Assert.Equal(
      ["OldY12Brick", "OldY12Band"],
      top.Door.FrameSetup().Hidden!()
    );
    Assert.Null(block.IronInfo(top.Door));
  }
}
