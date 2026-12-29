using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>What the missing-blocks report calls a cell whose legend is a pattern.</summary>
public class MissingReportNameTests {
  /// <summary>The report's missing lines, each as <c>{count} {name}</c>, for a structure of one cell under each
  /// legend of <paramref name="legend"/>, parted by <c>;</c>, that holds a block outside it, with
  /// <paramref name="registered"/> registered in that order.</summary>
  private static string MissingLine(
    string legend,
    params string[] registered
  ) => MissingLine(legend, false, registered);

  private static string MissingLine(
    string legend,
    bool named,
    params string[] registered
  ) {
    string[] legends = legend.Split(';');
    string[] keys = [.. legends.Select(MultiblockStructureKey)];
    foreach (string key in keys)
      TestLang
        .Service.HasTranslation(key, Arg.Any<bool>(), Arg.Any<bool>())
        .Returns(named);
    var world = new TestWorld();
    var machine = new TestMegablock { Angle = 0 };
    var anchor = new BlockPos(9600, 10, 0);
    world.Place(
      anchor,
      TestBlocks.Configure(new Block(), "exlib:testmega-n", 1),
      machine
    );
    world.Attach(machine);
    StructureRig.Around(
      world,
      machine,
      ExBlockDef
        .Create("exlib", "testmega")
        .Multiblock(m => {
          m.Number("exlib:testmega*", 1).At(0, 0, 0, 1);
          for (int i = 0; i < legends.Length; i++)
            m.Number(legends[i], i + 2).At(i + 1, 0, 0, i + 2);
        })
    );
    world.Register(TestBlocks.Configure(new Block(), "exlib:teststray", 2));
    for (int i = 0; i < legends.Length; i++)
      world.Accessor.SetBlock(2, anchor.AddCopy(i + 1, 0, 0));
    int id = 3;
    foreach (string code in registered)
      world.Register(TestBlocks.Configure(new Block(), code, id++));
    machine.Api = world.ClientApi;

    TestLang
      .Service.Get(ExlibLang.StructureMissingLine, Arg.Any<object[]>())
      .Returns(ci => string.Join(' ', ci.Arg<object[]>()));
    try {
      machine.Interact(world.Player().Player);
    } finally {
      TestLang
        .Service.Get(ExlibLang.StructureMissingLine, Arg.Any<object[]>())
        .Returns(ExlibLang.StructureMissingLine);
      foreach (string key in keys)
        TestLang
          .Service.HasTranslation(key, Arg.Any<bool>(), Arg.Any<bool>())
          .Returns(true);
    }

    var report = (string)
      world
        .ClientApi.ReceivedCalls()
        .Single(c => c.GetMethodInfo().Name == "ShowChatMessage")
        .GetArguments()[0]!;
    return string.Join('\n', report.Split('\n')[1..]);
  }

  private static string MultiblockStructureKey(string legend) =>
    BlockEntityMultiblockStructure.LegendLangKey(
      "exlib",
      new AssetLocation(legend)
    );

  private const string Ring = "*:@(testring-n|testring-(thin|corner)-(n|e))";

  [Theory]
  [InlineData(
    Ring,
    "game:testring-corner-e,game:testring-thin-n,exlib:testring-n",
    "1 exlib:block-testring-n"
  )]
  [InlineData(
    Ring,
    "game:testring-corner-n,game:testring-thin-e",
    "1 game:block-testring-thin-e"
  )]
  [InlineData(
    "game:testbrick-good-tier*",
    "game:testbrick-good-tier2",
    "1 game:block-testbrick-good-tier2"
  )]
  public void A_pattern_is_named_by_its_earliest_alternative_that_a_block_matches(
    string legend,
    string registered,
    string line
  ) => Assert.Equal(line, MissingLine(legend, registered.Split(',')));

  // Fails when the report writes a line a code: two legends that read alike then stand as two lines.
  [Fact]
  public void Legends_that_read_alike_are_one_line_with_their_sum() =>
    Assert.Equal(
      "2 game:block-testbrick-red\n1 game:block-testpile",
      MissingLine(
        "*:@(testbrick-red|testbrick-tan);game:testpile;*:@(testbrick-red|testbrick-tier1)",
        "game:testpile",
        "game:testbrick-red"
      )
    );

  // Fails when LegendBlock takes the filler as any block: the part then reads as the filler's name.
  [Fact]
  public void A_filler_names_a_pattern_only_when_nothing_else_matches() {
    string filler = StructureFillers.FillerCode.ToString();
    string path = StructureFillers.FillerCode.Path;

    Assert.Equal(
      "1 game:block-testpull",
      MissingLine($"*:@({path}|testpull)", filler, "game:testpull")
    );
    Assert.EndsWith(path, MissingLine($"*:@({path}|testpull)", filler));
  }

  [Fact]
  public void A_pattern_with_a_lang_key_is_named_by_it_though_blocks_match() =>
    Assert.Equal(
      "1 exlib:structure-legend-testring-n-testring-thin-n",
      MissingLine("*:@(testring-n|testring-thin-n)", true, "game:testring-n")
    );

  [Fact]
  public void A_pattern_no_block_matches_is_named_by_its_legends_lang_key() =>
    Assert.Equal(
      "1 exlib:structure-legend-nothing-a-nothing-b",
      MissingLine("*:@(nothing-a|nothing-b)", true)
    );

  [Fact]
  public void A_pattern_with_no_block_and_no_lang_key_is_named_unknown() {
    const string Key = "exlib:structure-legend-nothing-c-nothing-d";
    TestLang
      .Service.HasTranslation(Key, Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(false);
    try {
      Assert.Equal("1 unknown", MissingLine("*:@(nothing-c|nothing-d)"));
    } finally {
      TestLang
        .Service.HasTranslation(Key, Arg.Any<bool>(), Arg.Any<bool>())
        .Returns(true);
    }
  }

  [Theory]
  [InlineData("a|b", "a,b")]
  [InlineData(
    "x-(a|b-@(c|d))-(n|e)",
    "x-a-n,x-a-e,x-b-c-n,x-b-c-e,x-b-d-n,x-b-d-e"
  )]
  [InlineData("x(-a|-b)?-(n|e)", "x(-a|-b)?-n,x(-a|-b)?-e")]
  [InlineData("(?:a|b)-(n|e)", "(?:a|b)-n,(?:a|b)-e")]
  [InlineData("x-(a|b", "x-(a|b")]
  public void Alternatives_multiplies_the_groups_out_in_written_order(
    string pattern,
    string branches
  ) => Assert.Equal(branches.Split(','), ExWildcards.Alternatives(pattern));
}
