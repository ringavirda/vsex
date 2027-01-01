using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hoops and bands of a cupola's courses: by the items on the laid bricks, by click on the hearth part
/// and the top part, and off again by the crowbar.</summary>
[Collection("RccSettings")]
public class CupolaCourseTests {
  private const string Hoop = "iiex:hoop";
  private const string ThinHoop = "iiex:hoop-thin";
  private const string Band = "iiex:band";
  private const string SmallBand = "iiex:band-thin";
  private const string Red = "game:brickcourse-four-running-red";
  private const string RedBrick = "game:burnedbrick-red";
  private const string TanBrick = "game:burnedbrick-tan";
  private const string FireBrick = "game:burnedbrick-fire";
  private const string Mortar = "game:mortar";

  // North-turned: the bore stands straight over the hearth's principal.
  private sealed record Cupola(
    TestWorld World,
    TestPlayer Player,
    BlockPos Hearth
  ) {
    public BlockPos Cell(int course) =>
      course == 8 ? Hearth.UpCopy(8) : Hearth.AddCopy(0, course, -1);

    // Slots of the inventory outside the hotbar.
    public List<ItemSlot> Pack { get; } = [];

    public void Stock(string code, int count) =>
      Pack.Add(new DummySlot(new ItemStack(Item(code), count)));

    public int Owned(string code) =>
      Held(code)
      + Pack.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);

    public BlockEntityTunnelDoor Top =>
      (BlockEntityTunnelDoor)World.GetBlockEntity(Hearth.AddCopy(1, 5, 0))!;

    public ExRightClickConstructable Construction =>
      Top.GetBehavior<ExRightClickConstructable>()!;

    public void Crowbar(int course) =>
      Player.Interact(Cell(course), CrowbarTool.In(World), seconds: 1f);

    // Rewrites the top's saved tree and loads it back.
    public void Reload(Action<TreeAttribute> change) {
      var tree = new TreeAttribute();
      Top.ToTreeAttributes(tree);
      change(tree);
      Top.FromTreeAttributes(tree, World.World);
    }

    public IEnumerable<BlockPos> Ring(int course) =>
      from x in new[] { -1, 0, 1 }
      from z in new[] { -1, 0, 1 }
      where x != 0 || z != 0
      select Hearth.AddCopy(x, course, z);

    public CourseIron Worn(BlockPos at) => BrickUnhoop.Worn(World.Accessor, at);

    public Item Item(string code) =>
      World.World.GetItem(new AssetLocation(code));

    public void Lay(int course) {
      foreach (BlockPos at in Ring(course))
        World.Accessor.SetBlock(
          World.World.GetBlock(new AssetLocation(Red)).BlockId,
          at
        );
    }

    public void Click(int course, string iron) =>
      Player.Interact(Cell(course), new ItemStack(Item(iron), 2));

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

    // The items' own entry, as a click on a laid brick drives it.
    public (bool Done, string Failure, int Left) Try(int course, string code) {
      var slot = new DummySlot(new ItemStack(Item(code), 3));
      var aim = new BlockSelection {
        Position = Cell(course),
        Face = BlockFacing.NORTH,
      };
      string failure;
      bool done = Item(code) is ItemHoop hoop
        ? ItemHoop.TryHoop(
          World.World,
          slot,
          aim,
          hoop.Thin,
          false,
          true,
          out failure
        )
        : ItemBand.TryBand(World.World, slot, aim, false, true, out failure);
      return (done, failure, slot.Itemstack?.StackSize ?? 0);
    }

    public void Put(int course, CourseIron iron) =>
      CourseIrons.At(World.Accessor, Cell(course))!.Set(Cell(course), iron);
  }

  private static Cupola Stand(
    bool hearthBuilt = true,
    bool topBuilt = true,
    bool hammer = true
  ) {
    BreakReturnsTests.Register();
    ExBlockDef topDef = BlockCupolaTop.Definitions("iiex").Single();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockCupolaHearth.Definitions("iiex").Single(),
      "iiex:furnace-cupolahearth-n",
      hearthBuilt ? DefinitionStages.Last(BlockCupolaHearth.Definitions) : 0,
      register: w => {
        foreach (
          ExBlockDef def in BandedBrickDefinitions
            .Definitions("iiex")
            .Concat(HoopedBrickDefinitions.Definitions("iiex"))
            .Append(topDef)
        )
          foreach (
            DefinitionCodes.Registered variant in DefinitionCodes.Expand(def)
          )
            w.DefineBlock(def, variant);
        w.Register(TestBlocks.Configure(new Block(), Red, 9500));
      }
    );
    world.World.Side.Returns(EnumAppSide.Server);
    foreach (
      Block brick in world
        .World.Blocks.Where(b =>
          b?.Code?.Path is { } path
          && (path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick"))
        )
        .ToList()
    )
      brick.OnLoadedNative(world.Api);

    BlockPos at = pos.AddCopy(1, 5, 0);
    Block top = world.World.GetBlock(
      new AssetLocation("iiex:furnace-cupolatop-n")
    );
    string failure = "";
    Assert.True(
      top.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(top),
        new BlockSelection {
          Position = at,
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    if (topBuilt)
      CupolaScenes.Stage(
        world.GetBlockEntity(at)!,
        DefinitionStages.Last(BlockCupolaTop.Definitions) + 1,
        DefinitionStages.Last(BlockCupolaTop.Definitions)
      );

    int id = 9001;
    foreach (string code in new[] { Hoop, ThinHoop })
      world.Register(
        new ItemHoop { Code = new AssetLocation(code), ItemId = id++ }
      );
    foreach (string code in new[] { Band, SmallBand })
      world.Register(
        new ItemBand { Code = new AssetLocation(code), ItemId = id++ }
      );
    if (hammer) {
      Item held = world.RegisterItem("game:hammer-iron");
      held.Tool = EnumTool.Hammer;
      held.StorageFlags |= EnumItemStorageFlags.Offhand;
      player.HoldOffHand(new ItemStack(held));
    }
    var cupola = new Cupola(world, player, pos);
    foreach (string code in new[] { RedBrick, TanBrick, FireBrick, Mortar })
      world.RegisterItem(code).MaxStackSize = 64;
    player
      .Entity.When(e => e.WalkInventory(Arg.Any<OnInventorySlot>()))
      .Do(call => {
        var visit = call.Arg<OnInventorySlot>();
        foreach (ItemSlot slot in player.Hotbar.Concat(cupola.Pack))
          if (!visit(slot))
            return;
      });
    return cupola;
  }

  // One course of a house against the face `side` quarter turns round, two cells off the column.
  private static List<BlockPos> House(
    Cupola cupola,
    BlockPos hearth,
    int side,
    int course
  ) {
    List<BlockPos> cells = [];
    for (int x = -3; x <= 3; x++)
      for (int z = 2; z <= 4; z++) {
        if (Math.Abs(x) != 3 && z == 3)
          continue;
        BlockPos turned = ExOrientation.GlobalPos(
          new BlockPos(0, 0, 0),
          x,
          course,
          z,
          side * 90
        );
        cells.Add(hearth.AddCopy(turned.X, turned.Y, turned.Z));
        Assert.Equal(0, cupola.World.Accessor.GetBlock(cells[^1]).BlockId);
        cupola.World.Accessor.SetBlock(
          cupola.World.World.GetBlock(new AssetLocation(Red)).BlockId,
          cells[^1]
        );
      }
    return cells;
  }

  private static List<string> Codes(
    Cupola cupola,
    IEnumerable<BlockPos> cells
  ) =>
    [.. cells.Select(at => cupola.World.Accessor.GetBlock(at).Code.ToString())];

  // The block's own interaction first, then the held item's, as a right click runs.
  private static void RightClick(Cupola cupola, BlockPos at, string iron) {
    ItemStack held = new(cupola.Item(iron), 2);
    if (!cupola.Player.Interact(at, held))
      cupola.Player.UseHeld(at, held, null, BlockFacing.UP, false, false, 0f);
  }

  private static void TakeOff(Cupola cupola, BlockPos at) =>
    cupola.Player.Interact(at, CrowbarTool.In(cupola.World), seconds: 1f);

  // The same codes cell for cell. A wide band shows on open faces only, so under it a brick touched from outside
  // its own cells is not compared.
  private static void AssertLaidAlike(
    Cupola cupola,
    List<BlockPos> expected,
    List<BlockPos> actual,
    string iron
  ) {
    for (int i = 0; i < actual.Count; i++) {
      bool touched = BlockFacing.HORIZONTALS.Any(f =>
        !actual.Contains(actual[i].AddCopy(f))
        && cupola.World.Accessor.GetBlock(actual[i].AddCopy(f)).BlockId != 0
      );
      if (iron != Band || !touched)
        Assert.Equal(Codes(cupola, [expected[i]]), Codes(cupola, [actual[i]]));
    }
  }

  public static TheoryData<string, int> IronsAndCourses() {
    TheoryData<string, int> data = [];
    foreach (string iron in new[] { Band, SmallBand, Hoop, ThinHoop })
      foreach (int course in new[] { 0, 1, 2, 3, 4 })
        data.Add(iron, course);
    return data;
  }

  // Fails when a registration is not wrapped in HeldPress.Once: the hearth's band, the top's band, the top's course.
  [Theory]
  [InlineData(1, Band)]
  [InlineData(5, Hoop)]
  [InlineData(7, ThinHoop)]
  public void A_click_that_irons_a_course_spends_the_press(
    int course,
    string code
  ) {
    Cupola cupola = Stocked();
    cupola.Player.Hold(new ItemStack(cupola.Item(code), 2));
    BlockPos at = cupola.Cell(course);
    Block block = cupola.World.Accessor.GetBlock(at);
    var aim = new BlockSelection {
      Position = at,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    BlockPos principal = cupola.World.GetBlockEntity(at)
      is BlockEntityStructureFiller filler
      ? filler.Principal!
      : at;

    Assert.True(
      block.OnBlockInteractStart(cupola.World.World, cupola.Player.Player, aim)
    );

    Assert.Equal(1, cupola.Held(code));
    Assert.True(ControlPress.Holds(cupola.Player.Player, principal));
    Assert.True(
      block.OnBlockInteractStep(
        0.3f,
        cupola.World.World,
        cupola.Player.Player,
        aim
      )
    );
  }

  // Fails when an iron laid on or taken off a house against the cupola does other than on a free house, or
  // touches the cupola.
  [Theory]
  [MemberData(nameof(IronsAndCourses))]
  public void A_click_on_a_house_against_the_cupola_works_as_on_a_free_one(
    string iron,
    int course
  ) {
    for (int side = 0; side < 4; side++) {
      Cupola cupola = Stand();
      cupola.Lay(3);
      cupola.Lay(4);
      List<BlockPos> house = House(cupola, cupola.Hearth, side, course);
      List<BlockPos> free = House(
        cupola,
        cupola.Hearth.AddCopy(20, 0, 0),
        side,
        course
      );
      // The middle of the wall that stands against the cupola.
      int click = 9;
      List<CourseIron> bare = [.. cupola.Ring(course).Select(cupola.Worn)];

      RightClick(cupola, house[click], iron);
      RightClick(cupola, free[click], iron);

      Assert.Equal(bare, cupola.Ring(course).Select(cupola.Worn));
      AssertLaidAlike(cupola, free, house, iron);
      Assert.Equal(iron != SmallBand, Codes(cupola, house).Any(c => c != Red));

      // A bare brick breaks a course: each ironed stretch takes its own crowbar.
      foreach (BlockPos at in house.Concat(free).ToList())
        if (Codes(cupola, [at])[0] != Red)
          TakeOff(cupola, at);

      Assert.Equal(bare, cupola.Ring(course).Select(cupola.Worn));
      Assert.All(Codes(cupola, house), c => Assert.Equal(Red, c));
    }
  }

  // Fails when an iron laid on or taken off the cupola's course does other than with no house against it, or
  // touches the house.
  [Theory]
  [MemberData(nameof(IronsAndCourses))]
  public void A_click_on_the_cupola_works_as_with_no_house_against_it(
    string iron,
    int course
  ) {
    for (int side = 0; side < 4; side++) {
      Cupola cupola = Stand();
      Cupola alone = Stand();
      foreach (Cupola each in new[] { cupola, alone }) {
        each.Lay(3);
        each.Lay(4);
      }
      List<BlockPos> house = House(cupola, cupola.Hearth, side, course);

      RightClick(cupola, cupola.Cell(course), iron);
      RightClick(alone, alone.Cell(course), iron);

      Assert.Equal(
        alone.Ring(course).Select(alone.Worn),
        cupola.Ring(course).Select(cupola.Worn)
      );
      Assert.Equal(
        iron is Band or Hoop,
        cupola.Ring(course).Any(at => cupola.Worn(at) != CourseIron.None)
      );
      Assert.All(Codes(cupola, house), c => Assert.Equal(Red, c));

      // With both ironed, the crowbar on the house leaves the cupola its iron.
      List<CourseIron> strapped = [.. cupola.Ring(course).Select(cupola.Worn)];
      RightClick(cupola, house[9], iron);
      foreach (BlockPos at in house)
        if (Codes(cupola, [at])[0] != Red)
          TakeOff(cupola, at);

      Assert.Equal(strapped, cupola.Ring(course).Select(cupola.Worn));
      Assert.All(Codes(cupola, house), c => Assert.Equal(Red, c));

      cupola.Crowbar(course);
      alone.Crowbar(course);

      Assert.All(
        cupola.Ring(course),
        at => Assert.Equal(CourseIron.None, cupola.Worn(at))
      );
      Assert.All(Codes(cupola, house), c => Assert.Equal(Red, c));
    }
  }

  private static CourseIron IronOf(string code) =>
    code == Hoop ? CourseIron.Hoop : CourseIron.Band;

  // Fails when a laid course does not take a wide iron (mutant: RingAt answers no cell).
  [Theory]
  [InlineData(3, Hoop)]
  [InlineData(3, Band)]
  [InlineData(4, Hoop)]
  [InlineData(4, Band)]
  public void A_laid_course_takes_a_wide_iron_from_the_item(
    int course,
    string code
  ) {
    Cupola cupola = Stand();
    cupola.Lay(course);

    Assert.Equal((true, "", 2), cupola.Try(course, code));

    Assert.All(
      cupola.Ring(course),
      at => Assert.Equal(IronOf(code), cupola.Worn(at))
    );
    Assert.Equal(
      CourseIron.None,
      cupola.Worn(cupola.Cell(course == 3 ? 4 : 3))
    );
  }

  // Fails when a laid course takes a chimney iron, the other kind than the furnace wears, a second iron, or one
  // short of a brick (mutants: each guard of LaidRefusal dropped in turn).
  [Theory]
  [InlineData(ThinHoop, null, false, "iiex-cupola-bodythinhoop")]
  [InlineData(SmallBand, null, false, "iiex-cupola-bodysmallband")]
  [InlineData(Band, Hoop, false, "iiex-cupola-hooped")]
  [InlineData(Hoop, Band, false, "iiex-cupola-banded")]
  [InlineData(Hoop, null, true, "iiex-cupola-incomplete")]
  [InlineData(Band, null, true, "iiex-cupola-incomplete")]
  public void A_laid_course_refuses(
    string code,
    string? elsewhere,
    bool gap,
    string refusal
  ) {
    Cupola cupola = Stand();
    cupola.Lay(3);
    if (elsewhere is not null)
      cupola.Put(0, IronOf(elsewhere));
    if (gap)
      cupola.World.Accessor.SetBlock(0, cupola.Hearth.AddCopy(1, 3, 1));

    Assert.Equal((false, refusal, 3), cupola.Try(3, code));
    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(3)));
  }

  // Fails when an ironed laid course takes its iron again (mutant: the all-worn guard of LaidRefusal dropped).
  [Theory]
  [InlineData(Hoop, "iiex-hoopdone")]
  [InlineData(Band, "iiex-bandalready")]
  public void A_laid_course_takes_an_iron_once(string code, string refusal) {
    Cupola cupola = Stand();
    cupola.Lay(3);
    cupola.Try(3, code);

    Assert.Equal((false, refusal, 3), cupola.Try(3, code));
  }

  // Fails when the hearth owns a ring outside its two laid courses, over the bore or wider than the eight cells
  // round it (mutants: each bound of RingAt moved by one).
  [Theory]
  [InlineData(1, 2, 0, false)]
  [InlineData(1, 3, 0, true)]
  [InlineData(1, 4, 1, true)]
  [InlineData(1, 5, 0, false)]
  [InlineData(0, 3, 0, false)]
  [InlineData(2, 3, 0, false)]
  public void The_hearth_owns_the_two_laid_courses(
    int dx,
    int dy,
    int dz,
    bool owned
  ) {
    Cupola cupola = Stand();
    var owner = (ICourseRingOwner)cupola.World.GetBlock(cupola.Hearth);

    Assert.Equal(
      owned,
      owner.RingAt(
        cupola.World.Accessor,
        cupola.Hearth,
        cupola.Hearth.AddCopy(dx, dy, dz)
      ) != null
    );
  }

  // Fails when a click on a part's course puts no iron on it, irons another course, takes no item or the crowbar
  // leaves it (mutants: the rule left out of either part; CourseCells empty; the hearth cell left out of Cells).
  [Theory]
  [InlineData(0, Hoop)]
  [InlineData(1, Band)]
  [InlineData(2, Hoop)]
  [InlineData(5, Hoop)]
  [InlineData(5, Band)]
  [InlineData(6, Hoop)]
  [InlineData(6, Band)]
  public void A_part_course_takes_an_iron_by_click_and_the_crowbar_takes_it_off(
    int course,
    string code
  ) {
    Cupola cupola = Stand();

    cupola.Click(course, code);

    Assert.Empty(cupola.Refusals());
    Assert.Equal(1, cupola.Held(code));
    Assert.All(
      cupola.Ring(course),
      at => Assert.Equal(IronOf(code), cupola.Worn(at))
    );
    Assert.Equal(
      CourseIron.None,
      cupola.Worn(cupola.Cell(course % 2 == 0 ? course + 1 : course - 1))
    );

    cupola.Player.Interact(
      cupola.Cell(course),
      CrowbarTool.In(cupola.World),
      seconds: 1f
    );

    Assert.All(
      cupola.Ring(course),
      at => Assert.Equal(CourseIron.None, cupola.Worn(at))
    );
    Assert.Equal(1, cupola.Held(code));
  }

  // Fails when the crowbar at the hearth's principal, which is no filler, holds nothing (mutant: the hearth's own
  // step and stop left to the construction).
  [Fact]
  public void The_crowbar_on_the_principal_takes_its_course_off() {
    Cupola cupola = Stand();
    cupola.Put(0, CourseIron.Hoop);

    cupola.Player.Interact(
      cupola.Hearth,
      CrowbarTool.In(cupola.World),
      seconds: 1f
    );

    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(0)));
  }

  // Fails when the crowbar on the hearth part strips the banded brick beside it (mutant: BrickUnhoop.Cells walks
  // the course from the part's cell).
  [Fact]
  public void The_crowbar_on_the_hearth_leaves_the_wall_beside_it() {
    Cupola cupola = Stand();
    Block faced = cupola.World.World.GetBlock(
      new AssetLocation("iiex:bandedbrick-face-red-n")
    );
    BlockPos[] wall =
    [
      cupola.Cell(1).AddCopy(0, 0, -1),
      cupola.Cell(1).AddCopy(0, 0, -2),
    ];
    foreach (BlockPos at in wall)
      cupola.World.Accessor.SetBlock(faced.BlockId, at);
    cupola.Put(1, CourseIron.Band);

    cupola.Player.Interact(
      cupola.Cell(1),
      CrowbarTool.In(cupola.World),
      seconds: 1f
    );

    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(1)));
    Assert.All(wall, at => Assert.Equal(CourseIron.Band, cupola.Worn(at)));
  }

  // Fails when a part takes an iron it must not (mutants: each guard of PartRefusal dropped in turn, and the kind
  // read off the clicked part alone).
  [Theory]
  [InlineData(0, ThinHoop, -1, null, "iiex-cupola-bodythinhoop")]
  [InlineData(5, ThinHoop, -1, null, "iiex-cupola-bodythinhoop")]
  [InlineData(0, SmallBand, -1, null, "iiex-cupola-bodysmallband")]
  [InlineData(5, SmallBand, -1, null, "iiex-cupola-bodysmallband")]
  [InlineData(1, Band, 6, Hoop, "iiex-cupola-hooped")]
  [InlineData(6, Hoop, 1, Band, "iiex-cupola-banded")]
  [InlineData(1, Hoop, 1, Hoop, "iiex-hoopdone")]
  [InlineData(5, Band, 5, Band, "iiex-bandalready")]
  public void A_part_course_refuses(
    int course,
    string code,
    int ironed,
    string? worn,
    string refusal
  ) {
    Cupola cupola = Stand();
    if (worn is not null)
      cupola.Put(ironed, IronOf(worn));

    cupola.Click(course, code);

    Assert.Equal([refusal], cupola.Refusals());
    Assert.Equal(2, cupola.Held(code));
  }

  // Fails when an unfinished part takes an iron (mutant: the built guard of PartRefusal dropped).
  [Theory]
  [InlineData(false, true, 0)]
  [InlineData(true, false, 5)]
  public void An_unfinished_part_asks_for_its_brickwork(
    bool hearthBuilt,
    bool topBuilt,
    int course
  ) {
    Cupola cupola = Stand(hearthBuilt, topBuilt);

    cupola.Click(course, Hoop);

    Assert.Equal(["iiex-cupola-unbuilt"], cupola.Refusals());
    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(course)));
  }

  // Fails when an iron goes on with no hammer, or either iron names the other's refusal.
  [Theory]
  [InlineData(Hoop, ItemHoop.NoHammerCode)]
  [InlineData(Band, ItemBand.NoHammerCode)]
  public void A_part_course_wants_the_hammer(string code, string refusal) {
    Cupola cupola = Stand(hammer: false);

    cupola.Click(5, code);

    Assert.Equal([refusal], cupola.Refusals());
    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(5)));
  }

  // Fails when creative mode pays the iron.
  [Fact]
  public void Creative_mode_irons_a_part_for_nothing() {
    Cupola cupola = Stand();
    cupola.Player.GameMode = EnumGameMode.Creative;

    cupola.Click(5, Hoop);

    Assert.Equal(CourseIron.Hoop, cupola.Worn(cupola.Cell(5)));
    Assert.Equal(2, cupola.Held(Hoop));
  }

  // Fails when the second of two clicks in one tick pays again (mutant: the worn guard of ChimneyRefusal).
  [Fact]
  public void Two_clicks_in_one_tick_pay_once() {
    Cupola cupola = Stocked();

    cupola.Click(7, ThinHoop);
    cupola.Click(7, ThinHoop);

    Assert.Equal(["iiex-hoopdone"], cupola.Refusals());
    // Each click holds a fresh stack of two.
    Assert.Equal(2, cupola.Held(ThinHoop));
    Assert.Equal(28, cupola.Owned(RedBrick));
    Assert.Equal(9, cupola.Owned(Mortar));
  }

  // Fails when a course ironed for nothing gives the part a kind, which no brick then pays (mutant: the empty-code
  // guard of StorePaid).
  [Fact]
  public void A_course_ironed_for_nothing_leaves_the_part_no_kind() {
    Cupola cupola = Stand();
    cupola.Player.GameMode = EnumGameMode.Creative;

    cupola.Click(7, ThinHoop);

    AssertChimney(cupola, 7, CourseIron.ThinHoop);
    Assert.Null(cupola.Construction.StoredVariant("common"));
  }

  // Fails when a claim does not hold the iron off (mutant: the access guard dropped).
  [Fact]
  public void A_claimed_part_takes_no_iron() {
    Cupola cupola = Stand();
    cupola
      .World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(false);

    cupola.Click(5, Hoop);

    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(5)));
    Assert.Equal(2, cupola.Held(Hoop));
  }

  // Holds the player off one other cell of the course, and off nothing else.
  private static void ClaimBeside(Cupola cupola, int course) {
    BlockPos at = cupola.Cell(course);
    BlockPos far = CourseIrons
      .At(cupola.World.Accessor, at)!
      .Course(at)
      .First(p => !p.Equals(at));
    cupola
      .World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(c => !c.Arg<BlockPos>().Equals(far));
  }

  // Fails when an iron on a part asks the claim of the clicked cell alone (mutant: MayChange without the course of
  // CourseIrons.At).
  [Theory]
  [InlineData(1, Hoop)]
  [InlineData(1, Band)]
  [InlineData(5, Hoop)]
  [InlineData(7, ThinHoop)]
  public void A_part_course_that_reaches_into_a_claim_takes_no_iron(
    int course,
    string code
  ) {
    Cupola cupola = Stocked();
    ClaimBeside(cupola, course);

    cupola.Click(course, code);

    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(course)));
    Assert.Equal(2, cupola.Held(code));
    Assert.Equal(30, cupola.Owned(RedBrick));
  }

  // Fails when the crowbar on a part asks the claim of the clicked cell alone (mutants: MayChange without the course
  // of CourseIrons.At; MayChange out of BrickUnhoop.Start and Stop).
  [Theory]
  [InlineData(1, Hoop)]
  [InlineData(5, Hoop)]
  [InlineData(7, ThinHoop)]
  public void A_part_course_that_reaches_into_a_claim_keeps_its_iron(
    int course,
    string code
  ) {
    Cupola cupola = Stand();
    CourseIron iron = CourseIrons.Of(cupola.Item(code));
    cupola.Put(course, iron);
    ClaimBeside(cupola, course);

    cupola.Crowbar(course);

    Assert.Equal(iron, cupola.Worn(cupola.Cell(course)));
    Assert.Equal(0, cupola.Held(code));
  }

  // Fails when a client sets the iron or pays it (mutant: the server guard dropped).
  [Fact]
  public void A_client_changes_nothing() {
    Cupola cupola = Stand();
    cupola.World.World.Side.Returns(EnumAppSide.Client);

    cupola.Click(5, Hoop);

    Assert.Equal(CourseIron.None, cupola.Worn(cupola.Cell(5)));
    Assert.Equal(2, cupola.Held(Hoop));
  }

  // Fails when the preview of a part's cell is not the course it would iron, or does not mark a refused cell
  // (mutants: the part path left out of either Plot).
  [Theory]
  [InlineData(0, false)]
  [InlineData(1, true)]
  [InlineData(5, false)]
  [InlineData(6, true)]
  public void The_preview_of_a_part_shows_the_course_or_marks_the_cell(
    int course,
    bool banding
  ) {
    Cupola cupola = Stand();
    BlockPos at = cupola.Cell(course);
    (IReadOnlyList<BlockPos> Change, IReadOnlyList<BlockPos> Refuse) Show() =>
      banding
        ? ItemBand.Preview(cupola.World.World, at)
        : ItemHoop.Preview(cupola.World.World, at, false);

    var open = Show();

    Assert.Empty(open.Refuse);
    Assert.Superset(cupola.Ring(course).ToHashSet(), open.Change.ToHashSet());
    Assert.All(open.Change, p => Assert.Equal(at.Y, p.Y));

    cupola.Put(
      course == 0 ? 2 : 0,
      banding ? CourseIron.Hoop : CourseIron.Band
    );
    var shut = Show();

    Assert.Empty(shut.Change);
    Assert.Equal([at], shut.Refuse);
  }

  // Fails when an ironed course of a part names no crowbar, or names the other iron (mutants: the help left out of
  // the hearth part; the hint read off the block).
  [Theory]
  [InlineData(1, Hoop, "iiex:blockhelp-hoopedbrick-unhoop")]
  [InlineData(1, Band, "iiex:blockhelp-bandedbrick-unband")]
  [InlineData(5, Hoop, "iiex:blockhelp-hoopedbrick-unhoop")]
  [InlineData(5, Band, "iiex:blockhelp-bandedbrick-unband")]
  public void An_ironed_course_of_a_part_names_the_crowbar(
    int course,
    string code,
    string hint
  ) {
    Cupola cupola = Stand();
    cupola.Put(course, IronOf(code));
    BlockPos cell = cupola.Cell(course);
    var filler = (BlockEntityStructureFiller)cupola.World.GetBlockEntity(cell)!;
    var part = (IFillerInteractionTarget)
      cupola.World.GetBlock(filler.Principal!);

    Assert.Contains(
      hint,
      part.GetFillerInteractionHelp(
          cupola.World.World,
          new BlockSelection {
            Position = filler.Principal,
            Face = BlockFacing.NORTH,
          },
          cupola.Player.Player,
          cell
        )
        .Select(h => h.ActionLangCode)
    );
  }

  // A stood cupola whose top part is of red brick, with brick and mortar in the pack.
  private static Cupola Stocked(int red = 30, int mortar = 10) {
    Cupola cupola = Stand();
    cupola.Construction.StoreVariant("common", RedBrick);
    cupola.Stock(RedBrick, red);
    cupola.Stock(TanBrick, 30);
    cupola.Stock(Mortar, mortar);
    return cupola;
  }

  private static void AssertChimney(Cupola cupola, int course, CourseIron iron) {
    Assert.All(cupola.Ring(course), at => Assert.Equal(iron, cupola.Worn(at)));
  }

  // Fails when a chimney course costs or gives back another count, the brick is taken from the hotbar alone, or the
  // bared course keeps its brick recorded (mutants: any entry of the bill; Set leaving the record).
  [Theory]
  [InlineData(7, ThinHoop, 2, 1)]
  [InlineData(8, ThinHoop, 7, 1)]
  [InlineData(7, SmallBand, 0, 0)]
  [InlineData(8, SmallBand, 0, 0)]
  public void A_chimney_course_is_paid_and_given_back(
    int course,
    string code,
    int bricks,
    int mortar
  ) {
    Cupola cupola = Stocked();
    CourseIron iron =
      code == ThinHoop ? CourseIron.ThinHoop : CourseIron.SmallBand;
    if (course == 8)
      cupola.Put(7, iron);

    cupola.Click(course, code);

    Assert.Empty(cupola.Refusals());
    AssertChimney(cupola, course, iron);
    Assert.Equal(1, cupola.Held(code));
    Assert.Equal(30 - bricks, cupola.Owned(RedBrick));
    Assert.Equal(10 - mortar, cupola.Owned(Mortar));
    Assert.Equal(30, cupola.Owned(TanBrick));

    cupola.Crowbar(course);

    AssertChimney(cupola, course, CourseIron.None);
    // PaidBrick counts from the top part's principal, five courses up.
    Assert.Null(cupola.Top.PaidBrick(course - 5));
    // The crowbar took the hand the iron was held in.
    Assert.Equal(1, cupola.Owned(code));
    Assert.Equal(30, cupola.Owned(RedBrick));
    Assert.Equal(10, cupola.Owned(Mortar));
  }

  // Fails when bricks that only partly fit are lost (mutant: Unhoop drops on TryGiveItemstack's false only).
  [Fact]
  public void Course_bricks_that_partly_fit_are_given_and_the_rest_dropped() {
    Cupola cupola = Stocked();
    cupola.Item(RedBrick).MaxStackSize = 64;
    cupola.Put(7, CourseIron.ThinHoop);
    cupola.Click(8, ThinHoop);
    Item stick = cupola.World.RegisterItem("game:stick");
    for (int i = 1; i < TestPlayer.HotbarSlots; i++)
      cupola.Player.Hotbar[i].Itemstack = new ItemStack(stick);
    cupola.Player.Hotbar[1].Itemstack = new ItemStack(
      cupola.Item(RedBrick),
      61
    );
    cupola.World.Drops.Clear();

    cupola.Crowbar(8);

    Assert.Equal(64, cupola.Player.Hotbar[1].StackSize);
    Assert.Equal(
      4,
      cupola
        .World.Drops.Where(s => s.Collectible.Code.ToString() == RedBrick)
        .Sum(s => s.StackSize)
    );
  }

  // Fails when the upper course goes on a bare lower one, or the lower comes off under an ironed upper one (mutants:
  // the belowBare guard; the ironabove arm of KeepsIron).
  [Fact]
  public void The_chimney_is_ironed_from_below_and_bared_from_above() {
    Cupola cupola = Stocked();

    cupola.Click(8, ThinHoop);

    Assert.Equal(["iiex-cupola-below"], cupola.Refusals());
    Assert.Equal(30, cupola.Owned(RedBrick));

    cupola.Click(7, ThinHoop);
    cupola.Click(8, ThinHoop);
    cupola.Crowbar(7);

    Assert.Equal(
      ["iiex-cupola-below", "iiex-cupola-ironabove"],
      cupola.Refusals()
    );
    AssertChimney(cupola, 7, CourseIron.ThinHoop);
    Assert.Equal(21, cupola.Owned(RedBrick));

    cupola.Crowbar(8);

    Assert.Equal(28, cupola.Owned(RedBrick));
    Assert.Equal(9, cupola.Owned(Mortar));

    cupola.Crowbar(7);

    AssertChimney(cupola, 7, CourseIron.None);
    Assert.Equal(30, cupola.Owned(RedBrick));
    Assert.Equal(10, cupola.Owned(Mortar));
  }

  // Fails when the upper course comes off under the cap or a further course (mutant: either half of the capfirst
  // arm of KeepsIron).
  [Theory]
  [InlineData("cap")]
  [InlineData("courses")]
  public void The_cap_and_the_upper_courses_hold_the_top_iron(string held) {
    Cupola cupola = Stocked();
    cupola.Put(7, CourseIron.ThinHoop);
    cupola.Put(8, CourseIron.ThinHoop);
    cupola.Reload(tree => {
      if (held == "cap")
        tree.SetBool("cap", true);
      else
        tree.SetInt("courses", 1);
    });

    cupola.Crowbar(8);

    Assert.Equal(["iiex-cupola-capfirst"], cupola.Refusals());
    AssertChimney(cupola, 8, CourseIron.ThinHoop);
  }

  // Fails when a chimney course takes an iron it must not (mutants: each guard of ChimneyRefusal dropped in turn).
  [Theory]
  [InlineData(7, Hoop, -1, null, "iiex-cupola-chimneyhoop")]
  [InlineData(7, Band, -1, null, "iiex-cupola-chimneyband")]
  [InlineData(7, SmallBand, 1, Hoop, "iiex-cupola-hooped")]
  [InlineData(7, ThinHoop, 1, Band, "iiex-cupola-banded")]
  [InlineData(7, ThinHoop, 7, ThinHoop, "iiex-hoopdone")]
  [InlineData(7, SmallBand, 7, SmallBand, "iiex-bandalready")]
  public void A_chimney_course_refuses(
    int course,
    string code,
    int ironed,
    string? with,
    string refusal
  ) {
    Cupola cupola = Stocked();
    if (with != null)
      cupola.Put(
        ironed,
        with switch {
          Hoop => CourseIron.Hoop,
          Band => CourseIron.Band,
          ThinHoop => CourseIron.ThinHoop,
          _ => CourseIron.SmallBand,
        }
      );

    cupola.Click(course, code);

    Assert.Equal([refusal], cupola.Refusals());
    Assert.Equal(2, cupola.Held(code));
    Assert.Equal(30, cupola.Owned(RedBrick));
    Assert.Equal(10, cupola.Owned(Mortar));
  }

  // Fails when an unfinished top's chimney takes an iron (mutant: the built guard of ChimneyRefusal).
  [Fact]
  public void An_unfinished_chimney_asks_for_its_brickwork() {
    Cupola cupola = Stand(topBuilt: false);

    cupola.Click(7, ThinHoop);

    Assert.Equal(["iiex-cupola-unbuilt"], cupola.Refusals());
  }

  // Fails when a course is paid short, or with two kinds of brick together (mutants: the mortar guard; the count
  // guard; the stored kind ignored).
  [Theory]
  [InlineData(true, 6, 0, 10)]
  [InlineData(true, 30, 30, 0)]
  [InlineData(true, 3, 30, 10)]
  [InlineData(false, 5, 6, 10)]
  public void A_short_inventory_spends_nothing(
    bool kindStored,
    int red,
    int tan,
    int mortar
  ) {
    Cupola cupola = Stand();
    if (kindStored)
      cupola.Construction.StoreVariant("common", RedBrick);
    cupola.Stock(RedBrick, red);
    cupola.Stock(TanBrick, tan);
    cupola.Stock(Mortar, mortar);
    cupola.Put(7, CourseIron.ThinHoop);

    cupola.Click(8, ThinHoop);

    Assert.Equal(["iiex-cupola-fewbrick"], cupola.Refusals());
    AssertChimney(cupola, 8, CourseIron.None);
    Assert.Equal(2, cupola.Held(ThinHoop));
    Assert.Equal(red, cupola.Owned(RedBrick));
    Assert.Equal(tan, cupola.Owned(TanBrick));
    Assert.Equal(mortar, cupola.Owned(Mortar));
  }

  // Fails when a part with no kind stored is not paid by the one kind held in enough, or does not take that kind
  // (mutants: the fallback kinds cut to the first; StoreVariant left out of StorePaid).
  [Fact]
  public void A_part_of_no_kind_takes_the_kind_that_pays() {
    Cupola cupola = Stand();
    cupola.Stock(RedBrick, 5);
    cupola.Stock(TanBrick, 8);
    cupola.Stock(Mortar, 1);
    cupola.Put(7, CourseIron.ThinHoop);

    cupola.Click(8, ThinHoop);

    AssertChimney(cupola, 8, CourseIron.ThinHoop);
    Assert.Equal(5, cupola.Owned(RedBrick));
    Assert.Equal(1, cupola.Owned(TanBrick));
    Assert.Equal(TanBrick, cupola.Construction.StoredVariant("common"));
  }

  // Fails when the brick paid is not saved, or the crowbar gives back the part's kind for it (mutants: [Persist]
  // off chimney7; PaidBrick left out of Returns).
  [Fact]
  public void The_brick_paid_is_saved_with_its_course() {
    Cupola cupola = Stocked();
    cupola.Click(7, ThinHoop);
    cupola.Reload(_ => { });
    var saved = new TreeAttribute();
    cupola.Top.ToTreeAttributes(saved);
    cupola.Put(7, CourseIron.None);
    cupola.Top.FromTreeAttributes(saved, cupola.World.World);
    cupola.Construction.StoreVariant("common", TanBrick);

    cupola.Crowbar(7);

    Assert.Equal(30, cupola.Owned(RedBrick));
    Assert.Equal(30, cupola.Owned(TanBrick));
  }

  // Fails when a converted chimney gives back no brick, or another course's (mutant: the brick3 and brick4 fallback).
  [Fact]
  public void A_converted_chimney_gives_back_its_old_courses_brick() {
    Cupola cupola = Stand();
    cupola.Construction.StoreVariant("brick3", FireBrick);
    cupola.Construction.StoreVariant("brick4", TanBrick);
    cupola.Put(7, CourseIron.ThinHoop);
    cupola.Put(8, CourseIron.ThinHoop);

    cupola.Crowbar(8);

    Assert.Equal(7, cupola.Owned(TanBrick));
    Assert.Equal(0, cupola.Owned(FireBrick));

    cupola.Crowbar(7);

    Assert.Equal(2, cupola.Owned(FireBrick));
    Assert.Equal(2, cupola.Owned(Mortar));
  }

  // Fails when creative mode pays brick, or its course later gives brick back to a survival crowbar (mutants: the
  // creative guard of the payment; nothing recorded for a free course).
  [Fact]
  public void A_course_ironed_for_nothing_gives_no_brick_back() {
    Cupola cupola = Stocked();
    cupola.Construction.StoreVariant("brick3", FireBrick);
    cupola.Player.GameMode = EnumGameMode.Creative;

    cupola.Click(7, ThinHoop);

    AssertChimney(cupola, 7, CourseIron.ThinHoop);
    Assert.Equal(30, cupola.Owned(RedBrick));
    Assert.Equal(10, cupola.Owned(Mortar));

    cupola.Player.GameMode = EnumGameMode.Survival;
    cupola.Reload(_ => { });
    cupola.Crowbar(7);

    AssertChimney(cupola, 7, CourseIron.None);
    Assert.Equal(30, cupola.Owned(RedBrick));
    Assert.Equal(0, cupola.Owned(FireBrick));
    Assert.Equal(10, cupola.Owned(Mortar));
  }

  // Fails when a claim does not hold the iron and the brick off a chimney (mutant: the access guard dropped).
  [Fact]
  public void A_claimed_chimney_takes_no_iron_and_no_brick() {
    Cupola cupola = Stocked();
    cupola
      .World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(false);

    cupola.Click(7, ThinHoop);

    AssertChimney(cupola, 7, CourseIron.None);
    Assert.Equal(2, cupola.Held(ThinHoop));
    Assert.Equal(30, cupola.Owned(RedBrick));
  }

  // Fails when the item's own path hoops a chimney course unpaid, or its preview does not show the course (mutants:
  // the Costs guard of ItemHoop.TryHoop; the chimney path left out of ItemHoop.Preview).
  [Theory]
  [InlineData(7)]
  [InlineData(8)]
  public void The_item_alone_hoops_no_chimney_course(int course) {
    Cupola cupola = Stand();
    if (course == 8)
      cupola.Put(7, CourseIron.ThinHoop);

    var (done, _, left) = cupola.Try(course, ThinHoop);

    Assert.False(done);
    Assert.Equal(3, left);
    AssertChimney(cupola, course, CourseIron.None);
    var (change, refuse) = ItemHoop.Preview(
      cupola.World.World,
      cupola.Cell(course),
      true
    );
    Assert.Empty(refuse);
    Assert.Superset(cupola.Ring(course).ToHashSet(), change.ToHashSet());
    Assert.All(change, p => Assert.Equal(cupola.Cell(course).Y, p.Y));
  }

  // Fails when a small band on a chimney course asks for more than the band (mutant: Takes prices a band as a hoop).
  [Theory]
  [InlineData(7)]
  [InlineData(8)]
  public void The_item_alone_bands_a_chimney_course_for_its_band(int course) {
    Cupola cupola = Stand();
    if (course == 8)
      cupola.Put(7, CourseIron.SmallBand);

    var (done, _, left) = cupola.Try(course, SmallBand);

    Assert.True(done);
    Assert.Equal(2, left);
    AssertChimney(cupola, course, CourseIron.SmallBand);
  }
}
