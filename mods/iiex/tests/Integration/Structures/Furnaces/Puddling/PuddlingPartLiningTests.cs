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
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lining of the puddling furnace's hearth part and fire end: the cells and the price of each course, the
/// controls a trowel leaves to the block, what a broken part gives back, and what a save and the client read.</summary>
[Collection("RccSettings")]
public class PuddlingPartLiningTests {
  private const string Hearth = "hearth";
  private const string Firebox = "firebox";
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Red = "game:burnedbrick-red";
  private const string Mortar = "game:mortar";

  // The cells of each course a click lines, in the part's north frame.
  private static readonly Dictionary<(string Part, int Course), Vec3i[]> Asked =
    new() {
      [(Hearth, 1)] = [new(0, 1, -2), new(1, 1, -2), new(1, 1, 0)],
      [(Hearth, 2)] = [new(0, 2, -2), new(1, 2, -2)],
      [(Firebox, 1)] =
      [
        new(-1, 1, -2),
        new(0, 1, -2),
        new(1, 1, -2),
        new(-1, 1, -1),
        new(1, 1, -1),
        new(-1, 1, 0),
        new(1, 1, 0),
      ],
      [(Firebox, 2)] =
      [
        new(-1, 2, -2),
        new(0, 2, -2),
        new(1, 2, -2),
        new(-1, 2, -1),
        new(-1, 2, 0),
        new(0, 2, 0),
        new(1, 2, 0),
      ],
    };

  private static readonly Dictionary<
    (string Part, int Course),
    (int Bricks, int Mortar, int Faces)
  > Price = new() {
    [(Hearth, 1)] = (6, 1, 4),
    [(Hearth, 2)] = (8, 1, 5),
    [(Firebox, 1)] = (14, 2, 9),
    [(Firebox, 2)] = (9, 1, 6),
  };

  private static readonly Dictionary<
    (string Part, int Course),
    string[]
  > Places = new() {
    [(Hearth, 1)] = ["FlueBridge", "BackMid", "TapFront", "Jambs"],
    [(Hearth, 2)] = ["BackHigh", "DoorHead"],
    [(Firebox, 1)] = ["Sill", "Chamber", "Bridge", "Fireplace"],
    [(Firebox, 2)] = ["FireLintel", "ChamberHigh"],
  };

  private static ExBlockDef Def(string part) =>
    part == Hearth
      ? BlockPuddlingHearth.Definitions("iiex").Single()
      : BlockPuddlingFirebox.Definitions("iiex").Single();

  private static int Last(string part) =>
    part == Hearth
      ? DefinitionStages.Last(BlockPuddlingHearth.Definitions)
      : DefinitionStages.Last(BlockPuddlingFirebox.Definitions);

  private static int Lined(object part) =>
    part is BlockEntityPuddlingFurnace furnace
      ? furnace.LinedCourses
      : ((BlockEntityPuddlingFirebox)part).LinedCourses;

  private static string MeshKey(object part) =>
    part is BlockEntityPuddlingFurnace furnace
      ? furnace.MeshKey
      : ((BlockEntityPuddlingFirebox)part).MeshKey;

  private static void LineBy(ILinedPart part, int mask) {
    foreach (int course in part.Lining.Levels)
      if ((mask >> course & 1) == 1)
        part.Line(course);
  }

  private static ItemTrowel Trowel(TestWorld world) {
    var trowel = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-steel"),
      Durability = 100,
    };
    world.Register(trowel);
    return trowel;
  }

  private static void Carry(
    TestWorld world,
    TestPlayer player,
    Item trowel,
    int bricks,
    int mortar
  ) {
    player.ActiveSlot.Itemstack = new ItemStack(trowel);
    player.Hotbar[1].Itemstack = new ItemStack(
      world.RegisterItem(Tier1),
      bricks
    );
    player.Hotbar[2].Itemstack = new ItemStack(
      world.RegisterItem(Mortar),
      mortar
    );
  }

  private static (int Bricks, int Mortar, int Uses) Carried(
    TestPlayer player
  ) =>
    (
      player.Hotbar[1].StackSize,
      player.Hotbar[2].StackSize,
      player.ActiveSlot.Itemstack.Collectible.GetRemainingDurability(
        player.ActiveSlot.Itemstack
      )
    );

  // The block's own click first, the held item's after it when the block passes, as the game runs them.
  private static void Click(
    TestPlayer player,
    BlockPos cell,
    BlockFacing? face = null
  ) {
    if (!player.Interact(cell, face: face))
      player.UseHeld(cell, null, null, face, false, false, 0f);
  }

  private sealed record Scene(
    TestWorld World,
    TestPlayer Player,
    BlockEntity Entity,
    Item Held
  ) {
    public ILinedPart Part => (ILinedPart)Entity;

    public int Lined => PuddlingPartLiningTests.Lined(Entity);

    public BlockPos Cell(Vec3i at) =>
      ExOrientation.GlobalPos(
        Entity.Pos,
        at.X,
        at.Y,
        at.Z,
        ExOrientation.AngleFromSide(Entity.Block.Variant["side"])
      );

    // A click on a control's box in a filler's cell, passed on to the trowel when the block passes it.
    public void Press(Vec3i at, string control) {
      if (
        !((IFillerInteractionTarget)Entity.Block).OnFillerInteractStart(
          World.World,
          Player.Player,
          new BlockSelection {
            Position = Entity.Pos.Copy(),
            SelectionBoxId = control,
          },
          Cell(at)
        )
      )
        Player.UseHeld(Cell(at), null, null, null, false, false, 0f);
    }

    public void Carry(int bricks, int mortar) =>
      PuddlingPartLiningTests.Carry(World, Player, Held, bricks, mortar);
  }

  private static Scene Stand(string part, string side, int missing = 0) {
    BreakReturnsTests.Register();
    ExBlockDef def = Def(part);
    (int dx, int dz) = side switch {
      "n" => (0, 5),
      "e" => (-5, 0),
      "s" => (0, -5),
      _ => (5, 0),
    };
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      def,
      $"iiex:furnace-puddling{part}-n",
      Last(part) - missing,
      carry: stack => {
        if (part == Firebox)
          stack.Attributes.SetString(PartBrick.Key, Red);
      },
      register: world => {
        world.RegisterItem("iiex:trowel-iron");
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
    BreakReturnsTests.RegisterPaid(world, def, Last(part));
    world.World.Side.Returns(EnumAppSide.Server);
    player.GameMode = EnumGameMode.Survival;
    return new Scene(world, player, entity, Trowel(world));
  }

  public static TheoryData<string, string> Turned() {
    var rows = new TheoryData<string, string>();
    foreach (string part in new[] { Hearth, Firebox })
      foreach (string side in new[] { "n", "e", "s", "w" })
        rows.Add(part, side);
    return rows;
  }

  // Fails when a cell asks another course or none, or a course costs other than its own sides (mutant:
  // LiningFurnace.Part leaves the asked cells unturned).
  [Theory]
  [MemberData(nameof(Turned))]
  public void A_click_lines_one_course_from_any_of_its_cells(
    string part,
    string side
  ) {
    foreach (int course in new[] { 1, 2 }) {
      Scene scene = Stand(part, side);
      scene.Carry(64, 16);
      Vec3i[] cells = Asked[(part, course)];
      foreach (Vec3i cell in cells)
        Assert.Equal(
          course,
          LiningAct.Plan(scene.World.World, scene.Cell(cell))?.Course.Y
        );
      var (bricks, mortar, _) = Price[(part, course)];

      Click(scene.Player, scene.Cell(cells[0]), BlockFacing.NORTH);
      Assert.Equal(1 << course, scene.Lined);
      Assert.Equal((64 - bricks, 16 - mortar, 99), Carried(scene.Player));
      Click(scene.Player, scene.Cell(cells[^1]), BlockFacing.SOUTH);

      Assert.Equal(1 << course, scene.Lined);
      Assert.Equal((64 - bricks, 16 - mortar, 99), Carried(scene.Player));
    }
  }

  // Fails when the order of the courses shows in the drawing or the price, or a course undoes the one before it
  // (mutant: PartLining.Line keeps the last course alone).
  [Theory]
  [InlineData("north", "h1 h2 f1 f2")]
  [InlineData("north", "f2 h2 f1 h1")]
  [InlineData("east", "h2 f1 h1 f2")]
  [InlineData("south", "f1 f2 h2 h1")]
  [InlineData("west", "f2 f1 h1 h2")]
  public void Both_parts_are_lined_in_any_order(string side, string order) {
    CasingRig rig = CasingRig.Stand(side);
    rig.Player.GameMode = EnumGameMode.Survival;
    Carry(rig.World, rig.Player, Trowel(rig.World), 64, 16);

    foreach (string act in order.Split(' ')) {
      string part = act[0] == 'h' ? Hearth : Firebox;
      BlockPos principal = part == Hearth ? rig.Furnace.Pos : rig.Fire.Pos;
      Vec3i at = Asked[(part, act[1] - '0')][0];
      BlockPos cell = ExOrientation.GlobalPos(
        principal,
        at.X,
        at.Y,
        at.Z,
        ExOrientation.AngleFromSide(side)
      );
      if (rig.World.GetBlockEntity(cell) == null)
        rig.World.Place(
          cell,
          rig.World.Filler,
          new BlockEntityStructureFiller { Principal = principal.Copy() }
        );
      Assert.True(
        LiningAct.TryLine(rig.World.World, rig.Player.Player, cell, out _),
        act
      );
    }

    CasingRig whole = CasingRig.Stand(side);
    CasingRig.Line(whole.Furnace, whole.FirePart);
    Assert.Equal((64 - 37, 16 - 5, 96), Carried(rig.Player));
    Assert.Equal((0b110, 0b110), (Lined(rig.Furnace), Lined(rig.Fire)));
    Assert.Equal(
      whole.Furnace.DrawnElements().Order(),
      rig.Furnace.DrawnElements().Order()
    );
    Assert.Equal(MeshKey(whole.Furnace), MeshKey(rig.Furnace));
  }

  // Fails when a creative click pays or needs a pack.
  [Theory]
  [InlineData(Hearth)]
  [InlineData(Firebox)]
  public void A_creative_click_lines_and_pays_nothing(string part) {
    Scene scene = Stand(part, "n");
    scene.Player.GameMode = EnumGameMode.Creative;
    scene.Carry(1, 1);

    Click(scene.Player, scene.Cell(Asked[(part, 1)][0]));
    Click(scene.Player, scene.Cell(Asked[(part, 2)][0]));

    Assert.Equal(0b110, scene.Lined);
    Assert.Equal((1, 1, 100), Carried(scene.Player));
  }

  // Fails when a course is lined a brick or a mortar short, or the refusal takes any.
  [Theory]
  [InlineData(Hearth, 1, 5, 1)]
  [InlineData(Hearth, 2, 7, 1)]
  [InlineData(Firebox, 1, 13, 2)]
  [InlineData(Firebox, 1, 14, 1)]
  [InlineData(Firebox, 2, 8, 1)]
  public void Too_little_brick_or_mortar_is_refused_and_kept(
    string part,
    int course,
    int bricks,
    int mortar
  ) {
    Scene scene = Stand(part, "e");
    scene.Carry(bricks, mortar);
    BlockPos cell = scene.Cell(Asked[(part, course)][0]);

    Click(scene.Player, cell);

    Assert.False(
      LiningAct.TryLine(
        scene.World.World,
        scene.Player.Player,
        cell,
        out string failure
      )
    );
    Assert.Equal(LiningAct.ShortCode, failure);
    Assert.Equal((bricks, mortar, 100), Carried(scene.Player));
    Assert.Equal(0, scene.Lined);
  }

  // Fails when a part short of its last stage is lined (mutant: CourseAt of either part asks no built part).
  [Theory]
  [InlineData(Hearth)]
  [InlineData(Firebox)]
  public void An_unfinished_part_takes_no_lining(string part) {
    Scene scene = Stand(part, "n", missing: 1);
    scene.Carry(64, 16);

    foreach (int course in new[] { 1, 2 }) {
      BlockPos cell = scene.Cell(Asked[(part, course)][0]);
      Click(scene.Player, cell);
      Assert.Null(LiningAct.Plan(scene.World.World, cell));
    }

    Assert.Equal(0, scene.Lined);
    Assert.Equal((64, 16, 100), Carried(scene.Player));
  }

  // Fails when a trowel on a door control does not move the leaf (mutant: BlockPuddlingHearth.Doors passes a
  // trowel) or the click lines a course besides.
  [Theory]
  [InlineData(0, 1, "n")]
  [InlineData(0, 2, "n")]
  [InlineData(0, 2, "e")]
  [InlineData(0, 3, "n")]
  [InlineData(1, 2, "n")]
  [InlineData(1, 2, "e")]
  public void A_trowel_on_the_leaf_its_lever_or_chain_moves_the_leaf(
    int x,
    int y,
    string side
  ) {
    Scene scene = Stand(Hearth, side);
    scene.Carry(64, 16);
    var furnace = (BlockEntityPuddlingFurnace)scene.Entity;
    bool open = furnace.MainDoorOpen;

    scene.Press(
      new Vec3i(x, y, 0),
      x == 0 && y < 3
        ? BlockPuddlingHearth.MainDoorControl
        : BlockPuddlingHearth.LeverControl
    );

    Assert.Equal(!open, furnace.MainDoorOpen);
    Assert.Equal(0, scene.Lined);
    Assert.Equal((64, 16, 100), Carried(scene.Player));
  }

  // Fails when a click beside the chain in its cell lines a course (mutant: the chain's cell among the hearth's
  // asked cells).
  [Theory]
  [InlineData("n", false)]
  [InlineData("e", false)]
  [InlineData("n", true)]
  public void A_trowel_on_the_chain_s_cell_lines_nothing(
    string side,
    bool sneak
  ) {
    Scene scene = Stand(Hearth, side);
    scene.Carry(64, 16);
    BlockPos cell = scene.Cell(new Vec3i(1, 2, 0));

    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      scene.Player.Interact(cell, sneak: sneak, face: face);
      scene.Player.UseHeld(cell, null, null, face, sneak, false, 0f);
    }

    Assert.Null(LiningAct.Plan(scene.World.World, cell));
    Assert.Equal(0, scene.Lined);
    Assert.Equal((64, 16, 100), Carried(scene.Player));
  }

  // Fails when a cell of no course is lined (mutant: the firing hole's cell among the fire end's asked cells).
  [Theory]
  [InlineData(Hearth, 0, 0, 0)]
  [InlineData(Hearth, 0, 0, -1)]
  [InlineData(Hearth, 0, 3, 0)]
  [InlineData(Firebox, 0, 1, 0)]
  [InlineData(Firebox, 0, 1, -1)]
  [InlineData(Firebox, 0, 0, 0)]
  public void A_trowel_on_a_cell_of_no_course_lines_nothing(
    string part,
    int x,
    int y,
    int z
  ) {
    Scene scene = Stand(part, "n");
    scene.Carry(64, 16);
    BlockPos cell = scene.Cell(new Vec3i(x, y, z));

    Click(scene.Player, cell);

    Assert.Null(LiningAct.Plan(scene.World.World, cell));
    Assert.Equal(0, scene.Lined);
    Assert.Equal((64, 16, 100), Carried(scene.Player));
  }

  // Fails when the firing hole takes a trowel for fuel or lets it line, or the heat board's cell stops lining.
  [Fact]
  public void The_firing_hole_refuses_a_trowel_and_the_board_s_cell_lines() {
    Scene fire = Stand(Firebox, "n");
    fire.Carry(64, 16);
    fire.Press(new Vec3i(0, 1, 0), BlockPuddlingFirebox.MouthControl);
    fire.Player.ServerPlayer!.Received()
      .SendIngameError(
        "iiex-firebox-notfuel",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
    Assert.Equal(0, fire.Lined);

    Scene hearth = Stand(Hearth, "n");
    hearth.Carry(64, 16);
    hearth.Press(new Vec3i(1, 1, 0), BlockPuddlingHearth.BoardControl);
    Assert.Equal(0b010, hearth.Lined);
  }

  // Fails when a broken part gives back other than one refractory brick a lined side, or the lining costs it any of
  // its own stacks (mutant: BlockBandedBrick.LiningDrops counts the bare courses too).
  [Theory]
  [InlineData(Hearth, 0b010, 4)]
  [InlineData(Hearth, 0b100, 5)]
  [InlineData(Hearth, 0b110, 9)]
  [InlineData(Firebox, 0b010, 9)]
  [InlineData(Firebox, 0b100, 6)]
  [InlineData(Firebox, 0b110, 15)]
  public void A_broken_part_gives_back_a_brick_for_each_lined_side(
    string part,
    int lined,
    int bricks
  ) {
    SortedDictionary<string, int> Broken(int mask) {
      Scene scene = Stand(part, "n");
      BreakReturnsTests.StoreBrickTiers(
        scene.World,
        scene.Entity.Pos,
        Def(part)
      );
      if (scene.Entity is BlockEntityPuddlingFirebox)
        (
          (ExRightClickConstruction)
            ReflectionHelpers.GetField(
              scene.Entity.GetBehavior<ExRightClickConstructable>()!,
              "rcc"
            )!
        ).StoredWildCards[PartBrick.Key] = Red;
      scene.World.World.Rand.Returns(new Random(7));
      LineBy(scene.Part, mask);
      scene.World.Accessor.BreakBlock(scene.Entity.Pos, scene.Player.Player);
      if (part == Firebox)
        Assert.Equal(
          Red,
          Assert
            .Single(scene.World.Drops, s => s.Class == EnumItemClass.Block)
            .Attributes.GetString(PartBrick.Key)
        );
      return new(
        scene
          .World.Drops.GroupBy(s => s.Collectible.Code.ToString())
          .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize))
      );
    }

    SortedDictionary<string, int> bare = Broken(0);
    SortedDictionary<string, int> got = Broken(lined);

    bare[Tier1] = bare.GetValueOrDefault(Tier1) + bricks;
    Assert.Equal(bare, got);
  }

  // Fails when a save that names its lined courses loads with others.
  [Theory]
  [InlineData(Hearth, 0b000)]
  [InlineData(Hearth, 0b010)]
  [InlineData(Hearth, 0b110)]
  [InlineData(Firebox, 0b000)]
  [InlineData(Firebox, 0b100)]
  [InlineData(Firebox, 0b110)]
  public void The_lined_courses_load_as_they_were_saved(string part, int lined) {
    Scene scene = Stand(part, "n");
    LineBy(scene.Part, lined);

    Assert.Equal(lined, Lined(scene.World.Reload(scene.Entity.Pos)!));
  }

  private static string SavedKey(string part) =>
    part == Hearth ? "linedCourses" : "lined";

  // Fails when a part built before the lining was paid apart loads bare, or a half built one loads lined or is lined
  // by its last stage (mutant: PartLining.LineOldBuild asks no built part).
  [Theory]
  [InlineData(Hearth, 0, 0b110)]
  [InlineData(Hearth, 1, 0b000)]
  [InlineData(Firebox, 0, 0b110)]
  [InlineData(Firebox, 1, 0b000)]
  public void An_old_part_loads_lined_only_when_it_was_built(
    string part,
    int missing,
    int lined
  ) {
    Scene scene = Stand(part, "n", missing);

    BlockEntity loaded = scene.World.Reload(
      scene.Entity.Pos,
      tree => tree.RemoveAttribute(SavedKey(part))
    )!;
    Assert.Equal(lined, Lined(loaded));

    CupolaScenes.Finish(loaded);
    Assert.Equal(lined, Lined(scene.World.Reload(loaded.Pos)!));
  }

  // Fails when an old save read by a standing part waits for the next load (mutant: FromTreeAttributes of either part
  // leaves the old build to Initialize).
  [Theory]
  [InlineData(Hearth)]
  [InlineData(Firebox)]
  public void An_old_save_read_by_a_standing_part_lines_it(string part) {
    Scene scene = Stand(part, "n");
    var tree = new TreeAttribute();
    scene.Entity.ToTreeAttributes(tree);
    tree.RemoveAttribute(SavedKey(part));

    scene.Entity.FromTreeAttributes(tree, scene.World.World);

    Assert.Equal(0b110, scene.Lined);
  }

  // Fails when the client does not hear of a lined course (mutant: Line of either part marks nothing dirty) or keeps
  // the mesh it drew bare.
  [Theory]
  [InlineData(Hearth, 1)]
  [InlineData(Hearth, 2)]
  [InlineData(Firebox, 1)]
  [InlineData(Firebox, 2)]
  public void The_client_draws_the_course_lined(string part, int course) {
    Scene scene = Stand(part, "n");
    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Entity)[0];
    twin.Sync();
    string bareKey = MeshKey(twin.Twin);
    scene.Carry(64, 16);

    Click(scene.Player, scene.Cell(Asked[(part, course)][0]));

    Assert.True(twin.Sync());
    Assert.Equal(1 << course, Lined(twin.Twin));
    Assert.NotEqual(bareKey, MeshKey(twin.Twin));
  }

  private static string[] Groups(string part, int lined) =>
    [
      .. (
        part == Hearth
          ? PuddlingHearthLayout.ElementsFor(
            new bool[PuddlingHearthLayout.PigCapacity],
            new int[PuddlingHearthLayout.PigCapacity],
            false,
            0,
            false,
            lined: lined
          )
          : BlockEntityPuddlingFirebox
            .ElementsFor(true, 0, 0, 0, 0, lined)
            .ToArray()
      ).Select(e => e.Split('/')[0]),
    ];

  // Fails when a place is drawn twice, not at all or by the other course's lining, or the shape holds a place no
  // stage draws.
  [Theory]
  [InlineData(Hearth)]
  [InlineData(Firebox)]
  public void Every_place_of_the_shape_is_drawn_bare_or_lined(string part) {
    JObject shape = JObject.Parse(
      System.IO.File.ReadAllText(
        DefinitionGoldens.SolutionRelative(
          $"mods/iiex/assets/iiex/shapes/furnace/puddling{part}.json"
        )
      )
    );
    string[] roots = [.. shape["elements"]!.Select(e => (string)e["name"]!)];
    string[] places =
    [
      .. new[] { 1, 2 }.SelectMany(course => Places[(part, course)]),
    ];
    Assert.Equal(
      places.SelectMany(p => new[] { "Bare" + p, "Lined" + p }).Order(),
      roots.Where(r => r.StartsWith("Bare") || r.StartsWith("Lined")).Order()
    );

    foreach (int lined in new[] { 0b000, 0b010, 0b100, 0b110 })
      Assert.Equal(
        new[] { 1, 2 }
          .SelectMany(course =>
            Places[(part, course)]
              .Select(p => ((lined >> course & 1) == 1 ? "Lined" : "Bare") + p)
          )
          .Order(),
        Groups(part, lined)
          .Where(g => g.StartsWith("Bare") || g.StartsWith("Lined"))
          .Order()
      );
  }

  // Fails when the setup's finish lines one part alone, or a fire end whose stages are unfinished.
  [Theory]
  [InlineData(0b110, 0)]
  [InlineData(0b000, 1)]
  public void The_remaining_lining_is_put_on_every_built_part(
    int fireLined,
    int missing
  ) {
    Scene hearth = Stand(Hearth, "n");
    var furnace = (BlockEntityPuddlingFurnace)hearth.Entity;
    Scene fire = Stand(Firebox, "n", missing);
    BlockPos at = hearth.Cell(PuddlingCasingLayout.FirePrincipal);
    fire.Entity.Pos = at;
    hearth.World.Place(at, fire.Entity.Block, fire.Entity);

    furnace.FitRemaining();

    Assert.Equal((0b110, fireLined), (furnace.LinedCourses, fire.Lined));
  }
}
