using ExpandedLib.Registries;
using Xunit;

namespace ExpandedLib.Tests.Registries;

public class GameSeriesFitTests {
  // Fails when the patch, the preview suffix or only the first number is compared.
  [Theory]
  [InlineData("1.22", "1.22.0", true)]
  [InlineData("1.22", "1.22.9", true)]
  [InlineData("1.22", "1.22.0-rc.3", true)]
  [InlineData("1.22", "1.23.0-pre.1", false)]
  [InlineData("1.22", "1.23.0-rc.1", false)]
  [InlineData("1.22", "1.21.6", false)]
  [InlineData("1.22", "2.22.0", false)]
  [InlineData("1.2", "1.22.0", false)]
  public void A_build_opens_worlds_of_its_own_series_only(
    string built,
    string running,
    bool fits
  ) => Assert.Equal(fits, GameSeries.Fits(built, running));

  // Fails when the running version is read from a field that is not the short version.
  [Fact]
  public void The_game_built_against_is_accepted() =>
    Assert.True(GameSeries.Fits(GameSeries.Built, GameSeries.Running));
}
