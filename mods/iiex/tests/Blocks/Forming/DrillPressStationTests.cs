using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine's station: the lever held for the cut, the bed that mounts and takes the work, the bit
/// cell, the foot that gives the chips and the clip the cut plays, on the real block with a drive seeded on its drive
/// cell.</summary>
[Collection(IiexWorldCollection.Name)]
public class DrillPressStationTests : IClassFixture<IiexWorld> {
  private const float PeriodJoules = 140_000_000f;
  private const float RatedSpeed = 10.7f;
  internal const string Blank = "test:drillblank";
  private const string Other = "test:drillother";
  internal const string Drilled = "test:drilled";
  private const string Chips = "test:drillchips";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;
  private readonly Item _bit;

  internal TestWorld World => _world;

  public DrillPressStationTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    foreach (string code in new[] { Blank, Other, Drilled, Chips })
      _world.RegisterItem(code);
    _bit = _world.RegisterItem("test:drillbit");
    _bit.Durability = 3;
    _bit.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "bit", null, 1))
    );
  }

  internal sealed class TestPress : BlockEntityDrillingPress {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();

    public JobRegistry? Registry;

    protected override JobRegistry Jobs =>
      Registry
      ?? _bridge.Of(
        ToolJobBridge.Shipped("iiex:drillpress"),
        JobSet,
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;

    protected override bool OnClient => true;
  }

  internal sealed record Stand(TestPress Press, BlockPos Pos, Block Block);

  internal Stand Stood(
    string clip = "drilldown",
    float? turnAt = null,
    BlockPos? at = null
  ) {
    BlockPos cell = at ?? _shared.Cell(6);
    BlockPos pos = at ?? new BlockPos(cell.X + 4, 0, cell.Z + 2);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-drillingpress-n")
    );
    var press = new TestPress();
    press.JobSet.Contribute([
      new MachiningJob(
        "drill",
        Blank,
        Drilled,
        1,
        "castiron",
        null,
        PeriodJoules,
        0,
        1,
        null,
        [],
        [],
        clip
      ) with
      {
        TurnAt = turnAt,
      },
    ]);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, press);
    _world.Initialize(press);
    RccFake.Complete(press);
    press.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new ItemStack(
      _bit
    );
    return new Stand(press, pos, block);
  }

  internal ItemStack Stack(string code) =>
    new(_world.World.GetItem(new AssetLocation(code))!);

  internal TestPlayer Player(ItemStack? held = null) {
    TestPlayer player = TestPlayer.Create(_world);
    player.Hold(held);
    return player;
  }

  // The click lands in the middle of a moving control's box; a cell's control needs no point.
  internal static BlockSelection Aim(Stand s, string control) {
    Cuboidf? box = MovingBoxes.Carries(s.Block, control)
      ? MovingBoxes
        .At(s.Block, s.Press, 0, false)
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

  // Fails when the placement does not count the bed, a moving part, in the cell in front (mutant: no MovingIn
  // in PlacingCollision).
  [Fact]
  public void A_player_where_the_bed_will_stand_refuses_the_placement() {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 2);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-drillingpress-n")
    );
    var sel = new BlockSelection {
      Position = pos.Copy(),
      Face = BlockFacing.UP,
    };
    string failure = "";
    Action leave = StandingEntity.In(_world, pos.AddCopy(0, 0, 1), false);

    Assert.False(block.CanPlaceBlock(_world.World, null!, sel, ref failure));
    Assert.Equal("entityintersecting", failure);

    leave();
    Assert.True(
      block.CanPlaceBlock(_world.World, null!, sel, ref failure),
      failure
    );
  }

  // Fails when an empty tool slot leaves the bit drawn (mutant: HiddenElements ignores the tool slot).
  [Fact]
  public void The_bit_is_drawn_only_while_one_is_fitted() {
    Stand s = Stood();
    Assert.DoesNotContain("DrillBit", s.Press.HiddenElements() ?? []);

    s.Press.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;

    Assert.Contains("DrillBit", s.Press.HiddenElements() ?? []);
  }

  // Fails when only the shaper leaves out what a seat hides (mutant: HiddenElements leaves SeatHiddenElements out).
  [Fact]
  public void What_the_taken_seat_hides_is_left_out_while_it_holds_a_piece() {
    Stand s = Stood(at: new BlockPos(2, 4, 2));
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    JObject machine = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "jobmachines",
          "drillpress.json"
        )
      )
    );
    machine["seats"]!["blank"]!["hides"] = new JArray("Column");
    Assert.Empty(
      JobLoader.Load(
        [("iiex:config/jobmachines/drillpress.json", machine.ToString())],
        [
          (
            "test:config/jobs/drill.json",
            $$"""
            { "schema": 1, "id": "test:drill", "machine": "iiex:drillpress",
              "inputs": [{ "type": "item", "code": "{{Blank}}" }],
              "outputs": [{ "type": "item", "code": "{{Drilled}}" }],
              "show": { "seat": "blank" },
              "work": { "step": "drill", "material": "castiron", "removed": 1 } }
            """
          ),
        ],
        out _,
        registry
      )
    );
    s.Press.Registry = registry;
    Assert.DoesNotContain("Column", s.Press.HiddenElements() ?? []);

    s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Stack(Blank);

    Assert.Contains("Column", s.Press.HiddenElements() ?? []);
  }

  // Fails when the drive port's second lip half is drawn beside the shaft cell's (mutant: Undrawn answers none).
  [Fact]
  public void The_drive_port_hides_the_lip_half_its_shaft_shows() {
    Stand s = Stood();

    Assert.Contains(
      BlockDrillingPress.HiddenPortLip(s.Press.Block),
      ((IUndrawnElements)s.Press.Block).Undrawn(_world.World)
    );
  }

  internal void Turn(Stand s) =>
    MpRunSeed.Turn(_world, s.Press.Drive, RatedSpeed);

  internal void Second(int times = 1) {
    for (int i = 0; i < times; i++)
      _world.FireBlockEntityTicks(1f);
  }

  internal static string? Piece(Stand s) =>
    s
      .Press.Inventory[BlockEntityMachineTool.WorkSlot]
      .Itemstack?.Collectible.Code.ToString();

  private static string? Tool(Stand s) =>
    s
      .Press.Inventory[BlockEntityMachineTool.ToolSlot]
      .Itemstack?.Collectible.Code.ToString();

  // Fails when the drive is read at the principal or any cell but the one north of it (mutant: DriveOffset (0, 0, 0)).
  [Fact]
  public void Drive_is_the_cell_north_of_the_window() {
    Stand s = Stood();

    Assert.Equal(new BlockPos(s.Pos.X, s.Pos.Y, s.Pos.Z - 1), s.Press.Drive);
  }

  // Fails when the stop of the lever's hold is not routed to the press: the hold outlives the click (mutant: the
  // Release in OnFillerInteractStop removed).
  [Fact]
  public void Hold_feeds_only_while_held() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    Turn(s);
    TestPlayer player = Player();

    Assert.True(Start(s, player, BlockDrillingPress.HoldControl));
    Second();
    Assert.True(Step(s, player, BlockDrillingPress.HoldControl));
    Second();
    double cut = s.Press.Progress;
    Assert.True(cut > 0d);
    Assert.True(s.Press.IsRunning);

    Stop(s, player, BlockDrillingPress.HoldControl);
    Assert.False(s.Press.IsRunning);
    Second(2);

    Assert.Equal(cut, s.Press.Progress, 6);
  }

  // Fails when a step on a control that is not the lever refreshes the hold (mutant: HeldControl accepts any latched
  // control).
  [Fact]
  public void A_step_on_the_bed_is_not_a_hold() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    Turn(s);
    TestPlayer player = Player();

    Assert.False(Step(s, player, BlockDrillingPress.BedControl));
    Second(2);

    Assert.False(s.Press.IsRunning);
    Assert.Equal(0d, s.Press.Progress);
  }

  // Fails when a held lever cuts with the drive at rest (mutant: the cut credited without the drive's speed).
  [Fact]
  public void A_drive_at_rest_stalls_the_cut() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    MpRunSeed.Turn(_world, s.Press.Drive, 0f);
    TestPlayer player = Player();

    Start(s, player, BlockDrillingPress.HoldControl);
    Second();
    Step(s, player, BlockDrillingPress.HoldControl);
    Second();

    Assert.False(s.Press.IsCutting);
    Assert.Equal(0d, s.Press.Progress);
  }

  // Fails when the bed's click on a piece goes anywhere but the work slot (mutant: the mount routed to the bit cell)
  // or its empty-hand click takes the chips instead of the piece (mutant: take routed to the foot).
  [Fact]
  public void Bed_mounts_the_piece_and_takes_it_back() {
    Stand s = Stood();
    s.Press.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = Stack(
      Chips
    );
    TestPlayer holding = Player(Stack(Blank));

    Assert.True(Start(s, holding, BlockDrillingPress.BedControl));
    Assert.Equal(Blank, Piece(s));

    TestPlayer empty = Player();
    Assert.True(Start(s, empty, BlockDrillingPress.BedControl));

    Assert.Null(Piece(s));
    Assert.True(s.Press.HasChips);
  }

  // Fails when the bed mounts a piece no job takes (mutant: the refusal ignored by the router).
  [Fact]
  public void Bed_refuses_a_piece_no_job_takes() {
    Stand s = Stood();
    TestPlayer player = Player(Stack(Other));

    Assert.True(Start(s, player, BlockDrillingPress.BedControl));

    Assert.Null(Piece(s));
  }

  // Fails when an answer outlives a job list that changed and kept its length.
  [Fact]
  public void Takes_follows_a_job_list_of_the_same_length() {
    Stand s = Stood();
    _shared.ReleaseLast();
    Assert.True(s.Press.Takes(Stack(Blank)));
    MachiningJob job = s.Press.JobSet.All[0];

    s.Press.JobSet.Clear();
    s.Press.JobSet.Contribute([job with { Input = Other }]);

    Assert.False(s.Press.Takes(Stack(Blank)));
  }

  // Fails when a press with nothing mounted answers null, and the box lookups go on to the arrays it draws from.
  [Fact]
  public void A_press_with_nothing_mounted_answers_rest() {
    Stand s = Stood();
    _shared.ReleaseLast();

    Assert.Empty(((IMotionSource)s.Press).Motion!.Clips);
  }

  // Fails when the answer for one piece or job list is given for another.
  [Fact]
  public void The_press_takes_what_its_jobs_name_now() {
    Stand s = Stood();
    ItemStack other = Stack(Other);
    Assert.True(s.Press.Takes(Stack(Blank)));
    Assert.False(s.Press.Takes(other));

    s.Press.JobSet.Contribute([
      new MachiningJob(
        "drill",
        Other,
        Drilled,
        1,
        "castiron",
        null,
        PeriodJoules,
        0,
        1,
        null,
        [],
        [],
        "drilldown"
      ),
    ]);

    Assert.True(s.Press.Takes(other));
  }

  // Fails when a bit lands in the work slot, or its take-out does not empty the tool slot (mutant: the bit control
  // calls Mount).
  [Fact]
  public void Bit_cell_fits_and_takes_the_bit() {
    Stand s = Stood();
    s.Press.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;
    TestPlayer fitting = Player(Stack("test:drillbit"));

    Assert.True(Start(s, fitting, BlockDrillingPress.BitControl));

    Assert.Equal("test:drillbit", Tool(s));
    Assert.Null(Piece(s));

    TestPlayer taking = Player();
    taking.Player.Entity.Controls.ShiftKey = true;
    Assert.True(Start(s, taking, BlockDrillingPress.BitControl));
    Assert.Null(Tool(s));
  }

  // Fails when the client takes a click at the bit cell that the server passes on (mutant: UseBit answers the client
  // before it looks at the hand).
  [Fact]
  public void The_client_passes_on_what_the_bit_cell_passes_on() {
    Stand s = Stood();
    _shared.ReleaseLast();
    TestPlayer stock = Player(Stack(Blank));
    TestPlayer bare = Player();
    const string control = BlockDrillingPress.BitControl;

    Assert.False(Start(s, stock, control));
    Assert.False(Start(s, bare, control));
    _world.World.Side.Returns(EnumAppSide.Client);
    try {
      Assert.False(Start(s, stock, control));
      Assert.False(Start(s, bare, control));
      Assert.True(Start(s, Player(Stack("test:drillbit")), control));
      bare.Sneaking = true;
      Assert.True(Start(s, bare, control));
    } finally {
      _world.World.Side.Returns(EnumAppSide.Server);
    }
  }

  // Fails when the foot's click takes the work or does nothing with chips lying there (mutant: foot routed to the
  // bed).
  [Fact]
  public void Foot_gives_the_chips_and_leaves_the_piece() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    s.Press.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = Stack(
      Chips
    );
    TestPlayer player = Player();

    Assert.True(Start(s, player, BlockDrillingPress.FootControl));

    Assert.False(s.Press.HasChips);
    Assert.Equal(Blank, Piece(s));
  }

  // Fails when the drill-down clip plays on the run instead of the cut: with the lever released mid-cut it stands at
  // the cut's fraction, and before any cut at its first frame (mutant: the rest clip read from IsRunning).
  [Fact]
  public void Drilldown_stands_at_the_cut_fraction() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    Turn(s);
    const int frames = 21;

    HeldToolPose before = s.Press.RestPose(frames);
    Assert.Equal("drilldown", before.Rest);
    Assert.Equal(0f, before.Frame);

    TestPlayer player = Player();
    Start(s, player, BlockDrillingPress.HoldControl);
    Second(2);
    Stop(s, player, BlockDrillingPress.HoldControl);
    Assert.False(s.Press.IsRunning);

    HeldToolPose after = s.Press.RestPose(frames);
    Assert.Equal("drilldown", after.Rest);
    Assert.Equal((float)s.Press.Progress * (frames - 1), after.Frame, 3);
    Assert.True(after.Frame > 0f);
  }

  // Fails when the prop stand's job plays the shared clip (mutant: Stood's job given drilldown).
  [Fact]
  public void The_mounted_jobs_own_clip_is_the_rest_clip() {
    Stand s = Stood("feed-d6");
    s.Press.Mount(new DummySlot(Stack(Blank)));

    Assert.Equal("feed-d6", s.Press.RestPose(21).Rest);
  }

  // Fails when nothing mounted still plays a job clip (mutant: the last clip kept).
  [Fact]
  public void Idle_with_nothing_mounted() {
    Stand s = Stood();

    HeldToolPose pose = s.Press.RestPose(21);

    Assert.Equal(HeldToolPose.Idle, pose.Rest);
    Assert.Equal(0f, pose.Frame);
  }

  internal WorldInteraction[] Help(
    Stand s,
    TestPlayer player,
    string control
  ) =>
    ((IFillerInteractionTarget)s.Block).GetFillerInteractionHelp(
      _world.World,
      Aim(s, control),
      player.Player,
      s.Pos
    );

  internal static string[] Codes(WorldInteraction[] lines) =>
    [.. lines.Select(l => l.ActionLangCode)];

  // Fails when a control the plan boxes has no help table to show (mutant: a control id with no help table).
  [Fact]
  public void Every_box_is_a_control_or_a_body() {
    Stand s = Stood();
    s.Press.Mount(new DummySlot(Stack(Blank)));
    s.Press.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = Stack(
      Chips
    );
    TestPlayer player = Player();

    foreach (
      BlockControl control in BlockControls.Parse(
        new JsonObject(
          DefinitionLayouts.Resolved(
            BlockDrillingPress.Definitions("iiex").Single()
          )["attributes"]!["controls"]
        )
      )
    )
      Assert.NotEmpty(Help(s, player, control.Id));
  }

  // Fails when the bed offers to mount with the slot full or the piece unworkable, or offers to take with it empty
  // (mutant: When ignores the slot).
  [Fact]
  public void Bed_help_follows_the_slot() {
    Stand s = Stood();
    TestPlayer holding = Player(Stack(Blank));
    TestPlayer holdingOther = Player(Stack(Other));

    Assert.Equal(
      ["iiex:drillpress-help-mount"],
      Codes(Help(s, holding, BlockDrillingPress.BedControl))
    );
    Assert.Empty(Help(s, holdingOther, BlockDrillingPress.BedControl));

    s.Press.Mount(new DummySlot(Stack(Blank)));

    Assert.Equal(
      ["iiex:drillpress-help-takework"],
      Codes(Help(s, holding, BlockDrillingPress.BedControl))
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
    Item chips = _world.World.GetItem(new AssetLocation(Chips))!;
    chips.MaxStackSize = 30;
    s.Press.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack =
      count > 0 ? new ItemStack(chips, count) : null;

    Assert.Equal(
      hidden,
      (s.Press.HiddenElements() ?? []).Where(e => e.StartsWith("ChipPile"))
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

  // Fails when the bit cell fits a tool of another kind (mutant: the kind check dropped), which then cuts nothing, or
  // the refusal is not sent.
  [Fact]
  public void The_bit_cell_refuses_a_cutter() {
    Stand s = Stood();
    Item cutter = _world.RegisterItem("test:drillcutter");
    cutter.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
    var held = new ItemStack(cutter);
    TestPlayer player = Player(held);

    Assert.True(Start(s, player, BlockDrillingPress.BitControl));
    Assert.Equal(
      _bit,
      s.Press.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack!.Item
    );
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        BlockDrillingPress.NeedsBitError,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
    Assert.DoesNotContain(
      "iiex:drillpress-help-bit",
      Codes(Help(s, player, BlockDrillingPress.BitControl))
    );
  }

  // Fails when an item that is no machine tool is refused as a wrong bit (mutant: the IsTool condition dropped).
  [Fact]
  public void The_bit_cell_says_nothing_of_an_item_that_is_no_tool() {
    Stand s = Stood();
    TestPlayer player = Player(Stack(Other));

    Assert.False(Start(s, player, BlockDrillingPress.BitControl));

    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        BlockDrillingPress.NeedsBitError,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the foot offers the chips with none lying there (mutant: When true).
  [Fact]
  public void Foot_help_only_with_chips() {
    Stand s = Stood();
    TestPlayer player = Player();

    Assert.Empty(Help(s, player, BlockDrillingPress.FootControl));

    s.Press.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = Stack(
      Chips
    );

    Assert.Equal(
      ["iiex:drillpress-help-takechips"],
      Codes(Help(s, player, BlockDrillingPress.FootControl))
    );
  }

  // Fails when the refusal leaves {0} empty instead of the held piece's name (mutant: the name argument "").
  [Fact]
  public void Refusal_names_the_piece() {
    Stand s = Stood();
    ItemStack piece = Stack(Other);
    string name = piece.GetName();
    TestPlayer player = Player(piece);

    Start(s, player, BlockDrillingPress.BedControl);

    Assert.NotEmpty(name);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-drillpress-nojob",
        Arg.Any<string>(),
        Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] == name)
      );
  }
}
