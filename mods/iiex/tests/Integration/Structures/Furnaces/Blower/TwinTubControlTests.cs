using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.StrokeCounter;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The twin-tub blower's stroke counter, its lid and its receiver instrument, each routed by the id of the
/// control aimed at, at the four facings.</summary>
public class TwinTubControlTests : IDisposable {
  private static readonly BlockPos Pos = new(64, 64, 64);

  /// <summary>The counter's seat, (1,1,0) in the north frame, turned to the placed facing.</summary>
  private BlockPos Seat => Cell(1, 1, 0);

  /// <summary>A cell of the receiver, (1,2,-1) in the north frame, turned to the placed facing.</summary>
  private BlockPos Receiver => Cell(1, 2, -1);

  private BlockPos Cell(int x, int y, int z) =>
    ExOrientation.GlobalPos(
      Pos,
      x,
      y,
      z,
      ((BlockTwinTubMPBlower)_world.GetBlock(Pos)).StructureAngle
    );

  private readonly TestWorld _world = new();
  private readonly TestPlayer _player;

  public TwinTubControlTests() {
    TestLang.Init();
    _world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    _world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    _world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    _world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var power = new MechanicalPowerMod();
    _world.Mods.Register(power);
    power.Start(_world.Api);
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
      }.Concat(BlockTwinTubMPBlower.Definitions("iiex"))
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        _world.DefineBlock(def, variant);
    TwinTubPayment.Register(_world, Stages());
    _player = _world.Player();
    _player.Entity.LocalEyePos.Returns(new Vec3d());
    _player.Entity.WatchedAttributes.SetString("playerUID", "test");
    _world.World.PlayerByUid("test").Returns(_player.Player);
    _player.Entity.RightHandItemSlot.Returns(_player.ActiveSlot);
    _world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);
  }

  public void Dispose() => _world.Dispose();

  private BlockEntityTwinTubMPBlower Place(string orientation) {
    var block = (BlockTwinTubMPBlower)
      _world.World.GetBlock(
        new AssetLocation($"iiex:furnace-twintubblower-{orientation}")
      );
    BlockFacing stand = ExOrientation.RotateFacing(
      BlockFacing.EAST,
      block.StructureAngle
    );
    _player.Entity.Pos.SetPos(
      Pos.X + 0.5 + stand.Normali.X * 5,
      Pos.Y + 0.5,
      Pos.Z + 0.5 + stand.Normali.Z * 5
    );
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        _world.World,
        _player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = Pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(orientation, _world.GetBlock(Pos).Variant["orientation"]);
    return (BlockEntityTwinTubMPBlower)_world.GetBlockEntity(Pos)!;
  }

  private BlockEntityTwinTubMPBlower Build(string orientation, int clicks = 13) {
    BlockEntityTwinTubMPBlower be = Place(orientation);
    Item hammer = _world.RegisterItem("game:hammer-iron");
    hammer.Durability = 100;
    var held = new ItemStack(hammer);
    JArray stages = Stages();
    for (int i = 1; i <= clicks; i++) {
      TwinTubPayment.Stock(_world, _player, stages[i]);
      Assert.True(
        _player.Interact(
          Pos,
          TwinTubPayment.Tool(_world, stages[i], held),
          seconds: 3f
        )
      );
    }
    Assert.Equal(clicks == 13, be.IsConstructed);
    return be;
  }

  private static JArray Stages() =>
    DefinitionStages.Of(BlockTwinTubMPBlower.Definitions("iiex").First());

  private ItemStack Counter() =>
    new(_world.RegisterItem("iiex:" + "strokecounter"));

  private string Info(BlockPos cell, string? look) {
    if (look != null)
      _player.LookAt(cell, look);
    else
      _player.Player.CurrentBlockSelection.Returns(
        new BlockSelection { Position = cell.Copy() }
      );
    var text = new StringBuilder();
    ((BlockEntityTwinTubMPBlower)_world.GetBlockEntity(Pos)!).GetBlockInfo(
      _player.Player,
      text
    );
    return text.ToString();
  }

  public static TheoryData<string> Facings() => ["n", "e", "s", "w"];

  // Fails when the router no longer takes the counter's id.
  [Theory]
  [MemberData(nameof(Facings))]
  public void The_counter_is_fitted_through_its_control(string orientation) {
    BlockEntityTwinTubMPBlower be = Build(orientation);
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;

    Assert.True(_player.UseControl(Seat, "counter", Counter()));

    Assert.True(counter.Fitted);
  }

  // Fails when a wrench on the counter's control does not take the fitted counter off.
  [Theory]
  [MemberData(nameof(Facings))]
  public void A_wrench_on_the_counter_takes_it_off(string orientation) {
    BlockEntityTwinTubMPBlower be = Build(orientation);
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    Assert.True(counter.Fitted);
    var wrench = new ItemStack(_world.RegisterItem("game:wrench-steel"));

    Assert.True(_player.UseControl(Seat, "counter", wrench));

    Assert.False(counter.Fitted);
  }

  private ItemSlot Hold(ItemStack stack) {
    _player.Hold(stack);
    return _player.ActiveSlot;
  }

  // Fails when the counter is fitted to a machine whose stages are not all paid.
  [Fact]
  public void An_unfinished_machine_takes_no_counter() {
    BlockEntityTwinTubMPBlower be = Place("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;

    _player.UseControl(Seat, "counter", Counter());

    Assert.False(counter.Fitted);
  }

  // Fails when the blower prints its own unfinished line again on a look at the seat.
  [Fact]
  public void The_seat_of_an_unfinished_machine_prints_no_machine_line() {
    Place("n");

    Assert.DoesNotContain("blower-info-unfinished", Info(Seat, "counter"));
  }

  // Fails when an empty hand on the counter no longer flips its lid.
  [Theory]
  [MemberData(nameof(Facings))]
  public void The_lid_is_flipped_through_its_control(string orientation) {
    BlockEntityTwinTubMPBlower be = Build(orientation);
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));

    Assert.True(_player.UseControl(Seat, "counter"));
    Assert.True(counter.LidOpen);
    Assert.True(_player.UseControl(Seat, "counter"));
    Assert.False(counter.LidOpen);
  }

  // Fails when the lid offers the verb of the other state (mutant: the LidOpen test inverted in the blower's help).
  [Fact]
  public void The_lid_offers_to_shut_an_open_lid() {
    BlockEntityTwinTubMPBlower be = Build("n");
    be.GetBehavior<BEBehaviorStrokeCounter>()!.TryFit(Hold(Counter()));
    Assert.True(_player.UseControl(Seat, "counter"));

    WorldInteraction[] lines = (
      (BlockTwinTubMPBlower)_world.GetBlock(Pos)
    ).GetPlacedBlockInteractionHelp(
      _world.World,
      new BlockSelection { Position = Pos.Copy(), SelectionBoxId = "counter" },
      _player.Player
    );

    Assert.Contains(lines, l => l.ActionLangCode == "iiex:blower-help-lidshut");
    Assert.DoesNotContain(
      lines,
      l => l.ActionLangCode == "iiex:blower-help-lidopen"
    );
  }

  private static void SampleSpeed(BlockEntityTwinTubMPBlower be, float speed) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    tree.SetFloat("blowerSpeed", speed);
    be.FromTreeAttributes(tree, be.Api.World);
  }

  // Fails when the rate and air lines are dropped, shown with the lid shut, or read from other than the delivered
  // air: at speed 0.3 the blower delivers 598.7 L/s, where the strokes alone would read 29.
  [Fact]
  public void The_open_counter_gives_its_rate_and_air() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    SampleSpeed(be, 0.3f);

    Assert.DoesNotContain("strokecounter-rate", Info(Seat, "counter"));
    counter.TryToggleLid(_player.Player);
    string open = Info(Seat, "counter");

    Assert.Contains("strokecounter-rate", open);
    Assert.Contains("strokecounter-air", open);
    TestLang
      .Service.Received()
      .Get("iiex:strokecounter-rate", Arg.Is<object[]>(a => (int)a[0] == 29));
    TestLang
      .Service.Received()
      .Get(
        "iiex:strokecounter-air",
        Arg.Is<object[]>(a => ((string)a[0]).Contains("598.7"))
      );
  }

  // Fails when the air line ignores the speed: at speed 0 the blower delivers nothing.
  [Fact]
  public void The_air_line_reads_nothing_at_a_standstill() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    counter.TryToggleLid(_player.Player);
    SampleSpeed(be, 0f);

    Info(Seat, "counter");

    TestLang
      .Service.Received()
      .Get(
        "iiex:strokecounter-air",
        Arg.Is<object[]>(a => ((string)a[0]).Contains("0.0"))
      );
  }

  // Fails when the per cent is read on a band, or capped at the drawn 10 rpm: at speed 0.3 the receiver reads
  // 598.7 L/s and 143 %.
  [Fact]
  public void The_receiver_reads_air_and_per_cent_of_the_drawn_crank() {
    BlockEntityTwinTubMPBlower be = Build("n");
    SampleSpeed(be, 0.3f);

    string hud = Info(Receiver, null);

    Assert.Contains("blower-info-blowing", hud);
    TestLang
      .Service.Received()
      .Get(
        "iiex:blower-info-blowing",
        Arg.Is<object[]>(a =>
          ((string)a[0]).Contains("598.7") && (int)a[1] == 143
        )
      );
  }

  // Fails when a falling angle counts nothing (the delta is not taken absolute).
  [Fact]
  public void A_reversed_axle_counts_its_strokes() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    const float turn = 2f * MathF.PI;

    be.FeedStrokes(100f, 1, 1f);
    be.FeedStrokes(100f - 0.75f * turn, 1, 1f);

    Assert.Equal(1, counter.Strokes);
  }

  // Fails when the port's gearing is left out of the count: a ratio of 2 turns the axle twice the network's angle,
  // and a reversed gear counts the same.
  [Theory]
  [InlineData(2f)]
  [InlineData(-2f)]
  public void The_count_follows_the_ports_gearing(float ratio) {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    const float turn = 2f * MathF.PI;

    be.FeedStrokes(100f, 1, ratio);
    be.FeedStrokes(100f + 0.76f * turn, 1, ratio);

    Assert.Equal(3, counter.Strokes);
  }

  // Fails when the angle jump of a port joining another network is counted as strokes.
  [Fact]
  public void Joining_another_network_counts_no_strokes() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    const float turn = 2f * MathF.PI;

    be.FeedStrokes(100f, 1, 1f);
    be.FeedStrokes(100f + 1000f * turn, 2, 1f);
    Assert.Equal(0, counter.Strokes);
    be.FeedStrokes(100f + 1000.5f * turn, 2, 1f);

    Assert.Equal(1, counter.Strokes);
  }

  // Fails when a click where the receiver will stand is taken by a control instead of paying the stage.
  [Fact]
  public void A_click_at_the_receiver_cell_pays_stage_eight() {
    BlockEntityTwinTubMPBlower be = Build("n", clicks: 7);
    Item hammer = _world.RegisterItem("game:hammer-iron");
    hammer.Durability = 100;
    TwinTubPayment.Stock(_world, _player, Stages()[8]);

    Assert.True(_player.Interact(Receiver, new ItemStack(hammer), seconds: 3f));

    Assert.Equal(
      8,
      be.GetBehavior<ExRightClickConstructable>()!.CurrentCompletedStage
    );
    Assert.DoesNotContain("blower-info-unfinished", Info(Receiver, null));
  }

  // Fails when a turn counts other than two strokes, or the leftover of a stroke is dropped between calls.
  [Fact]
  public void The_turns_the_angle_completes_are_counted_two_strokes_each() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    const float turn = 2f * MathF.PI;

    be.FeedStrokes(100f, 1, 1f);
    be.FeedStrokes(100f + 0.75f * turn, 1, 1f);
    Assert.Equal(1, counter.Strokes);
    be.FeedStrokes(100f + 1.51f * turn, 1, 1f);

    Assert.Equal(3, counter.Strokes);
  }

  // Fails when a unit of axle speed is not 5 rad a second of two strokes a turn.
  [Fact]
  public void Speed_one_makes_ninety_five_strokes_a_minute() {
    Assert.Equal(
      95.49f,
      BlockEntityTwinTubMPBlower.StrokesPerMinute(1f),
      0.01f
    );
  }

  // Fails when the counter's reading is shown on a look at the body.
  [Fact]
  public void Each_look_gives_its_own_lines() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    counter.CountStrokes(7);
    counter.TryToggleLid(_player.Player);

    string seat = Info(Seat, "counter");
    string hud = Info(Receiver, null);

    Assert.Contains("strokecounter-strokes", seat);
    Assert.Contains("blower-info-idle", seat);
    Assert.Contains("blower-info-idle", hud);
    Assert.DoesNotContain("strokecounter", hud);
  }

  // Fails when the blower runs the counter's reading itself as well as the pipe base's behaviour loop: the strokes
  // line prints twice with the lid open.
  [Fact]
  public void The_strokes_line_prints_once_with_the_lid_open() {
    BlockEntityTwinTubMPBlower be = Build("n");
    var counter = be.GetBehavior<BEBehaviorStrokeCounter>()!;
    counter.TryFit(Hold(Counter()));
    counter.CountStrokes(7);
    counter.TryToggleLid(_player.Player);

    string seat = Info(Seat, "counter");

    Assert.Single(
      seat.Split('\n'),
      line => line.Contains("strokecounter-strokes")
    );
    Assert.Contains("strokecounter-rate", seat);
  }

  public static TheoryData<int, int, int> BodyCells() {
    var cells = new TheoryData<int, int, int> { { 0, 0, 0 } };
    foreach (
      var at in LayoutCells
        .Of(BlockTwinTubMPBlower.Definitions("iiex").First())
        .Where(c => c.Value.Selection is { Length: > 0 })
        .Select(c => c.Key)
        .Order()
    )
      cells.Add(at.X, at.Y, at.Z);
    return cells;
  }

  // Fails when a look at a body box, named or not, gives no reading (mutant: the reading behind a look at a control).
  [Theory]
  [MemberData(nameof(BodyCells))]
  public void Every_box_of_a_cell_shows_the_readings(int x, int y, int z) {
    BlockEntityTwinTubMPBlower be = Build("n");
    SampleSpeed(be, 0.3f);
    BlockPos cell = Cell(x, y, z);
    Cuboidf[] boxes = _world
      .Accessor.GetBlock(cell)
      .GetSelectionBoxes(_world.Accessor, cell);
    string?[] ids = [.. boxes.Select(b => (b as CuboidfWithId)?.Id).Distinct()];
    Premise.NotEmpty(ids, "boxes of the cell");
    Assert.Contains(null, ids);

    Assert.All(
      ids,
      id => {
        _player.Player.CurrentBlockSelection.Returns(
          new BlockSelection { Position = cell.Copy(), SelectionBoxId = id }
        );
        var text = new StringBuilder();
        be.GetBlockInfo(_player.Player, text);
        Assert.Contains("blower-info-blowing", text.ToString());
      }
    );
  }

  // Fails when the counter's seat drops one of its two lines or the bellows' state.
  [Fact]
  public void The_fitted_counter_shows_both_help_lines_and_the_readings() {
    BlockEntityTwinTubMPBlower be = Build("n");
    be.GetBehavior<BEBehaviorStrokeCounter>()!.TryFit(Hold(Counter()));
    SampleSpeed(be, 0.3f);

    Assert.Contains("blower-info-blowing", Info(Seat, "counter"));
    Assert.Equal(
      ["iiex:blower-help-lidopen", "iiex:blower-help-counteroff"],
      BlowerHelp("counter")
    );
  }

  private string[] BlowerHelp(string? control) =>
    [
      .. ((BlockTwinTubMPBlower)_world.GetBlock(Pos))
        .GetPlacedBlockInteractionHelp(
          _world.World,
          new BlockSelection
          {
            Position = Pos.Copy(),
            SelectionBoxId = control,
          },
          _player.Player
        )
        .Select(l => l.ActionLangCode)
        .Where(code => code.Contains("blower-help")),
    ];

  // Fails when the counter's seat offers the take-off line while none is fitted, or the fit line once one is, or
  // either line carries the other's stacks (mutant: the Fitted test inverted in the blower's help).
  [Theory]
  [InlineData(false, "blower-help-counter", "stroke")]
  [InlineData(true, "blower-help-counteroff", "wrench")]
  public void The_counter_seat_offers_the_line_of_its_state(
    bool fitted,
    string help,
    string stackWord
  ) {
    BlockEntityTwinTubMPBlower be = Build("n");
    _world.RegisterItem("game:wrench-steel");
    ItemStack counter = Counter();
    if (fitted)
      be.GetBehavior<BEBehaviorStrokeCounter>()!.TryFit(Hold(counter));

    WorldInteraction line = Assert.Single(
      (
        (BlockTwinTubMPBlower)_world.GetBlock(Pos)
      ).GetPlacedBlockInteractionHelp(
        _world.World,
        new BlockSelection {
          Position = Pos.Copy(),
          SelectionBoxId = "counter",
        },
        _player.Player
      ),
      l => l.ActionLangCode.Contains("blower-help-counter")
    );

    Assert.Equal(help, line.ActionLangCode.Replace("iiex:", ""));
    Assert.All(
      line.Itemstacks!,
      s => Assert.Contains(stackWord, s.Collectible.Code.Path)
    );
  }

  // Fails when a help line of the counter has no text in a locale.
  [Theory]
  [InlineData("counter")]
  [InlineData("counteroff")]
  [InlineData("lidopen")]
  [InlineData("lidshut")]
  public void A_counter_help_line_has_its_text(string line) {
    foreach (string locale in new[] { "en", "ru", "uk" }) {
      var lang = JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
        )
      );
      Assert.False(
        string.IsNullOrWhiteSpace((string?)lang["blower-help-" + line]),
        $"{locale} carries no text for {line}"
      );
    }
  }

  // Fails when a box with the id of the beam, pitman, a piston or a rod, or any id outside the seven parts and
  // the counter, is drawn on the blower.
  [Fact]
  public void No_box_lies_over_a_moving_part() {
    string[] allowed =
    [
      "tubs",
      "receiver",
      "staging",
      "sills",
      "blastboxes",
      "driveframe",
      "axleport",
      "counter",
    ];

    ExBlockDef def = BlockTwinTubMPBlower.Definitions("iiex").First();
    var cells = LayoutCells.Of(def);

    string[] drawn = cells
      .Values.SelectMany(c => c.Controls!.Select(b => b.Id))
      .Concat(LayoutCells.Controls(def).Select(c => c.Id))
      .Distinct()
      .Order()
      .ToArray();

    Assert.Equal(allowed.Order(), drawn);
    Assert.Equal(41, cells.Count);
    Assert.Single(
      cells.Where(c => c.Value.Controls!.Any(b => b.Id == "axleport")),
      c => c.Key == (0, 1, 0)
    );
  }
}
