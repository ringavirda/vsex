using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's station: the lever, the window, the cutter cell and the west cover on the real block with its
/// footprint and a drive seeded at the body cell.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperStationTests : IClassFixture<IiexWorld> {
  private const float PeriodJoules = 140_000_000f;
  private const string Blank = "test:shaperblank";
  private const string Planed = "test:shaperplaned";
  private const string Chips = "test:shaperchips";
  private const string Keyseat = "test:shaperkeyseat";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;
  private readonly Item _cutter;

  public ShaperStationTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    foreach (string code in new[] { Blank, Planed, Chips, Keyseat })
      _world.RegisterItem(code);
    _cutter = _world.RegisterItem("test:shapercutter");
    _cutter.Durability = 3;
    _cutter.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
  }

  internal sealed class TestShaper : BlockEntityShaper {
    public readonly TestCuts JobSet = new();
    public JobRegistry? Registry;
    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      Registry
      ?? _bridge.Of(
        ToolJobBridge.Shipped("iiex:shaper"),
        JobSet,
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;

    public string Key => DrawKey;
  }

  internal sealed record Stand(TestShaper Shaper, BlockPos Pos, Block Block);

  private static MachiningJob Job(string input, string output) =>
    new(
      "plane",
      input,
      output,
      1,
      "castiron",
      null,
      PeriodJoules,
      0,
      1,
      null,
      [],
      [],
      null
    );

  /// <summary>The <c>type</c> state of the shaper stood.</summary>
  internal string Hand { get; init; } = "shaper";

  /// <summary>The jobs of the shaper stood; null for the test's own.</summary>
  internal JobRegistry? Registry { get; init; }

  internal Stand Stood(bool tool = true) {
    BlockPos cell = _shared.Cell(6);
    return StoodAt(new BlockPos(cell.X + 4, 0, cell.Z + 3), tool, true);
  }

  private Stand StoodAt(BlockPos pos, bool tool, bool complete) {
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:forming-{Hand}-n")
    );
    var shaper = new TestShaper { Registry = Registry };
    shaper.JobSet.Contribute([Job(Blank, Planed)]);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, shaper);
    _world.Initialize(shaper);
    if (complete)
      RccFake.Complete(shaper);
    if (tool)
      shaper.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack =
        new ItemStack(_cutter);
    return new Stand(shaper, pos, block);
  }

  private void Turn(Stand s) =>
    MpRunSeed.Turn(_world, new BlockPos(s.Pos.X, s.Pos.Y, s.Pos.Z - 1), 5f);

  internal void Second(int times = 1) {
    for (int i = 0; i < times; i++)
      _world.FireBlockEntityTicks(1f);
  }

  // The click lands in the middle of a moving control's box; a cell's control needs no point.
  private static BlockSelection Aim(Stand s, string control) {
    Cuboidf? box = MovingBoxes.Carries(s.Block, control)
      ? MovingBoxes
        .At(s.Block, s.Shaper, 0, false)
        .Single(found => found.Control == control)
        .Box
      : null;
    return new BlockSelection {
      Position = s.Pos,
      SelectionBoxId = control,
      HitPosition = box is null
        ? new Vec3d()
        : new Vec3d(box.MidX, box.MidY, box.MidZ),
    };
  }

  internal bool Start(Stand s, TestPlayer player, string control) =>
    ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
      _world.World,
      player.Player,
      Aim(s, control),
      s.Pos
    );

  private bool Step(Stand s, TestPlayer player, string control) =>
    ((IFillerInteractionTarget)s.Block).OnFillerInteractStep(
      0.5f,
      _world.World,
      player.Player,
      Aim(s, control),
      s.Pos
    );

  private void Stop(Stand s, TestPlayer player, string control) =>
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

  private ItemStack Stack(string code) =>
    new(_world.World.GetItem(new AssetLocation(code))!);

  private static string? Code(Stand s, int slot) =>
    s.Shaper.Inventory[slot].Itemstack?.Collectible.Code.ToString();

  private bool Received(TestPlayer player, string code) =>
    player
      .Player.InventoryManager.ReceivedCalls()
      .Any(call =>
        call.GetMethodInfo().Name == "TryGiveItemstack"
        && ((ItemStack)call.GetArguments()[0]!).Collectible.Code.ToString()
          == code
      ) || _world.Drops.Any(d => d.Collectible.Code.ToString() == code);

  private static double Joules(BlockEntityMachineTool machine) {
    var tree = new TreeAttribute();
    machine.ToTreeAttributes(tree);
    return tree.GetDouble("toolJoules");
  }

  // At its own place: the fixture's free cells are spent by the other tests.
  private Stand Cutting(int y) {
    Stand s = StoodAt(new BlockPos(8, y, 8), true, true);
    Turn(s);
    s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(
      Blank
    );
    Assert.True(s.Shaper.TryStart());
    return s;
  }

  // Fails when the cut's clock does not follow the calendar's speed, as under FastForwardMode.Replay.
  [Fact]
  public void Sleep_speeds_a_cut() {
    Stand s = Cutting(20);
    Second();
    double awake = Joules(s.Shaper);

    _world.Calendar.SpeedOfTime.Returns(180f);
    Second();

    Assert.True(awake > 0d);
    Assert.Equal(3d * awake, Joules(s.Shaper) - awake, 6);
  }

  // Fails when the day away, or a day the calendar skips over the loaded chunk, is replayed or credited, as under
  // FastForwardMode.Replay.
  [Fact]
  public void A_self_fed_shaper_unloaded_for_a_day_has_cut_nothing() {
    Stand s = Cutting(28);
    Second();
    _world.Tick();
    double cut = Joules(s.Shaper);
    var saved = new TreeAttribute();
    s.Shaper.ToTreeAttributes(saved);
    s.Shaper.OnBlockUnloaded();

    _world.AdvanceHours(24);
    var back = new TestShaper();
    back.JobSet.Contribute([Job(Blank, Planed)]);
    _world.Place(s.Pos, s.Block, back);
    back.FromTreeAttributes(saved, _world.World);
    _world.Initialize(back);
    RccFake.Complete(back);
    Turn(s);
    _world.AdvanceHours(24);
    _world.Tick(5);

    Assert.True(cut > 0d);
    Assert.Equal(cut, Joules(back), 6);
    Turn(s);
    Second();
    Assert.Equal(2d * cut, Joules(back), 6);
  }

  // The stage before the one that builds the ram.
  private const int Unrammed = 2;

  // Above the ground cells the other tests take, with the block's own construction behaviour.
  private (Stand, ExRightClickConstructable) Unbuilt() {
    Stand s = StoodAt(new BlockPos(8, 12, 8), false, false);
    var rcc = new ExRightClickConstructable(s.Shaper);
    s.Shaper.Behaviors.Add(rcc);
    rcc.Initialize(
      _world.Api,
      s.Block.BlockEntityBehaviors.Single(b =>
        b.Name == "ExRightClickConstructable"
      ).properties
    );
    rcc.Construction.CurrentCompletedStage = Unrammed;
    return (s, rcc);
  }

  private bool Build(Stand s, ExRightClickConstructable rcc) {
    TestPlayer player = Player();
    player.GameMode = EnumGameMode.Creative;
    player.Entity.Controls.CtrlKey = true;
    EnumHandling handling = EnumHandling.PassThrough;
    return rcc.OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = s.Pos.Copy() },
      ref handling
    );
  }

  // Fails when a stage does not bring its moving parts to the entity test (mutant: no MovingIn in
  // ArrivingCollision).
  [Theory]
  [InlineData(2, 0)]
  [InlineData(1, -2)]
  public void A_player_where_the_ram_will_be_refuses_its_stage(int up, int z) {
    (Stand s, ExRightClickConstructable rcc) = Unbuilt();
    Action leave = StandingEntity.In(_world, s.Pos.AddCopy(0, up, z), false);

    Build(s, rcc);
    Assert.Equal(Unrammed, rcc.CurrentCompletedStage);

    leave();
    Build(s, rcc);
    Assert.Equal(Unrammed + 1, rcc.CurrentCompletedStage);
  }

  // The highest top of a cell's collision, in voxels; 0 for none.
  private int Top(Stand s, int up, int z) {
    BlockPos at = s.Pos.AddCopy(0, up, z);
    return (int)
      _world
        .Accessor.GetBlock(at)
        .GetCollisionBoxes(_world.Accessor, at)
        .Select(b => b.Y2 * 16f)
        .DefaultIfEmpty(0f)
        .Max();
  }

  // Fails when the live boxes hold a part before its stage (mutant: MovingBoxes.At does not skip by StageOf).
  [Fact]
  public void The_ram_is_not_solid_before_it_is_built() {
    (Stand s, ExRightClickConstructable rcc) = Unbuilt();

    Assert.Equal(0, Top(s, 2, 0));
    Assert.Equal(0, Top(s, 1, -2));

    rcc.Construction.CurrentCompletedStage = Unrammed + 1;

    Assert.Equal(8, Top(s, 2, 0));
    Assert.Equal(16, Top(s, 1, -2));
  }

  // Fails when the shaft host is read from any other cell than the body cell north of the principal (mutant: DriveOffset (0, 0, 0)).
  [Fact]
  public void The_drive_is_the_body_cell() {
    Stand s = Stood();

    Assert.Equal(new BlockPos(s.Pos.X, s.Pos.Y, s.Pos.Z - 1), s.Shaper.Drive);
  }

  private void Mount(Stand s) =>
    Assert.True(Start(s, Player(Stack(Blank)), BlockShaper.WindowControl));

  internal void Spin(Stand s, float speed, double angle = 0d) =>
    MpRunSeed.Turn(
      _world,
      new BlockPos(s.Pos.X, s.Pos.Y, s.Pos.Z - 1),
      speed,
      angle: angle
    );

  // Fails when mounting does not engage the machine (mutant: Mount does not call TryStart): nothing cuts with no click.
  [Fact]
  public void A_mounted_piece_cuts_with_a_cutter_and_a_turning_drive_and_no_click() {
    Stand s = Stood();
    Spin(s, 5f);

    Mount(s);
    Second(2);

    Assert.True(s.Shaper.IsRunning);
    Assert.True(s.Shaper.IsCutting);
    Assert.True(s.Shaper.Progress > 0d);
  }

  // Fails when the cut credits with no cutter fitted (mutant: the kind's tooling check dropped from the verdict, the
  // cut running on a fitted tool of any kind or none).
  [Fact]
  public void No_cutter_no_cut_until_one_is_fitted() {
    Stand s = Stood(tool: false);
    Spin(s, 5f);

    Mount(s);
    Second(2);

    Assert.False(s.Shaper.IsCutting);
    Assert.Equal(0d, s.Shaper.Progress);

    Assert.True(
      Start(s, Player(new ItemStack(_cutter)), BlockShaper.CutterControl)
    );
    Second(2);

    Assert.True(s.Shaper.Progress > 0d);
  }

  // Fails when a machine tool of another kind fits the tool post (mutant: UseCutter fits any IsTool stack), or the
  // refusal is not sent.
  [Fact]
  public void A_drill_bit_is_refused_at_the_tool_post() {
    Stand s = Stood(tool: false);
    _shared.ReleaseLast();
    Item bit = _world.RegisterItem("test:shaperbit");
    bit.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "bit", null, 1))
    );
    TestPlayer player = Player(new ItemStack(bit));

    Assert.True(Start(s, player, BlockShaper.CutterControl));

    Assert.Null(Code(s, BlockEntityMachineTool.ToolSlot));
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        BlockShaper.NeedsCutterError,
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
    Item bit = _world.RegisterItem("test:shaperclientbit");
    bit.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "bit", null, 1))
    );
    const string control = BlockShaper.CutterControl;

    Assert.False(Start(s, stock, control));
    Assert.False(Start(s, bare, control));
    _world.World.Side.Returns(EnumAppSide.Client);
    try {
      Assert.False(Start(s, stock, control));
      Assert.False(Start(s, bare, control));
      Assert.True(Start(s, Player(new ItemStack(_cutter)), control));
      Assert.True(Start(s, Player(new ItemStack(bit)), control));
      bare.Sneaking = true;
      Assert.True(Start(s, bare, control));
    } finally {
      _world.World.Side.Returns(EnumAppSide.Server);
    }
  }

  // Fails when a drive that does not turn lets the cut run (mutant: ReadDrive returns a turning run), and when the
  // cut loses its progress with the drive (mutant: the drive's stop calls TakePiece).
  [Fact]
  public void The_cut_stops_without_the_drive_and_keeps_its_progress() {
    Stand s = Stood();
    Spin(s, 5f);
    Mount(s);
    Second(2);
    double cut = s.Shaper.Progress;
    Assert.True(cut > 0d);

    Spin(s, 0f);
    Second(3);

    Assert.False(s.Shaper.IsCutting);
    Assert.Equal(cut, s.Shaper.Progress, 6);
    Assert.Equal(Blank, Code(s, BlockEntityMachineTool.WorkSlot));

    Spin(s, 5f);
    Second(2);

    Assert.True(s.Shaper.Progress > cut);
  }

  // Fails when the machine engages with no piece (mutant: BeforeCut calls TryStart): the ram strokes with the drive
  // while nothing is run or credited.
  [Fact]
  public void The_ram_strokes_with_no_piece_and_cuts_nothing() {
    Stand s = Stood();
    Spin(s, 5f);

    Second(3);

    Assert.False(s.Shaper.IsRunning);
    Assert.Equal(0d, s.Shaper.Progress);
    Assert.Equal(HeldToolPose.Idle, s.Shaper.RestPose(30).Rest);
  }

  // Fails when a chunk that is away still credits (mutant: BlockEntityShaper.OnBlockUnloaded does nothing, so the
  // cut's tick listener stays registered).
  [Fact]
  public void An_unloaded_chunk_credits_nothing() {
    Stand s = Stood();
    Spin(s, 5f);
    Mount(s);
    Second(2);
    double cut = s.Shaper.Progress;
    Assert.True(cut > 0d);

    _world.Unload(s.Pos);
    Second(5);

    Assert.Equal(cut, s.Shaper.Progress, 6);
  }

  // Fails when a finished job stays engaged (mutant: BeforeCut returns true without stopping): the piece waits idle for
  // a hand and does not run on.
  [Fact]
  public void A_done_piece_waits_for_an_empty_hand() {
    Stand s = Stood();
    Spin(s, 5f);
    Mount(s);

    Second(400);

    Assert.Equal(Planed, Code(s, BlockEntityMachineTool.WorkSlot));
    Assert.False(s.Shaper.IsRunning);
    Assert.False(s.Shaper.IsCutting);

    TestPlayer taker = Player();
    Assert.True(Start(s, taker, BlockShaper.WindowControl));

    Assert.Null(Code(s, BlockEntityMachineTool.WorkSlot));
    Assert.True(Received(taker, Planed));
  }

  // Fails when the disengaging of a finished job outlives its piece (mutant: TakePiece keeps _finished): the shaper
  // then stops with the new piece uncut.
  [Fact]
  public void A_piece_mounted_as_the_finished_one_leaves_is_cut() {
    Stand s = StoodAt(new BlockPos(8, 36, 8), true, true);
    Spin(s, 5f);
    Mount(s);
    for (
      int i = 0;
      i < 400 && Code(s, BlockEntityMachineTool.WorkSlot) == Blank;
      i++
    )
      Second();
    Assert.Equal(Planed, Code(s, BlockEntityMachineTool.WorkSlot));
    Assert.True(s.Shaper.IsRunning);

    Assert.True(Start(s, Player(), BlockShaper.WindowControl));
    Mount(s);
    Second(2);

    Assert.True(s.Shaper.IsRunning);
    Assert.True(s.Shaper.Progress > 0d);
  }

  // Fails when a piece taken out mid-cut leaves the machine engaged (mutant: TakePiece does not call Stop): the next
  // piece would start from the old run.
  [Fact]
  public void Taking_the_piece_out_disengages() {
    Stand s = Stood();
    Spin(s, 5f);
    Mount(s);
    Second(2);
    Assert.True(s.Shaper.IsRunning);

    Assert.True(Start(s, Player(), BlockShaper.WindowControl));

    Assert.False(s.Shaper.IsRunning);
    Assert.Equal(0d, s.Shaper.Progress);
  }

  // Fails when the empty-handed take at the window goes to the cutter slot (mutant: the take calls FitTool(null)).
  [Fact]
  public void Window_mounts_and_takes() {
    Stand s = Stood();
    TestPlayer player = Player(Stack(Blank));

    Assert.True(Start(s, player, BlockShaper.WindowControl));
    Assert.Equal(Blank, Code(s, BlockEntityMachineTool.WorkSlot));

    TestPlayer taker = Player();
    Assert.True(Start(s, taker, BlockShaper.WindowControl));

    Assert.Null(Code(s, BlockEntityMachineTool.WorkSlot));
    Assert.Equal("test:shapercutter", Code(s, BlockEntityMachineTool.ToolSlot));
    Assert.True(Received(taker, Blank));
  }

  // Fails when the cutter cell sends the cutter to the work slot (mutant: UseCutter calls Mount).
  [Fact]
  public void Cutter_cell_fits_the_cutter() {
    Stand s = Stood(tool: false);
    TestPlayer player = Player(new ItemStack(_cutter));

    Assert.True(Start(s, player, BlockShaper.CutterControl));

    Assert.Equal("test:shapercutter", Code(s, BlockEntityMachineTool.ToolSlot));
    Assert.Null(Code(s, BlockEntityMachineTool.WorkSlot));
  }

  // Fails when a click on the west cover does not flip its state (mutant: ToggleCover leaves _coverOpen as it was).
  [Fact]
  public void Cover_toggles_its_clip() {
    Stand s = Stood();
    TestPlayer player = Player();
    Assert.Null(s.Shaper.CoverClip);

    Assert.True(Start(s, player, BlockShaper.CoverControl));
    Assert.Equal("coveropen", s.Shaper.CoverClip);

    Assert.True(Start(s, player, BlockShaper.CoverControl));
    Assert.Null(s.Shaper.CoverClip);
  }

  // Fails when an empty tool slot leaves the cutter drawn (mutant: HiddenElements ignores the tool slot).
  [Fact]
  public void The_cutter_is_drawn_only_while_one_is_fitted() {
    Stand s = Stood();
    string[] fitted = Tools(s);
    s.Shaper.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;
    string[] empty = Tools(s);

    Assert.Contains(BlockEntityShaper.CutterStock, empty);
    Assert.DoesNotContain(BlockEntityShaper.CutterStock, fitted);
  }

  // Fails when a plain job draws the keyseating bar or a keyseat job draws the cutter (mutant: JobHiddenElements
  // hides the bar on every job).
  [Fact]
  public void A_keyseat_job_draws_the_bar_in_place_of_the_cutter() {
    Stand s = Stood();
    Assert.Contains(BlockEntityShaper.KeyBar, Tools(s));

    s.Shaper.JobSet.Contribute([
      new MachiningJob(
        "plane",
        Keyseat,
        Planed,
        1,
        "castiron",
        null,
        PeriodJoules,
        0,
        1,
        null,
        [],
        [],
        "feed-camring"
      ),
    ]);
    s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(
      Keyseat
    );

    string[] hidden = Tools(s);
    Assert.DoesNotContain(BlockEntityShaper.KeyBar, hidden);
    Assert.Contains(BlockEntityShaper.CutterStock, hidden);
  }

  // Fails when an arbor job leaves the standing table drawn or a table job draws the table aside (mutant: the seat's
  // hides are not read).
  [Fact]
  public void An_arbor_piece_stands_the_table_aside() {
    Stand s = Stood();
    (string? Code, bool OnArbor)[] pieces =
    [
      (null, false),
      ("iiex:gearblankspur-drilled", true),
      ("iiex:spurgear", true),
      ("iiex:gearblanksmall-drilled", true),
      ("iiex:castshaft", false),
    ];
    MachiningJob[] cuts = ToolJobBridge.ShippedCuts([
      .. pieces.Select(p => p.Code).OfType<string>(),
    ]);
    ToolJobBridge.Stock(_world, cuts);
    _world.RegisterItem("iiex:castshaft");
    s.Shaper.JobSet.Contribute(cuts);

    foreach ((string? code, bool onArbor) in pieces) {
      s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = code
        is null
        ? null
        : Stack(code);
      string[] hidden = [.. s.Shaper.HiddenElements() ?? []];
      Assert.Equal(onArbor, hidden.Contains(BlockEntityShaper.Table));
      Assert.Equal(!onArbor, hidden.Contains(BlockEntityShaper.TableAside));
    }
  }

  // Fails when a cutter of another metal leaves the drawing as it was (mutant: DrawKey drops the metal).
  [Fact]
  public void A_cutter_of_another_metal_redraws() {
    Stand s = Stood();
    string steel = s.Shaper.Key;

    _cutter.Variant = new RelaxedReadOnlyDictionary<string, string>(
      new Dictionary<string, string> { ["metal"] = "iron" }
    );

    Assert.NotEqual(steel, s.Shaper.Key);
  }

  private static string[] Tools(Stand s) =>
    [
      .. (s.Shaper.HiddenElements() ?? []).Where(e =>
        e is BlockEntityShaper.CutterStock or BlockEntityShaper.KeyBar
      ),
    ];

  private static JObject LayoutAttributes() =>
    (JObject)
      DefinitionLayouts.Resolved(IiexFileDefs.Block("forming/shaper"))[
        "attributes"
      ]!;

  private static CellBoxes LayoutPrincipal() =>
    CellBoxes.Read(new JsonObject(LayoutAttributes()["principalCell"]))!;

  private static Cuboidf[] CoverBoxes(Stand s) =>
    [
      .. ControlBoxes
        .Compose(
          LayoutPrincipal(),
          id => s.Shaper.StateOf(id) ?? ControlState.Shown,
          int.MaxValue
        )
        .Selection.Where(b =>
          (b as CuboidfWithId)?.Id == BlockShaper.CoverControl
        ),
    ];

  // Fails when opening the cover leaves the hit box on the shut leaf (mutant: StateOf returns null).
  [Fact]
  public void Opening_the_cover_moves_its_hit_box() {
    Stand s = Stood();
    TestPlayer player = Player();
    Assert.Empty(CoverBoxes(s));

    Assert.True(Start(s, player, BlockShaper.CoverControl));

    Cuboidf open = Assert.Single(CoverBoxes(s));
    Assert.Equal(-0.125f, open.X1);
    Assert.Null(s.Shaper.StateOf("window"));

    Assert.True(Start(s, player, BlockShaper.CoverControl));
    Assert.Empty(CoverBoxes(s));
  }

  private string[] Help(Stand s, TestPlayer player, string control) =>
    [
      .. ((IFillerInteractionTarget)s.Block)
        .GetFillerInteractionHelp(
          _world.World,
          Aim(s, control),
          player.Player,
          s.Pos
        )
        .Select(h => h.ActionLangCode),
    ];

  private void Chip(Stand s, int count) {
    Item chips = _world.World.GetItem(new AssetLocation(Chips))!;
    chips.MaxStackSize = 30;
    s.Shaper.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack =
      count > 0 ? new ItemStack(chips, count) : null;
  }

  // Fails when a box of the plan names a control the block has no help table for, a part standing as a body having
  // none (mutant: a control id of the plan with no entry in HelpTables, or the standard given the kind control).
  [Fact]
  public void Every_box_is_a_control_or_a_body() {
    JObject attributes = LayoutAttributes();
    IReadOnlyList<BlockControl> controls = BlockControls.Parse(
      new JsonObject(attributes["controls"])
    );
    string[] ids = [.. controls.Select(c => c.Id)];
    IEnumerable<string> boxed = attributes["fillerOffsets"]!
      .Cast<JObject>()
      .Append((JObject)attributes["principalCell"]!)
      .Select(r => CellBoxes.Read(new JsonObject(r))!)
      .SelectMany(c =>
        (c.Controls ?? [])
          .Select(b => b.Id)
          .Concat((c.Doors ?? []).Select(d => d.Control))
      )
      .Distinct();

    Assert.All(boxed, id => Assert.Contains(id, ids));
    Assert.All(
      controls.Where(c => c.Kind != "part" && c.Id != "hold").Select(c => c.Id),
      id => Assert.Contains(id, BlockShaper.HelpedControls)
    );
  }

  // Fails when the window's lines ignore the work slot (mutant: When of the mount line and the take line always true).
  [Fact]
  public void Window_help_follows_the_slot() {
    Stand s = Stood();
    TestPlayer holding = Player(Stack(Blank));
    TestPlayer empty = Player();

    Assert.Equal(
      ["iiex:shaper-help-mount"],
      Help(s, holding, BlockShaper.WindowControl)
    );
    Assert.Empty(Help(s, empty, BlockShaper.WindowControl));

    s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(
      Blank
    );

    Assert.Equal(
      ["iiex:shaper-help-takework"],
      Help(s, holding, BlockShaper.WindowControl)
    );
    Assert.Equal(
      ["iiex:shaper-help-takework"],
      Help(s, empty, BlockShaper.WindowControl)
    );
  }

  // Fails when a refusal does not carry the held piece's name (mutant: the {0} argument passed empty).
  [Fact]
  public void Refusal_names_the_piece() {
    Stand s = Stood();
    ItemStack other = Stack(Planed);
    TestPlayer player = Player(other);

    Assert.True(Start(s, player, BlockShaper.WindowControl));

    object[] sent = player
      .ServerPlayer!.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
      )
      .Select(c => c.GetArguments())
      .Single();
    Assert.Equal("iiex-shaper-nojob", sent[0]);
    Assert.Equal([other.GetName()], (object[])sent[2]!);
    Assert.NotEmpty(other.GetName());
    Assert.Null(Code(s, BlockEntityMachineTool.WorkSlot));
  }

  // Fails when the foot is routed to the window (mutant: FootControl routed to UseWindow): the chips stay and the piece
  // comes out.
  [Fact]
  public void Foot_gives_the_chips() {
    Stand s = Stood();
    s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(
      Blank
    );
    Chip(s, 5);
    TestPlayer player = Player();

    Assert.True(Start(s, player, BlockShaper.FootControl));

    Assert.Null(Code(s, BlockEntityMachineTool.ChipsSlot));
    Assert.Equal(Blank, Code(s, BlockEntityMachineTool.WorkSlot));
    Assert.True(Received(player, Chips));
  }

  // Fails when the foot shows its line with no chips lying there (mutant: the When of the chips line is true).
  [Fact]
  public void Foot_help_only_with_chips() {
    Stand s = Stood();
    TestPlayer player = Player();

    Assert.Empty(Help(s, player, BlockShaper.FootControl));

    Chip(s, 5);

    Assert.Equal(
      ["iiex:shaper-help-takechips"],
      Help(s, player, BlockShaper.FootControl)
    );
  }

  // Fails when the heap does not follow the chips (mutant: PileStep fixed at 0): every heap hidden at 30 chips.
  [Theory]
  [InlineData(0, new[] { "ChipPile1", "ChipPile2", "ChipPile3" })]
  [InlineData(10, new[] { "ChipPile2", "ChipPile3" })]
  [InlineData(20, new[] { "ChipPile3" })]
  [InlineData(30, new string[0])]
  public void Chips_draw_on_the_foot(int count, string[] hidden) {
    Stand s = Stood();
    Chip(s, count);

    Assert.Equal(
      hidden,
      (s.Shaper.HiddenElements() ?? []).Where(e => e.StartsWith("ChipPile"))
    );
    Assert.All(
      ["ChipPile1", "ChipPile2", "ChipPile3"],
      p =>
        Assert.True(
          ExShapeElements.Matches(p, BlockEntityHeldTool.Drawn(["Base/*"])!),
          p
        )
    );
  }

  // Fails when the block info leaves out the piece or the cutter (mutant: the cutter line dropped).
  [Fact]
  public void Block_info_names_the_piece_and_the_cutter() {
    Stand s = Stood();
    s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(
      Blank
    );
    var info = new System.Text.StringBuilder();

    s.Shaper.GetBlockInfo(Player().Player, info);

    Assert.Contains("shaper-info-work", info.ToString());
    Assert.Contains("shaper-info-cutter", info.ToString());
  }
}
