using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's roller blank jobs as shipped: the five rolls under their diagrams, the rolls' mount and the
/// sweep's times.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheRollTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _lathe;

  private readonly IiexWorld _shared;

  public LatheRollTests(IiexWorld shared) {
    _shared = shared;
    _lathe = new LatheStationTests(shared);
  }

  private const string RollerBlank = "iiex:castrollerblank";

  private static readonly (
    string Type,
    string Roll,
    int Cuttings,
    double Seconds
  )[] Rolls =
  [
    ("flat-top", "iiex:roll-flat-top", 41, 7.40),
    ("flat-bottom", "iiex:roll-flat-bottom", 28, 6.19),
    ("grooved-top", "iiex:roll-grooved-top", 49, 8.10),
    ("grooved-bottom", "iiex:roll-grooved-bottom", 36, 6.92),
    ("flatwide", "iiex:roll-flatwide", 44, 7.71),
  ];

  private static MachiningJob[] RollerJobs() =>
    [.. TestCuts.Shipped.All.Where(j => j.Matches("turn", RollerBlank))];

  private static string Diagram(string type) =>
    $"iiex:diagram-item-rollers{type}";

  private void Hand(TestPlayer player, string? code) =>
    player.OffHandSlot.Itemstack = code == null ? null : _lathe.Stack(code);

  private void Feed(LatheStationTests.Stand s, TestPlayer player, int seconds) {
    for (int i = 0; i < seconds; i++) {
      _lathe.Step(s, player, BlockLathe.TurretControl);
      _lathe.Second();
    }
  }

  // Fails when a diagram type's job turns another roll, or sheds other cuttings than the removed units make: the
  // piece comes out as the wrong roll or the chips hold the wrong count.
  [Fact]
  public void Each_diagram_type_turns_its_roll() {
    LatheStationTests.Stand s = _lathe.Stood(true, RollerJobs());
    _lathe.Turn(s);
    TestPlayer player = _lathe.Player();
    _lathe.Start(s, player, BlockLathe.TurretControl);

    foreach (var (type, roll, cuttings, _) in Rolls) {
      s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack =
        _lathe.Stack("test:cutter");
      _lathe.Mount(s, RollerBlank);
      Hand(player, Diagram(type));
      _lathe.WindIn(s, player);
      for (int i = 0; i < 40 && LatheStationTests.Piece(s) == RollerBlank; i++)
        Feed(s, player, 1);

      Assert.Equal(roll, LatheStationTests.Piece(s));
      Assert.Equal(
        Diagram(type),
        player.OffHandSlot.Itemstack!.Collectible.Code.ToString()
      );
      ItemSlot chipsSlot = s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot];
      Assert.Equal(
        "iiex:cuttings-castiron",
        chipsSlot.Itemstack!.Collectible.Code.ToString()
      );
      Assert.Equal(cuttings, chipsSlot.Itemstack.StackSize);
      chipsSlot.Itemstack = null;
      Hand(player, null);
    }
  }

  // Fails when a roller blank with no diagram, a diagram of no roll or a diagram of another input in the off hand is cut
  // by some job: it turns to a roll anyway.
  [Theory]
  [InlineData(null)]
  [InlineData("test:other")]
  [InlineData("iiex:diagram-item-plate")]
  [InlineData("iiex:diagram-item-column")]
  public void A_blank_without_its_diagram_waits(string? held) {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      [
        .. RollerJobs(),
        new MachiningJob(
          "turn",
          "test:other",
          "test:turned",
          1,
          "castiron",
          null,
          1f,
          0,
          1,
          "iiex:diagram-item-column",
          [],
          [],
          null
        ),
      ]
    );
    _lathe.Mount(s, RollerBlank);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    _lathe.Start(s, player, BlockLathe.TurretControl);
    Hand(player, held);

    Feed(s, player, 40);

    Assert.Equal(RollerBlank, LatheStationTests.Piece(s));
    Assert.Null(s.Lathe.Inventory[BlockEntityMachineTool.ChipsSlot].Itemstack);
    Assert.Equal(0d, s.Lathe.Progress);
    Assert.Equal(5, s.Lathe.DiagramsNeeded().Count);
    Assert.Equal(
      held,
      player.OffHandSlot.Itemstack?.Collectible.Code.ToString()
    );
  }

  // Fails when the job follows the off hand after the cut began, is lost over a save and load, or a second player
  // feeding the fixed cut is asked for a diagram.
  [Fact]
  public void The_fixed_roll_survives_a_reload_a_changed_hand_and_another_feeder() {
    LatheStationTests.Stand s = _lathe.Stood(true, RollerJobs());
    _lathe.Mount(s, RollerBlank);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    _lathe.Start(s, player, BlockLathe.TurretControl);
    Hand(player, Diagram("flat-top"));
    Feed(s, player, 2);
    Assert.Empty(s.Lathe.DiagramsNeeded());

    Hand(player, Diagram("flatwide"));
    Feed(s, player, 1);
    var tree = new TreeAttribute();
    s.Lathe.ToTreeAttributes(tree);
    Hand(player, null);
    s.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = null;
    Feed(s, player, 1);
    s.Lathe.FromTreeAttributes(tree, _lathe.World.World);
    Assert.Empty(s.Lathe.DiagramsNeeded());

    TestPlayer second = TestPlayer.Create(_lathe.World, "second");
    _lathe.Start(s, second, BlockLathe.TurretControl);
    for (int i = 0; i < 40 && LatheStationTests.Piece(s) == RollerBlank; i++)
      Feed(s, second, 1);

    Assert.Equal("iiex:roll-flat-top", LatheStationTests.Piece(s));
  }

  // Fails when the roller blank or a roll is mounted at another anchor than the rolls', the axis the drawings share.
  [Fact]
  public void Blank_and_roll_share_the_rolls_mount() {
    LatheStationTests.Stand s = _lathe.Stood(true, RollerJobs());

    _lathe.Mount(s, RollerBlank);
    Assert.Equal("rolls", s.Lathe.MountedDraw()?.Anchor.Name);
    foreach (var (_, roll, _, _) in Rolls) {
      _lathe.Mount(s, roll);
      Assert.Equal("rolls", s.Lathe.MountedDraw()?.Anchor.Name);
    }
  }

  // Fails when a roll's job takes another time than the sweep's figure: its removed units or the blank's differ.
  [Fact]
  public void Roll_jobs_take_the_sweeps_times() {
    MachineKindStep step = LatheStationTests.Kind("iiex:lathe").StepOf("turn")!;
    foreach (var (type, roll, _, seconds) in Rolls) {
      MachiningJob job = MachiningJobFiles.Resolved(
        RollerJobs().Single(j => j.Output == roll),
        _shared.World.World
      );
      Assert.Equal($"iiex:diagram-item-rollers{type}", job.Fixture);
      Assert.Equal(
        seconds,
        MachineCut.JobSeconds(MachineCut.Energy(job, step.Motion), step.Power),
        0.02
      );
    }
  }
}
