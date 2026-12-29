using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lining of the cupola's top part: what the trowel takes for its one course, what it refuses, what a
/// broken part gives back, and what a save and the client read.</summary>
[Collection("RccSettings")]
public class CupolaTopLiningTests {
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Common = "game:burnedbrick-cream";
  private const string Mortar = "game:mortar";
  private const string LinedKey = "lined";

  private static readonly int Last = DefinitionStages.Last(
    BlockCupolaTop.Definitions
  );

  private sealed record Scene(
    TestWorld World,
    TestPlayer Player,
    BlockEntityTunnelDoor Door,
    ItemTrowel Trowel
  ) {
    public BlockPos Cell(int x, int y, int z) =>
      ExOrientation.GlobalPos(
        Door.Pos,
        x,
        y,
        z,
        ExOrientation.AngleFromSide(Door.Block.Variant["side"])
      );

    public void Carry(int bricks, int mortar) {
      Player.ActiveSlot.Itemstack = new ItemStack(Trowel);
      Player.Hotbar[1].Itemstack = new ItemStack(
        World.RegisterItem(Tier1),
        bricks
      );
      Player.Hotbar[2].Itemstack = new ItemStack(
        World.RegisterItem(Mortar),
        mortar
      );
    }

    public (int Bricks, int Mortar, int Uses) Carried =>
      (
        Player.Hotbar[1].StackSize,
        Player.Hotbar[2].StackSize,
        Trowel.GetRemainingDurability(Player.ActiveSlot.Itemstack)
      );

    // The block's own click first, the held item's after it when the block passes, as the game runs them.
    public void Click(BlockPos cell) {
      if (!Player.Interact(cell))
        Player.UseHeld(cell, null, null, null, false, false, 0f);
    }

    public bool TryLine(BlockPos cell, out string failure) =>
      LiningAct.TryLine(World.World, Player.Player, cell, out failure);
  }

  private static Scene Stand(string side, int completed) {
    BreakReturnsTests.Register();
    (int dx, int dz) = side switch {
      "n" => (5, 0),
      "e" => (0, 5),
      "s" => (-5, 0),
      _ => (0, -5),
    };
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockCupolaTop.Definitions("iiex").Single(),
      "iiex:furnace-cupolatop-n",
      completed,
      aim: (_, player, pos, _) =>
        player.Entity.Pos.SetPos(
          pos.X + 0.5 + dx,
          pos.Y + 0.5,
          pos.Z + 0.5 + dz
        )
    );
    var door = (BlockEntityTunnelDoor)world.GetBlockEntity(pos)!;
    Assert.Equal(side, door.Block.Variant["side"]);
    BreakReturnsTests.RegisterPaid(
      world,
      BlockCupolaTop.Definitions("iiex").Single(),
      Last
    );
    world.World.Side.Returns(EnumAppSide.Server);
    player.GameMode = EnumGameMode.Survival;
    var trowel = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-iron"),
      Durability = 100,
    };
    world.Register(trowel);
    return new Scene(world, player, door, trowel);
  }

  public static TheoryData<string, int, int> Clicks() {
    var rows = new TheoryData<string, int, int>();
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      rows.Add(side, -1, -1);
      rows.Add(side, -1, 1);
      rows.Add(side, -2, 0);
      rows.Add(side, 0, 1);
    }
    return rows;
  }

  // Fails when a click on the ring's brick never reaches the trowel, or the course costs other than its four sides
  // (mutant: TunnelDoorVerbs.Brick without the trowel's pass).
  [Theory]
  [MemberData(nameof(Clicks))]
  public void A_click_lines_the_course_for_six_bricks_and_one_mortar(
    string side,
    int x,
    int z
  ) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);

    scene.Click(scene.Cell(x, 0, z));

    Assert.True(scene.Door.IsLined(0));
    Assert.Equal((58, 15, 99), scene.Carried);
  }

  // Fails when the door's cell or a course above the first is lined on (mutant: LiningFurnace.CupolaTop asks the
  // principal's cell).
  [Theory]
  [InlineData("n", 0, 0, 0)]
  [InlineData("e", 0, 0, 0)]
  [InlineData("s", 0, 0, 0)]
  [InlineData("w", 0, 0, 0)]
  [InlineData("n", -1, 1, 1)]
  [InlineData("e", -2, 2, 0)]
  public void The_door_and_the_courses_above_take_no_lining(
    string side,
    int x,
    int y,
    int z
  ) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);
    BlockPos cell = scene.Cell(x, y, z);

    scene.Click(cell);

    Assert.Null(LiningAct.Plan(scene.World.World, cell));
    Assert.False(scene.Door.IsLined(0));
    Assert.Equal((64, 16, 100), scene.Carried);
  }

  // Fails when the course is tinted with other cells than the four beside the bore (mutant: LiningFurnace.CupolaTop
  // leaves out the door's side).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_course_tints_its_four_cells_at_every_turn(string side) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);

    (IReadOnlyList<BlockPos> change, IReadOnlyList<BlockPos> refuse) =
      LiningAct.Preview(
        scene.World.World,
        scene.Player.Player,
        scene.Cell(-1, 0, 1)
      );

    Assert.Empty(refuse);
    Assert.Equal(
      new[]
      {
        scene.Cell(0, 0, 0),
        scene.Cell(-2, 0, 0),
        scene.Cell(-1, 0, -1),
        scene.Cell(-1, 0, 1),
      }.ToHashSet(),
      change.ToHashSet()
    );
  }

  // Fails when the course is lined with a brick or a mortar short, or the refusal takes any (mutants:
  // LiningAct.Affords asks no brick, or no mortar).
  [Theory]
  [InlineData(5, 1)]
  [InlineData(6, 0)]
  public void A_short_pack_is_refused_and_kept(int bricks, int mortar) {
    Scene scene = Stand("e", Last);
    scene.Carry(bricks, mortar);
    BlockPos cell = scene.Cell(-1, 0, 1);

    scene.Click(cell);

    Assert.False(scene.TryLine(cell, out string failure));
    Assert.Equal(LiningAct.ShortCode, failure);
    Assert.Equal((bricks, mortar, 100), scene.Carried);
    Assert.False(scene.Door.IsLined(0));
  }

  // Fails when a lined course is paid for again (mutant: PartLining.Line answers true for a lined course).
  [Fact]
  public void A_lined_course_takes_no_second_lining() {
    Scene scene = Stand("n", Last);
    scene.Carry(64, 16);
    BlockPos cell = scene.Cell(-1, 0, 1);
    scene.Click(cell);

    scene.Click(cell);

    Assert.Equal((58, 15, 99), scene.Carried);
  }

  // Fails when a top short of its last stage is lined (mutant: ILinedPart.CourseAt of BlockEntityTunnelDoor asks no
  // built part).
  [Fact]
  public void An_unfinished_top_takes_no_lining() {
    Scene scene = Stand("n", Last - 1);
    scene.Carry(64, 16);
    BlockPos cell = scene.Cell(-1, 0, 1);

    scene.Click(cell);

    Assert.Null(LiningAct.Plan(scene.World.World, cell));
    Assert.False(scene.TryLine(cell, out string failure));
    Assert.Equal("", failure);
    Assert.False(scene.Door.IsLined(0));
    Assert.Equal((64, 16, 100), scene.Carried);
  }

  // Fails when a broken top gives back other than one refractory brick a lined side, or the lining costs it any of its
  // common brick (mutant: OnBlockBroken without the lining's drops).
  [Theory]
  [InlineData("n", false, 0)]
  [InlineData("n", true, 4)]
  [InlineData("e", true, 4)]
  public void A_broken_top_gives_back_a_brick_for_each_lined_side(
    string side,
    bool lined,
    int bricks
  ) {
    Scene scene = Stand(side, Last);
    foreach (string code in new[] { Tier1, Mortar, Common })
      scene.World.RegisterItem(code);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        scene.Door.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.StoredWildCards["common"] = Common;
    if (lined)
      scene.Door.Line(0);

    scene.World.Accessor.BreakBlock(scene.Door.Pos, scene.Player.Player);

    int Count(string code) =>
      scene
        .World.Drops.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    float ratio = IiexValues.RccBrokenDropsRatio;
    int[] common = [15, 17, 9, 7];
    Assert.Equal(bricks, Count(Tier1));
    Assert.InRange(
      Count(Common),
      common.Sum(n => (int)Math.Floor(n * ratio)),
      common.Sum(n => (int)Math.Ceiling(n * ratio))
    );
  }

  // Fails when a save that names its lining loads with another, a bare finished top included (mutant: PartLining.Read
  // takes every save for one without it).
  [Theory]
  [InlineData("n", false)]
  [InlineData("e", true)]
  public void The_lining_loads_as_it_was_saved(string side, bool lined) {
    Scene scene = Stand(side, Last);
    if (lined)
      scene.Door.Line(0);

    var loaded = (BlockEntityTunnelDoor)scene.World.Reload(scene.Door.Pos)!;

    Assert.True(loaded.IsConstructed);
    Assert.Equal(lined, loaded.IsLined(0));
  }

  // Fails when a top built before the lining was paid apart loads bare, or a half built one loads lined (mutant:
  // LineOldBuild of BlockEntityTunnelDoor asks no built part).
  [Theory]
  [InlineData("n", 0, true)]
  [InlineData("e", 0, true)]
  [InlineData("n", 1, false)]
  [InlineData("e", 1, false)]
  public void An_old_top_loads_lined_only_when_it_was_built(
    string side,
    int missing,
    bool lined
  ) {
    Scene scene = Stand(side, Last - missing);

    var loaded = (BlockEntityTunnelDoor)
      scene.World.Reload(
        scene.Door.Pos,
        tree => tree.RemoveAttribute(LinedKey)
      )!;
    Assert.Equal(lined, loaded.IsLined(0));

    var again = (BlockEntityTunnelDoor)scene.World.Reload(loaded.Pos)!;
    Assert.Equal(lined, again.IsLined(0));
  }

  // Fails when the client does not hear of the lining, or draws the bare brick with it or neither, square, hooped or
  // banded (mutant: DrawnGroups without the lined group).
  [Theory]
  [InlineData("n", CourseIron.None)]
  [InlineData("e", CourseIron.Hoop)]
  [InlineData("w", CourseIron.Band)]
  public void The_client_draws_the_course_lined(string side, CourseIron iron) {
    Scene scene = Stand(side, Last);
    if (iron != CourseIron.None)
      ((ICourseIron)scene.Door).Set(scene.Cell(-1, 0, 1), iron);
    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Door)[0];
    twin.Sync();
    var seen = (BlockEntityTunnelDoor)twin.Twin;
    var block = (BlockCupolaTop)scene.Door.Block;
    Assert.DoesNotContain("BareY5", block.HiddenGroups(seen));
    Assert.DoesNotContain(("LinedY5", 0), block.DrawnGroups(seen));

    scene.Door.Line(0);

    Assert.True(twin.Sync());
    Assert.Contains("BareY5", block.HiddenGroups(seen));
    Assert.Contains(("LinedY5", 0), block.DrawnGroups(seen));
  }
}
