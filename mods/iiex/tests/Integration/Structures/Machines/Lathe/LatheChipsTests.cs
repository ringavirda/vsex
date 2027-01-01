using System.Linq;
using System.Reflection;
using System.Text;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Machines.Lathe;
using NSubstitute;
using NSubstitute.ClearExtensions;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The chips on the lathe's bed: what the block info names, the bed click that takes them, and the message
/// when they hold up the next cut.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheChipsTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _lathe;

  public LatheChipsTests(IiexWorld shared) {
    _lathe = new LatheStationTests(shared);
  }

  private static void PutChips(LatheStationTests.Stand s, ItemStack chips) =>
    s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack = chips;

  private static string Info(LatheStationTests.Stand s, TestPlayer player) {
    var text = new StringBuilder();
    s.Lathe.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  private static bool Said(string key, params object[] args) =>
    TestLang
      .Service.ReceivedCalls()
      .Any(call =>
        call.GetMethodInfo().Name == "Get"
        && (string)call.GetArguments()[0]! == key
        && ((object[])call.GetArguments()[1]!).SequenceEqual(args)
      );

  // Fails when the info omits the chips' name or count, or names chips with none lying there (mutant: the chips line printed unconditionally).
  [Fact]
  public void Block_info_names_the_chips_and_their_count_only_while_they_lie_there() {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer player = _lathe.Player();
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();

    Assert.DoesNotContain("iiex:lathe-info-chips", Info(s, player));

    ItemStack chips = _lathe.Stack("test:chips");
    chips.StackSize = 28;
    PutChips(s, chips);

    Assert.Contains("iiex:lathe-info-chips", Info(s, player));
    Assert.True(Said("iiex:lathe-info-chips", chips.GetName(), 28));
  }

  // Fails when the info leaves out the mounted piece, or names a piece with nothing mounted.
  [Fact]
  public void Block_info_names_the_mounted_piece() {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer player = _lathe.Player();
    TestLang.Init();
    TestLang.Service.ClearReceivedCalls();

    Assert.DoesNotContain("iiex:lathe-info-work", Info(s, player));

    _lathe.Mount(s);

    Assert.Contains("iiex:lathe-info-work", Info(s, player));
    Assert.True(
      Said("iiex:lathe-info-work", _lathe.Stack("test:blank").GetName())
    );
  }

  private static bool Holds(TestPlayer player, string code) =>
    Enumerable
      .Range(0, TestPlayer.HotbarSlots)
      .Any(i => player.StackInSlot(i)?.Collectible.Code.ToString() == code);

  private WorldInteraction[] Help(
    LatheStationTests.Stand s,
    TestPlayer player,
    string control
  ) =>
    ((IFillerInteractionTarget)s.Block).GetFillerInteractionHelp(
      _lathe.World.World,
      LatheStationTests.Aim(s, control),
      player.Player,
      s.Pos
    );

  // Fails when the bed click leaves any chips behind or takes the piece with them (mutant: the click gives TakeFromChuck's stack).
  [Fact]
  public void A_click_on_the_bed_gives_every_chip_to_the_hand() {
    LatheStationTests.Stand s = _lathe.Stood();
    _lathe.Mount(s);
    ItemStack chips = _lathe.Stack("test:chips");
    chips.StackSize = 28;
    PutChips(s, chips);
    TestPlayer player = _lathe.Player();

    Assert.True(_lathe.Start(s, player, BlockLathe.BedControl));

    Assert.Null(s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack);
    Assert.Equal(
      28,
      Enumerable
        .Range(0, TestPlayer.HotbarSlots)
        .Select(player.StackInSlot)
        .Single(x => x?.Collectible.Code.ToString() == "test:chips")!
        .StackSize
    );
    Assert.Equal("test:blank", LatheStationTests.Piece(s));
  }

  // Fails when chips a full hand cannot take are lost instead of dropped.
  [Fact]
  public void A_full_hand_drops_the_chips_on_the_ground() {
    LatheStationTests.Stand s = _lathe.Stood();
    PutChips(s, _lathe.Stack("test:chips"));
    TestPlayer player = _lathe.Player();
    for (int i = 0; i < TestPlayer.HotbarSlots; i++)
      player.Hotbar[i].Itemstack = _lathe.Stack("test:other");
    int before = _lathe.World.Drops.Count;

    Assert.True(_lathe.Start(s, player, BlockLathe.BedControl));

    Assert.Null(s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack);
    Assert.False(Holds(player, "test:chips"));
    Assert.Equal(before + 1, _lathe.World.Drops.Count);
  }

  // Fails when a click on a bed with no chips is taken (mutant: the chips test removed).
  [Fact]
  public void A_click_on_a_bare_bed_is_refused() {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer player = _lathe.Player();

    Assert.False(_lathe.Start(s, player, BlockLathe.BedControl));
  }

  // Fails when the bed's help shows with no chips lying there, or does not show once they do (mutant: the condition removed).
  [Fact]
  public void The_bed_help_shows_only_while_chips_lie_there() {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer player = _lathe.Player();

    Assert.Empty(Help(s, player, BlockLathe.BedControl));

    PutChips(s, _lathe.Stack("test:chips"));

    Assert.Equal(
      ["iiex:lathe-help-takechips"],
      Help(s, player, BlockLathe.BedControl).Select(h => h.ActionLangCode)
    );
  }

  private LatheStationTests.Stand Shedding(string? clip = null) {
    MachiningJob job = LatheStationTests.Job(clip: clip) with {
      Byproducts = [new MachiningByproduct("test:chips", 1)],
    };
    return _lathe.Stood(true, job);
  }

  // Fails when chips of another code do not stop the cut, or the message does not name the bed (mutant: the code ignored when the chips are counted).
  [Fact]
  public void Chips_of_another_code_stop_the_cut_and_the_message_names_the_bed() {
    LatheStationTests.Stand s = Shedding();
    _lathe.Mount(s);
    PutChips(s, _lathe.Stack("test:other"));
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();

    _lathe.Start(s, player, BlockLathe.TurretControl);
    _lathe.Second();

    Assert.Equal(MachineCutVerdict.ChipsFull, s.Lathe.Verdict);
    Assert.False(s.Lathe.IsCutting);
    string info = Info(s, player);
    Assert.Contains("iiex:lathe-info-bedother", info);
    Assert.DoesNotContain("exlib:machine-tool-info-chips", info);
  }

  // Fails when a bed with no room for the job's own chips is told as holding another metal, or the message does not
  // name the bed (mutant: the lathe's ChipsInfoKey dropped).
  [Fact]
  public void A_full_bed_is_told_as_full() {
    LatheStationTests.Stand s = Shedding();
    _lathe.Mount(s);
    ItemStack chips = _lathe.Stack("test:chips");
    chips.StackSize = chips.Collectible.MaxStackSize;
    PutChips(s, chips);
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();

    _lathe.Start(s, player, BlockLathe.TurretControl);

    Assert.Contains("iiex:lathe-info-bedfull", Info(s, player));
  }

  // Fails when a lathe still winding in says it cuts at 0% though the bed stops the cut (mutants: the Judge calls
  // dropped from Hold and from the BeforeCut branch).
  [Fact]
  public void The_bed_is_named_from_the_first_moment_of_the_wind_in() {
    LatheStationTests.Stand s = Shedding("feed-l1");
    _lathe.Mount(s);
    PutChips(s, _lathe.Stack("test:other"));
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();

    _lathe.Start(s, player, BlockLathe.TurretControl);
    Assert.Contains("iiex:lathe-info-bedother", Info(s, player));
    _lathe.World.FireBlockEntityTicks(0.25f);

    Assert.False(s.Lathe.WoundIn);
    Assert.Contains("iiex:lathe-info-bedother", Info(s, player));
  }

  // Fails when chips of the same code are refused while there is room.
  [Fact]
  public void Chips_of_the_same_code_do_not_stop_the_cut() {
    LatheStationTests.Stand s = Shedding();
    _lathe.Mount(s);
    PutChips(s, _lathe.Stack("test:chips"));
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();

    _lathe.Start(s, player, BlockLathe.TurretControl);
    _lathe.Second();

    Assert.NotEqual(MachineCutVerdict.ChipsFull, s.Lathe.Verdict);
    Assert.DoesNotContain("iiex:lathe-info-bedfull", Info(s, player));
  }

  private string[] Lines(
    LatheStationTests.Stand s,
    TestPlayer player,
    string control
  ) => [.. Help(s, player, control).Select(h => h.ActionLangCode)];

  // Fails when the feed line shows with nothing mounted, or not once a piece is (mutant: the mounted test removed), on either handwheel.
  [Theory]
  [InlineData(BlockLathe.TurretControl)]
  [InlineData(BlockLathe.TailstockControl)]
  public void The_feed_help_shows_only_with_a_piece_mounted(string control) {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer player = _lathe.Player();

    Assert.Empty(Lines(s, player, control));

    _lathe.Mount(s);

    Assert.Equal(["iiex:lathe-help-feed"], Lines(s, player, control));
  }

  // Fails when the feed line is hidden, or a line beside it tells of the diagram, on a piece several diagrams choose between (mutant: a second turret line).
  [Fact]
  public void A_piece_with_two_jobs_offers_the_feed_line_alone() {
    LatheStationTests.Stand two = _lathe.Stood(
      true,
      LatheStationTests.Job(fixture: "test:blank"),
      LatheStationTests.Job(output: "test:other", fixture: "test:other")
    );
    _lathe.Mount(two);

    Assert.NotEmpty(two.Lathe.DiagramsNeeded());
    Assert.Equal(
      ["iiex:lathe-help-feed"],
      Lines(two, _lathe.Player(), BlockLathe.TurretControl)
    );
  }

  // Fails when the fit line shows with an empty hand or a thing that is no cutter, or not with a cutter (mutant: the held test removed).
  [Fact]
  public void The_fit_help_shows_only_with_a_cutter_in_hand() {
    LatheStationTests.Stand s = _lathe.Stood(tool: false);
    TestPlayer player = _lathe.Player();

    Assert.Empty(Lines(s, player, BlockLathe.CutterControl));

    player.Hold(_lathe.Stack("test:other"));
    Assert.Empty(Lines(s, player, BlockLathe.CutterControl));

    player.Hold(_lathe.Stack("test:cutter"));
    Assert.Equal(
      ["iiex:lathe-help-cutter"],
      Lines(s, player, BlockLathe.CutterControl)
    );
  }

  // Fails when the take-out line shows with no cutter fitted, or not with one (mutant: the fitted test removed).
  [Fact]
  public void The_cutter_take_out_help_shows_only_with_a_cutter_fitted() {
    LatheStationTests.Stand bare = _lathe.Stood(tool: false);
    LatheStationTests.Stand fitted = _lathe.Stood();
    TestPlayer player = _lathe.Player();

    Assert.Empty(Lines(bare, player, BlockLathe.CutterControl));
    Assert.Equal(
      ["iiex:lathe-help-takecutter"],
      Lines(fitted, player, BlockLathe.CutterControl)
    );
  }

  // Fails when the mount line shows with an empty hand or an occupied chuck, or not with a piece in hand and room (mutant: the hand test or the room test removed).
  [Fact]
  public void The_mount_help_shows_only_with_a_piece_in_hand_and_room() {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer empty = _lathe.Player();
    TestPlayer holding = _lathe.Player(_lathe.Stack("test:blank"));
    s.Lathe.SetPose(_lathe.Stack("test:blank"));

    Assert.Empty(Lines(s, empty, BlockLathe.ChuckControl));
    Assert.Equal(
      ["iiex:lathe-help-mount"],
      Lines(s, holding, BlockLathe.ChuckControl)
    );

    _lathe.Mount(s);

    Assert.DoesNotContain(
      "iiex:lathe-help-mount",
      Lines(s, holding, BlockLathe.ChuckControl)
    );
  }

  // Fails when the take-out line shows with nothing mounted, or not once a piece is (mutant: the mounted test removed).
  [Fact]
  public void The_take_out_help_shows_only_with_a_piece_mounted() {
    LatheStationTests.Stand s = _lathe.Stood();
    TestPlayer player = _lathe.Player();

    Assert.Empty(Lines(s, player, BlockLathe.ChuckControl));

    _lathe.Mount(s);

    Assert.Equal(
      ["iiex:lathe-help-takework"],
      Lines(s, player, BlockLathe.ChuckControl)
    );
  }

  // Fails when the shipped cutter's wear attribute is not read: the worn cutter vanishes from the lathe.
  [Theory]
  [InlineData("iron")]
  [InlineData("steel")]
  public void Spent_cutter_at_the_lathe_drops_into_the_chips(string metal) {
    LatheStationTests.Stand s = _lathe.Stood();
    Item cutter = _lathe.World.RegisterItem($"test:wornout-{metal}");
    cutter.Durability = 1;
    cutter.Attributes = new JsonObject(
      MachineCutterItemDefinitions.Definitions("iiex").Single().ToJson()[
        "attributesByType"
      ]![$"*-{metal}"]!
    );
    _lathe.World.RegisterItem($"iiex:spentmachinecutter-{metal}");
    s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack =
      new ItemStack(cutter);
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();
    _lathe.Start(s, player, BlockLathe.TurretControl);
    _lathe.Mount(s);
    _lathe.WindIn(s, player);
    for (int i = 0; i < 40 && LatheStationTests.Piece(s) == "test:blank"; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.Second();
    }

    Assert.Null(s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack);
    Assert.Equal(
      $"iiex:spentmachinecutter-{metal}",
      s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot]
        .Itemstack!.Collectible.Code.ToString()
    );
  }
}
