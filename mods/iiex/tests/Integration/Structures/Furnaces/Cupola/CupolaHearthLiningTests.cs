using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lining of the cupola's hearth part: what the trowel takes for each of its two courses, what it
/// refuses, when the furnace forms, what a broken part gives back, and what a save and the client read.</summary>
[Collection("RccSettings")]
public class CupolaHearthLiningTests {
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Common = "game:burnedbrick-cream";
  private const string Mortar = "game:mortar";
  private const string LinedKey = "lined";

  private static readonly int Last = DefinitionStages.Last(
    BlockCupolaHearth.Definitions
  );

  private sealed record Scene(
    TestWorld World,
    TestPlayer Player,
    BlockEntityCupolaFurnace Furnace,
    ItemTrowel Trowel
  ) {
    public BlockPos Cell(int x, int y, int z) =>
      ExOrientation.GlobalPos(
        Furnace.Pos,
        x,
        y,
        z,
        ExOrientation.AngleFromSide(Furnace.Block.Variant["side"])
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
      "n" => (-5, 0),
      "e" => (0, -5),
      "s" => (5, 0),
      _ => (0, 5),
    };
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockCupolaHearth.Definitions("iiex").Single(),
      "iiex:furnace-cupolahearth-n",
      completed,
      aim: (_, player, pos, _) =>
        player.Entity.Pos.SetPos(
          pos.X + 0.5 + dx,
          pos.Y + 0.5,
          pos.Z + 0.5 + dz
        )
    );
    var furnace = (BlockEntityCupolaFurnace)world.GetBlockEntity(pos)!;
    Assert.Equal(side, furnace.Block.Variant["side"]);
    BreakReturnsTests.RegisterPaid(
      world,
      BlockCupolaHearth.Definitions("iiex").Single(),
      Last
    );
    world.World.Side.Returns(EnumAppSide.Server);
    player.GameMode = EnumGameMode.Survival;
    var trowel = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-iron"),
      Durability = 100,
    };
    world.Register(trowel);
    return new Scene(world, player, furnace, trowel);
  }

  public static TheoryData<string, int, int, int, int> Clicks() {
    var rows = new TheoryData<string, int, int, int, int>();
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      rows.Add(side, 1, 0, 0, 1);
      rows.Add(side, -1, 1, 0, 1);
      rows.Add(side, 0, 1, 1, 1);
      rows.Add(side, 0, 2, -1, 2);
      rows.Add(side, 1, 2, 0, 2);
    }
    return rows;
  }

  // Fails when a click asks the other course, or a course costs other than its four sides (mutants: PartLining.CourseAt
  // answers no course for the lowest level; LiningFurnace.CupolaHearths takes a floor cell).
  [Theory]
  [MemberData(nameof(Clicks))]
  public void A_click_lines_one_course_for_six_bricks_and_one_mortar(
    string side,
    int x,
    int y,
    int z,
    int course
  ) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);

    scene.Click(scene.Cell(x, y, z));

    Assert.Equal(1 << course, scene.Furnace.LinedCourses);
    Assert.Equal((58, 15, 99), scene.Carried);
  }

  // Fails when a course is tinted with other cells than the four beside the bore (mutant: LiningFurnace.CupolaHearths
  // takes a floor cell).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_course_tints_its_four_cells_at_every_turn(string side) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);

    foreach (int y in new[] { 1, 2 }) {
      (IReadOnlyList<BlockPos> change, IReadOnlyList<BlockPos> refuse) =
        LiningAct.Preview(
          scene.World.World,
          scene.Player.Player,
          scene.Cell(0, y, 1)
        );

      Assert.Empty(refuse);
      Assert.Equal(
        new[]
        {
          scene.Cell(-1, y, 0),
          scene.Cell(1, y, 0),
          scene.Cell(0, y, -1),
          scene.Cell(0, y, 1),
        }.ToHashSet(),
        change.ToHashSet()
      );
    }
  }

  // Fails when a course is lined with a brick or a mortar short, or the refusal takes any (mutants:
  // LiningAct.Affords asks no brick, or no mortar).
  [Theory]
  [InlineData(1, 5, 1)]
  [InlineData(2, 5, 1)]
  [InlineData(1, 6, 0)]
  [InlineData(2, 6, 0)]
  public void A_short_pack_is_refused_and_kept(
    int course,
    int bricks,
    int mortar
  ) {
    Scene scene = Stand("e", Last);
    scene.Carry(bricks, mortar);
    BlockPos cell = scene.Cell(0, course, 1);

    scene.Click(cell);

    Assert.False(scene.TryLine(cell, out string failure));
    Assert.Equal(LiningAct.ShortCode, failure);
    Assert.Equal((bricks, mortar, 100), scene.Carried);
    Assert.Equal(0, scene.Furnace.LinedCourses);
  }

  // Fails when a hearth short of its last stage is lined (mutant: CourseAt asks no built part).
  [Fact]
  public void An_unfinished_hearth_takes_no_lining() {
    Scene scene = Stand("n", Last - 1);
    scene.Carry(64, 16);

    foreach (int y in new[] { 0, 1, 2 }) {
      BlockPos cell = scene.Cell(0, y, 1);
      scene.Click(cell);
      Assert.Null(LiningAct.Plan(scene.World.World, cell));
      Assert.False(scene.TryLine(cell, out string failure));
      Assert.Equal("", failure);
    }

    Assert.Equal(0, scene.Furnace.LinedCourses);
    Assert.Equal((64, 16, 100), scene.Carried);
  }

  // Fails when a broken hearth gives back other than one refractory brick a lined side, or the lining costs it any of
  // its common brick (mutant: OnBlockBroken counts a bare course).
  [Theory]
  [InlineData("n", 0b000, 0)]
  [InlineData("n", 0b010, 4)]
  [InlineData("e", 0b100, 4)]
  [InlineData("e", 0b110, 8)]
  public void A_broken_hearth_gives_back_a_brick_for_each_lined_side(
    string side,
    int lined,
    int bricks
  ) {
    Scene scene = Stand(side, Last);
    foreach (string code in new[] { Tier1, Mortar, Common })
      scene.World.RegisterItem(code);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        scene.Furnace.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.StoredWildCards["common"] = Common;
    foreach (int course in new[] { 1, 2 })
      if ((lined >> course & 1) == 1)
        scene.Furnace.Line(course);

    scene.World.Accessor.BreakBlock(scene.Furnace.Pos, scene.Player.Player);

    int Count(string code) =>
      scene
        .World.Drops.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    float ratio = IiexValues.RccBrokenDropsRatio;
    int[] common = [18, 14, 2, 12, 4];
    Assert.Equal(bricks, Count(Tier1));
    Assert.InRange(
      Count(Common),
      common.Sum(n => (int)Math.Floor(n * ratio)),
      common.Sum(n => (int)Math.Ceiling(n * ratio))
    );
  }

  // Fails when a save that names its lined courses loads with others, a bare finished hearth among them (mutant:
  // PartLining.Read takes every save for one without them).
  [Theory]
  [InlineData("n", 0b000)]
  [InlineData("n", 0b010)]
  [InlineData("e", 0b100)]
  [InlineData("e", 0b110)]
  public void The_lined_courses_load_as_they_were_saved(string side, int lined) {
    Scene scene = Stand(side, Last);
    foreach (int course in new[] { 1, 2 })
      if ((lined >> course & 1) == 1)
        scene.Furnace.Line(course);

    var loaded = (BlockEntityCupolaFurnace)
      scene.World.Reload(scene.Furnace.Pos)!;

    Assert.True(loaded.IsConstructed);
    Assert.Equal(lined, loaded.LinedCourses);
  }

  // Fails when a hearth built before the lining was paid apart loads bare, or a half built one loads lined (mutants:
  // PartLining.Read notes no old save; LineOldBuild asks no built part).
  [Theory]
  [InlineData("n", 0, 0b110)]
  [InlineData("e", 0, 0b110)]
  [InlineData("n", 1, 0b000)]
  [InlineData("e", 1, 0b000)]
  public void An_old_hearth_loads_lined_only_when_it_was_built(
    string side,
    int missing,
    int lined
  ) {
    Scene scene = Stand(side, Last - missing);

    var loaded = (BlockEntityCupolaFurnace)
      scene.World.Reload(
        scene.Furnace.Pos,
        tree => tree.RemoveAttribute(LinedKey)
      )!;
    Assert.Equal(lined, loaded.LinedCourses);

    var again = (BlockEntityCupolaFurnace)scene.World.Reload(loaded.Pos)!;
    Assert.Equal(lined, again.LinedCourses);
  }

  private static readonly Dictionary<int, string[]> Drawn = new() {
    [1] = ["Course1", "IronTap"],
    [2] = ["Course2", "Tuyeres"],
  };

  // Fails when the client does not hear of a lined course or draws the other one lined, square or hooped (mutants: Line
  // marks nothing dirty; the courses of LiningGroups swapped; MeshKey drops the lined courses).
  [Theory]
  [InlineData("n", 1, false)]
  [InlineData("e", 2, false)]
  [InlineData("s", 1, true)]
  [InlineData("w", 2, true)]
  public void The_client_draws_the_course_lined(
    string side,
    int course,
    bool hooped
  ) {
    Scene scene = Stand(side, Last);
    if (hooped)
      for (int y = 0; y < CupolaHearthLayout.IronCourses; y++)
        ((ICourseIron)scene.Furnace).Set(
          scene.Furnace.Pos.UpCopy(y),
          CourseIron.Hoop
        );
    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Furnace)[0];
    twin.Sync();
    var seen = (BlockEntityCupolaFurnace)twin.Twin;
    string bareKey = seen.MeshKey;
    Assert.All(
      Drawn.Values.SelectMany(g => g),
      g => Assert.Contains($"Bare{g}/*", seen.DrawnElements())
    );
    scene.Carry(64, 16);

    scene.Click(scene.Cell(0, course, 1));

    Assert.True(twin.Sync());
    Assert.Equal(1 << course, seen.LinedCourses);
    Assert.NotEqual(bareKey, seen.MeshKey);
    string[] drawn = seen.DrawnElements();
    foreach ((int y, string[] groups) in Drawn) {
      Assert.Contains((hooped ? "Round" : "Square") + $"Y{y}/*", drawn);
      foreach (string g in groups) {
        Assert.Contains((y == course ? "Lined" : "Bare") + g + "/*", drawn);
        Assert.DoesNotContain(
          (y == course ? "Bare" : "Lined") + g + "/*",
          drawn
        );
      }
    }
  }

  // Fails when the furnace forms with a course of its hearth part, its stack or its top part still bare, or its line
  // counts a part's courses out (mutants: UnfinishedReason asks no part; ToLineText leaves out a part's courses).
  [Fact]
  public void The_furnace_forms_once_all_five_courses_are_lined() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityCupolaFurnace furnace = rig.Furnace;
    int[] stack = [.. LiningFurnace.Cupola.Levels];
    var faces = stack.ToDictionary(
      y => y,
      y => rig.World.GetBlock(rig.Structure.Cell(0, y, 1))
    );
    var bare = TestBlocks.Configure(
      new BlockHoopedBrick(),
      "iiex:hoopedbrick-face-red-n",
      90,
      ("side", "n")
    );
    void Lay(int y, Block block) {
      foreach (LiningCell c in LiningFurnace.Cupola.CellsOf(y))
        rig.Structure.Occupy(
          rig.Structure.Cell(c.Pos.X, c.Pos.Y, c.Pos.Z),
          block
        );
    }
    void Bare(BlockEntity part) {
      var tree = new TreeAttribute();
      part.ToTreeAttributes(tree);
      tree.SetInt(LinedKey, 0);
      part.FromTreeAttributes(tree, rig.World.World);
    }
    void Check(int left) {
      rig.World.AdvanceBlockEntityTime(3000);
      Assert.Equal(left == 0, furnace.StructureComplete);
      string info = furnace.InfoText(null, false);
      if (left > 0)
        Assert.Contains($"toline {left}/5", info);
      else
        Assert.DoesNotContain("toline", info);
    }

    TestLang
      .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
      .Returns(ci => "toline " + string.Join('/', ci.Arg<object[]>()));
    try {
      Check(0);
      Bare(furnace);
      Check(2);
      Bare(rig.Door!);
      Check(3);
      foreach (int y in stack)
        Lay(y, bare);
      Check(5);

      foreach (int y in stack)
        Lay(y, faces[y]);
      Check(3);
      rig.Door!.Line(0);
      Check(2);
      furnace.Line(2);
      Check(1);
      furnace.Line(1);
      Check(0);
      Lay(stack[0], bare);
      Check(1);
    } finally {
      TestLang
        .Service.Get("iiex:bf-info-toline", Arg.Any<object[]>())
        .Returns("iiex:bf-info-toline");
    }
  }
}
