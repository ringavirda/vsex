using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="TestWorld.LoadAssets(string, string)"/> over the AssetFiles fixture, whose folder
/// the repository's asset lookup does not know.</summary>
public class AssetFileLoadTests {
  private static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Harness",
    "Fixtures",
    "AssetFiles"
  );

  // Fails when the load reads no layout file (no control) and when it reads them before the patch loader
  // (no wheel).
  [Fact]
  public void A_block_takes_its_layout_as_patched() {
    using var world = new TestWorld();

    world.LoadAssets(Fixture);

    Block stand = world.World.GetBlock(new AssetLocation("fxfiles:stand"));
    Assert.Equal(["lever", "wheel"], BlockControls.Of(stand).Select(c => c.Id));
  }

  // Fails when the load reads no surface file.
  [Fact]
  public void A_surface_file_of_the_mod_is_read() {
    using var world = new TestWorld();

    world.LoadAssets(Fixture);

    SurfaceAsset surfaces = ShapeSurfaces.For(
      new AssetLocation("fxfiles:block/stand")
    );
    Assert.Equal("metal", Assert.Single(surfaces.Regions).Name);
  }

  // Fails when the load keeps its logger for the layout files.
  [Fact]
  public void A_block_outside_the_load_logs_no_layout_failure_into_it() {
    using var world = new TestWorld();
    world.LoadAssets(Fixture);
    var stray = new Block {
      Code = new AssetLocation("fxfiles:stray"),
      Attributes = JsonObject.FromJson("{\"layout\": \"fxfiles:none\"}"),
    };

    Assert.Empty(BlockControls.Of(stray));

    Assert.DoesNotContain(
      world.Log.Entries,
      e => e.Message.Contains("fxfiles:stray")
    );
  }
}
