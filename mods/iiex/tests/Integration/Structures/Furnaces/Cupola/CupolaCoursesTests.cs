using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.CupolaByHandTests;

namespace IronIndustryExpanded.Tests;

[Collection("RccSettings")]
public class CupolaCoursesTests {
  private const string ThinHoop = "iiex:hoop-thin";
  private const string SmallBand = "iiex:band-thin";
  private const string OtherBrick = "game:burnedbrick-black";

  private static BlockEntityTunnelDoor Built(Site site, bool hooped) =>
    hooped ? Hooped(site) : Assemble(site, "iiex:band", SmallBand);

  private static string Iron(bool hooped) => hooped ? ThinHoop : SmallBand;

  // A click on the head with two of `iron` in hand, 64 of each of `kit` in the hotbar.
  private static ItemStack Click(Site site, string iron, params string[] kit) {
    ItemStack hand = site.Stack(iron, 2);
    site.Player.Hold(null);
    site.Restock(kit);
    site.Player.Interact(site.Head, hand);
    site.Player.Hold(null);
    site.World.AdvanceBlockEntityTime(200);
    return hand;
  }

  private static void Raise(
    Site site,
    BlockEntityTunnelDoor door,
    bool hooped,
    int courses
  ) {
    for (int i = 0; i < courses; i++) {
      int before = door.ChimneyCourses;
      Click(site, Iron(hooped), site.CommonBrick, Mortar);
      Assert.True(
        door.ChimneyCourses == before + 1,
        $"course {before + 1}: {string.Join(", ", site.Refusals())}"
      );
    }
  }

  // The cells over the drawn chimney that a filler of `door` holds, counted from 0.
  private static int[] Held(Site site, BlockEntityTunnelDoor door) =>
    [
      .. Enumerable
        .Range(0, 9)
        .Where(i =>
          site.World.GetBlockEntity(site.CapCell.UpCopy(i))
            is BlockEntityStructureFiller filler
          && door.Pos.Equals(filler.Principal)
        ),
    ];

  private static Dictionary<string, int> Hotbar(Site site) =>
    site
      .Player.Hotbar.Take(10)
      .Where(s => s.Itemstack != null)
      .GroupBy(s => s.Itemstack!.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));

  // Fails when a band costs brick, a hoop another count than its taper has over the bare brick, or the crowbar gives
  // back other than the click took (mutants: the band's early answer out of Takes; HoopedY7 at seven bricks).
  [Theory]
  [InlineData(true, 7, 2)]
  [InlineData(true, 8, 7)]
  [InlineData(false, 7, 0)]
  [InlineData(false, 8, 0)]
  public void A_chimney_iron_takes_its_taper_alone_and_gives_it_back(
    bool hooped,
    int course,
    int bricks
  ) {
    Site site = Stand("red");
    if (hooped)
      Hooped(site, irons: course - 1);
    else
      Assemble(site, "iiex:band", SmallBand, irons: course - 1);
    int mortar = hooped ? 1 : 0;
    ItemStack hand = site.Stack(Iron(hooped), 2);
    site.Player.Hold(null);
    site.Restock([site.CommonBrick, Mortar]);

    site.Player.Interact(site.Cell(course), hand);

    Assert.Equal(Iron(hooped), CourseIrons.ItemCode(site.Worn(course)));
    Assert.Equal(1, hand.StackSize);
    Assert.Equal(64 - bricks, site.Owned(site.CommonBrick));
    Assert.Equal(64 - mortar, site.Owned(Mortar));

    Empty(site);
    site.Player.Interact(
      site.Cell(course),
      CrowbarTool.In(site.World),
      seconds: 1f
    );
    site.Player.Hold(null);
    Dictionary<string, int> back = new() { [Iron(hooped)] = 1 };
    if (hooped) {
      back[site.CommonBrick] = bricks;
      back[Mortar] = mortar;
    }
    Assert.Equal(CourseIron.None, site.Worn(course));
    Assert.Equal(back, Hotbar(site));
  }

  [Theory]
  [InlineData(true, 4)]
  [InlineData(false, 3)]
  public void A_course_takes_its_iron_brick_and_mortar(bool hooped, int bricks) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);

    ItemStack hand = Click(site, Iron(hooped), site.CommonBrick, Mortar);

    Assert.Equal(1, door.ChimneyCourses);
    Assert.Equal(1, hand.StackSize);
    Assert.Equal(64 - bricks, site.Owned(site.CommonBrick));
    Assert.Equal(63, site.Owned(Mortar));
    Assert.Equal([0], Held(site, door));
  }

  // Fails when the top's "course" registration is not wrapped in HeldPress.Once.
  [Fact]
  public void A_click_that_raises_a_course_spends_the_press() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, true);
    site.Restock([site.CommonBrick, Mortar]);
    site.Player.Hold(site.Stack(ThinHoop, 2));
    Block block = site.World.Accessor.GetBlock(site.Head);
    var aim = new BlockSelection {
      Position = site.Head,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

    Assert.True(
      block.OnBlockInteractStart(site.World.World, site.Player.Player, aim)
    );

    Assert.Equal(1, door.ChimneyCourses);
    Assert.True(ControlPress.Holds(site.Player.Player, door.Pos));
    Assert.True(
      block.OnBlockInteractStep(0.3f, site.World.World, site.Player.Player, aim)
    );
  }

  [Theory]
  [InlineData(true, SmallBand, "iiex-cupola-coursehooped")]
  [InlineData(true, "iiex:hoop", "iiex-cupola-coursehooped")]
  [InlineData(false, ThinHoop, "iiex-cupola-coursebanded")]
  [InlineData(false, "iiex:band", "iiex-cupola-coursebanded")]
  public void Another_iron_is_refused_and_spends_nothing(
    bool hooped,
    string iron,
    string refusal
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);

    ItemStack hand = Click(site, iron, site.CommonBrick, Mortar);

    Assert.Equal(refusal, site.Refusals().Last());
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(2, hand.StackSize);
    Assert.Equal(64, site.Owned(site.CommonBrick));
    Assert.Equal(64, site.Owned(Mortar));
  }

  [Theory]
  [InlineData(true, 4, "4")]
  [InlineData(false, 3, "3")]
  public void Another_kind_of_brick_is_refused_and_spends_nothing(
    bool hooped,
    int bricks,
    string named
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);
    site.World.RegisterItem(OtherBrick).MaxStackSize = 64;

    ItemStack hand = Click(site, Iron(hooped), OtherBrick, Mortar);

    Assert.Equal("iiex-cupola-coursebrick", site.Refusals().Last());
    var told = (object[])
      site
        .Player.ServerPlayer!.ReceivedCalls()
        .Last(c => c.GetMethodInfo().Name == "SendIngameError")
        .GetArguments()[2]!;
    Assert.Equal(named, told[0].ToString());
    Assert.Equal(site.Stack(site.CommonBrick).GetName(), told[1]);
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(2, hand.StackSize);
    Assert.Equal(64, site.Owned(OtherBrick));
    Assert.Equal(64, site.Owned(Mortar));

    // One brick short of the cost, then the brick without mortar.
    site.Player.Hotbar[1].Itemstack = site.Stack(site.CommonBrick, bricks - 1);
    site.Player.Interact(site.Head, hand);
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(bricks - 1, site.Owned(site.CommonBrick));
    Click(site, Iron(hooped), site.CommonBrick);
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(64, site.Owned(site.CommonBrick));
  }

  [Fact]
  public void A_chimney_with_a_bare_upper_course_takes_no_course() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site, irons: 7);

    Click(site, ThinHoop, site.CommonBrick, Mortar);

    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal("iiex-cupola-capbind", site.Refusals().Last());
    Assert.Equal(64, site.Owned(site.CommonBrick));
  }

  [Fact]
  public void A_course_takes_a_hammer_and_the_land() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    ItemStack hammer = site.Player.Hotbar[^1].Itemstack!;
    site.Player.HoldOffHand(null);

    Click(site, ThinHoop, site.CommonBrick, Mortar);
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(ItemHoop.NoHammerCode, site.Refusals().Last());

    site.Player.HoldOffHand(hammer);
    site.World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(false);
    Click(site, ThinHoop, site.CommonBrick, Mortar);
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(64, site.Owned(site.CommonBrick));
  }

  [Fact]
  public void A_creative_player_spends_and_gets_nothing() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    site.Player.GameMode = EnumGameMode.Creative;

    ItemStack hand = Click(site, ThinHoop);
    Assert.Equal(1, door.ChimneyCourses);
    Assert.Equal(2, hand.StackSize);

    Empty(site);
    Pry(site, 0f);
    Assert.Equal(0, door.ChimneyCourses);
    site.Player.Hold(null);
    Assert.Empty(Hotbar(site));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Six_courses_are_the_most(bool hooped) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);
    Raise(site, door, hooped, 6);
    Assert.DoesNotContain(
      "iiex:blockhelp-cupolatop-raisecourse",
      CupolaByHandTests.Help(site, door)
    );

    ItemStack hand = Click(site, Iron(hooped), site.CommonBrick, Mortar);

    Assert.Equal(6, door.ChimneyCourses);
    Assert.Equal("iiex-cupola-coursefull", site.Refusals().Last());
    Assert.Equal(2, hand.StackSize);
    Assert.Equal(64, site.Owned(site.CommonBrick));
    Assert.Equal([0, 1, 2, 3, 4, 5], Held(site, door));

    SetCap(site);
    Assert.True(door.CapStands);
    Assert.Equal([0, 1, 2, 3, 4, 5, 6], Held(site, door));
  }

  [Theory]
  [InlineData(false, 0, false)]
  [InlineData(false, 1, true)]
  [InlineData(true, 1, false)]
  [InlineData(true, 2, true)]
  public void A_course_needs_the_cell_over_the_head_and_the_caps(
    bool capped,
    int blockAt,
    bool goesUp
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    if (capped)
      SetCap(site);
    Block rock = site.World.GetBlock(site.Cell(3));
    site.World.Place(site.CapCell.UpCopy(blockAt), rock);

    ItemStack hand = Click(site, ThinHoop, site.CommonBrick, Mortar);

    Assert.Equal(goesUp ? 1 : 0, door.ChimneyCourses);
    Assert.Equal(goesUp ? 1 : 2, hand.StackSize);
    Assert.Equal(goesUp ? 60 : 64, site.Owned(site.CommonBrick));
    Assert.Equal(capped, door.CapStands);
    Assert.Same(rock, site.World.GetBlock(site.CapCell.UpCopy(blockAt)));
    if (!goesUp)
      Assert.Equal("iiex-cupola-capblocked", site.Refusals().Last());
  }

  // Fails when a course is raised into another player's claim, or its brick is spent on the refusal.
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 1)]
  public void A_course_is_refused_with_its_cells_in_a_claim(
    bool capped,
    int claimedAt
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    if (capped)
      SetCap(site);
    BlockPos claimed = site.CapCell.UpCopy(claimedAt);
    ClaimedLand.Take(site.World, [claimed]);

    ItemStack hand = Click(site, ThinHoop, site.CommonBrick, Mortar);

    Assert.Equal(0, door.ChimneyCourses);
    Assert.Equal(2, hand.StackSize);
    Assert.Equal(64, site.Owned(site.CommonBrick));
    Assert.True(Free(site, claimed));
    ClaimedLand.AssertOwnerNamed(site.World, site.Player.Player, claimed);
    Assert.DoesNotContain(
      "iiex:blockhelp-cupolatop-raisecourse",
      Help(site, door)
    );
  }

  // Fails when a course asks the claim over the cells the part holds already.
  [Fact]
  public void A_claim_over_the_cells_a_part_holds_leaves_its_next_course() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    SetCap(site);
    ClaimedLand.Take(site.World, [site.CapCell]);

    Click(site, ThinHoop, site.CommonBrick, Mortar);

    Assert.Equal(1, door.ChimneyCourses);
    Assert.True(door.CapStands);
  }

  // Fails when a cap is set into another player's claim or offered there.
  [Fact]
  public void The_cap_is_refused_with_its_cells_in_a_claim() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    BlockPos corner = site.CapCell.AddCopy(1, 0, -1);
    ClaimedLand.Take(site.World, [corner]);

    ItemStack hand = SetCap(site);

    Assert.False(door.IsCapped);
    Assert.Equal(2, hand.StackSize);
    Assert.True(Free(site, corner));
    ClaimedLand.AssertOwnerNamed(site.World, site.Player.Player, corner);
    Assert.DoesNotContain("iiex:blockhelp-cupolatop-setcap", Help(site, door));
    (IReadOnlyList<BlockPos> change, IReadOnlyList<BlockPos> refuse) =
      CapClick.Preview(site.World.World, site.Head, site.Player.Player);
    Assert.Empty(change);
    Assert.Equal(9, refuse.Count);
  }

  // Fails when a player the owner lets build is refused, or what he set is left without its cells (mutant: SetCap
  // leaves its cells to the tick).
  [Fact]
  public void A_player_the_owner_lets_build_sets_the_cap_and_a_course() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    ClaimedLand.Take(
      site.World,
      Enumerable.Range(0, 3).Select(i => site.CapCell.UpCopy(i)),
      EnumWorldAccessResponse.Granted
    );

    SetCap(site);
    Assert.True(door.CapStands);
    Click(site, ThinHoop, site.CommonBrick, Mortar);

    Assert.Equal(1, door.ChimneyCourses);
    Assert.True(door.CapStands);
    Assert.Equal([0, 1], Held(site, door));
  }

  // Fails when a claim laid over a standing part stops its shutter, changes what the crowbar or the break gives back,
  // or leaves a cell.
  [Fact]
  public void A_claim_over_a_standing_part_changes_nothing() {
    Dictionary<string, int> free = Broken(true, 2, true);
    Dictionary<string, int> claimed = Broken(true, 2, true, claim: true);

    Assert.NotEmpty(free);
    Assert.Equal(free, claimed);

    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    SetCap(site);
    ClaimedLand.Take(site.World, Cells(door));
    bool open = door.IsOpen;
    door.Toggle();
    site.World.AdvanceBlockEntityTime(4000);
    Assert.NotEqual(open, door.IsOpen);
    Assert.True(door.CapStands);
    Empty(site);
    Pry(site);
    Assert.False(door.IsCapped);
    Assert.True(Free(site, site.CapCell));
  }

  private static IEnumerable<BlockPos> Cells(BlockEntityTunnelDoor door) =>
    [
      door.Pos,
      .. ((BlockShaftTop)door.Block)
        .ReservedCellsAt(door.Api.World, door.Pos)
        .Select(c => c.Pos),
      .. door.ClaimedCells.Select(c => c.Pos),
    ];

  // The hat as drawn, in voxels: the eave's distance from the axis, its height over the feet, the rise a voxel inward,
  // the sheet's height through the slope and the four legs' boxes in the shaft cell's frame.
  private static (
    double Eave,
    double Height,
    double Rise,
    double Sheet,
    List<Cuboidd> Legs
  ) Hat() {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "cupolahat.json"
        )
      )
    );
    List<Cuboidd> legs = [];
    double eave = 0;
    double height = 0;
    double angle = 0;
    double sheet = 0;
    foreach (
      JObject side in shape["elements"]!
        .OfType<JObject>()
        .Where(e => ((string)e["name"]!).StartsWith("Side"))
    ) {
      JToken pitch = side["children"]!.Single(e =>
        (string?)e["name"] == "Pitch"
      );
      eave = (double)pitch["rotationOrigin"]![2]! - 8;
      height = (double)pitch["rotationOrigin"]![1]!;
      angle = (double)pitch["rotationX"]! * GameMath.DEG2RAD;
      sheet = pitch["children"]!
        .Where(e => ((string)e["name"]!).StartsWith("Plate"))
        .Max(e => (double)e["to"]![1]! - (double)e["from"]![1]!);
      JToken[] leg =
      [
        .. side["children"]!.Where(e => ((string)e["name"]!).StartsWith("Leg")),
      ];
      double turn = (double?)side["rotationY"] ?? 0;
      (double x1, double x2) = (Low(leg, 0), High(leg, 0));
      (double z1, double z2) = (Low(leg, 2), High(leg, 2));
      legs.Add(
        turn switch {
          90 => new(z1, 0, 16 - x2, z2, height, 16 - x1),
          180 => new(16 - x2, 0, 16 - z2, 16 - x1, height, 16 - z1),
          270 => new(16 - z2, 0, x1, 16 - z1, height, x2),
          _ => new(x1, 0, z1, x2, height, z2),
        }
      );
    }
    return (eave, height, Math.Tan(angle), sheet / Math.Cos(angle), legs);

    static double Low(JToken[] boxes, int axis) =>
      boxes.Min(e => (double)e["from"]![axis]!);
    static double High(JToken[] boxes, int axis) =>
      boxes.Max(e => (double)e["to"]![axis]!);
  }

  // Fails when a box stands off the drawn hat by over two voxels, a leg has none, the gap is shut to the aim, or
  // the boxes stay when the chimney is raised (mutants: a HatLegs row out; `courses` out of the cap's cells).
  [Theory]
  [InlineData(true, 0)]
  [InlineData(true, 2)]
  [InlineData(false, 0)]
  [InlineData(false, 3)]
  public void The_caps_boxes_are_the_drawn_hat(bool hooped, int courses) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);
    Raise(site, door, hooped, courses);
    SetCap(site);
    BlockPos mouth = site.CapCell.UpCopy(courses);
    var (eave, height, rise, sheet, legs) = Hat();
    Assert.Equal(4, legs.Count);
    const double near = 2;

    foreach (bool solid in new[] { false, true }) {
      List<Cuboidd> boxes = [];
      for (int x = -2; x <= 2; x++)
        for (int y = 0; y <= 1; y++)
          for (int z = -2; z <= 2; z++) {
            BlockPos cell = mouth.AddCopy(x, y, z);
            if (site.World.GetBlock(cell) is not BlockStructureFiller filler)
              continue;
            foreach (
              Cuboidf b in solid
                ? filler.GetCollisionBoxes(site.World.Accessor, cell)
                : filler.GetSelectionBoxes(site.World.Accessor, cell)
            )
              boxes.Add(
                new Cuboidd(
                  (x + b.X1) * 16,
                  (y + b.Y1) * 16,
                  (z + b.Z1) * 16,
                  (x + b.X2) * 16,
                  (y + b.Y2) * 16,
                  (z + b.Z2) * 16
                )
              );
          }

      for (double x = -31.75; x < 48; x += 0.5)
        for (double z = -31.75; z < 48; z += 0.5) {
          double away = Math.Max(Math.Abs(x - 8), Math.Abs(z - 8));
          Cuboidd[] over =
          [
            .. boxes.Where(b => b.X1 < x && x < b.X2 && b.Z1 < z && z < b.Z2),
        ];
          Cuboidd[] roof = [.. over.Where(b => b.Y1 >= height)];
          if (away > eave) {
            Assert.Empty(roof);
          } else {
            double top = height + ((eave - away) * rise) + sheet;
            Assert.InRange(roof.Max(b => b.Y2), top - near, top + near);
            Assert.Equal(height, roof.Min(b => b.Y1), 3);
          }
          Cuboidd[] under = [.. over.Where(b => b.Y1 < height)];
          Assert.True(
            under.Length == 0
              || legs.Any(l =>
                l.X1 - near < x
                && x < l.X2 + near
                && l.Z1 - near < z
                && z < l.Z2 + near
              ),
            $"a box under the brim at {x}, {z}"
          );
          if (legs.Any(l => l.X1 < x && x < l.X2 && l.Z1 < z && z < l.Z2))
            Assert.Contains(under, b => b.Y1 == 0 && b.Y2 >= height - 1e-3);
        }
    }
  }

  // Fails when the cap covers a neighbour of the mouth that a block holds, or leaves a cell behind (mutants: CapCell
  // alone asked in CapRefusal, freed in SetCap).
  [Fact]
  public void The_cap_takes_the_cells_round_the_mouth_and_gives_them_back() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    BlockPos corner = site.CapCell.AddCopy(1, 0, -1);
    site.World.Place(corner, site.World.GetBlock(site.Cell(3)));
    SetCap(site);
    Assert.False(door.IsCapped);
    Assert.Equal("iiex-cupola-capblocked", site.Refusals().Last());

    site.World.Accessor.SetBlock(0, corner);
    SetCap(site);
    Assert.True(door.CapStands);
    Assert.False(Free(site, corner));

    Empty(site);
    Pry(site);
    Assert.False(door.IsCapped);
    for (int x = -1; x <= 1; x++)
      for (int z = -1; z <= 1; z++)
        Assert.True(Free(site, site.CapCell.AddCopy(x, 0, z)), $"{x}, {z}");
  }

  [Fact]
  public void The_cap_goes_on_over_the_courses_and_moves_up_with_the_next() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    Raise(site, door, true, 2);

    SetCap(site);
    Assert.True(door.CapStands);
    Assert.Equal([0, 1, 2], Held(site, door));

    // From the cap's own cell.
    ItemStack hand = site.Stack(ThinHoop, 2);
    site.Restock([site.CommonBrick, Mortar]);
    site.Player.Interact(site.CapCell.UpCopy(2), hand);

    Assert.Equal(3, door.ChimneyCourses);
    Assert.True(door.CapStands);
    Assert.Equal([0, 1, 2, 3], Held(site, door));
  }

  [Theory]
  [InlineData(true, 4)]
  [InlineData(false, 3)]
  public void The_crowbar_takes_the_cap_then_a_course_at_a_time(
    bool hooped,
    int bricks
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);
    Raise(site, door, hooped, 2);
    SetCap(site);

    Empty(site);
    Pry(site, 0.2f);
    Assert.True(door.IsCapped);
    Pry(site);
    site.Player.Hold(null);
    Assert.False(door.IsCapped);
    Assert.Equal(2, door.ChimneyCourses);
    Assert.Equal(new() { [Cap] = 1 }, Hotbar(site));
    Assert.Equal([0, 1], Held(site, door));

    Empty(site);
    Pry(site);
    site.Player.Hold(null);
    Assert.Equal(1, door.ChimneyCourses);
    Assert.Equal(
      new() {
        [site.CommonBrick] = bricks,
        [Mortar] = 1,
        [Iron(hooped)] = 1,
      },
      Hotbar(site)
    );
    Assert.Equal([0], Held(site, door));
    Assert.True(Free(site, site.CapCell.UpCopy(1)));

    Pry(site);
    Assert.Equal(0, door.ChimneyCourses);
    Assert.Empty(Held(site, door));
    Assert.True(Free(site, site.CapCell));
  }

  [Fact]
  public void The_upper_courses_iron_stays_under_a_further_course() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    Raise(site, door, true, 1);
    Empty(site);

    site.Player.Interact(site.Cell(8), CrowbarTool.In(site.World), seconds: 1f);
    Assert.Equal(CourseIron.ThinHoop, site.Worn(8));
    Assert.Equal("iiex-cupola-capfirst", site.Refusals().Last());

    Pry(site);
    Empty(site);
    site.Player.Interact(site.Cell(8), CrowbarTool.In(site.World), seconds: 1f);
    Assert.Equal(CourseIron.None, site.Worn(8));
  }

  [Theory]
  [InlineData(true, 4)]
  [InlineData(false, 3)]
  public void A_broken_top_gives_its_courses_back(bool hooped, int bricks) {
    Dictionary<string, int> plain = Broken(hooped, 0, false);
    Dictionary<string, int> raised = Broken(hooped, 3, true);

    Dictionary<string, int> more = raised
      .Select(d => (d.Key, Count: d.Value - plain.GetValueOrDefault(d.Key)))
      .Where(d => d.Count != 0)
      .ToDictionary(d => d.Key, d => d.Count);

    Assert.Equal(
      new() {
        ["game:burnedbrick-red"] = 3 * bricks,
        [Mortar] = 3,
        [Iron(hooped)] = 3,
        [Cap] = 1,
      },
      more
    );
  }

  // What a top with `courses` further ones drops when it is broken; its cells over the chimney end free.
  private static Dictionary<string, int> Broken(
    bool hooped,
    int courses,
    bool capped,
    bool claim = false
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);
    Raise(site, door, hooped, courses);
    if (capped)
      SetCap(site);
    if (claim)
      ClaimedLand.Take(site.World, Cells(door));
    Assert.Equal(courses + (capped ? 1 : 0), Held(site, door).Length);
    site.World.Drops.Clear();

    site.World.Accessor.BreakBlock(door.Pos, site.Player.Player);

    for (int i = 0; i < 8; i++)
      Assert.True(Free(site, site.CapCell.UpCopy(i)), $"cell {i} is held");
    return site
      .World.Drops.GroupBy(d => d.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(d => d.StackSize));
  }

  [Fact]
  public void Courses_are_saved_and_loaded() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    Raise(site, door, true, 3);
    SetCap(site);

    var loaded = (BlockEntityTunnelDoor)site.World.Reload(door.Pos)!;
    site.World.AdvanceBlockEntityTime(200);

    Assert.NotSame(door, loaded);
    Assert.Equal(3, loaded.ChimneyCourses);
    Assert.True(loaded.CapStands);
    Assert.Equal([0, 1, 2, 3], Held(site, loaded));
    Empty(site);
    Pry(site);
    Pry(site);
    Assert.Equal(2, loaded.ChimneyCourses);
    Assert.Equal(4, site.Owned(site.CommonBrick));
  }

  [Fact]
  public void Two_cupolas_side_by_side_keep_their_own_courses() {
    Site one = Stand("red");
    Site two = one with { Hearth = one.Hearth.AddCopy(0, 0, 5) };
    Place(
      two,
      two.Hearth,
      new ItemStack(
        one.World.World.GetBlock(
          new AssetLocation("iiex:furnace-cupolahearth-n")
        )
      )
    );
    BlockEntityTunnelDoor first = Hooped(one);
    BlockEntityTunnelDoor second = Built(two, false);

    Raise(one, first, true, 2);
    Raise(two, second, false, 3);
    SetCap(two);

    Assert.Equal(2, first.ChimneyCourses);
    Assert.False(first.IsCapped);
    Assert.Equal([0, 1], Held(one, first));
    Assert.Equal(3, second.ChimneyCourses);
    Assert.Equal([0, 1, 2, 3], Held(two, second));

    one.World.Accessor.BreakBlock(first.Pos, one.Player.Player);
    Assert.True(Free(one, one.CapCell));
    Assert.Equal([0, 1, 2, 3], Held(two, second));
    Assert.True(second.CapStands);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_smoke_and_the_flame_leave_at_the_new_head(bool capped) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    if (capped)
      SetCap(site);
    var furnace = (BlockEntityCupolaFurnace)
      site.World.GetBlockEntity(site.Hearth)!;
    int top = furnace.ChimneyTopY;
    var before = furnace.ThroatMouths();

    Raise(site, door, true, 3);
    var after = furnace.ThroatMouths();

    Assert.Equal(top + 3, furnace.ChimneyTopY);
    Assert.Equal(capped ? 4 : 1, after.Count);
    foreach (var (was, now) in before.Zip(after)) {
      Assert.Equal(SmokeY(was) + 3, SmokeY(now), 3);
      Assert.Equal(was.Min.Y, now.Min.Y, 3);
      // The flame climbs three blocks further in its life.
      Assert.Equal(Climb(was) + 3, Climb(now), 2);
    }

    static double SmokeY(BlockEntityShaftFurnace.ThroatMouth mouth) =>
      mouth.Vent?.Mouth.Y ?? mouth.SmokeMin!.Y;

    // Under a cap the fastest quad over its life in the client, else the middle one over the life it is given.
    static double Climb(BlockEntityShaftFurnace.ThroatMouth mouth) =>
      mouth.Vent != null
        ? mouth.MaxVel.Y * mouth.Life * GapVentTests.ClientLife
        : (mouth.MinVel.Y + mouth.MaxVel.Y) / 2 * mouth.Life;
  }

  [Theory]
  [InlineData(true, "RoundCourse", "RoundHead")]
  [InlineData(false, "SquareCourse", "SquareHead")]
  public void Each_course_is_drawn_under_the_lifted_head(
    bool hooped,
    string course,
    string head
  ) {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Built(site, hooped);
    var top = (BlockCupolaTop)door.Block;
    var plain = top.DrawnGroups(door);
    // The square head stands in the fourth stage until a course lifts it.
    Assert.Equal(hooped, plain.Contains((head, 0)));

    Raise(site, door, hooped, 3);

    Assert.Equal(
      plain
        .Where(g => g.Group != head)
        .Concat([(course, 0), (course, 1), (course, 2), (head, 3)])
        .Order(),
      top.DrawnGroups(door).Order()
    );
  }

  [Fact]
  public void The_head_names_the_course_clicks() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    string[] plain = CupolaByHandTests.Help(site, door);
    Assert.Contains("iiex:blockhelp-cupolatop-raisecourse", plain);
    Assert.DoesNotContain("iiex:blockhelp-cupolatop-removecourse", plain);

    Raise(site, door, true, 1);
    Assert.Contains(
      "iiex:blockhelp-cupolatop-removecourse",
      CupolaByHandTests.Help(site, door)
    );
  }

  // The line's figures and names as the last look at `key` filled them in.
  private static void Told(
    Site site,
    string key,
    CourseAnswer cost,
    CourseIron iron
  ) {
    var told = (object[])
      TestLang
        .Service.ReceivedCalls()
        .Last(c =>
          c.GetMethodInfo().Name == nameof(ITranslationService.Get)
          && Equals(c.GetArguments()[0], key)
        )
        .GetArguments()[1]!;
    Assert.Equal(
      [
        $"{cost.Bricks}x {site.Stack(cost.BrickCode!).GetName()}",
        $"{cost.Mortar}x {site.Stack(Mortar).GetName()}",
        $"1x {site.Stack(CourseIrons.ItemCode(iron)!).GetName()}",
      ],
      told
    );
  }

  // Fails when the head names no course or another cost than the click takes (mutant: Info's Line given Bricks + 1), or
  // the line hangs on the game mode.
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public void The_head_says_what_the_next_course_costs(
    bool hooped,
    bool creative
  ) {
    TestLang.Init();
    Site site = Stand("tan");
    BlockEntityTunnelDoor door = Built(site, hooped);
    CourseIron iron = CourseIrons.Of(site.Stack(Iron(hooped)).Collectible);
    CourseAnswer cost = ((BlockShaftTop)door.Block).TakesCourse(
      door,
      iron,
      null
    );
    Assert.Equal(site.CommonBrick, cost.BrickCode);
    if (creative)
      site.Player.GameMode = EnumGameMode.Creative;
    site.Player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = site.Head }
    );
    var info = new System.Text.StringBuilder();

    door.GetBlockInfo(site.Player.Player, info);

    Assert.Contains(IiexLang.TunneldoorNextcourse, info.ToString());
    Told(site, IiexLang.TunneldoorNextcourse, cost, iron);
    site.Player.GameMode = EnumGameMode.Survival;
    Click(site, Iron(hooped), site.CommonBrick, Mortar);
    Assert.Equal(64 - cost.Bricks, site.Owned(site.CommonBrick));
    Assert.Equal(64 - cost.Mortar, site.Owned(Mortar));
  }

  // Fails when a bare taper says nothing (mutant: the hoopcourse branch out of Info) or another cost than the hoop takes.
  [Theory]
  [InlineData(7)]
  [InlineData(8)]
  public void A_bare_taper_course_says_what_its_hoop_costs(int course) {
    TestLang.Init();
    Site site = Stand("tan");
    BlockEntityTunnelDoor door = Hooped(site, irons: course - 1);
    CourseAnswer cost = door.Asks(site.Cell(course), CourseIron.ThinHoop);

    string? line = CourseClick.Info(door, site.Cell(course), null);

    Assert.Equal(IiexLang.TunneldoorHoopcourse, line);
    Told(site, IiexLang.TunneldoorHoopcourse, cost, CourseIron.ThinHoop);
    site.Player.Hold(null);
    site.Restock([site.CommonBrick, Mortar]);
    site.Player.Interact(site.Cell(course), site.Stack(ThinHoop, 2));
    Assert.Equal(64 - cost.Bricks, site.Owned(site.CommonBrick));
    Assert.Equal(64 - cost.Mortar, site.Owned(Mortar));
  }

  // Fails when a chimney at its height still names a course (mutant: raising.Refusal not asked in Info).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_full_chimney_names_no_further_course(bool hooped) {
    TestLang.Init();
    Site site = Stand("tan");
    BlockEntityTunnelDoor door = Built(site, hooped);
    Raise(site, door, hooped, 5);
    Assert.NotNull(CourseClick.Info(door, site.Head, null));

    Raise(site, door, hooped, 1);

    Assert.Null(CourseClick.Info(door, site.Head, null));
  }

  // Fails when any cell of the part names the next course (mutant: the IsHead check out of Info).
  [Theory]
  [InlineData(3)]
  [InlineData(7)]
  [InlineData(8)]
  public void A_bound_course_under_the_head_says_nothing(int course) {
    TestLang.Init();
    Site site = Stand("tan");
    BlockEntityTunnelDoor door = Hooped(site);

    Assert.Null(CourseClick.Info(door, site.Cell(course), null));
  }
}
