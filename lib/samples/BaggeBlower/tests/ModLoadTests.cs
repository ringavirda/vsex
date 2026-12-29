using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The sample after one game load: its mod info, its dependencies and its drawing.</summary>
public class ModLoadTests : LoadedTest {
  [Fact]
  public void The_sample_loads_with_iiex_and_its_drawing() {
    TestWorld world = World;

    Mod? mod = world.Api.ModLoader.GetMod("bbm");
    Assert.NotNull(mod);
    Assert.Equal(
      ["game", "exlib", "iiex"],
      mod.Info.Dependencies.Select(d => d.ModID)
    );
    Assert.NotNull(world.Api.ModLoader.GetMod("iiex"));
    Assert.NotNull(
      world.Api.Assets.TryGet(new AssetLocation("bbm:shapes/block/blower.json"))
    );
  }
}
