using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.Text.Progress;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cuts a stock piece has had off it, as its item text reads them.</summary>
public class ShearProgressReaderTests {
  private static ProgressState? Read(int cropped, int count) {
    var world = new TestWorld();
    world.RegisterItem("iiex:stock-pile2");
    ItemStack stack = ShearStationTests.Stock(world, cropped);
    var reader = new ShearProgressReader(
      world.World,
      ShearStationTests.Registry(count),
      () =>
        new ProcessWords(
          (key, args) => key + "|" + string.Join(",", args),
          code => code,
          _ => ""
        )
    );
    return reader.TryRead(stack, out ProgressState? state) ? state : null;
  }

  // Fails when the cuts taken or the cuts the piece takes in all are read from the wrong place (mutants: Done reads
  // the count; Total reads the job's count).
  [Fact]
  public void A_piece_with_two_of_four_cuts_taken_says_so() {
    ProgressState? state = Read(2, 4);

    Assert.NotNull(state);
    Assert.Equal(2, state.Done);
    Assert.Equal(3, state.Total);
    Assert.Equal("iiex:squarebar", state.Output);
    Assert.Equal(
      "iiex:processtext-cutleft|2,3,exlib:processtext-times|2,iiex:squarebar",
      Assert.Single(state.Lines!)
    );
  }

  // Fails when a piece nothing has been cut off or one with every cut taken still reads as part cut (mutants: the
  // Cropped > 0 test removed; the IsSpent test removed).
  [Theory]
  [InlineData(0, 4)]
  [InlineData(4, 4)]
  public void A_whole_or_worked_out_piece_reads_no_progress(
    int cropped,
    int count
  ) => Assert.Null(Read(cropped, count));
}
