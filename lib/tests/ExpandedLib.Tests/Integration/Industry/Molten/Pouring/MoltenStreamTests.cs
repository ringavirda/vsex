using ExpandedLib.Blocks;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests.Molten;

/// <summary>The tree keys a <see cref="MoltenStream"/> is saved under, spelled out.</summary>
public class MoltenStreamTests {
  private sealed class Owner : BlockEntity;

  [Theory]
  [InlineData("", "streamPouring", "streamMetal", "streamTemperature")]
  [InlineData(
    "slag",
    "slagStreamPouring",
    "slagStreamMetal",
    "slagStreamTemperature"
  )]
  public void StateIsReadFromAndWrittenUnderItsKeys(
    string prefix,
    string pouring,
    string metal,
    string temperature
  ) {
    var saved = new TreeAttribute();
    saved.SetBool(pouring, true);
    saved.SetString(metal, "game:ingot-iron");
    saved.SetFloat(temperature, 1450f);

    var stream = new MoltenStream(new Owner());
    var state = new ExBlockState();
    stream.Declare(state, prefix);
    state.FromTree(saved, new TestWorld().World);

    Assert.True(stream.Pouring);
    Assert.Equal("game:ingot-iron", stream.Metal);
    Assert.Equal(1450f, stream.Temperature);

    var written = new TreeAttribute();
    state.ToTree(written);

    Assert.True(written.GetBool(pouring));
    Assert.Equal("game:ingot-iron", written.GetString(metal));
    Assert.Equal(1450f, written.GetFloat(temperature));
  }
}
