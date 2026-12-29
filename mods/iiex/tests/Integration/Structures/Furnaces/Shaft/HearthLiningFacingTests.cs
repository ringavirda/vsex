using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lining of every hearth part at each of its four facings, and the trowel on a tap-hole's cell.</summary>
[Collection("RccSettings")]
public class HearthLiningFacingTests {
  private const string Cupola = "cupola";
  private const string Blast = "blast";
  private const string Hearth = "hearth";
  private const string Firebox = "firebox";
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Common = "game:burnedbrick-cream";
  private const string Red = "game:burnedbrick-red";
  private const string Mortar = "game:mortar";

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  // Each course's asked cell in the part's north frame, and its price.
  private static readonly Dictionary<
    string,
    (Vec3i At, int Bricks, int Mortar, int Faces)[]
  > Courses = new() {
    [Cupola] = [(new(0, 1, 1), 6, 1, 4), (new(0, 2, -1), 6, 1, 4)],
    [Blast] = [(new(0, 1, -2), 17, 2, 11), (new(0, 2, 2), 21, 2, 14)],
    [Hearth] = [(new(0, 1, -2), 6, 1, 4), (new(0, 2, -2), 8, 1, 5)],
    [Firebox] = [(new(0, 1, -2), 14, 2, 9), (new(0, 2, -2), 9, 1, 6)],
  };

  private sealed record Scene(
    TestWorld World,
    TestPlayer Player,
    BlockEntity Entity,
    ItemTrowel Trowel
  ) {
    public ILinedPart Part => (ILinedPart)Entity;

    public int Lined => Part.Lining.Levels.Where(Part.IsLined).Sum(y => 1 << y);

    public BlockPos Cell(Vec3i at) =>
      ExOrientation.GlobalPos(
        Entity.Pos,
        at.X,
        at.Y,
        at.Z,
        ExOrientation.AngleFromSide(Entity.Block.Variant["side"])
      );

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
  }

  private static ExBlockDef Def(string part) =>
    (
      part switch {
        Cupola => BlockCupolaHearth.Definitions("iiex"),
        Blast => BlockColdBlastHearth.Definitions("iiex"),
        Hearth => BlockPuddlingHearth.Definitions("iiex"),
        _ => BlockPuddlingFirebox.Definitions("iiex"),
      }
    ).Single();

  private static string Code(string part) =>
    part switch {
      Cupola => "iiex:furnace-cupolahearth-n",
      Blast => "iiex:furnace-coldblasthearth-n",
      _ => $"iiex:furnace-puddling{part}-n",
    };

  // Where the player stands from the part to place it facing side.
  private static (int X, int Z) Stance(string part, string side) {
    (int X, int Z)[] ring = [(-5, 0), (0, -5), (5, 0), (0, 5)];
    int first = part switch {
      Cupola => 0,
      Blast => 2,
      _ => 3,
    };
    return ring[(first + Array.IndexOf(Sides, side)) % 4];
  }

  private static Scene Stand(string part, string side) {
    BreakReturnsTests.Register();
    ExBlockDef def = Def(part);
    int last = def.ToJson()["entityBehaviors"] is null
      ? 0
      : DefinitionStages.Last(_ => [def]);
    (int dx, int dz) = Stance(part, side);
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      def,
      Code(part),
      last,
      carry: stack => {
        if (part == Firebox)
          stack.Attributes.SetString(PartBrick.Key, Red);
      },
      register: world => {
        world.RegisterItem(Tier1).VariantStrict["type"] = "tier1";
        world.RegisterItem(Red);
      },
      aim: (_, player, pos, _) =>
        player.Entity.Pos.SetPos(
          pos.X + 0.5 + dx,
          pos.Y + 0.5,
          pos.Z + 0.5 + dz
        )
    );
    BlockEntity entity = world.GetBlockEntity(pos)!;
    Assert.Equal(side, entity.Block.Variant["side"]);
    BreakReturnsTests.RegisterPaid(world, def, last);
    world.World.Side.Returns(EnumAppSide.Server);
    player.GameMode = EnumGameMode.Survival;
    var trowel = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-iron"),
      Durability = 100,
    };
    world.Register(trowel);
    player.ActiveSlot.Itemstack = new ItemStack(trowel);
    player.Hotbar[1].Itemstack = new ItemStack(world.RegisterItem(Tier1), 64);
    player.Hotbar[2].Itemstack = new ItemStack(world.RegisterItem(Mortar), 16);
    return new Scene(world, player, entity, trowel);
  }

  private static int BrokenBricks(Scene scene, string part) {
    if (part is Hearth or Firebox)
      BreakReturnsTests.StoreBrickTiers(
        scene.World,
        scene.Entity.Pos,
        Def(part)
      );
    if (part is Cupola or Firebox) {
      var rcc = (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          scene.Entity.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!;
      if (part == Cupola) {
        scene.World.RegisterItem(Common);
        rcc.StoredWildCards["common"] = Common;
      } else
        rcc.StoredWildCards[PartBrick.Key] = Red;
    }
    scene.World.World.Rand.Returns(new Random(7));
    scene.World.Accessor.BreakBlock(scene.Entity.Pos, scene.Player.Player);
    return scene
      .World.Drops.Where(s => s.Collectible.Code.ToString() == Tier1)
      .Sum(s => s.StackSize);
  }

  public static TheoryData<string, string> Turned() {
    var rows = new TheoryData<string, string>();
    foreach (string part in Courses.Keys)
      foreach (string side in Sides)
        rows.Add(part, side);
    return rows;
  }

  // Fails when a turned part lines no course or another one from its asked cell, takes another bill, or gives back
  // other than a brick a lined side when broken (mutant: BlockBandedBrick.LiningDrops counts the first course alone).
  [Theory]
  [MemberData(nameof(Turned))]
  public void Every_course_is_lined_billed_and_given_back(
    string part,
    string side
  ) {
    int bare = BrokenBricks(Stand(part, side), part);
    Scene scene = Stand(part, side);
    (int bricks, int mortar, int uses, int lined, int faces) = (
      64,
      16,
      100,
      0,
      0
    );

    for (int i = 0; i < Courses[part].Length; i++) {
      var course = Courses[part][i];
      scene.Click(scene.Cell(course.At));
      bricks -= course.Bricks;
      mortar -= course.Mortar;
      uses--;
      lined |= 1 << (i + 1);
      faces += course.Faces;

      Assert.Equal(lined, scene.Lined);
      Assert.Equal((bricks, mortar, uses), scene.Carried);
    }

    Assert.Equal(bare + faces, BrokenBricks(scene, part));
  }

  public static TheoryData<string, string> TurnedShafts() {
    var rows = new TheoryData<string, string>();
    foreach (string part in new[] { Cupola, Blast })
      foreach (string side in Sides)
        rows.Add(part, side);
    return rows;
  }

  // Fails when a cell of a turned shaft hearth asks another course than its level's (mutant: LiningFurnace.HearthPart
  // leaves its asked cells unturned).
  [Theory]
  [MemberData(nameof(TurnedShafts))]
  public void Every_cell_of_a_shaft_hearth_asks_the_course_of_its_level(
    string part,
    string side
  ) {
    Scene scene = Stand(part, side);
    IReadOnlyList<FillerCellSpec> footprint =
      part == Cupola
        ? BlockCupolaHearth.Footprint
        : BlockColdBlastHearth.Footprint;

    foreach (
      Vec3i at in footprint
        .Select(c => new Vec3i(c.X, c.Y, c.Z))
        .Prepend(new Vec3i(0, 0, 0))
    )
      Assert.Equal(
        at.Y switch {
          0 or 1 => 1,
          2 => 2,
          _ => (int?)null,
        },
        LiningAct.Plan(scene.World.World, scene.Cell(at))?.Course.Y
      );
  }

  public static TheoryData<string, string, int, bool> TapCells() {
    var rows = new TheoryData<string, string, int, bool>();
    foreach (
      (string part, int x) in new[] { (Cupola, -1), (Blast, 2), (Blast, -2) }
    )
      foreach (string side in Sides)
        foreach (bool plugged in new[] { false, true })
          rows.Add(part, side, x, plugged);
    return rows;
  }

  // Fails when a tap-hole keeps a trowel's click on its tinted cell (mutants: FurnaceTapVerbs.Answer takes any held
  // item at an open tap; it takes any but the rabble at a plugged one).
  [Theory]
  [MemberData(nameof(TapCells))]
  public void A_trowel_on_a_tap_hole_s_cell_lines_its_course(
    string part,
    string side,
    int x,
    bool plugged
  ) {
    Scene scene = Stand(part, side);
    BlockPos cell = scene.Cell(new Vec3i(x, 1, 0));
    FurnaceTapHole hole = scene.Entity is BlockEntityCupolaFurnace cupola
      ? cupola.HoleAt(cell)!
      : ((BlockEntityBlastFurnaceCold)scene.Entity).HoleAt(cell)!;
    hole.SetPlugged(plugged);
    Assert.Contains(
      cell,
      LiningAct.Preview(scene.World.World, scene.Player.Player, cell).Change
    );

    scene.Click(cell);

    Assert.Equal(1 << 1, scene.Lined);
    Assert.Equal(64 - Courses[part][0].Bricks, scene.Carried.Bricks);
    Assert.Equal(plugged, hole.IsPlugged);
  }
}
