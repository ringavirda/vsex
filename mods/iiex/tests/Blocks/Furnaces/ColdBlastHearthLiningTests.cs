using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lining of the cold blast furnace's hearth part: what the trowel takes for each of its two courses,
/// what it refuses, what a broken part gives back, and what a save and the client read.</summary>
[Collection("RccSettings")]
public class ColdBlastHearthLiningTests {
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Tier2 = "game:refractorybrick-fired-tier2";
  private const string Common = "game:burnedbrick-cream";
  private const string Mortar = "game:mortar";
  private const string LinedKey = "lined";

  private static readonly int Last = DefinitionStages.Last(
    BlockColdBlastHearth.Definitions
  );

  private sealed record Scene(
    TestWorld World,
    TestPlayer Player,
    BlockEntityBlastFurnaceCold Furnace,
    ItemTrowel Trowel
  ) {
    public ILinedPart Part => Furnace;

    public BlockPos Cell(int x, int y, int z) =>
      ExOrientation.GlobalPos(
        Furnace.Pos,
        x,
        y,
        z,
        ExOrientation.AngleFromSide(Furnace.Block.Variant["side"])
      );

    public void Carry(int tier1, int mortar, int tier2 = 0) {
      Player.ActiveSlot.Itemstack = new ItemStack(Trowel);
      Put(1, Tier1, tier1);
      Put(2, Mortar, mortar);
      Put(3, Tier2, tier2);
    }

    private void Put(int slot, string code, int count) =>
      Player.Hotbar[slot].Itemstack =
        count == 0 ? null : new ItemStack(World.RegisterItem(code), count);

    public (int Tier1, int Mortar, int Tier2, int Uses) Carried =>
      (
        Player.Hotbar[1].StackSize,
        Player.Hotbar[2].StackSize,
        Player.Hotbar[3].StackSize,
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
    (int dx, int dz) = side == "e" ? (0, 5) : (5, 0);
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      "iiex:furnace-coldblasthearth-n",
      completed,
      aim: (_, player, pos, _) =>
        player.Entity.Pos.SetPos(
          pos.X + 0.5 + dx,
          pos.Y + 0.5,
          pos.Z + 0.5 + dz
        )
    );
    var furnace = (BlockEntityBlastFurnaceCold)world.GetBlockEntity(pos)!;
    Assert.Equal(side, furnace.Block.Variant["side"]);
    BreakReturnsTests.RegisterPaid(
      world,
      BlockColdBlastHearth.Definitions("iiex").Single(),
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

  public static TheoryData<string, int, int, int, int, int, int> Clicks() {
    var rows = new TheoryData<string, int, int, int, int, int, int>();
    foreach (string side in new[] { "n", "e" }) {
      rows.Add(side, 1, 0, 0, 17, 2, 1);
      rows.Add(side, 0, 1, -2, 17, 2, 1);
      rows.Add(side, 2, 1, 0, 17, 2, 1);
      rows.Add(side, 0, 2, 2, 21, 2, 2);
      rows.Add(side, 2, 2, 0, 21, 2, 2);
    }
    return rows;
  }

  // Fails when a course costs other than its own sides, or a click lines the other course
  // (mutant: LiningFurnace.BlastHearth leaves out a floor cell and the tops open to the shaft).
  [Theory]
  [MemberData(nameof(Clicks))]
  public void A_click_lines_one_course_for_its_brick_and_mortar(
    string side,
    int x,
    int y,
    int z,
    int bricks,
    int mortar,
    int course
  ) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);

    scene.Click(scene.Cell(x, y, z));

    Assert.Equal(1 << course, scene.Furnace.LinedCourses);
    Assert.Equal((64 - bricks, 16 - mortar, 0, 99), scene.Carried);
  }

  // Fails when a creative click pays (mutant: LiningAct.TryLine pays in every game mode).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void A_creative_click_lines_and_pays_nothing(string side) {
    Scene scene = Stand(side, Last);
    scene.Player.GameMode = EnumGameMode.Creative;
    scene.Carry(64, 16);

    scene.Click(scene.Cell(0, 1, -2));
    Assert.Equal(0b010, scene.Furnace.LinedCourses);
    scene.Click(scene.Cell(0, 2, -2));

    Assert.Equal(0b110, scene.Furnace.LinedCourses);
    Assert.Equal((64, 16, 0, 100), scene.Carried);
  }

  // Fails when a lined course is paid again (mutant: LiningAct.Plan asks no part whether the course is lined).
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void A_second_click_on_a_course_pays_nothing(int course) {
    Scene scene = Stand("n", Last);
    scene.Carry(64, 16);
    BlockPos cell = scene.Cell(0, course, -2);
    scene.Click(cell);
    var paid = scene.Carried;

    scene.Click(cell);

    Assert.Equal(paid, scene.Carried);
    Assert.Equal(1 << course, scene.Furnace.LinedCourses);
    Assert.False(scene.TryLine(cell, out string failure));
    Assert.Equal(LiningAct.DoneCode, failure);
  }

  // Fails when a course is lined with a brick or a mortar short, or the refusal takes any (mutants:
  // LiningAct.Affords asks no brick, or no mortar).
  [Theory]
  [InlineData(1, 16, 2)]
  [InlineData(1, 17, 1)]
  [InlineData(2, 20, 2)]
  [InlineData(2, 21, 1)]
  public void Too_little_brick_or_mortar_is_refused_and_kept(
    int course,
    int bricks,
    int mortar
  ) {
    Scene scene = Stand("e", Last);
    scene.Carry(bricks, mortar);
    BlockPos cell = scene.Cell(0, course, 2);

    scene.Click(cell);

    Assert.False(scene.TryLine(cell, out string failure));
    Assert.Equal(LiningAct.ShortCode, failure);
    Assert.Equal((bricks, mortar, 0, 100), scene.Carried);
    Assert.Equal(0, scene.Furnace.LinedCourses);
  }

  // Fails when the last brick or mortar of an exact pack is refused, or a higher tier is paid before a lower one.
  [Fact]
  public void An_exact_pack_of_two_tiers_lines_the_course() {
    Scene scene = Stand("n", Last);
    scene.Carry(10, 2, tier2: 8);

    scene.Click(scene.Cell(0, 1, -2));

    Assert.Equal(0b010, scene.Furnace.LinedCourses);
    Assert.Equal((0, 0, 1, 99), scene.Carried);
  }

  // Fails when the cells tinted are not the turned hearth's own (mutant: HearthLining takes the row of the north turn).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void The_first_course_tints_the_floor_and_both_taps(string side) {
    Scene scene = Stand(side, Last);
    scene.Carry(64, 16);

    (IReadOnlyList<BlockPos> change, IReadOnlyList<BlockPos> refuse) =
      LiningAct.Preview(
        scene.World.World,
        scene.Player.Player,
        scene.Cell(0, 1, -2)
      );

    Assert.Empty(refuse);
    Assert.Equal(11, change.Count);
    Assert.Contains(scene.Furnace.IronHole.Pos, change);
    Assert.Contains(scene.Furnace.SlagHole.Pos, change);
    foreach (int x in new[] { -1, 0, 1 })
      Assert.Contains(scene.Cell(x, 0, 0), change);
  }

  // Fails when a hearth short of its last stage is lined (mutant: CourseAt asks no built part).
  [Fact]
  public void An_unfinished_hearth_takes_no_lining() {
    Scene scene = Stand("n", Last - 1);
    scene.Carry(64, 16);

    foreach (int y in new[] { 0, 1, 2 }) {
      BlockPos cell = scene.Cell(y == 0 ? 1 : 0, y, y == 0 ? 0 : -2);
      scene.Click(cell);
      Assert.Null(LiningAct.Plan(scene.World.World, cell));
      Assert.False(scene.TryLine(cell, out string failure));
      Assert.Equal("", failure);
    }

    Assert.Equal(0, scene.Furnace.LinedCourses);
    Assert.Equal((64, 16, 0, 100), scene.Carried);
  }

  // Fails when a broken hearth gives back other than one refractory brick a lined side, or the lining costs it any of
  // its common brick (mutant: BlockColdBlastHearth.GetDrops counts a bare course).
  [Theory]
  [InlineData("n", 0b000, 0)]
  [InlineData("n", 0b010, 11)]
  [InlineData("e", 0b100, 14)]
  [InlineData("e", 0b110, 25)]
  public void A_broken_hearth_gives_back_a_brick_for_each_lined_side(
    string side,
    int lined,
    int bricks
  ) {
    Scene scene = Stand(side, Last);
    foreach (string code in new[] { Tier1, Mortar, Common })
      scene.World.RegisterItem(code);
    foreach (int course in scene.Part.Lining.Levels)
      if ((lined >> course & 1) == 1)
        scene.Part.Line(course);

    scene.World.Accessor.BreakBlock(scene.Furnace.Pos, scene.Player.Player);

    int Count(string code) =>
      scene
        .World.Drops.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    float ratio = IiexValues.RccBrokenDropsRatio;
    int[] common = [48, 57, 2, 2, 2, 2];
    Assert.Equal(bricks, Count(Tier1));
    Assert.InRange(
      Count(Common),
      common.Sum(n => (int)Math.Floor(n * ratio)),
      common.Sum(n => (int)Math.Ceiling(n * ratio))
    );
  }

  // Fails when a save that names its lined courses loads with others (mutant: FromTreeAttributes takes a save with the
  // lined courses for one without).
  [Theory]
  [InlineData("n", 0b000)]
  [InlineData("n", 0b010)]
  [InlineData("e", 0b100)]
  [InlineData("e", 0b110)]
  public void The_lined_courses_load_as_they_were_saved(string side, int lined) {
    Scene scene = Stand(side, Last);
    foreach (int course in scene.Part.Lining.Levels)
      if ((lined >> course & 1) == 1)
        scene.Part.Line(course);

    var loaded = (BlockEntityBlastFurnaceCold)
      scene.World.Reload(scene.Furnace.Pos)!;

    Assert.True(loaded.IsConstructed);
    Assert.Equal(lined, loaded.LinedCourses);
  }

  // Fails when a hearth built before the lining was paid apart loads bare, or a half built one loads lined
  // (mutants: as above; LineOldBuild asks no built part).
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

    var loaded = (BlockEntityBlastFurnaceCold)
      scene.World.Reload(
        scene.Furnace.Pos,
        tree => tree.RemoveAttribute(LinedKey)
      )!;
    Assert.Equal(lined, loaded.LinedCourses);

    var again = (BlockEntityBlastFurnaceCold)scene.World.Reload(loaded.Pos)!;
    Assert.Equal(lined, again.LinedCourses);
  }

  private static readonly Dictionary<int, string[]> Drawn = new() {
    [1] = ["Floor", "Course1", "SlagTap", "IronTap"],
    [2] = ["Course2", "BackStone", "Timpstone"],
  };

  // Fails when the client does not hear of a lined course or draws it bare (mutant: Line marks nothing dirty).
  [Theory]
  [InlineData("n", 1)]
  [InlineData("e", 2)]
  public void The_client_draws_the_course_lined(string side, int course) {
    Scene scene = Stand(side, Last);
    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Furnace)[0];
    twin.Sync();
    var seen = (BlockEntityBlastFurnaceCold)twin.Twin;
    string bareKey = seen.MeshKey;
    Assert.All(
      Drawn.Values.SelectMany(g => g),
      g => Assert.Contains($"Bare{g}/*", seen.DrawnElements())
    );
    scene.Carry(64, 16);

    scene.Click(scene.Cell(0, course, -2));

    Assert.True(twin.Sync());
    Assert.Equal(1 << course, seen.LinedCourses);
    Assert.NotEqual(bareKey, seen.MeshKey);
    foreach ((int y, string[] groups) in Drawn)
      foreach (string g in groups) {
        Assert.Contains(
          (y == course ? "Lined" : "Bare") + g + "/*",
          seen.DrawnElements()
        );
        Assert.DoesNotContain(
          (y == course ? "Bare" : "Lined") + g + "/*",
          seen.DrawnElements()
        );
      }
  }
}
