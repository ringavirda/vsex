using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A part a structure needs outside its layout counts, is listed and is owned through the
/// block entity's two overrides; a layout cell out of the loaded world is not missing.</summary>
[Collection("WorldState")]
public class BeyondLayoutTests {
  /// <summary>A structure of the anchor and one brick, every layout cell satisfied.</summary>
  private static (
    TestWorld World,
    TestMegablock Machine,
    BlockPos Anchor
  ) Stand(BlockPos anchor) {
    var world = new TestWorld();
    var machine = new TestMegablock();
    Block core = TestBlocks.Configure(new Block(), "exlib:testmega-n", 1);
    world.Place(anchor, core, machine);
    world.Attach(machine);
    machine.Block = core;
    StructureRig
      .Around(
        world,
        machine,
        ExBlockDef
          .Create("exlib", "testmega")
          .MultiblockLayout(s =>
            s.Origin(0, 0)
              .Legend('C', "exlib:testmega*")
              .Legend('#', "exlib:testbrick*")
              .Layer(0, "C #")
          )
      )
      .Occupy(
        anchor.AddCopy(1, 0, 0),
        TestBlocks.Configure(new Block(), "exlib:testbrick-n", 2)
      )
      .Raise();
    return (world, machine, anchor);
  }

  private static BlockEntityMultiblockStructure.MissingCell Top(
    BlockPos at,
    string wanted = "exlib:testtop",
    string? reason = null
  ) =>
    new(
      TestBlocks.Configure(new Block(), "exlib:teststray", 3),
      new AssetLocation(wanted),
      at,
      null
    ) {
      Reason = reason,
    };

  /// <summary>The chat report's lines after a right click.</summary>
  private static string[] Report(TestWorld world, TestMegablock machine) {
    machine.Api = world.ClientApi;
    machine.Interact(world.Player().Player);
    var report = (string)
      world
        .ClientApi.ReceivedCalls()
        .Single(c => c.GetMethodInfo().Name == "ShowChatMessage")
        .GetArguments()[0]!;
    return report.Split('\n');
  }

  // Fails when IncompleteBlockCount does not ask MissingBeyondLayout.
  [Fact]
  public void A_part_missing_beyond_the_layout_keeps_the_structure_incomplete() {
    var (_, machine, anchor) = Stand(new BlockPos(12000, 10, 0));
    machine.DriveMonitorTick();
    Assert.True(machine.StructureComplete);

    machine.Beyond = [Top(anchor.UpCopy(3))];
    machine.DriveMonitorTick();

    Assert.False(machine.StructureComplete);
    Assert.Equal(1, machine.IncompleteBlockCount());
    Assert.Contains(
      anchor.UpCopy(3),
      machine.IncompleteOutline().Select(c => c.At)
    );
  }

  // Fails when a cell with no Reason is listed any other way than by its block.
  [Fact]
  public void A_beyond_cell_with_no_reason_is_listed_by_its_block() {
    var (world, machine, anchor) = Stand(new BlockPos(12100, 10, 0));
    machine.Beyond = [Top(anchor.UpCopy(3))];

    Assert.Equal(
      [ExlibLang.StructureMissingHeader, ExlibLang.StructureMissingLine],
      Report(world, machine)
    );
  }

  // Fails when a block in a cell that must be empty is counted under the wanted code, which reads as air.
  [Theory]
  [InlineData("game:air")]
  [InlineData("*:@(air|testtop)")]
  public void A_block_in_the_way_is_named_and_not_the_air(string wanted) {
    var (world, machine, anchor) = Stand(new BlockPos(12125, 10, 0));
    machine.Beyond =
    [
      Top(anchor.UpCopy(3), wanted),
      Top(anchor.UpCopy(4), wanted),
    ];

    var tally = machine.TallyMissing(out int incomplete);

    Assert.Equal(2, incomplete);
    Assert.Empty(tally.ByCode);
    Assert.Equal(2, tally.InTheWay.Count);
    Assert.Equal(2, tally.Count);
    Assert.Equal(
      [ExlibLang.StructureInthewayHeader, ExlibLang.StructureInthewayLine],
      Report(world, machine)
    );
  }

  // Fails when the report writes a line for each cell of one block and side.
  [Fact]
  public void Parts_turned_the_same_way_are_one_line() {
    var (world, machine, anchor) = Stand(new BlockPos(12140, 10, 0));
    machine.Beyond =
    [
      Top(anchor.UpCopy(3)) with
      {
        TurnedTo = "n",
      },
      Top(anchor.UpCopy(4)) with
      {
        TurnedTo = "n",
      },
    ];

    Assert.Equal(
      [ExlibLang.StructureTurnedHeader, ExlibLang.StructureTurnedLine],
      Report(world, machine)
    );
  }

  // Fails when an empty cell beyond the layout is not outlined, is tinted as a wrong block, or is
  // taken for an auto-filled one.
  [Fact]
  public void An_empty_cell_beyond_the_layout_is_outlined_and_listed_by_its_block() {
    var (world, machine, anchor) = Stand(new BlockPos(12150, 10, 0));
    Block top = TestBlocks.Configure(new Block(), "exlib:testtop", 4);
    world.Register(top);
    machine.Beyond = [Top(anchor.UpCopy(3)) with { Actual = world.Air }];

    Assert.Equal(
      [ExlibLang.StructureMissingHeader, ExlibLang.StructureMissingLine],
      Report(world, machine)
    );
    var (at, color, principal) = Assert.Single(machine.IncompleteOutline());
    Assert.Equal(anchor.UpCopy(3), at);
    Assert.Equal(ProjectionColors.Of(top.GetColor(world.ClientApi, at)), color);
    Assert.False(principal);
  }

  // Fails when the report reads Reason after Unfinished, OutwardFace, TurnedTo or the auto-filled
  // cells, or never.
  [Theory]
  [InlineData("plain")]
  [InlineData("unfinished")]
  [InlineData("misfaced")]
  [InlineData("turned")]
  [InlineData("filler")]
  public void A_reason_is_the_whole_line(string kind) {
    var (world, machine, anchor) = Stand(new BlockPos(12200, 10, 0));
    var cell = Top(anchor.UpCopy(3), reason: "7 courses, 4 stand");
    machine.Beyond =
    [
      kind switch
      {
        "unfinished" => cell with { Unfinished = true },
        "misfaced" => cell with { OutwardFace = "n" },
        "turned" => cell with { TurnedTo = "n" },
        "filler" => cell with { Wanted = StructureFillers.FillerCode },
        _ => cell,
      },
    ];

    Assert.Equal(
      [ExlibLang.StructureMissingHeader, "7 courses, 4 stand"],
      Report(world, machine)
    );
    world
      .ClientApi.Received(1)
      .TriggerIngameError(machine, "incomplete", "missing 1");
  }

  // Fails when each cell of one reason gets its own line.
  [Fact]
  public void A_reason_shared_by_two_cells_is_listed_once() {
    var (world, machine, anchor) = Stand(new BlockPos(12300, 10, 0));
    machine.Beyond =
    [
      Top(anchor.UpCopy(3), reason: "the chimney top"),
      Top(anchor.UpCopy(4), reason: "the chimney top"),
    ];

    Assert.Equal(
      [ExlibLang.StructureMissingHeader, "the chimney top"],
      Report(world, machine)
    );
  }

  // Fails when OwnsCell does not ask OwnsBeyondLayout.
  [Fact]
  public void A_cell_claimed_beyond_the_layout_finds_its_structure() {
    var (world, machine, anchor) = Stand(new BlockPos(12400, 10, 0));
    BlockPos top = anchor.UpCopy(3);
    machine.BeyondOwned = [top];

    Assert.True(machine.OwnsCell(top));
    Assert.True(machine.OwnsCell(anchor.AddCopy(1, 0, 0)));
    Assert.False(machine.OwnsCell(anchor.UpCopy(4)));
    Assert.Same(
      machine,
      BlockEntityMultiblockStructure.FindAnchorOwning<TestMegablock>(
        world.World,
        top,
        1,
        4,
        0
      )
    );
  }

  // Fails when AnyCellUnloaded answers false: the cell reads as air and the structure is lost with its chunk.
  [Fact]
  public void A_cell_in_an_unloaded_chunk_is_not_missing_until_it_loads_empty() {
    var (world, machine, anchor) = Stand(new BlockPos(31, 10, 0));
    BlockPos brick = anchor.EastCopy();
    machine.DriveMonitorTick();
    Assert.True(machine.StructureComplete);

    world.UnloadChunkAt(brick);
    machine.DriveMonitorTick();

    Assert.Equal(1, machine.IncompleteBlockCount());
    Assert.True(machine.StructureComplete);

    world.Accessor.SetBlock(0, brick);
    world.LoadChunkAt(brick);
    machine.DriveMonitorTick();

    Assert.False(machine.StructureComplete);
  }

  // Fails when a block of another mod that throws ends the report or the outline (mutants: StandingName and
  // OutlineColor asking the block itself).
  [Fact]
  public void A_block_that_throws_is_reported_and_outlined_all_the_same() {
    var (world, machine, anchor) = Stand(new BlockPos(12175, 10, 0));
    Block hostile = TestBlocks.Configure(
      new ForeignAskTests.HostileBlock(),
      "exlib:testtop",
      4
    );
    world.Register(hostile);
    ILogger? before = ExDefinitions.Logger;
    var log = new RecordingLogger();
    log.Expect(EnumLogType.Error, "exlib:testtop");
    ExDefinitions.Logger = log;
    try {
      machine.Beyond = [Top(anchor.UpCopy(3)) with { Actual = world.Air }];
      var (_, color, _) = Assert.Single(machine.IncompleteOutline());
      Assert.Equal(ProjectionColors.Unknown, color);

      machine.Beyond =
      [
        Top(anchor.UpCopy(3), "game:air") with
        {
          Actual = hostile,
        },
      ];
      Assert.Equal(
        [ExlibLang.StructureInthewayHeader, ExlibLang.StructureInthewayLine],
        Report(world, machine)
      );
    } finally {
      ExDefinitions.Logger = before;
    }
  }
}
