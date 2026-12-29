using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Events;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The slope runner megablock on blocks stood up from the shipped definitions: laid whole by hand
/// assembly against a level canal, the metal it carries from that canal down to the start under
/// its drop, and the chisel on a cell that has set.</summary>
public class SlopeRunnerTests {
  private const string Iron = "game:ingot-iron";
  private const string Trowel = "iiex:trowel-iron";
  internal static readonly BlockPos Level = new(64, 16, 70);

  internal static TestWorld Stand() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:metalbit-iron", 1500f);
    Item trowel = world.RegisterItem(Trowel);
    trowel.Durability = 200;
    trowel.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);
    foreach (
      ExBlockDef def in ExDefinitions
        .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
        .Concat(BlockMoltenCanal.Definitions("iiex"))
        .Concat(BlockMoltenCanalStart.Definitions("iiex"))
        .Concat(BlockMoltenCanalSlopeRunner.Definitions("iiex"))
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (
          !variant.Code.StartsWith("iiex:molten-canal", StringComparison.Ordinal)
          || variant.Code.Contains("-red-", StringComparison.Ordinal)
          || variant.Code.Contains("-start-", StringComparison.Ordinal)
        )
          world.DefineBlock(def, variant);
    return world;
  }

  private static Block Code(TestWorld world, string code) =>
    world.World.GetBlock(new AssetLocation(code));

  private static BlockEntityMoltenCanal PlaceLevel(
    TestWorld world,
    BlockPos pos,
    string orientation = "ns"
  ) {
    var be = new BlockEntityMoltenCanal();
    world.Place(
      pos,
      Code(world, $"iiex:molten-canal-straight-red-{orientation}"),
      be
    );
    world.Attach(be);
    world.AddNode(pos, "molten");
    return be;
  }

  private static BlockEntityMoltenCanalStart PlaceStart(
    TestWorld world,
    BlockPos pos
  ) {
    var be = new BlockEntityMoltenCanalStart();
    world.Place(pos, Code(world, "iiex:molten-canal-start-fire-n"), be);
    world.Attach(be);
    return be;
  }

  private static BlockPos StartUnder(BlockFacing toward) =>
    Level.AddCopy(toward.Normali.X * 10, -1, toward.Normali.Z * 10);

  private static bool TryRunner(
    TestWorld world,
    BlockFacing toward,
    out string failure
  ) {
    BlockSelection aim = Aim(Level.AddCopy(toward), toward);
    failure = Refusal(world, aim) ?? "";
    AssemblyCandidate? first = Offers(world, aim).FirstOrDefault();
    return first != null && Lay(world, Holder(world), aim, first) == null;
  }

  private static BlockSelection Aim(BlockPos at, BlockFacing face) =>
    new() {
      Position = at.Copy(),
      Face = face,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

  private static TestPlayer Holder(TestWorld world, float yaw = 0f) {
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(Level.X + 0.5, Level.Y + 1, Level.Z + 0.5);
    player.Entity.Pos.Yaw = yaw;
    player.Hold(new ItemStack(Code(world, "iiex:molten-canal-slope-red-n"), 2));
    player.HoldOffHand(
      new ItemStack(world.World.GetItem(new AssetLocation(Trowel)))
    );
    return player;
  }

  private static IReadOnlyList<AssemblyCandidate> Offers(
    TestWorld world,
    BlockSelection aim
  ) =>
    HandAssemblyCandidates.Of(
      world.World,
      Holder(world).Player,
      Code(world, "iiex:molten-canal-slope-red-n"),
      aim
    );

  private static string? Refusal(
    TestWorld world,
    BlockSelection aim,
    float yaw = 0f
  ) =>
    HandAssemblyCandidates.EmptyRefusal(
      world.World,
      Holder(world, yaw).Player,
      Code(world, "iiex:molten-canal-slope-red-n"),
      aim
    );

  private static AssemblyResult? Lay(
    TestWorld world,
    TestPlayer player,
    BlockSelection aim,
    AssemblyCandidate candidate
  ) =>
    HandAssemblyServer.Fix(
      world.World,
      player.Player,
      new AssemblyFix {
        X = aim.Position.X,
        Y = aim.Position.Y,
        Z = aim.Position.Z,
        Face = aim.Face.Index,
        HitX = aim.HitPosition.X,
        HitY = aim.HitPosition.Y,
        HitZ = aim.HitPosition.Z,
        Slot = player.ActiveNumber,
        PartCode = player.ActiveSlot.Itemstack!.Block.Code.ToString(),
        CandidateCode = candidate.Block.Code.ToString(),
      }
    );

  internal static BlockEntityMoltenCanalSlopeRunner PlaceRunner(
    TestWorld world,
    out BlockEntityMoltenCanal level,
    out BlockEntityMoltenCanalStart start
  ) {
    level = PlaceLevel(world, Level);
    start = PlaceStart(world, StartUnder(BlockFacing.SOUTH));
    Assert.True(
      TryRunner(world, BlockFacing.SOUTH, out string failure),
      failure
    );
    return (BlockEntityMoltenCanalSlopeRunner)
      world.GetBlockEntity(Level.SouthCopy())!;
  }

  private static BEBehaviorMoltenCell CellAt(TestWorld world, int k) =>
    world
      .GetBlockEntity(Level.AddCopy(0, 0, k))!
      .GetBehavior<BEBehaviorMoltenCell>()!;

  private static void Run(
    TestWorld world,
    BlockEntityMoltenCanalSlopeRunner runner,
    int seconds
  ) {
    for (int i = 0; i < seconds; i++) {
      world.Tick();
      ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);
    }
  }

  // Fails when the client's runner takes the glow from its tree without lighting its lower cell (mutant: the Follow
  // call of BlockEntityMoltenCanalSlopeRunner.FromTreeAttributes removed).
  [Fact]
  public void A_glow_from_the_tree_lights_the_clients_lower_cell() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(world, out _, out _);
    BlockPos lit = ((BlockMoltenCanalSlopeRunner)runner.Block).CellPositions(
      runner.Pos
    )[^1];
    var tree = new TreeAttribute();
    runner.ToTreeAttributes(tree);
    tree.SetInt("glow", 16);
    runner.Api = world.ClientApi;
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    int id = client.GetBlock(lit).BlockId;
    client.ClearReceivedCalls();

    runner.FromTreeAttributes(tree, world.ClientApi.World);

    client.Received(1).ExchangeBlock(id, lit);
  }

  #region Placement

  // Fails when CanPlaceBlock passes with no level cell beside the placing cell: the runner stands
  // with nothing to feed it.
  [Fact]
  public void A_runner_with_no_level_cell_beside_it_is_refused() {
    TestWorld world = Stand();
    PlaceStart(world, StartUnder(BlockFacing.SOUTH));

    Assert.False(TryRunner(world, BlockFacing.SOUTH, out string failure));
    Assert.Equal("iiex-slopeneedsrun", failure);
    Assert.Equal(0, world.GetBlock(Level.SouthCopy()).Id);
  }

  // Fails when the level cell's connector toward the placing cell is not asked: the runner is set against the
  // side of a straight.
  [Fact]
  public void A_runner_against_the_side_of_a_straight_is_refused() {
    TestWorld world = Stand();
    PlaceLevel(world, Level, "we");
    PlaceStart(world, StartUnder(BlockFacing.SOUTH));

    Assert.False(TryRunner(world, BlockFacing.SOUTH, out string failure));
    Assert.Equal("iiex-slopeneedsrun", failure);
  }

  // Fails when CandidateRank is dropped (the side the look gives leads), when Allows or CanPlaceBlock leaves out the
  // second side, or when a side with no level cell is offered.
  [Theory]
  [InlineData("east", "w", "n")]
  [InlineData("south", "n", "w")]
  public void The_aimed_canals_side_comes_first_and_the_next_step_takes_the_other(
    string face,
    string first,
    string second
  ) {
    TestWorld world = Stand();
    BlockPos cell = TwoLevels(world);
    PlaceStart(world, cell.AddCopy(9, -1, 0));
    PlaceStart(world, cell.AddCopy(0, -1, 9));

    foreach (BlockFacing look in BlockFacing.HORIZONTALS) {
      IReadOnlyList<AssemblyCandidate> offered = HandAssemblyCandidates.Of(
        world.World,
        Holder(world, YawOf(look)).Player,
        Code(world, "iiex:molten-canal-slope-red-n"),
        Aim(cell, BlockFacing.FromCode(face)!)
      );

      Assert.Equal([first, second], offered.Select(c => c.Token));
    }
  }

  private static BlockPos TwoLevels(TestWorld world) {
    BlockPos cell = Level.SouthCopy();
    PlaceLevel(world, Level);
    PlaceLevel(world, cell.WestCopy(), "we");
    return cell;
  }

  private static float YawOf(BlockFacing look) =>
    Enumerable
      .Range(0, 4)
      .Select(q => q * GameMath.PIHALF)
      .First(yaw => BlockFacing.HorizontalFromYaw(yaw) == look);

  // Fails when a side with no level cell answers for itself: three of the four looks then say slopeneedsrun where the
  // room is missing; the bare case fails when that line is dropped.
  [Theory]
  [InlineData("bare", "iiex-slopeneedsrun")]
  [InlineData("noroom", "notenoughspace")]
  public void The_refusal_is_the_same_from_every_look(
    string scene,
    string refusal
  ) {
    TestWorld world = Stand();
    BlockPos cell = Level.SouthCopy();
    if (scene != "bare")
      PlaceLevel(world, Level);
    if (scene == "noroom")
      PlaceLevel(world, cell.SouthCopy(4), "we");

    foreach (BlockFacing look in BlockFacing.HORIZONTALS)
      foreach (BlockFacing face in BlockFacing.ALLFACES)
        Assert.Equal(refusal, Refusal(world, Aim(cell, face), YawOf(look)));
  }

  // Fails when a side without a level cell reports that nothing stops it while another side could be laid: the
  // refusal is then empty.
  [Fact]
  public void A_side_away_from_the_level_cell_is_not_offered() {
    TestWorld world = Stand();
    PlaceLevel(world, Level);
    PlaceStart(world, StartUnder(BlockFacing.SOUTH));
    string failure = "";

    bool placeable = Code(world, "iiex:molten-canal-slope-red-e")
      .CanPlaceBlock(
        world.World,
        Holder(world).Player,
        Aim(Level.SouthCopy(), BlockFacing.SOUTH),
        ref failure
      );

    Assert.False(placeable);
    Assert.Equal("exlib-handassembly-notoffered", failure);
    // The site rule leaves this turn to CanPlaceBlock.
    Assert.Null(
      (
        (IMegablockPlacement)Code(world, "iiex:molten-canal-slope-red-e")
      ).SiteRefusal(world.World, Aim(Level.SouthCopy(), BlockFacing.SOUTH))
    );
  }

  // Fails when HandLaid is dropped from the runner's def, when the brick or the count is lost, or when the whole
  // runner costs more than one use.
  [Fact]
  public void A_runner_costs_itself_and_one_use_of_the_trowel() {
    TestWorld world = Stand();
    PlaceLevel(world, Level);
    PlaceStart(world, StartUnder(BlockFacing.SOUTH));
    BlockSelection aim = Aim(Level, BlockFacing.SOUTH);

    TestPlayer player = Holder(world);

    Assert.Null(Lay(world, player, aim, Assert.Single(Offers(world, aim))));

    Block laid = world.GetBlock(Level.SouthCopy());
    Assert.Equal("iiex:molten-canal-slope-red-n", laid.Code.ToString());
    Assert.Equal(
      (true, "iiex:trowel-*"),
      (HandAssemblySpec.Of(laid)!.Laid, HandAssemblySpec.Of(laid)!.Tool)
    );
    Assert.Equal(1, player.ActiveSlot.StackSize);
    ItemStack trowel = player.OffHandSlot.Itemstack!;
    Assert.Equal(199, trowel.Collectible.GetRemainingDurability(trowel));
  }

  // Fails when a missing start refuses the runner, or when the mark reads any canal piece as the start (mutant:
  // HasStart asks for BlockMoltenCanal).
  [Theory]
  [InlineData("bare", true)]
  [InlineData("straight", true)]
  [InlineData("start", false)]
  public void A_runner_is_laid_and_marks_the_cell_its_start_belongs_in(
    string scene,
    bool open
  ) {
    TestWorld world = Stand();
    PlaceLevel(world, Level);
    if (scene == "straight")
      PlaceLevel(world, StartUnder(BlockFacing.SOUTH));
    if (scene == "start")
      PlaceStart(world, StartUnder(BlockFacing.SOUTH));
    HandAssemblyControl control = Aimed(
      world,
      Aim(Level, BlockFacing.SOUTH),
      0f
    );

    Assert.Null(control.Refusal);
    Assert.False(control.Short);
    JToken mark = Assert.Single(Drawn(world, control)["marks"]!);
    Assert.Equal(
      (PlacingProjections.Cell(StartUnder(BlockFacing.SOUTH)).ToString(), open),
      (mark["abs"]!.ToString(), (bool)mark["open"]!)
    );
    Assert.True(
      TryRunner(world, BlockFacing.SOUTH, out string failure),
      failure
    );
  }

  // Fails when a refused runner is offered no projection (mutant: Bar in HandAssemblyCandidates adds none), when the
  // refused turn does not follow the look (mutant: fresh false), or when a face with no canal ranks the turn against it.
  [Fact]
  public void A_runner_with_no_canal_end_is_drawn_red_away_from_the_player_and_turns() {
    TestWorld world = Stand();
    BlockPos ground = Level.DownCopy();
    world.Place(ground, TestBlocks.Configure(new Block(), "test:ground", 9003));
    TestPlayer player = Holder(world);
    var control = Control();
    foreach (BlockFacing look in BlockFacing.HORIZONTALS)
      foreach (BlockFacing face in new[] { BlockFacing.UP, look.Opposite }) {
        player.Entity.Pos.SetPos(
          Level.X + 0.5 - 3 * look.Normali.X,
          Level.Y,
          Level.Z + 0.5 - 3 * look.Normali.Z
        );
        player.Entity.Pos.Yaw = YawOf(look);
        control.Refresh(world.World, player.Player, Aim(ground, face));

        string shown =
          $"{control.Shown?.Token} {control.Refusal} {control.Short}";
        Assert.True(
          shown == $"{look.Opposite.Code[..1]} iiex-slopeneedsrun True",
          $"{look.Code} {face.Code}: {shown}"
        );
      }
    string first = control.Shown!.Token;

    control.Press(
      world.World,
      player.Player,
      Aim(ground, BlockFacing.UP),
      sneak: false
    );
    control.Refresh(world.World, player.Player, Aim(ground, BlockFacing.UP));

    Assert.NotEqual(first, control.Shown!.Token);
    JObject drawn = Drawn(world, control);
    Assert.Equal(PlacingProjections.State(true), (string)drawn["state"]!);
    Assert.NotNull(drawn["line"]);
    Assert.Null(drawn["ghost"]);
  }

  // Fails when the turn away from the open end is drawn too where the room is missing (mutant: Bar keeps notoffered).
  [Fact]
  public void A_runner_with_no_room_is_drawn_red_against_the_open_end_alone() {
    TestWorld world = Stand();
    PlaceLevel(world, Level);
    PlaceLevel(world, Level.SouthCopy(5), "we");

    foreach (BlockFacing look in BlockFacing.HORIZONTALS) {
      HandAssemblyControl control = Aimed(
        world,
        Aim(Level, BlockFacing.SOUTH),
        YawOf(look)
      );

      Assert.Equal(
        ("n", 1, "notenoughspace", true),
        (control.Shown?.Token, control.Count, control.Refusal, control.Short)
      );
    }
  }

  private static HandAssemblyControl Control() =>
    new(Substitute.For<IClientNetworkChannel>(), (_, _) => { });

  private static HandAssemblyControl Aimed(
    TestWorld world,
    BlockSelection aim,
    float yaw
  ) {
    HandAssemblyControl control = Control();
    control.Refresh(world.World, Holder(world, yaw).Player, aim);
    return control;
  }

  private static JObject Drawn(TestWorld world, HandAssemblyControl control) =>
    HandAssemblyClient.Drawn(control, world.World, false, null, null)!;

  // Fails when the runner turns its side to the face it was set on and not back toward the level cell: its
  // footprint then runs into the canal, or the cells stand off the line.
  [Theory]
  [InlineData("north", "ns")]
  [InlineData("east", "we")]
  [InlineData("south", "ns")]
  [InlineData("west", "we")]
  public void A_runner_stands_whole_in_ten_cells_running_away_from_the_level_cell(
    string side,
    string orientation
  ) {
    TestWorld world = Stand();
    BlockFacing toward = BlockFacing.FromCode(side)!;
    PlaceLevel(world, Level, orientation);
    PlaceStart(world, StartUnder(toward));

    Assert.True(TryRunner(world, toward, out string failure), failure);

    BlockPos principal = Level.AddCopy(toward);
    var runner = Assert.IsAssignableFrom<BlockMoltenCanalSlopeRunner>(
      world.GetBlock(principal)
    );
    Assert.Equal(toward.Opposite, runner.InletFace);
    for (int k = 1; k <= 10; k++) {
      BlockPos cell = Level.AddCopy(
        toward.Normali.X * k,
        0,
        toward.Normali.Z * k
      );
      BlockEntity be = world.GetBlockEntity(cell)!;
      Assert.NotNull(be.GetBehavior<BEBehaviorMoltenCell>());
      if (k > 1)
        Assert.Equal(
          principal,
          Assert.IsType<BlockEntityStructureFiller>(be).Principal
        );
    }
    Assert.Equal(10, runner.ReservedCellsAt(world.World, principal).Count + 1);
  }

  // Fails when BlockMoltenCanal.IsValidNonNetworkConnection does not open toward a runner's inlet: the level
  // cell draws an end cap across the runner's mouth.
  [Fact]
  public void The_level_cell_opens_into_the_runners_inlet_and_nowhere_else() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(
      world,
      out BlockEntityMoltenCanal level,
      out _
    );
    world.Place(
      Level.DownCopy(),
      TestBlocks.Configure(new Block(), "test:ground", 9003)
    );
    Block canal = world.GetBlock(Level);
    canal.OnNeighbourBlockChange(world.World, Level, runner.Pos);
    var block = (BlockMoltenCanal)canal;

    Assert.Equal([BlockFacing.NORTH], level.OpenConnectorFaces);
    Assert.False(
      block.IsValidNonNetworkConnection(
        world.Accessor,
        Level.AddCopy(BlockFacing.EAST),
        runner.Block,
        BlockFacing.EAST
      )
    );
  }

  #endregion

  #region The run

  // Fails when the runner stops handing each step's metal on to the next: the pour stops in step 1.
  [Fact]
  public void Metal_in_the_level_canal_runs_down_through_the_drop_into_the_start() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(
      world,
      out BlockEntityMoltenCanal level,
      out BlockEntityMoltenCanalStart start
    );
    level.PushMetalRaw(60, Iron, 1500f, world.World);

    Run(world, runner, 30);

    Assert.Equal(
      (0, 0, 60),
      (
        (int)level.CellAmount,
        Enumerable.Range(1, 10).Sum(k => CellAt(world, k).CellAmount),
        (int)start.CellAmount
      )
    );
  }

  // Fails when the runner draws from the level cell without asking for the plate at its inlet: the metal runs down.
  [Fact]
  public void A_plate_at_the_inlet_shuts_the_runner_until_it_is_drawn() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(
      world,
      out BlockEntityMoltenCanal level,
      out BlockEntityMoltenCanalStart start
    );
    BlockFacing joint = ((BlockMoltenCanalSlopeRunner)runner.Block)
      .InletFace
      .Opposite;
    level.PushMetalRaw(60, Iron, 1500f, world.World);

    level.SetPlate(joint, true);
    Run(world, runner, 30);
    int held = (int)level.CellAmount;
    level.SetPlate(joint, false);
    Run(world, runner, 30);

    Assert.Equal((60, 60), (held, (int)start.CellAmount));
  }

  // Fails when the drop pours into the start before the start is offered the metal: iron is lost into a start
  // that holds another metal.
  [Fact]
  public void The_drop_keeps_its_metal_over_a_start_of_another_metal() {
    TestWorld world = Stand();
    world.RegisterItem("game:ingot-copper", 1084f);
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(
      world,
      out _,
      out BlockEntityMoltenCanalStart start
    );
    start.PushMetalRaw(40, "game:ingot-copper", 1200f, world.World);
    CellAt(world, 10).PushMetalRaw(30, Iron, 1500f, world.World);

    ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);

    Assert.Equal(
      (30, 40),
      (CellAt(world, 10).CellAmount, (int)start.CellAmount)
    );
  }

  // Fails when the drop's pour stops at the start: the metal sits in the start and the canal beyond it stays empty.
  [Fact]
  public void The_pour_runs_on_past_the_start_through_the_canal_beyond() {
    TestWorld world = Stand();
    PlaceLevel(world, Level);
    BlockEntityMoltenCanalStart start = PlaceStart(
      world,
      StartUnder(BlockFacing.NORTH)
    );
    world.AddNode(start.Pos, "molten");
    BlockEntityMoltenCanal[] beyond =
    [
      PlaceLevel(world, start.Pos.NorthCopy()),
      PlaceLevel(world, start.Pos.NorthCopy(2)),
    ];
    Assert.True(
      TryRunner(world, BlockFacing.NORTH, out string failure),
      failure
    );
    var runner = (BlockEntityMoltenCanalSlopeRunner)
      world.GetBlockEntity(Level.NorthCopy())!;
    ((BlockEntityMoltenCanal)world.GetBlockEntity(Level)!).PushMetalRaw(
      20,
      Iron,
      1500f,
      world.World
    );

    Run(world, runner, 40);

    Assert.Equal(
      (0, 20),
      (
        (int)((BlockEntityMoltenCanal)world.GetBlockEntity(Level)!).CellAmount,
        beyond.Sum(c => (int)c.CellAmount) + (int)start.CellAmount
      )
    );
    Assert.True(beyond.Sum(c => c.CellAmount) > 0);
  }

  // Fails when the stream leaves a lip the drawn metal does not stand at, is redrawn for under 0.05 voxels or loses
  // its height as the drop empties (mutant: the slope's end taken out of LipSpout's height).
  [Fact]
  public void The_stream_leaves_the_lip_at_the_drawn_metals_edge() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(world, out _, out _);
    BEBehaviorMoltenCell drop = CellAt(world, 10);
    MoltenSpout Lip() =>
      (MoltenSpout)ReflectionHelpers.Invoke(runner, "LipSpout")!;
    var heights = new List<float>();
    // The first tick gives each step a canal cell's capacity.
    ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);

    // 110 units fill a cell: 4 drained lower the edge by 0.036 voxels, under the step that redraws.
    drop.PushMetalRaw(110, Iron, 1500f, world.World);
    heights.Add(Lip().Lip.Y);
    drop.DrainMetal(4);
    heights.Add(Lip().Lip.Y);
    drop.DrainMetal(84);
    heights.Add(Lip().Lip.Y);
    drop.DrainMetal(22);
    heights.Add(Lip().Lip.Y);

    float[] expected = [2.333333f, 2.333333f, 1.533333f, 1.533333f];
    for (int i = 0; i < expected.Length; i++)
      Assert.Equal(expected[i], heights[i], 0.0001f);
    Assert.Equal((8f, 152.5f), (Lip().Lip.X, Lip().Lip.Z));
  }

  // Fails when the stream runs on without a pour or stops at the first tick that moved none (mutant: StreamHoldTicks 0):
  // over a start grown full it runs through the tick after its last pour and is dark after the next.
  [Fact]
  public void The_stream_stops_one_tick_after_the_last_pour_into_a_full_start() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(
      world,
      out _,
      out BlockEntityMoltenCanalStart start
    );
    start.PushMetalRaw(start.MaxUnitCapacity - 5, Iron, 1500f, world.World);
    CellAt(world, 10).PushMetalRaw(20, Iron, 1500f, world.World);

    Assert.Equal([true, true, false], PouringTicks(runner, 3));
  }

  // Fails when the stream runs on over an empty runner (mutant: HoldTicks held at StreamHoldTicks).
  [Fact]
  public void The_stream_stops_with_the_last_of_the_metal() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(world, out _, out _);
    CellAt(world, 10).PushMetalRaw(5, Iron, 1500f, world.World);

    Assert.Equal([true, false], PouringTicks(runner, 2));
  }

  // Fails when a drop with no start under it loses its metal, or when the stream runs on for the held tick once the
  // start is gone (mutant: HasStart dropped from HoldTicks).
  [Fact]
  public void With_no_start_the_runner_holds_its_metal_until_one_is_laid() {
    TestWorld world = Stand();
    BlockEntityMoltenCanal level = PlaceLevel(world, Level);
    Assert.True(
      TryRunner(world, BlockFacing.SOUTH, out string failure),
      failure
    );
    var runner = (BlockEntityMoltenCanalSlopeRunner)
      world.GetBlockEntity(Level.SouthCopy())!;
    int Held() => Enumerable.Range(1, 10).Sum(k => CellAt(world, k).CellAmount);
    // More than one tick pours, so metal is left when the start goes.
    for (int i = 0; i < 2; i++) {
      level.PushMetalRaw(100, Iron, 1500f, world.World);
      Run(world, runner, 20);
    }

    Assert.Equal((200, false), (Held(), runner.Pouring));

    BlockPos under = StartUnder(BlockFacing.SOUTH);
    TestPlayer layer = Holder(world);
    layer.Hold(new ItemStack(Code(world, "iiex:molten-canal-start-fire-n")));
    layer.Entity.Pos.SetPos(under.X + 0.5, under.Y, under.Z + 2.5);
    world.Place(
      under.DownCopy(),
      TestBlocks.Configure(new Block(), "test:ground", 9003)
    );
    BlockSelection ground = Aim(under.DownCopy(), BlockFacing.UP);
    AssemblyCandidate shown = HandAssemblyCandidates.Of(
      world.World,
      layer.Player,
      layer.ActiveSlot.Itemstack!.Block,
      ground
    )[0];
    Assert.Null(Lay(world, layer, ground, shown));
    ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);

    Assert.True(runner.Pouring);
    int left = Held();
    Assert.InRange(left, 1, 199);

    world.World.BlockAccessor.SetBlock(0, under);
    Assert.Null(world.GetBlockEntity(under));
    ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);

    Assert.Equal((left, false), (Held(), runner.Pouring));
  }

  private static List<bool> PouringTicks(
    BlockEntityMoltenCanalSlopeRunner runner,
    int ticks
  ) {
    var pouring = new List<bool>();
    for (int i = 0; i < ticks; i++) {
      ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);
      pouring.Add(runner.Pouring);
    }
    return pouring;
  }

  // Fails when the stream goes dark over a full start whose canal draws in every other tick of the runner (mutant:
  // StreamHoldTicks 0).
  [Fact]
  public void The_stream_runs_without_a_gap_into_a_full_start() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(
      world,
      out _,
      out BlockEntityMoltenCanalStart start
    );
    start.PushMetalRaw(start.MaxUnitCapacity, Iron, 1500f, world.World);

    var pouring = new List<bool>();
    for (int i = 0; i < 8; i++) {
      CellAt(world, 10).PushMetalRaw(10, Iron, 1500f, world.World);
      if (i % 2 == 0)
        start.DrainMetal(10);
      ReflectionHelpers.Invoke(runner, "OnServerTick", 1f);
      pouring.Add(runner.Pouring);
    }

    Assert.DoesNotContain(false, pouring);
  }

  #endregion

  #region Chisel

  // Fails when a click on a filler cell does not reach the runner's chisel: the set iron stays in step 5.
  [Fact]
  public void A_chisel_and_hammer_on_a_set_cell_clear_it_and_give_its_bits() {
    TestWorld world = Stand();
    PlaceRunner(world, out _, out _);
    BEBehaviorMoltenCell cell = CellAt(world, 5);
    cell.PushMetalRaw(50, Iron, 300f, world.World);
    cell.UpdateThermal(world.World);
    Assert.True(cell.Solidified);
    TestPlayer player = world.Player("chiseller");
    player.GameMode = EnumGameMode.Creative;
    player.HoldOffHand(HandTool("game:hammer-iron", EnumTool.Hammer));

    Assert.True(
      player.Interact(
        Level.AddCopy(0, 0, 5),
        HandTool("game:chisel-iron", EnumTool.Chisel)
      )
    );

    Assert.Equal(0, cell.CellAmount);
    Assert.Equal(
      10,
      player
        .Hotbar.Select(s => s.Itemstack)
        .Where(s => s?.Collectible.Code.Path == "metalbit-iron")
        .Sum(s => s!.StackSize)
    );
  }

  // Fails when the break leaves out what a cell holds (mutant: SetMetalDrops dropped from GetDrops), or drops the
  // turned variant and not the north one (mutant: new ItemStack(this) as the block drop).
  [Theory]
  [InlineData(0)]
  [InlineData(6)]
  [InlineData(9)]
  public void A_broken_runner_gives_itself_and_the_set_metal_of_its_cells(
    int struck
  ) {
    TestWorld world = Stand();
    PlaceLevel(world, Level, "we");
    PlaceStart(world, StartUnder(BlockFacing.EAST));
    Assert.True(
      TryRunner(world, BlockFacing.EAST, out string failure),
      failure
    );
    BlockPos principal = Level.EastCopy();
    foreach (int k in new[] { 0, 6 }) {
      BEBehaviorMoltenCell cell = world
        .GetBlockEntity(principal.EastCopy(k))!
        .GetBehavior<BEBehaviorMoltenCell>()!;
      cell.PushMetalRaw(50, Iron, 300f, world.World);
      cell.UpdateThermal(world.World);
    }
    world.Drops.Clear();
    world.Spawns.Clear();

    BlockPos at = principal.EastCopy(struck);
    world.GetBlock(at).OnBlockBroken(world.World, at, world.Player().Player);

    ItemStack[] got = [.. world.Drops];
    Assert.Equal(
      ["iiex:molten-canal-slope-red-n"],
      got.Where(s => s.Block != null).Select(s => s.Collectible.Code.ToString())
    );
    Assert.Equal(
      20,
      got.Where(s => s.Collectible.Code.Path == "metalbit-iron")
        .Sum(s => s.StackSize)
    );
    for (int k = 0; k < 10; k++)
      Assert.Equal(0, world.GetBlock(principal.EastCopy(k)).Id);
  }

  // Fails when the runner asks a tool tier or its resistance leaves the canal pieces' (mutant: Resistance dropped from
  // the runner's def).
  [Fact]
  public void A_runner_breaks_as_the_canal_pieces_do() {
    TestWorld world = Stand();
    Block runner = Code(world, "iiex:molten-canal-slope-red-n");
    Block straight = Code(world, "iiex:molten-canal-straight-red-ns");

    Assert.Equal(
      (straight.BlockMaterial, straight.RequiredMiningTier, 2f),
      (runner.BlockMaterial, runner.RequiredMiningTier, runner.Resistance)
    );
  }

  private static ItemStack HandTool(string code, EnumTool tool) =>
    new(
      new Item {
        Code = new AssetLocation(code),
        Tool = tool,
        StorageFlags =
          EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
      }
    );

  // Fails when the line of the missing start is left out, or stands once the start does (mutant: the HasStart test of
  // GetBlockInfo dropped).
  [Theory]
  [InlineData(false, 1)]
  [InlineData(true, 0)]
  public void The_info_names_a_missing_start(bool start, int lines) {
    TestLang.Init();
    TestWorld world = Stand();
    PlaceLevel(world, Level);
    if (start)
      PlaceStart(world, StartUnder(BlockFacing.SOUTH));
    Assert.True(
      TryRunner(world, BlockFacing.SOUTH, out string failure),
      failure
    );
    TestLang.Service.ClearReceivedCalls();

    world
      .GetBlockEntity(Level.SouthCopy())!
      .GetBlockInfo(world.Player("looker").Player, new StringBuilder());

    TestLang
      .Service.Received(lines)
      .Get("iiex:canal-slopeneedsstart", Arg.Any<object[]>());
  }

  // Fails when either line of a cold runner prints a figure (mutant: that line back to ExMeasure).
  [Theory]
  [InlineData(false, "iiex:canal-content2", 4)]
  [InlineData(true, "iiex:canal-solidified", 3)]
  public void A_cold_runner_reads_cold_and_no_figure(
    bool set,
    string key,
    int at
  ) {
    TestLang.Init();
    TestWorld world = Stand();
    BlockEntityMoltenCanalSlopeRunner runner = PlaceRunner(world, out _, out _);
    BEBehaviorMoltenCell cell = CellAt(world, 1);
    cell.PushMetalRaw(10, Iron, 15f, world.World);
    if (set)
      cell.UpdateThermal(world.World);
    Assert.Equal(set, cell.Solidified);
    TestLang.Service.ClearReceivedCalls();

    runner.GetBlockInfo(world.Player("looker").Player, new StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        key,
        Arg.Is<object[]>(a => (string)a[at] == "exlib:metalstate-cold")
      );
  }

  #endregion
}
