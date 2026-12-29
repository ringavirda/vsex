using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The disengaging coupling joins the "mpshaft" runs at its two faces as an overrunning link that takes its driver side
/// and its claws' way from the line, its one box throws it out and engages it, its HUD reads what it is doing, and its
/// bill takes two box castings.
/// </summary>
public class DisengagingCouplingTests {
  // A negative drive turns the line the other way, as a breast wheel on side n or w does.
  private sealed class DrivenShaft
    : BlockEntityCastIronShaft,
      IMpEnergyProducer,
      IMpEnergyStorage {
    public float Drive { get; set; }

    /// <summary>The cell's inertia, kg*m^2; a shaft cell's when unset.</summary>
    public float? Held { get; set; }

    float IMpEnergyStorage.Inertia => Held ?? Inertia;

    public int DriveSense => Drive < 0f ? -1 : 1;

    /// <summary>Torque lost for each rad/s of speed, Nm; 0 gives the same torque at every speed.</summary>
    public float Falloff { get; set; }

    public float DriveTorque(float speed) =>
      Math.Max(0f, Math.Abs(Drive) - Falloff * Math.Abs(speed));
  }

  // A machine with no inertia and no standing torque, as an unbuilt rolling mill or a stage-0 lathe presents to the run.
  private sealed class BareMember : BEBehaviorNetworkMember {
    public BareMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
    }
  }

  private sealed class BareMachine : BlockEntity {
    public BareMachine() {
      Behaviors.Add(new BareMember(this));
    }
  }

  // A machine with standing torque and no inertia, as a built shaper presents to the run.
  private sealed class StandingMember
    : BEBehaviorNetworkMember,
      IMpEnergyConsumer {
    public StandingMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
    }

    public float StandingNm => 300f;

    public float LoadTorque(float speed) => 0f;
  }

  private sealed class StandingMachine : BlockEntity {
    public StandingMachine() {
      Behaviors.Add(new StandingMember(this));
    }
  }

  // On a chunk corner: the north and west neighbours lie in other chunks.
  internal static readonly BlockPos At = new(32, 64, 32);

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  private static BlockCastIronShaft ShaftBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      orientation == "ns" ? 701 : 702,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  private static string Axis(string side) => side is "n" or "s" ? "ns" : "we";

  // A producer for a drive, a plain shaft (no producer) for null.
  private static BlockEntityCastIronShaft Shaft(float? drive) =>
    drive is { } d
      ? new DrivenShaft { Drive = d }
      : new BlockEntityCastIronShaft();

  // The cell beside the coupling at its port 0 (step -1) or port 1 (step 1).
  private static BlockPos Port(Block coupling, int step) =>
    At.AddCopy(((BlockDisengagingCoupling)coupling).PortFace(At, step));

  private static BlockPos Port(BlockEntityDisengagingCoupling be, int step) =>
    Port(be.Block, step);

  private static NodeKey PortKey(int step) =>
    NodeKey.Port(At, step < 0 ? 0 : 1);

  // A coupling facing the given side with a shaft on each port: a producer of the given drive, or a plain shaft for null.
  internal static (TestWorld World, BlockEntityDisengagingCoupling Be) Scene(
    string side,
    float? port0,
    float? port1,
    string hand = "drawn",
    bool bareDriven = false,
    bool standingDriven = false
  ) {
    var (world, block) = Defined(hand, side);
    world.Accessor.SetBlock(block.Id, At);
    var be = (BlockEntityDisengagingCoupling)world.GetBlockEntity(At)!;
    foreach (var (step, drive) in new[] { (-1, port0), (1, port1) }) {
      BlockPos pos = Port(be, step);
      world.Place(
        pos,
        ShaftBlock(Axis(side)),
        step > 0 && standingDriven ? new StandingMachine()
          : step > 0 && bareDriven ? new BareMachine()
          : Shaft(drive)
      );
      world.AddNode(pos, "mpshaft");
    }
    world.Initialize(be);
    return (world, be);
  }

  private static DrivenShaft Producer(
    TestWorld world,
    BlockEntityDisengagingCoupling be,
    int step
  ) => (DrivenShaft)world.GetBlockEntity(Port(be, step))!;

  // A world holding the coupling's and the filler's blocks, and the coupling block of the given hand and side.
  private static (TestWorld World, Block Block) Defined(
    string hand,
    string side
  ) {
    TestLang.Init();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");

    ExBlockDef def = BlockDisengagingCoupling.Definitions("iiex").Single();
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    foreach (var variant in DefinitionCodes.Expand(filler))
      world.DefineBlock(filler, variant);
    Block block = null!;
    foreach (var variant in DefinitionCodes.Expand(def)) {
      Block defined = world.DefineBlock(def, variant);
      if (variant.Code.EndsWith($"-disengagingcoupling-{side}-{hand}"))
        block = defined;
    }
    return (world, block);
  }

  // Fails when a port draws the lip half its shaft cell also draws, or both: a north-facing coupling shows LipS
  // north and LipN south (mutant: HiddenLips returns the shown half).
  [Theory]
  [InlineData("n", "drawn", "LipN", "LipS")]
  [InlineData("e", "drawn", "LipS", "LipN")]
  [InlineData("s", "drawn", "LipS", "LipN")]
  [InlineData("w", "drawn", "LipN", "LipS")]
  [InlineData("n", "mirror", "LipN", "LipS")]
  [InlineData("e", "mirror", "LipS", "LipN")]
  [InlineData("s", "mirror", "LipS", "LipN")]
  [InlineData("w", "mirror", "LipN", "LipS")]
  public void A_port_hides_the_lip_half_its_world_face_leaves_to_the_shaft(
    string side,
    string hand,
    string hiddenNorth,
    string hiddenSouth
  ) {
    var (world, block) = Defined(hand, side);
    using (world) {
      Assert.Equal(
        [$"CouplingN{hiddenNorth}", $"CouplingS{hiddenSouth}"],
        BlockDisengagingCoupling.HiddenLips(block)
      );
    }
  }

  // The tree a block entity saves, written to bytes and read back as a loading chunk reads it.
  private static TreeAttribute Saved(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var read = new TreeAttribute();
    read.FromBytes(tree.ToBytes());
    return read;
  }

  /// <summary>
  /// The scene as a fresh server loads it from its saved trees: a new world with no graph, each block entity read
  /// from its bytes. "together" initializes all with no tick between; "coupling" loads the coupling's chunk first and
  /// the other chunk a second later, "other" the reverse.
  /// </summary>
  private static (TestWorld World, BlockEntityDisengagingCoupling Be) Loaded(
    TestWorld saved,
    BlockEntityDisengagingCoupling be,
    string load
  ) {
    var (world, block) = Defined(
      be.Block.Variant["hand"],
      be.Block.Variant["side"]
    );
    var coupling = (BlockEntityDisengagingCoupling)
      world.Api.ClassRegistry.CreateBlockEntity(block.EntityClass);
    coupling.CreateBehaviors(block, world.World);
    world.Place(At, block, coupling);
    coupling.FromTreeAttributes(Saved(be), world.World);
    var shafts = new[] { -1, 1 }
      .Select(step => {
        var old = (BlockEntityCastIronShaft)
          saved.GetBlockEntity(Port(be, step))!;
        BlockEntityCastIronShaft shaft = Shaft((old as DrivenShaft)?.Drive);
        world.Place(old.Pos, old.Block, shaft);
        shaft.FromTreeAttributes(Saved(old), world.World);
        return shaft;
      })
      .ToArray();
    BlockEntity[] all = [coupling, .. shafts];
    if (load == "together") {
      foreach (BlockEntity loaded in all)
        world.Initialize(loaded);
      return (world, coupling);
    }
    BlockPos other = all.First(e => !SameChunk(e.Pos, At)).Pos;
    BlockPos[] chunks = load == "coupling" ? [At, other] : [other, At];
    foreach (BlockPos chunk in chunks)
      world.UnloadChunkAt(chunk);
    foreach (BlockPos chunk in chunks) {
      world.LoadChunkAt(chunk);
      foreach (BlockEntity loaded in all.Where(e => SameChunk(e.Pos, chunk)))
        world.Initialize(loaded);
      world.Tick(1);
    }
    return (world, coupling);
  }

  private static bool SameChunk(BlockPos a, BlockPos b) =>
    a.X / 32 == b.X / 32 && a.Y / 32 == b.Y / 32 && a.Z / 32 == b.Z / 32;

  // The run turns for the given seconds, then the coupling's server tick fires once.
  private static void Run(TestWorld world, int seconds) {
    world.Tick(seconds);
    world.FireBlockEntityTicks(0.25f);
  }

  // One 200 ms network fire: a take and the joints it rebuilds land in different fires.
  private static void Fire(TestWorld world) {
    world.Networks.ListenerTick(
      world.Accessor,
      BlockNetworkModSystem.ListenerIntervalMs / 1000f
    );
    world.FireBlockEntityTicks(0.25f);
  }

  private static float SpeedAt(TestWorld world, BlockPos pos) {
    var store = ((MpShaftNetwork)world.NetworkAt(pos)!).Store;
    return store.NodeSpeed(store.IndexOf(NodeKey.Centre(pos)));
  }

  private static bool BothTurn(
    TestWorld world,
    BlockEntityDisengagingCoupling be
  ) =>
    Math.Abs(SpeedAt(world, Port(be, -1))) > 1f
    && Math.Abs(SpeedAt(world, Port(be, 1))) > 1f;

  // +1 for the drawn hand, -1 for the mirror.
  private static int HandOf(TestWorld world) =>
    world.GetBlock(At).Variant["hand"] == "mirror" ? -1 : 1;

  /// <summary>
  /// The hand whose claws carry a line turning <paramref name="way"/> (+1 or -1 in the run's signed speed) from the
  /// producer at <paramref name="powerStep"/> (-1 port 0, 1 port 1): the drawn claws carry port 0 forward on a drawing
  /// turned 0 or 90 degrees, and every flip of way, power side or a 180-degree turn takes the other hand.
  /// </summary>
  private static int CarryingHand(Block coupling, int way, int powerStep) =>
    way
    * (powerStep < 0 ? 1 : -1)
    * (coupling.Shape.rotateY is 0 or 90 ? 1 : -1);

  private static string Info(BlockEntityDisengagingCoupling be) {
    var text = new StringBuilder();
    be.GetBlockInfo(null!, text);
    return text.ToString();
  }

  private static string State(string name) =>
    $"iiex:disengagingcoupling-{name}";

  // Fails when the coupling keeps a base box beside its control, when the box loses its lever id, or when the box no
  // longer spans the coupling along its run.
  [Theory]
  [InlineData("n", "drawn")]
  [InlineData("n", "mirror")]
  [InlineData("e", "drawn")]
  [InlineData("e", "mirror")]
  [InlineData("s", "drawn")]
  [InlineData("s", "mirror")]
  [InlineData("w", "drawn")]
  [InlineData("w", "mirror")]
  public void One_box_throws_and_engages(string side, string hand) {
    var (world, be) = Scene(side, null, null, hand);

    Cuboidf box = Assert.Single(
      world.GetBlock(At).GetSelectionBoxes(world.Accessor, At)
    );
    Assert.Equal("lever", Assert.IsType<CuboidfWithId>(box).Id);
    Assert.Equal(
      1.375f,
      Axis(side) == "ns" ? box.Z2 - box.Z1 : box.X2 - box.X1,
      3
    );

    Assert.True(world.Player().UseControl(At, "lever"));
    Assert.True(be.Thrown);
    Assert.False(be.Link.Engaged);

    Assert.True(world.Player().UseControl(At, "lever"));
    Assert.False(be.Thrown);
    Assert.True(be.Link.Engaged);
  }

  // Fails when an engage onto a standing machine brakes the line before it starts (mutants: Inertia reads 0;
  // MpShaftNetwork.MeetCatches takes the share of a linear step).
  [Fact]
  public void Engaging_onto_a_standing_machine_brings_it_up_at_once_and_the_line_keeps_its_speed() {
    var (world, be) = Scene("n", 5000f, null, standingDriven: true);
    BlockPos driver = Port(be, -1);
    BlockPos driven = Port(be, 1);
    DrivenShaft producer = Producer(world, be, -1);
    producer.Falloff = 200f;
    producer.Held = 6000f;
    world.Player().UseControl(At, "lever");
    Assert.True(be.Thrown);
    Run(world, 600);
    float before = SpeedAt(world, driver);
    Assert.True(Math.Abs(before) > 1f, $"the line turns: {before}");
    Assert.Equal(0f, SpeedAt(world, driven), 3);

    world.Player().UseControl(At, "lever");
    Assert.False(be.Thrown);
    var seen = new StringBuilder();
    for (int fire = 0; fire < 20; fire++) {
      Fire(world);
      float line = SpeedAt(world, driver);
      float machine = SpeedAt(world, driven);
      seen.Append($" {line:F3}/{machine:F3}");
      Assert.True(
        Math.Abs(line) >= 0.95f * Math.Abs(before),
        $"fire {fire}:{seen}"
      );
      if (fire >= 1)
        Assert.True(
          Math.Abs(Math.Abs(machine) - Math.Abs(line))
            <= 0.01f * Math.Abs(line),
          $"fire {fire}:{seen}"
        );
    }
  }

  // Fails when a thrown side with no machine on it keeps turning (mutant: Inertia and StandingNm read 0, the Step guard
  // `_resist > 0` back).
  [Fact]
  public void A_thrown_side_with_no_standing_machine_on_it_coasts_to_rest() {
    var (world, be) = Scene("n", 300f, null, bareDriven: true);
    BlockPos driven = Port(be, 1);
    world.Tick(3);
    Assert.True(SpeedAt(world, driven) > 1f);

    world.Player().UseControl(At, "lever");
    world.Tick(20);

    Assert.Equal(0f, SpeedAt(world, driven), 3);
    Assert.True(SpeedAt(world, Port(be, -1)) > 1f);
  }

  // Fails when a thrown coupling still carries the driver's speed to the driven side.
  [Fact]
  public void A_thrown_coupling_carries_nothing() {
    var (world, be) = Scene("n", 1000f, null);
    world.Player().UseControl(At, "lever");

    world.Tick(30);

    Assert.True(SpeedAt(world, Port(be, -1)) > 1f);
    Assert.Equal(0f, SpeedAt(world, Port(be, 1)), 3);
  }

  public static TheoryData<string, string, int, int> Lines() {
    var rows = new TheoryData<string, string, int, int>();
    foreach (string side in Sides)
      foreach (string hand in new[] { "drawn", "mirror" })
        foreach (int way in new[] { 1, -1 })
          foreach (int power in new[] { -1, 1 })
            rows.Add(side, hand, way, power);
    return rows;
  }

  // Fails when a coupling carries only the way its placed hand drives (the take, the exchange or the claws' sign per
  // port is lost), or when its info reads overrunning while it carries.
  [Theory]
  [MemberData(nameof(Lines))]
  public void A_coupling_carries_any_line_from_either_side(
    string side,
    string hand,
    int way,
    int power
  ) {
    float drive = 1000f * way;
    var (world, be) = Scene(
      side,
      power < 0 ? drive : null,
      power > 0 ? drive : null,
      hand
    );
    int carrying = CarryingHand(be.Block, way, power);

    for (int pass = 0; pass < 2; pass++) {
      Run(world, 30);

      Assert.True(BothTurn(world, be));
      Assert.Equal(carrying, HandOf(world));
      Assert.Equal(PortKey(power), be.Link.From);
      Assert.Contains(State("engaged"), Info(be));
      Assert.DoesNotContain(State("overrunning"), Info(be));
    }
  }

  public static TheoryData<string, bool, bool> Placements() {
    var rows = new TheoryData<string, bool, bool>();
    foreach (string side in Sides)
      foreach (bool sneak in new[] { false, true })
        foreach (bool running in new[] { false, true })
          rows.Add(side, sneak, running);
    return rows;
  }

  // Fails when sneaking changes the hand, the block is placed in anything but the drawn hand, a standing line takes a hand,
  // the look does not pick the facing, or the picked block or the drop is not the one drawn item.
  [Theory]
  [MemberData(nameof(Placements))]
  public void A_placed_coupling_faces_the_look_and_takes_its_hand_from_the_line(
    string side,
    bool sneak,
    bool running
  ) {
    var (world, sided) = Defined("drawn", side);
    foreach (int step in new[] { -1, 1 }) {
      BlockPos pos = Port(sided, step);
      world.Place(
        pos,
        ShaftBlock(Axis(side)),
        Shaft(step < 0 ? (running ? 1000f : 0f) : null)
      );
      world.AddNode(pos, "mpshaft");
    }
    if (running)
      world.Tick(30);
    var drawn = (BlockDisengagingCoupling)
      world.World.GetBlock(
        new AssetLocation("iiex:mpenergy-disengagingcoupling-n-drawn")
      );
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    (double dx, double dz) = side switch {
      "n" => (0.0, 3.5),
      "s" => (0.0, -3.5),
      "e" => (-3.5, 0.0),
      _ => (3.5, 0.0),
    };
    player.Entity.Pos.SetPos(At.X + 0.5 + dx, At.Y + 0.5, At.Z + 0.5 + dz);
    player.Sneaking = sneak;
    string failure = "";
    Assert.True(
      drawn.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(drawn),
        new BlockSelection {
          Position = At.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );

    Block placed = world.GetBlock(At);
    Assert.Equal(side, placed.Variant["side"]);
    Assert.Equal("drawn", placed.Variant["hand"]);
    Assert.Equal(
      new ItemStack(placed).GetName(),
      placed.GetPlacedBlockName(world.World, At)
    );
    foreach (
      ItemStack stack in new[]
      {
        placed.OnPickBlock(world.World, At),
        placed.GetDrops(world.World, At, player.Player).Single(),
      }
    )
      Assert.Equal(
        "iiex:mpenergy-disengagingcoupling-n-drawn",
        stack.Collectible.Code.ToString()
      );

    var be = (BlockEntityDisengagingCoupling)world.GetBlockEntity(At)!;
    if (!running) {
      Run(world, 30);
      Assert.Equal(1, HandOf(world));
      Producer(world, be, -1).Drive = 1000f;
    }
    Run(world, 30);
    Assert.True(BothTurn(world, be));
    Assert.Equal(CarryingHand(placed, 1, -1), HandOf(world));
  }

  public static TheoryData<string, bool> Changes() {
    var rows = new TheoryData<string, bool>();
    foreach (string side in Sides)
      foreach (bool moved in new[] { false, true })
        rows.Add(side, moved);
    return rows;
  }

  // Fails when a coupling re-takes its driver, its way or its hand once taken, as the line reverses or moves to the
  // other side, or when the reversed line then carries instead of overrunning.
  [Theory]
  [MemberData(nameof(Changes))]
  public void A_taken_coupling_keeps_its_hand_under_a_changed_line(
    string side,
    bool moved
  ) {
    var (world, be) = Scene(side, 1000f, moved ? 0f : null);
    Run(world, 30);
    Assert.True(BothTurn(world, be));
    int hand = HandOf(world);
    NodeKey from = be.Link.From;
    int sense = ((BEBehaviorMpOverrun)be.Link).Sense;

    if (moved) {
      Producer(world, be, -1).Drive = 0f;
      Producer(world, be, 1).Drive = 1000f;
    } else
      Producer(world, be, -1).Drive = -1000f;

    for (int step = 0; step < 3000; step++) {
      Fire(world);
      Assert.Equal(hand, HandOf(world));
      Assert.Equal(from, be.Link.From);
      Assert.Equal(sense, ((BEBehaviorMpOverrun)be.Link).Sense);
    }
    Run(world, 30);
    Assert.Equal(hand, HandOf(world));
    Assert.Equal(from, be.Link.From);
    if (!moved)
      Assert.True(Math.Abs(SpeedAt(world, Port(be, 1))) < 0.01f);
  }

  public static TheoryData<string, int, int, string> Reloads() {
    var rows = new TheoryData<string, int, int, string>();
    foreach (string side in Sides)
      foreach (int way in new[] { 1, -1 })
        foreach (int power in new[] { -1, 1 })
          foreach (string load in new[] { "together", "coupling", "other" })
            rows.Add(side, way, power, load);
    return rows;
  }

  // Fails when the coupling skips its behaviours' saved trees, so a loaded one forgets its driver side or way, or when a
  // load order of its chunk and the shafts' leaves its line in two or changes its hand.
  [Theory]
  [MemberData(nameof(Reloads))]
  public void A_loaded_coupling_keeps_its_take(
    string side,
    int way,
    int power,
    string load
  ) {
    float drive = 1000f * way;
    var (world, be) = Scene(
      side,
      power < 0 ? drive : null,
      power > 0 ? drive : null
    );
    Run(world, 30);
    Assert.True(BothTurn(world, be));
    int hand = HandOf(world);
    NodeKey from = be.Link.From;
    int sense = ((BEBehaviorMpOverrun)be.Link).Sense;

    var (loaded, coupling) = Loaded(world, be, load);

    Assert.Equal(hand, HandOf(loaded));
    Assert.Equal(from, coupling.Link.From);
    Assert.Equal(sense, ((BEBehaviorMpOverrun)coupling.Link).Sense);
    Run(loaded, 30);
    Assert.True(BothTurn(loaded, coupling));
    Assert.Equal(hand, HandOf(loaded));
    Assert.Equal(from, coupling.Link.From);
  }

  // Fails when a thrown coupling loads engaged, or when it no longer carries once engaged after the load.
  [Theory]
  [InlineData("n", "together")]
  [InlineData("s", "coupling")]
  [InlineData("e", "other")]
  [InlineData("w", "coupling")]
  public void A_loaded_thrown_coupling_stays_thrown(string side, string load) {
    var (world, be) = Scene(side, null, -1000f);
    Run(world, 30);
    int hand = HandOf(world);
    world.Player().UseControl(At, "lever");

    var (loaded, coupling) = Loaded(world, be, load);

    Assert.True(coupling.Thrown);
    Assert.Equal(hand, HandOf(loaded));
    loaded.Player().UseControl(At, "lever");
    Run(loaded, 30);
    Assert.True(BothTurn(loaded, coupling));
    Assert.Equal(hand, HandOf(loaded));
  }

  // Fails when the taken hand is not saved: the loaded coupling then takes the line again, and the line that reversed
  // after the load takes its other hand.
  [Theory]
  [InlineData("s", 1)]
  [InlineData("n", -1)]
  public void A_loaded_coupling_keeps_its_hand_under_a_reversed_line(
    string side,
    int way
  ) {
    var (world, be) = Scene(side, 1000f * way, null);
    Run(world, 30);
    int hand = HandOf(world);
    NodeKey from = be.Link.From;
    Assert.True(
      Saved(be).GetBool(BlockEntityDisengagingCoupling.HandTakenState)
    );

    var (loaded, coupling) = Loaded(world, be, "together");
    Producer(loaded, coupling, -1).Drive = -1000f * way;
    Run(loaded, 300);
    Run(loaded, 300);

    Assert.Equal(hand, HandOf(loaded));
    Assert.Equal(from, coupling.Link.From);
    Assert.True(Math.Abs(SpeedAt(loaded, Port(coupling, 1))) < 0.01f);
  }

  // Fails when a take the network made before the save but the block entity had not yet seen is lost on load, so the
  // loaded coupling keeps the hand whose claws freewheel under the line.
  [Theory]
  [InlineData("s", 1)]
  [InlineData("n", -1)]
  public void A_take_saved_before_its_hand_exchanges_after_the_load(
    string side,
    int way
  ) {
    var (world, be) = Scene(side, 1000f * way, null);
    world.Tick(30);
    Assert.Equal(1, HandOf(world));
    Assert.False(
      Saved(be).GetBool(BlockEntityDisengagingCoupling.HandTakenState)
    );
    Assert.Equal(-1, CarryingHand(be.Block, way, -1));

    var (loaded, coupling) = Loaded(world, be, "together");
    loaded.FireBlockEntityTicks(0.25f);

    Assert.Equal(-1, HandOf(loaded));
    Assert.Equal(PortKey(-1), coupling.Link.From);
    Run(loaded, 30);
    Assert.True(BothTurn(loaded, coupling));
    Assert.Equal(-1, HandOf(loaded));
  }

  // Fails when a coupling retakes its line while its driven side still turns: loaded before the chunk of its producer,
  // it then takes its weak other side as the driver.
  [Fact]
  public void A_coupling_loaded_before_its_producer_keeps_its_driver() {
    var (world, be) = Scene("s", 0f, -1000f);
    Assert.False(SameChunk(Port(be, 1), At));
    Assert.True(SameChunk(Port(be, -1), At));
    Run(world, 30);
    Assert.Equal(PortKey(1), be.Link.From);
    Assert.True(BothTurn(world, be));
    Producer(world, be, -1).Drive =
      50f * Math.Sign(SpeedAt(world, Port(be, -1)));
    Run(world, 5);

    var (loaded, coupling) = Loaded(world, be, "coupling");

    Assert.Equal(PortKey(1), coupling.Link.From);
    Run(loaded, 30);
    Assert.Equal(PortKey(1), coupling.Link.From);
    Assert.True(BothTurn(loaded, coupling));
  }

  // Fails when the HUD reads Engaged while the driven side runs ahead, when the overrun is not synced to the client, when
  // the overrun takes the driven side as the driver, or when the overrun rate is kept after the driver drives again.
  [Fact]
  public void Hud_reads_overrunning_only_while_the_driven_side_runs_ahead() {
    var (world, be) = Scene("n", 1000f, 0f);
    Run(world, 30);
    Assert.Contains(State("engaged"), Info(be));
    Assert.DoesNotContain(State("overrunning"), Info(be));

    Producer(world, be, 1).Drive = 3000f;
    Run(world, 30);

    Assert.True(be.Overrunning);
    Assert.Contains(State("overrunning"), Info(be));
    Assert.DoesNotContain(State("engaged"), Info(be));
    Assert.Equal(PortKey(-1), be.Link.From);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    var (clientWorld, client) = Scene("n", null, null);
    client.FromTreeAttributes(tree, clientWorld.World);
    Assert.Contains(State("overrunning"), Info(client));

    Producer(world, be, 1).Drive = 0f;
    Run(world, 300);

    Assert.False(be.Overrunning);
    Assert.Contains(State("engaged"), Info(be));
    Assert.DoesNotContain(State("overrunning"), Info(be));
    Assert.Equal(PortKey(-1), be.Link.From);
  }

  // Fails when the overrun clip is chosen from the drawn angle gap instead of the synced couplingOverrun.
  [Fact]
  public void The_overrun_clip_shows_only_while_couplingOverrun_is_set() {
    var (world, client) = Scene("n", null, null);
    var tree = new TreeAttribute();
    tree.SetFloat(BlockEntityDisengagingCoupling.OverrunState, 0f);
    client.FromTreeAttributes(tree, world.World);
    Assert.False(client.OverrunClipShown(false));

    tree.SetFloat(
      BlockEntityDisengagingCoupling.OverrunState,
      BlockEntityDisengagingCoupling.OverrunTurnsPerSecond
    );
    client.FromTreeAttributes(tree, world.World);
    Assert.True(client.OverrunClipShown(false));
    Assert.False(client.OverrunClipShown(true));
  }

  // Fails when the HUD does not read Thrown out once the lever has thrown it.
  [Fact]
  public void Hud_reads_thrown_after_the_lever() {
    var (world, be) = Scene("n", null, null);
    world.Player().UseControl(At, "lever");

    Assert.Contains(State("thrown"), Info(be));
  }

  // Fails when both hands share one shape: the mirror's overrun clip then spins the drawn sense.
  [Fact]
  public void Mirrored_variant_drives_the_other_sense() {
    JObject shapes = (JObject)
      BlockDisengagingCoupling.Definitions("iiex").Single().ToJson()[
        "shapebytype"
      ]!;

    float Sense(string wildcard) {
      string name = ((string)shapes[wildcard]!["base"]!).Split('/').Last();
      var shape = JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "mpenergy",
            name + ".json"
          )
        )
      );
      JToken overrun = shape["animations"]!.Single(a =>
        (string)a["code"]! == "overrun"
      );
      JToken last = overrun["keyframes"]!.Last(k =>
        k["elements"]!["Driven"] != null
      );
      return (float)last["elements"]!["Driven"]!["rotationZ"]!;
    }

    Assert.True(Sense("*-n-drawn") > 0f);
    Assert.True(Sense("*-n-mirror") < 0f);
  }

  /// <summary>What the coupling's grid recipes take.</summary>
  [Collection(SharedIiex.Name)]
  public class Bill(SharedIiex shared) {
    // Fails when the coupling's recipes take fewer than two box castings, or lose the bearings, rods or the one bolt
    // bundle its four seats draw.
    [Fact]
    public void Coupling_bill_takes_two_boxes() {
      TestWorld world = shared.World;
      GridRecipe[] recipes =
      [
        .. world.World.GridRecipes.Where(r =>
          r.Output.ResolvedItemStack.Collectible.Code.ToString()
            .StartsWith("iiex:mpenergy-disengagingcoupling-")
        ),
      ];

      Assert.NotEmpty(recipes);
      Assert.All(
        recipes,
        r => {
          Assert.Equal(2, Quantity(r, "iiex:castcouplingbox"));
          Assert.Equal(2, Quantity(r, "iiex:bearing-plain"));
          Assert.Equal(1, Quantity(r, "iiex:bolt"));
          Assert.Equal(2, Quantity(r, "game:rod-"));
        }
      );
    }

    private static int Quantity(GridRecipe recipe, string codePrefix) =>
      recipe
        .ResolvedIngredients.Where(i => i != null)
        .Single(i => i.Code.ToString().StartsWith(codePrefix))
        .Quantity;
  }

  // Fails when a tree read into a standing coupling leaves the claws connected the default way.
  [Fact]
  public void A_pasted_coupling_keeps_the_driver_it_took() {
    var (world, be) = Scene("n", null, 1000f);
    Run(world, 30);
    var saved = Saved(be);
    Assert.True(saved.GetBool(BlockEntityDisengagingCoupling.HandTakenState));

    var (_, copy) = Scene("n", null, null, be.Block.Variant["hand"]);
    Assert.NotEqual(be.Link.From, copy.Link.From);
    copy.FromTreeAttributes(saved, world.World);

    Assert.Equal(be.Link.From, copy.Link.From);
  }
}
