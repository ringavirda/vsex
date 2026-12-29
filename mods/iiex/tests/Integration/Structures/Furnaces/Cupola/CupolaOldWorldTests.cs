using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A cupola top saved by a world with the older top: four courses of fire brick, a hoops stage and a
/// hat stage.</summary>
[Collection("RccSettings")]
public class CupolaOldWorldTests {
  private const string Fire = "game:burnedbrick-fire";
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Red = "game:burnedbrick-red";
  private const string Charge = "game:coke";

  private static readonly BlockPos At = new(8, 16, 8, 0);

  private static readonly string[] OldStages =
  [
    "frame",
    "first-course",
    "second-course",
    "third-course",
    "fourth-course",
    "hoops",
    "hat",
    "door",
  ];

  // What each old stage reads as: the stage, the hoop mask and the cap.
  private static readonly (string Stage, int Hoops, bool Cap)[] Read =
  [
    ("frame", 0, false),
    ("first-course", 0, false),
    ("second-course", 0, false),
    ("third-course", 0, false),
    ("fourth-course", 0, false),
    ("fourth-course", 15, false),
    ("fourth-course", 15, true),
    ("charging-door", 15, true),
  ];

  private static ExBlockDef Def => BlockCupolaTop.Definitions("iiex").Single();

  public static IEnumerable<object[]> Alone() =>
    from stage in Enumerable.Range(0, OldStages.Length)
    from named in new[] { false, true }
    select new object[] { stage, named };

  private static ExRightClickConstructable Construction(
    TestWorld world,
    BlockEntityTunnelDoor door
  ) {
    var properties = new JsonObject(
      DefinitionLayouts.Resolved(Def)["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == nameof(ExRightClickConstructable)
      )["properties"]!
    );
    var construction = new ExRightClickConstructable(door) {
      properties = properties,
    };
    construction.Initialize(world.Api, properties);
    return construction;
  }

  // Gives the door the top's real construction in place of whatever it has.
  private static BlockEntityTunnelDoor Real(
    TestWorld world,
    BlockEntityTunnelDoor door
  ) {
    ReflectionHelpers.SetField(
      door,
      "Behaviors",
      new List<BlockEntityBehavior> { Construction(world, door) }
    );
    return door;
  }

  // The tree an older world saved for a top at `stage`: no irons, cap, growth or brick kind, and four brick
  // keys, the last three fire brick. The door stands open over a loaded tank and a tally.
  private static TreeAttribute OldTree(
    TestWorld world,
    Block block,
    int stage,
    bool named = true
  ) {
    var door = Real(
      world,
      new BlockEntityTunnelDoor { Pos = At.Copy(), Block = block }
    );
    door.Api = world.Api;
    ReflectionHelpers.SetField(
      door,
      "_tank",
      new ItemStack(world.RegisterItem(Charge), 37)
    );
    ReflectionHelpers.SetField(door, "_droppedBurden", 3);
    ReflectionHelpers.SetField(door, "_tipped", 2);
    var tree = new TreeAttribute();
    door.ToTreeAttributes(tree);
    foreach (
      string key in new[] { "hoops", "bands", "cap", "courses", "grown" }
    )
      tree.RemoveAttribute(key);
    tree.SetBool(BlockEntityTunnelDoor.OpenKey, true);
    tree.SetInt("currentStage", stage);
    if (named)
      tree.SetString("currentStageName", OldStages[stage]);
    else
      tree.RemoveAttribute("currentStageName");
    var wildcards = new TreeAttribute();
    if (stage >= 1)
      wildcards.SetString("brick1", "tier1");
    for (int course = 2; course <= System.Math.Min(stage, 4); course++)
      wildcards.SetString($"brick{course}", Fire);
    tree["wildcards"] = wildcards;
    return tree;
  }

  private static TreeAttribute Saved(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree;
  }

  private static BlockPos Further(BlockEntityTunnelDoor door) =>
    ExOrientation.GlobalPos(
      door.Pos,
      -1,
      3,
      0,
      ((BlockShaftTop)door.Block).StructureAngle
    );

  private static bool Linked(TestWorld world, BlockEntityTunnelDoor door) =>
    world.Accessor.GetBlockEntity(Further(door))
      is BlockEntityStructureFiller filler
    && door.Pos.Equals(filler.Principal);

  private static void RegisterFiller(TestWorld world) {
    world.Register(world.Filler);
    world.RegisterBlockEntityFactory(
      "test.Filler",
      () => new BlockEntityStructureFiller()
    );
    world.Filler.EntityClass = "test.Filler";
  }

  private static (TestWorld World, BlockEntityTunnelDoor Door) Stand(
    string side = "n"
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    RegisterFiller(world);
    world.RegisterItem("game:mortar");
    var block = new BlockCupolaTop();
    TestBlocks.Configure(
      block,
      $"iiex:furnace-cupolatop-{side}",
      80,
      ("side", side)
    );
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(Def)["attributes"]!
    );
    var door = new BlockEntityTunnelDoor { Pos = At.Copy(), Block = block };
    world.Place(At, block, door);
    world.Attach(door);
    return (world, Real(world, door));
  }

  private static void Load(
    TestWorld world,
    BlockEntityTunnelDoor door,
    int stage,
    bool named = true
  ) =>
    door.FromTreeAttributes(
      OldTree(world, door.Block, stage, named),
      world.World
    );

  private static void AssertRead(BlockEntityTunnelDoor door, int stage) {
    var (name, hoops, cap) = Read[stage];
    var construction = door.GetBehavior<ExRightClickConstructable>()!;

    Assert.Equal(
      DefinitionStages.Index(BlockCupolaTop.Definitions, name),
      construction.CurrentCompletedStage
    );
    Assert.Equal(hoops, door.HoopMask);
    Assert.Equal(0, door.BandMask);
    Assert.Equal(cap, door.IsCapped);
    Assert.Equal(
      stage == 0 ? null : Fire,
      construction.StoredVariant(PartBrick.Key)
    );
  }

  // Fails when a stage, its hoops, cap, brick, door, tank or tally reads wrong, or a second load differs.
  [Theory]
  [MemberData(nameof(Alone))]
  public void An_old_top_reads_at_what_it_had_built(int stage, bool named) {
    var (world, door) = Stand();

    Load(world, door, stage, named);
    Assert.False(door.IsGrown);
    door.Initialize(world.Api);
    world.AdvanceBlockEntityTime(200);

    AssertRead(door, stage);
    Assert.Equal(Read[stage].Cap, door.CapStands);
    Assert.True(door.IsGrown);
    Assert.True(Linked(world, door));
    Assert.True(door.IsOpen);
    Assert.Equal(37, door.TankCount);
    Assert.Equal(3, door.DroppedBurdenBoxes);
    TreeAttribute first = Saved(door);
    Assert.Equal(2, first.GetInt("tipped"));

    BlockEntityTunnelDoor again = Real(
      world,
      new BlockEntityTunnelDoor { Pos = At.Copy(), Block = door.Block }
    );
    again.Api = world.Api;
    again.FromTreeAttributes(first, world.World);

    Assert.Equal(
      first.ToJsonToken().ToString(),
      Saved(again).ToJsonToken().ToString()
    );
  }

  // Fails when an old top takes part of its chimney past a block in the ring, or does not grow once the block is
  // gone (mutant: FurtherCells of the middle cell alone).
  [Theory]
  [InlineData(-1, 0, 0)]
  [InlineData(1, 1, 1)]
  public void A_block_round_the_chimney_holds_an_old_top_off_growing(
    int x,
    int y,
    int z
  ) {
    var (world, door) = Stand();
    BlockPos taken = Further(door).AddCopy(x, y, z);
    world.Place(taken, TestBlocks.Configure(new Block(), "test:rock", 92));
    Load(world, door, 7);
    door.Initialize(world.Api);
    List<BlockPos> further =
    [
      .. ((BlockShaftTop)door.Block).FurtherCells(door).Select(c => c.Pos),
    ];
    bool Holds(BlockPos cell) =>
      world.GetBlockEntity(cell) is BlockEntityStructureFiller filler
      && door.Pos.Equals(filler.Principal);

    world.AdvanceBlockEntityTime(4000);

    Assert.False(door.IsGrown);
    Assert.DoesNotContain(further, Holds);
    Assert.Equal(92, world.GetBlock(taken).Id);

    world.Place(taken, world.Air);
    world.AdvanceBlockEntityTime(4000);

    Assert.True(door.IsGrown);
    Assert.Equal(17, further.Count(Holds));
    Assert.True(Saved(door).GetBool("grown"));
  }

  // Fails when an old top or its cap grows into a claim that is not its owner's, loses its cap to it, or does not grow
  // in its owner's own claim or once the claim is gone.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_old_top_grows_into_no_claim_but_its_owners(bool own) {
    var (world, door) = Stand();
    Load(world, door, 7);
    var top = (BlockShaftTop)door.Block;
    List<BlockPos> over =
    [
      .. top.FurtherCells(door).Select(c => c.Pos),
      .. top.CapCells(door).Select(c => c.Pos),
    ];
    ClaimedLand.Take(world, over);
    if (own)
      ClaimedLand.Take(world, [door.Pos]);
    door.Initialize(world.Api);

    world.AdvanceBlockEntityTime(8000);

    bool Holds(BlockPos cell) =>
      world.GetBlockEntity(cell) is BlockEntityStructureFiller filler
      && door.Pos.Equals(filler.Principal);
    Assert.Equal(own, door.IsGrown);
    Assert.Equal(own ? over.Count : 0, over.Count(Holds));
    Assert.True(door.IsCapped);
    Assert.Equal(own, door.CapStands);

    world.World.Claims.Get(Arg.Any<BlockPos>()).Returns([]);
    world.AdvanceBlockEntityTime(4000);

    Assert.True(door.IsGrown);
    Assert.True(door.CapStands);
  }

  // Fails when a top is placed with a cell of its chimney in another player's claim.
  [Fact]
  public void A_top_is_not_placed_with_its_chimney_in_a_claim() {
    var (world, door) = Stand();
    Block block = door.Block;
    var at = new BlockPos(24, 16, 24, 0);
    var selection = new BlockSelection { Position = at, Face = BlockFacing.UP };
    IPlayer player = world.Player().Player;
    string code = "";
    Assert.True(block.CanPlaceBlock(world.World, player, selection, ref code));
    ClaimedLand.Take(world, [Further(door).AddCopy(16, 0, 16)]);

    Assert.False(block.CanPlaceBlock(world.World, player, selection, ref code));
    Assert.Equal("claimed", code);
  }

  // Fails when a block beside an old cap's one cell takes the cap off or leaves it the whole block it was (mutant:
  // LayStack laying nothing on a refused claim), or the cap never takes the rest.
  [Fact]
  public void An_old_cap_beside_a_block_stands_as_the_drawn_hat() {
    var (world, door) = Stand();
    Load(world, door, 7);
    var top = (BlockShaftTop)door.Block;
    FillerCell[] cap = [.. top.CapCells(door)];
    BlockPos mouth = cap[^1].Pos;
    StructureFillers.PlaceFillers(
      world.World,
      door.Pos,
      [new FillerCell(mouth, false, null)]
    );
    BlockPos taken = mouth.AddCopy(1, 0, -1);
    world.Place(taken, TestBlocks.Configure(new Block(), "test:rock", 92));
    door.Initialize(world.Api);
    int Held() =>
      cap.Count(c =>
        world.GetBlockEntity(c.Pos) is BlockEntityStructureFiller filler
        && door.Pos.Equals(filler.Principal)
      );

    world.AdvanceBlockEntityTime(4000);

    Assert.True(door.CapStands);
    Assert.Equal(1, Held());
    Assert.Equal(92, world.GetBlock(taken).Id);
    Assert.Equal(3, cap[^1].CollisionBoxes!.Length);
    Assert.Equal(
      cap[^1].CollisionBoxes,
      world.Filler.GetSelectionBoxes(world.Accessor, mouth)
    );
    Assert.Equal(
      cap[^1].CollisionBoxes,
      world.Filler.GetCollisionBoxes(world.Accessor, mouth)
    );

    world.Place(taken, world.Air);
    world.AdvanceBlockEntityTime(4000);

    Assert.Equal(9, Held());
  }

  // The cap's boxes at a turn of the top, as they lie round the chimney's mouth.
  private static List<string> CapRoundTheMouth(string side) {
    var (world, door) = Stand(side);
    Load(world, door, 7);
    FillerCell[] cap = [.. ((BlockShaftTop)door.Block).CapCells(door)];
    BlockPos mouth = cap[^1].Pos;
    return
    [
      .. cap.SelectMany(c =>
          c.CollisionBoxes!.Select(b =>
            string.Join(
              " ",
              new[]
              {
                b.X1 + c.Pos.X - mouth.X,
                b.Y1,
                b.Z1 + c.Pos.Z - mouth.Z,
                b.X2 + c.Pos.X - mouth.X,
                b.Y2,
                b.Z2 + c.Pos.Z - mouth.Z,
              }.Select(v => System.MathF.Round(v, 3) + 0f)
            )
          )
        )
        .Order(System.StringComparer.Ordinal),
    ];
  }

  // Fails when the cap's boxes keep to the north-turned part (mutant: StackCells without RotateBoxes).
  [Theory]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_caps_boxes_lie_the_same_at_every_turn(string side) {
    List<string> north = CapRoundTheMouth("n");

    Assert.True(north.Count > 9, $"{north.Count} boxes");
    Assert.Equal(north, CapRoundTheMouth(side));
  }

  private static List<string> Broken(int stage, bool old) {
    BreakReturnsTests.Register();
    int finished = DefinitionStages.Last(BlockCupolaTop.Definitions);
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      Def,
      "iiex:furnace-cupolatop-n",
      stage
    );
    BreakReturnsTests.RegisterPaid(world, Def, finished);
    foreach (string code in new[] { Fire, Tier1, Charge })
      world.RegisterItem(code);
    for (CourseIron iron = CourseIron.Band; iron <= CourseIron.ThinHoop; iron++)
      world.RegisterItem(CourseIrons.ItemCode(iron)!);
    world.RegisterItem($"iiex:{CupolaHatDefinitions.HatCode}");
    var door = (BlockEntityTunnelDoor)world.GetBlockEntity(pos)!;
    TreeAttribute tree = OldTree(world, door.Block, old ? 7 : 0);
    if (!old) {
      tree.SetInt("currentStage", stage);
      tree.SetString(
        "currentStageName",
        DefinitionStages.Names(BlockCupolaTop.Definitions)[stage]
      );
      tree.SetInt("hoops", 15);
      tree.SetInt("bands", 0);
      tree.SetBool("cap", true);
      tree.SetString("chimney7", Fire);
      tree.SetString("chimney8", Fire);
      var wildcards = new TreeAttribute();
      wildcards.SetString("brick1", "tier1");
      wildcards.SetString(PartBrick.Key, Fire);
      tree["wildcards"] = wildcards;
    }
    door.FromTreeAttributes(tree, world.World);
    world.Drops.Clear();

    world.Accessor.BreakBlock(pos, player.Player);

    return
    [
      .. world
        .Drops.GroupBy(s => s.Collectible.Code.ToString())
        .Select(g => $"{g.Key} {g.Sum(s => s.StackSize)}")
        .Order(),
    ];
  }

  // Fails when a finished old top gives back other than a new one of fire brick with four hoops and the cap.
  [Fact]
  public void A_broken_old_top_gives_back_what_a_new_one_of_fire_brick_does() {
    int finished = DefinitionStages.Last(BlockCupolaTop.Definitions);

    List<string> old = Broken(finished, old: true);

    Assert.Equal(Broken(finished, old: false), old);
    Assert.Contains(old, d => d.StartsWith($"{Fire} "));
    Assert.Contains($"{CourseIrons.ItemCode(CourseIron.Hoop)} 2", old);
    Assert.Contains($"{CourseIrons.ItemCode(CourseIron.ThinHoop)} 2", old);
    Assert.Contains($"iiex:{CupolaHatDefinitions.HatCode} 1", old);
    Assert.Contains($"{Charge} 37", old);
  }
}
