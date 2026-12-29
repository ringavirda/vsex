using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Matrix4x4 = System.Numerics.Matrix4x4;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's station: the held turret, the chuck and cutter cells, the feed clip a mounted piece plays and the
/// kinds' feed, on the real block with its footprint and a drive seeded at its drive cell.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheStationTests : IClassFixture<IiexWorld> {
  private const float PeriodJoules = 140_000_000f;
  private const string Blank = "test:blank";
  private const string Other = "test:other";
  private const string Turned = "test:turned";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  internal TestWorld World => _world;
  private readonly Item _cutter;
  private readonly Item _spare;

  public LatheStationTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    foreach (string code in new[] { Blank, Other, Turned, "test:chips" })
      _world.RegisterItem(code);
    _cutter = Cutter("test:cutter");
    _spare = Cutter("test:cutter2");
  }

  private Item Cutter(string code) {
    Item item = _world.RegisterItem(code);
    item.Durability = 3;
    item.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
    return item;
  }

  internal sealed class TestLathe : BlockEntityLathe, IMpEnergyStorage {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();

    /// <summary>A registry read in place of the bridge's, or null.</summary>
    public JobRegistry? Registry;

    protected override JobRegistry Jobs =>
      Registry
      ?? _bridge.Of(
        ToolJobBridge.Shipped("iiex:lathe"),
        JobSet,
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;

    public bool Drawn;

    /// <summary>Stands for a drive that covers the lathe's standing torque: the seeded run keeps its seeded
    /// speed and the lathe carries the inertia of its shaft, as a run with none stops.</summary>
    public bool Unloaded;

    float IMpEnergyStorage.Inertia => Unloaded ? IiexValues.ShaftInertia : 0f;

    protected override bool IsBuilt => !Unloaded && base.IsBuilt;

    public void JobDone(MachiningJob job) => OnJobDone(job);

    protected override bool OnClient => Drawn || base.OnClient;

    protected override bool BeforeCut(float dt) =>
      Drawn ? WoundIn : base.BeforeCut(dt);
  }

  internal sealed record Stand(TestLathe Lathe, BlockPos Pos, Block Block);

  internal static MachiningJob Job(
    string input = Blank,
    string output = Turned,
    string? fixture = null,
    string? clip = null
  ) =>
    new(
      "turn",
      input,
      output,
      1,
      "castiron",
      null,
      PeriodJoules,
      0,
      1,
      fixture,
      [],
      [],
      clip
    );

  internal Stand Stood(bool tool = true, params MachiningJob[] jobs) =>
    Placed(tool, null, jobs);

  internal Stand Reloaded(TreeAttribute saved, params MachiningJob[] jobs) =>
    Placed(false, saved, jobs);

  /// <summary>The facing of the lathes placed from now on.</summary>
  internal string Facing = "n";

  /// <summary>The <c>type</c> state of the lathes placed from now on.</summary>
  internal string Hand = "lathe";

  /// <summary>The registry of the lathes placed from now on, or null for the bridge's.</summary>
  internal JobRegistry? Registry;

  private Stand Placed(bool tool, TreeAttribute? saved, MachiningJob[] jobs) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 1);
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:forming-{Hand}-{Facing}")
    );
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          Hand + ".json"
        )
      )
    )!;
    BlockLayouts.Bind(block, ShapeMotion.From(shape));
    var lathe = new TestLathe { Registry = Registry };
    MachiningJob[] held = jobs.Length == 0 ? [Job()] : jobs;
    ToolJobBridge.Stock(_world, held);
    lathe.JobSet.Contribute(held);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, lathe);
    if (saved != null)
      lathe.FromTreeAttributes(saved, _world.World);
    _world.Initialize(lathe);
    LatheConstructionTests.Plant(lathe, LatheConstructionTests.Stages - 1);
    if (tool)
      lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack =
        new ItemStack(_cutter);
    return new Stand(lathe, pos, block);
  }

  internal void Turn(Stand s, float speed = 5f) =>
    MpRunSeed.Turn(_world, s.Lathe.Drive, speed);

  internal ItemStack Stack(string code) =>
    new(_world.World.GetItem(new AssetLocation(code))!);

  internal void Mount(Stand s, string code = Blank) {
    s.Lathe.SetFor = s.Lathe.PoseKey(code);
    s.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(code);
  }

  internal void WindIn(Stand s, TestPlayer? holding = null) {
    for (int i = 0; i < 120 && !s.Lathe.WoundIn; i++) {
      if (holding != null)
        Step(s, holding, BlockLathe.TurretControl);
      _world.FireBlockEntityTicks(0.25f);
    }
    Assert.True(s.Lathe.WoundIn);
  }

  internal void Second(int times = 1) {
    for (int i = 0; i < times; i++)
      _world.FireBlockEntityTicks(1f);
  }

  private sealed class Posed((string Clip, float Frame)? pose)
    : BlockEntity,
      IMotionSource {
    public MotionState? Motion =>
      pose is { } at ? MotionState.At(at.Clip, at.Frame) : null;

    public MotionState? PreviousMotion => Motion;
  }

  internal static (string Clip, float Frame)? PoseOf(MotionState? motion) =>
    motion is { Clips: [var shown, ..] } ? (shown.Clip, shown.Frame) : null;

  // The box of a moving control of the north lathe at a pose, in voxels.
  internal static Cuboidf BoxAt(
    Block block,
    string control,
    (string Clip, float Frame)? pose
  ) {
    Cuboidf box = MovingBoxes
      .At(block, new Posed(pose), 0, false)
      .Single(found => found.Control == control)
      .Box;
    return new Cuboidf(
      box.X1 * 16f,
      box.Y1 * 16f,
      box.Z1 * 16f,
      box.X2 * 16f,
      box.Y2 * 16f,
      box.Z2 * 16f
    );
  }

  internal static BlockSelection Aim(Stand s, string control) {
    Cuboidf? box = MovingBoxes.Carries(s.Block, control)
      ? ControlBoxes.BoxesOf(s.Block, s.Lathe, control)[0]
      : null;
    return new BlockSelection {
      Position = s.Pos,
      SelectionBoxId = control,
      HitPosition =
        box == null
          ? new Vec3d()
          : new Vec3d(
            (box.X1 + box.X2) / 2f,
            (box.Y1 + box.Y2) / 2f,
            (box.Z1 + box.Z2) / 2f
          ),
    };
  }

  internal bool Start(Stand s, TestPlayer player, string control) =>
    ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
      _world.World,
      player.Player,
      Aim(s, control),
      s.Pos
    );

  internal bool Step(Stand s, TestPlayer player, string control) =>
    ((IFillerInteractionTarget)s.Block).OnFillerInteractStep(
      0.5f,
      _world.World,
      player.Player,
      Aim(s, control),
      s.Pos
    );

  internal void Stop(Stand s, TestPlayer player, string control) =>
    ((IFillerInteractionTarget)s.Block).OnFillerInteractStop(
      0.5f,
      _world.World,
      player.Player,
      Aim(s, control),
      s.Pos
    );

  internal TestPlayer Player(ItemStack? held = null) {
    TestPlayer player = TestPlayer.Create(_world);
    player.Hold(held);
    return player;
  }

  internal static string? Piece(Stand s) =>
    s
      .Lathe.Inventory[BlockEntityMachineTool.WorkSlot]
      .Itemstack?.Collectible.Code.ToString();

  private bool Received(TestPlayer player, string code) =>
    player
      .Player.InventoryManager.ReceivedCalls()
      .Any(call =>
        call.GetMethodInfo().Name == "TryGiveItemstack"
        && ((ItemStack)call.GetArguments()[0]!).Collectible.Code.ToString()
          == code
      ) || _world.Drops.Any(d => d.Collectible.Code.ToString() == code);

  // Fails when the stop of a held turret is not routed to the lathe: the hold outlives the click.
  [Fact]
  public void The_cut_advances_only_while_the_turret_is_held() {
    Stand s = Stood();
    Mount(s);
    Turn(s);
    TestPlayer player = Player();

    Assert.True(Start(s, player, BlockLathe.TurretControl));
    Second();
    Assert.True(Step(s, player, BlockLathe.TurretControl));
    Second();
    double cut = s.Lathe.Progress;
    Assert.True(cut > 0d);
    Assert.True(s.Lathe.IsRunning);

    Stop(s, player, BlockLathe.TurretControl);
    Assert.False(s.Lathe.IsRunning);
    Second(2);

    Assert.Equal(cut, s.Lathe.Progress, 6);
  }

  // Fails when the handwheel's hold does not feed the cut as the turret's does.
  [Fact]
  public void The_handwheel_feeds_the_cut_as_the_turret_does() {
    Stand s = Stood();
    Mount(s);
    Turn(s);
    TestPlayer player = Player();

    Assert.True(Start(s, player, BlockLathe.TailstockControl));
    Second();

    Assert.True(s.Lathe.Progress > 0d);
    Stop(s, player, BlockLathe.TailstockControl);
    Assert.False(s.Lathe.IsRunning);
  }

  // Fails when a step on a control that is not held is taken, or the stop of one that is not held is dropped.
  [Fact]
  public void A_step_on_the_chuck_is_not_a_hold() {
    Stand s = Stood();
    Mount(s);
    Turn(s);
    TestPlayer player = Player();

    Assert.False(Step(s, player, BlockLathe.ChuckControl));
    Second(2);

    Assert.False(s.Lathe.IsRunning);
    Assert.Equal(0d, s.Lathe.Progress);
  }

  // Fails when a piece taken out of the chuck part cut loses its cut (mutant: TakeFromChuck empties the slot without
  // TakeWork) or mounted again starts over.
  [Fact]
  public void A_part_cut_piece_taken_from_the_chuck_resumes_when_mounted_again() {
    Stand s = Stood();
    Mount(s);
    Turn(s);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);
    Second();
    Stop(s, player, BlockLathe.TurretControl);
    double cut = s.Lathe.Progress;
    Assert.True(cut > 0d);

    ItemStack? taken = s.Lathe.TakeFromChuck();

    Assert.Equal(0d, s.Lathe.Progress);
    Assert.True(WorkProgress.Within(taken?.Attributes) > 0f);
    Assert.Equal(LatheRefusal.None, s.Lathe.Mount(new DummySlot(taken)));
    Assert.Equal(cut, s.Lathe.Progress, 3);
  }

  // Fails when the block's stop empties the work slot after releasing: the piece and the cut it holds are lost.
  [Fact]
  public void Released_the_lathe_keeps_its_progress() {
    Stand s = Stood();
    Mount(s);
    Turn(s);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);
    Second();
    double cut = s.Lathe.Progress;
    Assert.True(cut > 0d);

    Stop(s, player, BlockLathe.TurretControl);
    Second(2);

    Assert.Equal(Blank, Piece(s));
    Assert.Equal(cut, s.Lathe.Progress, 6);
  }

  // Fails when the drive reading is taken from anywhere but the run at the drive cell: a lathe whose run is at rest cuts.
  [Fact]
  public void A_starved_drive_stalls_the_cut() {
    Stand s = Stood();
    Mount(s);
    TestPlayer player = Player();

    Start(s, player, BlockLathe.TurretControl);
    Second();
    Step(s, player, BlockLathe.TurretControl);
    Second();

    Assert.True(s.Lathe.IsRunning);
    Assert.False(s.Lathe.IsCutting);
    Assert.Equal(0d, s.Lathe.Progress);
  }

  // Fails when the cutter cell sends the cutter to the work slot: the lathe stays without a cutter and the piece is not cut.
  [Fact]
  public void No_cutter_no_cut() {
    Stand s = Stood(tool: false);
    Mount(s);
    Turn(s);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);
    Second(2);

    Assert.Equal(0d, s.Lathe.Progress);
    Assert.False(s.Lathe.IsCutting);
    Stop(s, player, BlockLathe.TurretControl);

    player.Hold(new ItemStack(_cutter));
    Assert.True(Start(s, player, BlockLathe.CutterControl));
    Start(s, player, BlockLathe.TurretControl);
    Second(2);

    Assert.Equal(
      "test:cutter",
      s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot]
        .Itemstack?.Collectible.Code.ToString()
    );
    Assert.Equal(Blank, Piece(s));
    Assert.True(s.Lathe.Progress > 0d);
  }

  // Fails when a machine tool of another kind fits the tool post (mutant: UseCutter fits any IsTool stack), or the
  // refusal is not sent.
  [Fact]
  public void A_drill_bit_is_refused_at_the_tool_post() {
    Stand s = Stood(tool: false);
    _shared.ReleaseLast();
    Item bit = _world.RegisterItem("test:lathebit");
    bit.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "bit", null, 1))
    );
    TestPlayer player = Player(new ItemStack(bit));

    Assert.True(Start(s, player, BlockLathe.CutterControl));

    Assert.Null(s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack);
    Assert.Equal(
      "test:lathebit",
      player.ActiveSlot.Itemstack?.Collectible.Code.ToString()
    );
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        BlockLathe.NeedsCutterError,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the client takes a click at the tool post that the server passes on (mutant: UseCutter answers the
  // client before it looks at the hand).
  [Fact]
  public void The_client_passes_on_what_the_tool_post_passes_on() {
    Stand s = Stood();
    _shared.ReleaseLast();
    TestPlayer stock = Player(Stack(Blank));
    TestPlayer bare = Player();
    Item bit = _world.RegisterItem("test:latheclientbit");
    bit.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "bit", null, 1))
    );
    const string control = BlockLathe.CutterControl;

    Assert.False(Start(s, stock, control));
    Assert.False(Start(s, bare, control));
    _world.World.Side.Returns(EnumAppSide.Client);
    try {
      Assert.False(Start(s, stock, control));
      Assert.False(Start(s, bare, control));
      Assert.True(Start(s, Player(new ItemStack(_spare)), control));
      Assert.True(Start(s, Player(new ItemStack(bit)), control));
      bare.Sneaking = true;
      Assert.True(Start(s, bare, control));
    } finally {
      _world.World.Side.Returns(EnumAppSide.Server);
    }
  }

  // Fails when a cutter swap keeps the old cutter from the player, or the empty-handed sneak does not give it back.
  [Fact]
  public void The_cutter_cell_swaps_and_takes_the_cutter() {
    Stand s = Stood();
    TestPlayer player = Player(new ItemStack(_spare));

    Assert.True(Start(s, player, BlockLathe.CutterControl));

    Assert.Equal(
      "test:cutter2",
      s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot]
        .Itemstack?.Collectible.Code.ToString()
    );
    Assert.True(Received(player, "test:cutter"));

    TestPlayer taker2 = Player();
    TestPlayer taker = Player();
    taker.Sneaking = true;
    Assert.False(Start(s, taker2, BlockLathe.CutterControl));
    Assert.NotNull(
      s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack
    );
    Assert.True(Start(s, taker, BlockLathe.CutterControl));
    Assert.Null(s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack);
    Assert.True(Received(taker, "test:cutter2"));
  }

  // Fails when a second piece overwrites or swaps out the mounted one: the first is lost to the player's pocket.
  [Fact]
  public void A_mounted_piece_is_not_replaced() {
    Stand s = Stood(true, Job(), Job(Other));
    s.Lathe.SetFor = s.Lathe.PoseKey(Blank);
    TestPlayer player = Player(Stack(Blank));
    Start(s, player, BlockLathe.ChuckControl);
    player.Hold(Stack(Other));

    Assert.True(Start(s, player, BlockLathe.ChuckControl));

    Assert.Equal(Blank, Piece(s));
    Assert.Equal(
      Other,
      player.ActiveSlot.Itemstack?.Collectible.Code.ToString()
    );
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-lathe-occupied",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the chuck takes a piece no job works (mutant: the nojob refusal dropped from UseChuck).
  [Fact]
  public void A_piece_no_job_works_is_refused_at_the_chuck() {
    Stand s = Stood();
    _world.RegisterItem("iiex:cylinderblank");
    TestPlayer player = Player(Stack("iiex:cylinderblank"));
    player.ActiveSlot.Itemstack!.StackSize = 3;

    Assert.True(Start(s, player, BlockLathe.ChuckControl));

    Assert.Null(Piece(s));
    Assert.Equal(3, player.ActiveSlot.Itemstack!.StackSize);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-lathe-nojob",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the refusal also bars a piece a job takes.
  [Fact]
  public void A_piece_a_job_takes_still_mounts() {
    Stand s = Stood();
    s.Lathe.SetFor = s.Lathe.PoseKey(Blank);
    TestPlayer player = Player(Stack(Blank));

    Assert.True(Start(s, player, BlockLathe.ChuckControl));

    Assert.Equal(Blank, Piece(s));
  }

  // Fails when the take-out gives the chips (mutant: TakeFromChuck's chips step restored), or gives anything after the piece.
  [Fact]
  public void The_chuck_gives_the_piece_only() {
    Stand s = Stood();
    Mount(s);
    s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = Stack(
      "test:chips"
    );

    Assert.Equal(Blank, s.Lathe.TakeFromChuck()?.Collectible.Code.ToString());
    Assert.Null(s.Lathe.TakeFromChuck());
    Assert.NotNull(
      s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack
    );

    Mount(s);
    TestPlayer player = Player();
    Assert.True(Start(s, player, BlockLathe.ChuckControl));
    Assert.Null(Piece(s));
    Assert.True(Received(player, Blank));
  }

  // Fails when the pose waits for the mount: a set tailstock shows its feed clip before any piece is in the chuck.
  [Fact]
  public void Setting_the_tailstock_starts_the_feed_clip_and_the_mount_keeps_it() {
    Stand s = Stood(true, Job(clip: "feed-l1"));
    Assert.Equal(new LathePose("idle"), s.Lathe.CurrentPose);
    TestPlayer player = Player(Stack(Blank));
    Assert.Equal(LatheRefusal.None, s.Lathe.SetPose(Stack(Blank)));
    Assert.Equal(new LathePose("feed-l1"), s.Lathe.CurrentPose);

    Assert.True(Start(s, player, BlockLathe.ChuckControl));

    Assert.Equal(new LathePose("feed-l1"), s.Lathe.CurrentPose);
  }

  // Fails when the take-out sends the tailstock home (mutant: TakeFromChuck clears the set key).
  [Fact]
  public void Taking_the_piece_out_leaves_the_tailstock_set() {
    Stand s = Stood(true, Job(clip: "feed-l1"));
    Mount(s);
    Assert.Equal("feed-l1", s.Lathe.CurrentPose.Rest);
    TestPlayer player = Player();

    Assert.True(Start(s, player, BlockLathe.ChuckControl));

    Assert.Null(Piece(s));
    Assert.Equal(new LathePose("feed-l1"), s.Lathe.CurrentPose);
    Assert.Equal(LatheRefusal.None, s.Lathe.SendHome());
    Assert.Equal(new LathePose("idle"), s.Lathe.CurrentPose);
  }

  // Fails when the turret's frame ignores the cut: it stands at the first frame however far the cut has gone.
  [Fact]
  public void The_turret_stands_at_the_cut_progress() {
    Stand s = Stood(true, Job(clip: "feed-l1"));
    Mount(s);
    Turn(s);
    WindIn(s);
    Assert.Equal(LathePose.WindInFrames, s.Lathe.Frame);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);

    Second(3);

    Assert.True(s.Lathe.Progress > 0d);
    Assert.Equal(20f + (float)s.Lathe.Progress * 99f, s.Lathe.Frame, 3);
  }

  // Fails when every piece plays the first job's clip.
  [Fact]
  public void Feed_clip_is_the_jobs() {
    Stand s = Stood(
      true,
      Job(clip: "feed-l1"),
      Job(Other, Turned, clip: "feed-l4")
    );
    Mount(s);
    Assert.Equal("feed-l1", s.Lathe.CurrentPose.Rest);

    Mount(s, Other);

    Assert.Equal("feed-l4", s.Lathe.CurrentPose.Rest);
  }

  private static void Draw(Stand s, params string[] elements) =>
    ReflectionHelpers.SetProperty(
      s.Lathe.GetBehavior<ExRightClickConstructable>()!,
      "shape",
      new CompositeShape { SelectiveElements = elements }
    );

  /// <summary>Gives <paramref name="world"/> the lathe's shape, as a loaded game holds it.</summary>
  internal static void HoldShape(TestWorld world) {
    var location = new AssetLocation("iiex:shapes/forming/lathe.json");
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<JsonSerializerSettings>())
      .Returns(LatheHoldFeedTests.LoadShape());
    world.Api.Assets.TryGet(Arg.Is(location), Arg.Any<bool>()).Returns(asset);
  }

  private static float Advanced(Stand s, double nodeRad) =>
    LathePose.TrainFrame(nodeRad, LathePose.TrainSign(s.Block.Shape.rotateY));

  private static float TrainFrame(Stand s) =>
    (float)ReflectionHelpers.GetField(s.Lathe, "_cycleFrame")!;

  // Fails when the train waits for the cut: a built lathe whose node turns, with nothing held, stands still
  // (mutant: `if (!IsCutting) return;` at the head of StepTrain).
  [Fact]
  public void A_built_lathe_turns_its_train_without_the_hold() {
    Stand s = Stood();
    Draw(s, "Base/*", "GearGroup/*");
    s.Lathe.StepTrain(MathF.PI / 2f);

    Assert.False(s.Lathe.IsCutting);
    Assert.Equal(Advanced(s, MathF.PI / 2f), TrainFrame(s), 3);
    Assert.NotEqual(0f, TrainFrame(s));
  }

  // Fails when a lathe short of its drive shaft turns its train, or the drive shaft's stage does not start it (mutant:
  // the coupled check dropped).
  [Fact]
  public void A_lathe_short_of_its_drive_shaft_stands_its_train() {
    Stand s = Stood();
    Draw(s, "Base/*", "SpindleGroup/*");
    s.Lathe.StepTrain(1f);
    Assert.Equal(0f, TrainFrame(s));

    Draw(s, "Base/*", "SpindleGroup/*", "GearGroup/*");
    s.Lathe.StepTrain(2f + MathF.PI / 2f);
    Assert.Equal(Advanced(s, 2f + MathF.PI / 2f), TrainFrame(s), 3);
  }

  // Fails when the frame depends on the angles seen before, as a lathe that has only the present angle after a
  // reload would show (mutant: StepTrain adds the delta from the last angle it saw).
  [Fact]
  public void The_train_frame_is_the_nodes_absolute_angle_after_a_reload() {
    Stand s = Stood();
    Draw(s, "GearGroup/*");
    CompositeShape shipped = s.Block.Shape;
    try {
      foreach (float rotateY in new[] { 0f, 90f, 180f, 270f })
        foreach (double node in new[] { 0.0, 0.7, -1.3, 3.0, 7.9, -13.0 }) {
          CompositeShape turned = shipped.Clone();
          turned.rotateY = rotateY;
          s.Block.Shape = turned;
          ReflectionHelpers.SetField(s.Lathe, "_cycleFrame", 0f);

          s.Lathe.StepTrain(node);

          double lip = TrainFrame(s) / LathePose.FramesPerNodeTurn * Math.Tau;
          double gap = (lip - LathePose.TrainSign(rotateY) * node) % Math.Tau;
          Assert.InRange(
            Math.Min(Math.Abs(gap), Math.Tau - Math.Abs(gap)),
            0d,
            0.001d
          );
        }
    } finally {
      s.Block.Shape = shipped;
    }
  }

  // Fails when the train's sense ignores the block's turn (mutant: TrainSign returns a constant -1).
  [Fact]
  public void Train_sign_follows_the_line_at_each_orientation() {
    Assert.Equal(-1f, LathePose.TrainSign(0f));
    Assert.Equal(1f, LathePose.TrainSign(90f));
    Assert.Equal(1f, LathePose.TrainSign(180f));
    Assert.Equal(-1f, LathePose.TrainSign(270f));
  }

  // Fails when a node turn is not thirty frames (mutant: 60 for 30), or the sign is dropped, or the frame does not
  // wrap.
  [Fact]
  public void Train_frame_is_thirty_frames_a_node_turn() {
    Assert.Equal(0f, LathePose.TrainFrame(0d, 1f));
    Assert.Equal(7.5f, LathePose.TrainFrame(MathF.PI / 2f, 1f), 3);
    Assert.Equal(52.5f, LathePose.TrainFrame(-MathF.PI / 2f, 1f), 3);
    Assert.Equal(52.5f, LathePose.TrainFrame(MathF.PI / 2f, -1f), 3);
    Assert.Equal(15f, LathePose.TrainFrame(5d * MathF.PI, 1f), 3);
  }

  // Fails when a feed clip moves faster than its whole travel in two seconds, or the wind-in frames run at the cut's
  // rate.
  [Fact]
  public void The_clips_glide() {
    Assert.Equal(119f, LathePose.Glide(100f, 119f, 3f, 16f), 3);
    Assert.Equal(40.5f, LathePose.Glide(100f, 0f, 1f, 59.5f), 3);
    Assert.Equal(16f, LathePose.Glide(0f, 119f, 1f, 16f), 3);
    Assert.Equal(79.5f, LathePose.Glide(0f, 119f, 1.5f, 40f), 3);
    Assert.Equal(20f - 16f * 0.5f, LathePose.Glide(20f, 0f, 0.5f, 16f), 3);
    Assert.Equal(
      20f - 16f * (1.5f - 30f / 59.5f),
      LathePose.Glide(50f, 0f, 1.5f, 16f),
      3
    );
  }

  // Fails when the tailstock moves faster than 3 voxels a second at a tick of a mount, a held cut or a take-out, the
  // handwheel strays from 180 degrees a voxel, or a clip swaps off frame 0 (mutant: HandVoxelsPerSecond times 10).
  [Fact]
  public void The_tailstock_winds_at_the_hands_rate_and_the_handwheel_turns_with_it() {
    const float tick = 1f / 30f;
    Stand s = Stood(true, Job(clip: "feed-l1-flat-top"));
    s.Lathe.Drawn = true;
    Turn(s);
    var swaps = new List<(string Clip, float Frame)>();
    float last = 0f;
    float widest = 0f;
    float deepest = 0f;
    float furthest = 0f;
    void Run(int ticks) {
      for (int i = 0; i < ticks; i++) {
        s.Lathe.Retarget(s.Lathe.CurrentPose);
        if (s.Lathe.Due() is { } next) {
          swaps.Add((next, s.Lathe.Frame));
          s.Lathe.Shown(next);
        }
        s.Lathe.Advance(tick);
        BEBehaviorMotion motion = s.Lathe.GetBehavior<BEBehaviorMotion>()!;
        float offset = motion.PoseOf("StaticSpindle").Translation.X;
        Matrix4x4 turned = motion.PoseOf("HandleSpindle");
        float handle = MathF.Atan2(turned.M23, turned.M22) * GameMath.RAD2DEG;
        Assert.True(
          System.Math.Abs(offset - last) <= 3f / 30f + 1e-3f,
          $"StaticSpindle offsetX moved {offset - last:0.0000} voxels in one tick, from {last:0.000} to {offset:0.000}"
        );
        Assert.True(
          System.Math.Abs(GameMath.AngleDegDistance(handle, 180f * offset))
            <= 0.1f,
          $"HandleSpindle rotationX {handle:0.00} against 180 x StaticSpindle offsetX {offset:0.000}"
        );
        widest = System.Math.Max(widest, System.Math.Abs(offset - last));
        deepest = System.Math.Min(deepest, offset);
        last = offset;
        furthest = System.Math.Max(furthest, s.Lathe.Frame);
      }
    }

    s.Lathe.Shown(LathePose.Idle);
    Run(5);
    Mount(s);
    Run(60);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);
    for (int i = 0; i < 600 && Piece(s) == Blank; i++) {
      Step(s, player, BlockLathe.TurretControl);
      Second();
      Run(30);
    }
    Run(60);
    Assert.Equal(Turned, Piece(s));
    Stop(s, player, BlockLathe.TurretControl);
    Start(s, TestPlayer.Create(_world), BlockLathe.ChuckControl);
    s.Lathe.SendHome();
    Run(450);

    Assert.Equal(
      new[] { "feed-l1-flat-top", "idle" },
      swaps.Select(w => w.Clip)
    );
    Assert.All(swaps, w => Assert.Equal(0f, w.Frame));
    Assert.Equal(LathePose.FeedLastFrame, furthest, 3);
    Assert.Equal(-31.1f, deepest, 2);
    Assert.Equal(3f / 30f, widest, 2);
    Assert.Equal(0f, last, 3);
  }

  // Fails when an anchor of the mounts' table is dropped from the kind, or the kind is not held.
  [Fact]
  public void The_lathe_kind_is_held_with_its_six_anchors() {
    MachineKind kind = Kind("iiex:lathe");

    Assert.Equal(MachineFeed.Held, kind.Feed);
    Assert.Equal(
      ["centres", "chock", "faceplate", "rod", "rolls", "valvebody"],
      kind.Anchors.Select(a => a.Name).Order()
    );
  }

  // Fails when a kind other than the planer and the shaper is self-fed, or either is held.
  [Fact]
  public void Only_the_planer_and_the_shaper_are_self_fed() {
    var self = TestKinds
      .All.Where(k => k.Code.StartsWith("iiex:") && k.Feed == MachineFeed.Self)
      .Select(k => k.Code)
      .ToList();

    Assert.Equal(["iiex:planer", "iiex:shaper"], self.Order());
  }

  private const string Rod = "game:rod-iron";
  private const string TurnedRod = "iiex:turnedrod-iron";

  private Stand StoodOnTheRodJob() {
    MachiningJob l4 = TestCuts.Shipped.All.Single(j => j.Matches("turn", Rod));
    return Stood(true, l4);
  }

  // Fails when L4's output is not the turned rod: the held cut ends in another item.
  [Fact]
  public void Rod_turns_to_a_turned_rod_while_held() {
    Stand s = StoodOnTheRodJob();
    Mount(s, Rod);
    Turn(s);
    WindIn(s);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);

    for (int i = 0; i < 30 && Piece(s) == Rod; i++) {
      Step(s, player, BlockLathe.TurretControl);
      Second();
    }

    Assert.Equal(TurnedRod, Piece(s));
    Assert.Equal(
      "iiex:cuttings-iron",
      s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot]
        .Itemstack?.Collectible.Code.ToString()
    );
  }

  // Fails when the rod's mount is dropped from the kind: the rod falls back to the step's anchor, which the lathe's turn step does not name.
  [Fact]
  public void The_rod_mounts_on_the_spindle_axis() {
    Stand s = StoodOnTheRodJob();

    Mount(s, Rod);
    Assert.Equal("rod", s.Lathe.MountedDraw()?.Anchor.Name);
    Mount(s, TurnedRod);
    Assert.Equal("rod", s.Lathe.MountedDraw()?.Anchor.Name);
    Assert.Equal(
      new System.Numerics.Vector3(5.0f, 25.5f, 8.0f),
      s.Lathe.MountedDraw()!.Value.Anchor.Origin
    );
  }

  private const string Slug = "iiex:bushblank-brass";
  private const string Bush = "iiex:bush-brass";

  private Stand StoodOnTheBushJob() {
    MachiningJob l6 = TestCuts.Shipped.All.Single(j => j.Matches("turn", Slug));
    return Stood(true, l6);
  }

  // Fails when L6 sheds no cuttings, or sheds iron's: the bush's brass comes back as the removed 194 u in seven curls.
  [Fact]
  public void Bush_sheds_brass_cuttings() {
    Stand s = StoodOnTheBushJob();
    Mount(s, Slug);
    Turn(s);
    WindIn(s);
    TestPlayer player = Player();
    Start(s, player, BlockLathe.TurretControl);

    for (int i = 0; i < 30 && Piece(s) == Slug; i++) {
      Step(s, player, BlockLathe.TurretControl);
      Second();
    }

    Assert.Equal(Bush, Piece(s));
    ItemStack chips = s.Lathe
      .Inventory[BlockEntityMachineTool.ChipsSlot]
      .Itemstack!;
    Assert.Equal("iiex:cuttings-brass", chips.Collectible.Code.ToString());
    Assert.Equal(7, chips.StackSize);
  }

  // Fails when the slug or the bush leaves the kind's mounts: each falls back to the step's anchor, which the lathe's turn step does not name.
  [Fact]
  public void The_slug_and_the_bush_mount_on_the_faceplate() {
    Stand s = StoodOnTheBushJob();

    Mount(s, Slug);
    Assert.Equal("faceplate", s.Lathe.MountedDraw()?.Anchor.Name);
    Mount(s, Bush);
    Assert.Equal("faceplate", s.Lathe.MountedDraw()?.Anchor.Name);
  }

  // Fails when a lathe job takes a piece the drilling machine drills (mutant: the bevel job's input put back to iiex:castgearblankbevel).
  [Fact]
  public void No_lathe_job_takes_a_piece_the_drilling_machine_drills() {
    string[] drilled =
    [
      .. TestCuts
        .Shipped.All.Where(j => j.Step == "drill")
        .Select(j => j.Input),
    ];

    Assert.NotEmpty(drilled);
    Assert.Empty(
      TestCuts
        .Shipped.All.Where(j => j.Step is "turn" or "bore")
        .Select(j => j.Input)
        .Intersect(drilled)
    );
  }

  private static readonly (
    string Step,
    string Input,
    string Output,
    string Anchor,
    string Clip,
    int Chips
  )[] EyePieces =
  [
    (
      "turn",
      "iiex:gearblankbevel-bored",
      "iiex:gearblankbevel-turned",
      "faceplate",
      "feed-l7",
      1
    ),
  ];

  // Fails when the bevel's turn job is dropped or takes the casting, the bored blank's or the turned blank's mount leaves the
  // kind or its anchor, the job loses its clip or output, or the band sheds other than one cutting.
  [Fact]
  public void Eye_pieces_mount_and_cut_on_the_faceplate() {
    MachiningJob[] jobs =
    [
      .. EyePieces.Select(e =>
        TestCuts.Shipped.All.Single(j => j.Matches(e.Step, e.Input))
      ),
    ];
    Stand s = Stood(true, jobs);
    TestPlayer player = Player();

    foreach (var (job, e) in jobs.Zip(EyePieces)) {
      s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = null;
      s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack =
        new ItemStack(_cutter);
      Mount(s, e.Input);
      Assert.Equal(e.Anchor, s.Lathe.MountedDraw()?.Anchor.Name);
      Assert.Equal(e.Clip, job.Clip);
      Assert.Equal(e.Output, job.Output);

      Turn(s);
      WindIn(s);
      Start(s, player, BlockLathe.TurretControl);
      for (int i = 0; i < 40 && Piece(s) == e.Input; i++) {
        Step(s, player, BlockLathe.TurretControl);
        Second();
      }
      Stop(s, player, BlockLathe.TurretControl);

      Assert.Equal(e.Output, Piece(s));
      Mount(s, e.Output);
      Assert.Equal(e.Anchor, s.Lathe.MountedDraw()?.Anchor.Name);
      ItemStack? chips = s.Lathe
        .Inventory[BlockEntityMachineTool.ChipsSlot]
        .Itemstack;
      Assert.Equal(e.Chips, chips?.StackSize ?? 0);
      s.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = null;
    }
  }

  internal static MachineKind Kind(string code) {
    Assert.True(TestKinds.TryGet(code, out MachineKind? kind));
    return kind!;
  }

  // Fails when a tree read into a standing lathe leaves the clip and frame it was initialised with.
  [Fact]
  public void A_pasted_lathe_shows_the_saved_clip_at_its_frame() {
    Stand s = Placed(true, null, [Job()]);
    ReflectionHelpers.SetField(s.Lathe, "_active", "feed");
    ReflectionHelpers.SetField(s.Lathe, "_frame", 12f);
    var tree = new TreeAttribute();
    s.Lathe.ToTreeAttributes(tree);
    ReflectionHelpers.SetField(s.Lathe, "_active", "");
    ReflectionHelpers.SetField(s.Lathe, "_frame", 0f);

    s.Lathe.FromTreeAttributes(tree, _world.World);

    Assert.Equal("feed", s.Lathe.ShownClip);
    Assert.Equal(12f, s.Lathe.Frame);
    // The class has no cell to spare, and a lathe left on "feed" warns in a later test.
    _world.Accessor.BreakBlock(s.Pos, null);
    _shared.ReleaseLast();
  }
}
