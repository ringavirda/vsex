using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

[Collection("RccSettings")]
public class CupolaByHandTests {
  private const string Trowel = "iiex:trowel-iron";
  private const string Wrench = "game:wrench-iron";
  internal const string Mortar = "game:mortar";
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Sand = "game:sand-granite";
  private const string Coke = "game:coke";
  private const string Pig = "iiex:metalchunk-pigiron";
  internal const string Cap = "iiex:cupolahat";

  // North-turned: the bore stands straight over the hearth's principal.
  internal sealed record Site(
    TestWorld World,
    TestPlayer Player,
    BlockPos Hearth,
    string Colour
  ) {
    public string CommonBrick => $"game:burnedbrick-{Colour}";

    public string LaidBrick => $"game:brickcourse-four-running-{Colour}";

    public BlockPos Cell(int course) =>
      course == 8 ? Hearth.UpCopy(8) : Hearth.AddCopy(0, course, -1);

    public IEnumerable<BlockPos> Ring(int course) =>
      from x in new[] { -1, 0, 1 }
      from z in new[] { -1, 0, 1 }
      where x != 0 || z != 0
      select Hearth.AddCopy(x, course, z);

    public int Stage(BlockPos at) =>
      World
        .GetBlockEntity(at)!
        .GetBehavior<ExRightClickConstructable>()!
        .CurrentCompletedStage;

    public ItemStack Stack(string code, int count = 1) =>
      World.World.GetItem(new AssetLocation(code)) is { } item
        ? new ItemStack(item, count)
        : new ItemStack(World.World.GetBlock(new AssetLocation(code)), count);

    // Fills hotbar slots 1 upward, from which alone a stage is paid, and empties the rest.
    public void Restock(IEnumerable<string> codes) {
      string[] kit =
      [
        .. codes.Where(c => !c.StartsWith("game:sand-")).Distinct(),
      ];
      for (int i = 1; i < 10; i++)
        Player.Hotbar[i].Itemstack =
          i <= kit.Length ? Stack(kit[i - 1], 64) : null;
    }

    public int Owned(string code) =>
      Player
        .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);

    public int Carried() => Player.Hotbar.Sum(s => s.Itemstack?.StackSize ?? 0);

    public IEnumerable<string> Refusals() =>
      Player
        .ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!);

    public CourseIron Worn(int course) =>
      BrickUnhoop.Worn(World.Accessor, Cell(course));

    // The chimney's head, and the cell over it that the cap takes.
    public BlockPos Head => Hearth.UpCopy(9);

    public BlockPos CapCell => Hearth.UpCopy(10);
  }

  internal static Site Stand(string colour) {
    string commonBrick = $"game:burnedbrick-{colour}";
    string laidBrick = $"game:brickcourse-four-running-{colour}";
    BreakReturnsTests.Register();
    ExBlockDef hearthDef = BlockCupolaHearth.Definitions("iiex").Single();
    ExBlockDef topDef = BlockCupolaTop.Definitions("iiex").Single();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      hearthDef,
      "iiex:furnace-cupolahearth-n",
      0,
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
        w.Register(TestBlocks.Configure(new Block(), laidBrick, 9500));
        w.Register(
          TestBlocks.Configure(new Block(), Sand, 9501, ("rock", "granite"))
        );
        var codes = new HashSet<string>(
          new[]
          {
            (hearthDef, DefinitionStages.Last(BlockCupolaHearth.Definitions)),
            (topDef, DefinitionStages.Last(BlockCupolaTop.Definitions)),
          }.SelectMany(p =>
            BreakReturnsTests
              .Paid(p.Item1, p.Item2)
              .Select(c => BreakReturnsTests.Resolved(c.Code, null))
          )
        )
        {
          Mortar,
          Tier1,
          commonBrick,
          Coke,
          Pig,
        };
        foreach (string code in codes.Where(c => !c.StartsWith("game:sand-")))
          if (w.World.GetItem(new AssetLocation(code)) is null)
            w.RegisterItem(code).MaxStackSize = 64;
        // A stage keeps the variant it is paid in and gives the same back.
        w.World.GetItem(new AssetLocation(Tier1))!.VariantStrict["type"] =
          "tier1";
        w.World.GetItem(new AssetLocation("game:plank-oak"))!.VariantStrict[
          "wood"
        ] = "oak";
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

    Item trowel = new ItemTrowel {
      Code = new AssetLocation(Trowel),
      ItemId = 9101,
    };
    world.Register(trowel);
    world.RegisterItem(Wrench);
    int id = 9001;
    foreach (string code in new[] { "iiex:hoop", "iiex:hoop-thin" })
      world.Register(
        new ItemHoop { Code = new AssetLocation(code), ItemId = id++ }
      );
    foreach (string code in new[] { "iiex:band", "iiex:band-thin" })
      world.Register(
        new ItemBand { Code = new AssetLocation(code), ItemId = id++ }
      );
    world.Register(
      new ItemCupolaCap { Code = new AssetLocation(Cap), ItemId = 9201 }
    );
    Item hammer = world.RegisterItem("game:hammer-iron");
    hammer.Tool = EnumTool.Hammer;
    hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(hammer));

    var site = new Site(world, player, pos, colour);
    player
      .Entity.When(e => e.WalkInventory(Arg.Any<OnInventorySlot>()))
      .Do(call => {
        var visit = call.Arg<OnInventorySlot>();
        foreach (ItemSlot slot in player.Hotbar)
          if (!visit(slot))
            return;
      });
    return site;
  }

  // The codes the stage after `completed` takes.
  private static IEnumerable<string> Takes(
    ExBlockDef def,
    int completed,
    string commonBrick
  ) =>
    BreakReturnsTests
      .Paid(def, completed + 1)
      .Skip(BreakReturnsTests.Paid(def, completed).Count)
      .Select(c =>
        c.Code == $"@({string.Join('|', PartBrick.Codes)})"
          ? commonBrick
          : BreakReturnsTests.Resolved(c.Code, null)
      );

  // One click on the part at `at` with `held` in hand: the stage advances and something is spent.
  private static void Build(Site site, ExBlockDef def, BlockPos at, string held) {
    int stage = site.Stage(at);
    ItemStack hand = site.Stack(held, held is Trowel or Wrench ? 1 : 4);
    site.Player.Hold(null);
    site.Restock(Takes(def, stage, site.CommonBrick));
    int before = site.Carried() + hand.StackSize;
    site.Player.Interact(at, hand);
    int after = site.Carried();
    Assert.True(
      site.Stage(at) == stage + 1,
      $"stage {stage + 1} at {at} with {held} was not built: {string.Join(", ", site.Refusals())}"
    );
    Assert.True(after < before, $"stage {stage + 1} at {at} took nothing");
    site.Player.Hold(null);
  }

  private static void Iron(Site site, int course, string iron) {
    site.Player.Hold(null);
    // A chimney iron takes its course's brick and mortar with it.
    site.Restock([site.CommonBrick, Mortar]);
    ItemStack hand = site.Stack(iron, 2);
    CourseIron was = site.Worn(course);
    // As the game clicks: the block first, then the held item where the block does not answer.
    if (!site.Player.Interact(site.Cell(course), hand))
      site.Player.UseHeld(
        site.Cell(course),
        hand,
        null,
        BlockFacing.NORTH,
        false,
        false,
        0f
      );
    Assert.Equal(CourseIron.None, was);
    Assert.True(
      CourseIrons.ItemCode(site.Worn(course)) == iron,
      $"course {course} took no {iron}: {string.Join(", ", site.Refusals())}"
    );
    Assert.Equal(1, hand.StackSize);
    site.Player.Hold(null);
  }

  internal static void Place(Site site, BlockPos at, ItemStack stack) {
    string failure = "";
    Assert.True(
      stack.Block.TryPlaceBlock(
        site.World.World,
        site.Player.Player,
        stack,
        new BlockSelection {
          Position = at,
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      $"{stack.Block.Code} at {at}: {failure}"
    );
  }

  private static void Lay(Site site, int course) {
    foreach (BlockPos at in site.Ring(course))
      Place(site, at, site.Stack(site.LaidBrick));
  }

  // The course is laid whole and lined at one press of the trowel on its north face.
  private static void Line(Site site, int course) {
    Lay(site, course);
    site.Player.Hold(null);
    site.Restock([Tier1, Mortar]);
    int brick = site.Owned(Tier1);
    site.Player.UseHeld(
      site.Cell(course),
      site.Stack(Trowel),
      null,
      BlockFacing.UP,
      false,
      false,
      0f
    );
    Assert.False(
      LiningCourse.IsBare(site.World.GetBlock(site.Cell(course))),
      $"course {course} was not lined: {string.Join(", ", site.Refusals())}"
    );
    Assert.True(site.Owned(Tier1) < brick, $"lining {course} took no brick");
    site.Player.Hold(null);
  }

  // One press of the trowel on the north face of the part at `at` lines the cupola's course, the part's `own`.
  private static void LinePart(Site site, int course, BlockPos at, int own) {
    site.Player.Hold(null);
    site.Restock([Tier1, Mortar]);
    int brick = site.Owned(Tier1);
    ItemStack trowel = site.Stack(Trowel);
    if (!site.Player.Interact(site.Cell(course), trowel))
      site.Player.UseHeld(
        site.Cell(course),
        trowel,
        null,
        BlockFacing.NORTH,
        false,
        false,
        0f
      );
    var part = (ILinedPart)site.World.GetBlockEntity(at)!;
    Assert.True(
      part.IsLined(own),
      $"course {course} was not lined: {string.Join(", ", site.Refusals())}"
    );
    Assert.Equal(6, brick - site.Owned(Tier1));
    site.Player.Hold(null);
  }

  private static void Charge(
    Site site,
    BlockEntityTunnelDoor door,
    string code,
    int count
  ) {
    ItemStack hand = site.Stack(code, count);
    site.Player.UseControl(door.Pos, TunnelDoorVerbs.DoorControl, hand);
    Assert.True(
      hand.StackSize < count,
      $"the door took no {code}: {string.Join(", ", site.Refusals())}"
    );
    site.Player.Hold(null);
    for (int i = 0; i < 64 && door.TankCount > 0; i++)
      ReflectionHelpers.Invoke(door, "OnServerTick", 1f);
    Assert.Equal(0, door.TankCount);
  }

  // Builds, lines and tops the cupola by click and irons its courses up to `irons`; `bare` is a course left
  // unlined, -1 for none.
  internal static BlockEntityTunnelDoor Assemble(
    Site site,
    string body,
    string chimney,
    int bare = -1,
    int irons = 8
  ) {
    ExBlockDef hearthDef = BlockCupolaHearth.Definitions("iiex").Single();
    ExBlockDef topDef = BlockCupolaTop.Definitions("iiex").Single();
    BlockPos hearth = site.Hearth;
    foreach (
      string held in new[]
      {
        Trowel,
        Trowel,
        Trowel,
        Wrench,
        Trowel,
        Trowel,
        "iiex:riveted-tuyere",
        "iiex:riveted-tuyere",
        Sand,
      }
    )
      Build(site, hearthDef, hearth, held);
    foreach (int course in new[] { 1, 2 })
      if (course != bare)
        LinePart(site, course, hearth, course);
    for (int course = 0; course < 3; course++)
      Iron(site, course, body);
    foreach (int course in new[] { 3, 4 }) {
      if (course == bare)
        Lay(site, course);
      else
        Line(site, course);
      Iron(site, course, body);
    }
    BlockPos topAt = hearth.AddCopy(1, 5, 0);
    Place(
      site,
      topAt,
      new ItemStack(
        site.World.World.GetBlock(new AssetLocation("iiex:furnace-cupolatop-n"))
      )
    );
    foreach (string held in new[] { Trowel, Trowel, Trowel, Trowel, Wrench })
      Build(site, topDef, topAt, held);
    if (bare != 5)
      LinePart(site, 5, topAt, 0);
    foreach (int course in new[] { 5, 6 })
      Iron(site, course, body);
    for (int course = 7; course <= irons; course++)
      Iron(site, course, chimney);
    site.World.AdvanceBlockEntityTime(5000);
    return (BlockEntityTunnelDoor)site.World.GetBlockEntity(topAt)!;
  }

  // Assembles the cupola, opens its door and charges it.
  private static BlockEntityTunnelDoor Raise(
    Site site,
    string body,
    string chimney,
    int bare = -1
  ) {
    BlockEntityTunnelDoor door = Assemble(site, body, chimney, bare);
    site.Player.UseControl(door.Pos, TunnelDoorVerbs.DoorControl);
    Charge(site, door, Coke, 64);
    for (int round = 0; round < 4; round++) {
      Charge(site, door, Pig, 16);
      Charge(site, door, Coke, 8);
    }
    return door;
  }

  // Seconds of world time with both tuyere nets fed each second.
  private static void Blow(Site site, int seconds) {
    for (int i = 0; i < seconds; i++) {
      foreach (int side in new[] { -1, 1 }) {
        var net = Assert.IsType<PipeNetwork>(
          site.World.NetworkAt(site.Hearth.AddCopy(0, 2, side))
        );
        net.TryProduceGas(
          150f,
          950f,
          "Air",
          site.World.Accessor,
          maxOutputPressure: 5f
        );
        net.BroadcastUpdate(site.World.Accessor);
      }
      site.World.AdvanceBlockEntityTime(1000);
    }
  }

  private static void Unplug(Site site) {
    site.Player.Interact(
      site.Hearth.AddCopy(-1, 1, 0),
      BlowInRig.Rabble(site.World),
      face: BlockFacing.WEST
    );
    site.Player.Hold(null);
  }

  // A lit torch clicked and held on the tap-hole, in the client's click order.
  private static void Torch(Site site) {
    site.Player.Hold(BlowInRig.LitTorch(site.World));
    site.Player.Entity.RightHandItemSlot.Returns(site.Player.ActiveSlot);
    site.Player.Click(
      new BlockSelection {
        Position = site.Hearth.AddCopy(-1, 1, 0),
        Face = BlockFacing.WEST,
        HitPosition = new Vec3d(0, 0.5, 0.5),
      },
      sneak: false,
      ctrl: false,
      sprint: false,
      seconds: 4f,
      slices: null
    );
    site.Player.Hold(null);
  }

  [Theory]
  [InlineData("iiex:hoop", "iiex:hoop-thin", "red")]
  [InlineData("iiex:band", "iiex:band-thin", "red")]
  [InlineData("iiex:hoop", "iiex:hoop-thin", "black")]
  public void A_player_builds_and_lights_a_new_cupola(
    string body,
    string chimney,
    string colour
  ) {
    Site site = Stand(colour);
    Raise(site, body, chimney);
    var furnace = (BlockEntityCupolaFurnace)
      site.World.GetBlockEntity(site.Hearth)!;
    Assert.True(furnace.StructureComplete, "the furnace is not whole");

    Torch(site);
    Assert.False(furnace.BlownIn);
    Torch(site);
    Assert.False(furnace.BlownIn);
    Assert.Equal("iiex-tap-plugneedsrabble", site.Refusals().Last());

    Unplug(site);
    Torch(site);
    Assert.False(furnace.BlownIn);
    Assert.Equal("iiex-tapnoblast", site.Refusals().Last());

    Blow(site, 5);
    Torch(site);
    Assert.True(
      furnace.BlownIn,
      $"the torch did not light it: {string.Join(", ", site.Refusals())}"
    );
    for (int i = 0; i < 600 && !furnace.IronMade && furnace.BlownIn; i++)
      Blow(site, 10);
    Assert.True(
      furnace.IronMade,
      $"no iron: {furnace.State}, {furnace.LastOut}"
    );
  }

  // Fails when the furnace forms over a bare course of the hearth part, the laid brick or the top part (mutant:
  // UnfinishedReason asks nothing of a part's lining).
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(4)]
  [InlineData(5)]
  public void A_course_left_bare_takes_no_fire(int bare) {
    Site site = Stand("red");
    Raise(site, "iiex:hoop", "iiex:hoop-thin", bare: bare);
    var furnace = (BlockEntityCupolaFurnace)
      site.World.GetBlockEntity(site.Hearth)!;
    Assert.False(furnace.StructureComplete);

    Unplug(site);
    Blow(site, 5);
    Torch(site);
    Assert.False(furnace.BlownIn);
    Assert.Equal("iiex-igniteincomplete", site.Refusals().Last());
  }

  internal static BlockEntityTunnelDoor Hooped(Site site, int irons = 8) =>
    Assemble(site, "iiex:hoop", "iiex:hoop-thin", irons: irons);

  // A click on the head with a stack of two caps.
  internal static ItemStack SetCap(Site site) {
    ItemStack hand = site.Stack(Cap, 2);
    site.Player.Interact(site.Head, hand);
    site.Player.Hold(null);
    site.World.AdvanceBlockEntityTime(200);
    return hand;
  }

  // The crowbar held on the head for `seconds`.
  internal static ItemStack Pry(Site site, float seconds = 1f) {
    ItemStack crowbar = CrowbarTool.In(site.World);
    site.Player.Interact(site.Head, crowbar, seconds: seconds);
    return crowbar;
  }

  internal static void Empty(Site site) {
    foreach (ItemSlot slot in site.Player.Hotbar.Take(10))
      slot.Itemstack = null;
  }

  internal static bool Free(Site site, BlockPos cell) =>
    site.World.GetBlock(cell).Id == 0;

  internal static string[] Help(Site site, BlockEntityTunnelDoor door) =>
    [
      .. ((IFillerInteractionTarget)door.Block)
        .GetFillerInteractionHelp(
          site.World.World,
          new BlockSelection { Position = door.Pos, Face = BlockFacing.UP },
          site.Player.Player,
          site.Head
        )
        .Select(h => h.ActionLangCode),
    ];

  [Fact]
  // Mutants: the "cap" rule, the "uncap" rule, the Free in SetCap.
  public void A_player_caps_the_cupola_and_takes_the_cap_off() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);

    ItemStack hand = SetCap(site);
    Assert.True(door.CapStands, string.Join(", ", site.Refusals()));
    Assert.Equal(1, hand.StackSize);

    Empty(site);
    Pry(site, 0.2f);
    Assert.True(door.IsCapped);
    ItemStack crowbar = Pry(site);
    Assert.False(door.IsCapped);
    Assert.True(Free(site, site.CapCell));
    Assert.Equal(1, site.Owned(Cap));
    Assert.Equal(CrowbarTool.Durability - 1, CrowbarTool.Remaining(crowbar));

    // The upper chimney iron is free of the cap.
    site.Player.Interact(site.Cell(8), CrowbarTool.In(site.World), seconds: 1f);
    Assert.Equal(CourseIron.None, site.Worn(8));
  }

  [Fact]
  // Fails when a cap goes on a chimney whose upper course is bare (mutant: the iron check out of CapRefusal).
  public void A_cap_waits_for_the_upper_course_iron() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site, irons: 7);
    Assert.DoesNotContain("iiex:blockhelp-cupolatop-setcap", Help(site, door));

    ItemStack hand = SetCap(site);

    Assert.False(door.IsCapped);
    Assert.Equal(2, hand.StackSize);
    Assert.Equal("iiex-cupola-capbind", site.Refusals().Last());
  }

  [Fact]
  // Fails when a capped chimney takes a second cap (mutant: the IsCapped check out of CapRefusal).
  public void A_capped_chimney_takes_no_second_cap() {
    Site site = Stand("red");
    Hooped(site);
    SetCap(site);

    ItemStack hand = SetCap(site);

    Assert.Equal(2, hand.StackSize);
    Assert.Equal("iiex-cupola-capon", site.Refusals().Last());
  }

  [Fact]
  // Fails when a cap goes into a cell a block holds (mutant: the Refusing check out of CapRefusal).
  public void A_cap_is_refused_under_a_block() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    site.World.Place(site.CapCell, site.World.GetBlock(site.Cell(3)));

    ItemStack hand = SetCap(site);

    Assert.False(door.IsCapped);
    Assert.Equal(2, hand.StackSize);
    Assert.Equal("iiex-cupola-capblocked", site.Refusals().Last());
  }

  [Fact]
  // Fails when a cap is set with no hammer in the off hand, or without the claim's access (mutants: the hammer
  // check, the access check).
  public void A_cap_takes_a_hammer_and_the_land() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    ItemStack hammer = site.Player.Hotbar[^1].Itemstack!;
    site.Player.HoldOffHand(null);

    SetCap(site);
    Assert.False(door.IsCapped);
    Assert.Equal("iiex-cupola-capnohammer", site.Refusals().Last());

    site.Player.HoldOffHand(hammer);
    site.World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(false);
    SetCap(site);
    Assert.False(door.IsCapped);
  }

  [Fact]
  // Fails when a creative player pays a cap or is given one (mutant: either creative check out).
  public void A_creative_player_spends_and_gets_no_cap() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    site.Player.GameMode = EnumGameMode.Creative;

    ItemStack hand = SetCap(site);
    Assert.True(door.IsCapped);
    Assert.Equal(2, hand.StackSize);

    Empty(site);
    Pry(site, 0f);
    Assert.False(door.IsCapped);
    Assert.Equal(0, site.Owned(Cap));
  }

  [Fact]
  // Fails when an older world's cap under a block cannot be taken off, or takes the block's cell with it (mutant:
  // the crowbar asking CapStands).
  public void An_older_worlds_cap_comes_off_and_then_its_iron() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);
    Block rock = site.World.GetBlock(site.Cell(3));
    site.World.Place(site.CapCell, rock);
    var tree = new TreeAttribute();
    door.ToTreeAttributes(tree);
    tree.SetBool("cap", true);
    door.FromTreeAttributes(tree, site.World.World);
    site.World.AdvanceBlockEntityTime(200);
    Assert.False(door.CapStands);

    Empty(site);
    site.Player.Interact(site.Cell(8), CrowbarTool.In(site.World), seconds: 1f);
    Assert.Equal("iiex-cupola-capfirst", site.Refusals().Last());
    Pry(site);
    Assert.False(door.IsCapped);
    Assert.Same(rock, site.World.GetBlock(site.CapCell));
    Empty(site);
    site.Player.Interact(site.Cell(8), CrowbarTool.In(site.World), seconds: 1f);
    Assert.Equal(CourseIron.None, site.Worn(8));
  }

  [Fact]
  // Fails when the head names no click, or the wrong one (mutant: CapClick.Help out of the top's help).
  public void The_head_names_the_cap_click() {
    Site site = Stand("red");
    BlockEntityTunnelDoor door = Hooped(site);

    Assert.Contains("iiex:blockhelp-cupolatop-setcap", Help(site, door));
    SetCap(site);
    Assert.DoesNotContain("iiex:blockhelp-cupolatop-setcap", Help(site, door));
    Assert.Contains("iiex:blockhelp-cupolatop-removecap", Help(site, door));
  }

  [Fact]
  // Fails when a held cap tints nothing, or tints the cap's cells where the part refuses (mutants: Drive out of
  // OnHeldIdle; the arms of CapClick.Preview swapped).
  public void A_held_cap_tints_the_cells_it_would_take() {
    Site site = Stand("red");
    Hooped(site);
    var item = (ItemCupolaCap)site.World.World.GetItem(new AssetLocation(Cap))!;
    item.OnLoaded(site.World.ClientApi);
    site.Player.Hold(new ItemStack(item));
    site.Player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = site.Head, Face = BlockFacing.UP }
    );

    item.OnHeldIdle(site.Player.ActiveSlot, site.Player.Entity);

    var tint = Assert.Single(
      site.World.ClientApi.World.ReceivedCalls(),
      c => c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
    );
    HashSet<BlockPos> cells =
    [
      .. from x in new[] { -1, 0, 1 }
      from z in new[] { -1, 0, 1 }
      select site.CapCell.AddCopy(x, 0, z),
    ];
    Assert.Equal(cells, [.. (List<BlockPos>)tint.GetArguments()[2]!]);
    Assert.Empty(CapClick.Preview(site.World.World, site.Head, null).Refuse);

    site.World.Place(site.CapCell, site.World.GetBlock(site.Cell(3)));
    var blocked = CapClick.Preview(site.World.World, site.Head, null);
    Assert.Empty(blocked.Change);
    Assert.Equal(cells, [.. blocked.Refuse]);

    site.World.Place(site.CapCell, site.World.Air);
    SetCap(site);
    Assert.Equal(
      [site.Head],
      CapClick.Preview(site.World.World, site.Head, null).Refuse
    );
  }
}
