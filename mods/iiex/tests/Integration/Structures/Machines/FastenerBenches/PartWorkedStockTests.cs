using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A piece a fastener bench has part worked: what it stacks with, what the grid makes of it and which assets
/// name the stock a bench takes.</summary>
public class PartWorkedStockTests {
  private static ItemStack Marked(Item item, int strokes) {
    var stack = new ItemStack(item);
    if (strokes > 0)
      stack.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, strokes);
    return stack;
  }

  // Fails when stacking ignores the strokes (mutant: ItemBenchStock.GetMergableQuantity answering the free room).
  [Theory]
  [InlineData(2, 3, 0)]
  [InlineData(2, 0, 0)]
  [InlineData(2, 2, 1)]
  public void Only_pieces_with_the_same_strokes_stack(
    int sink,
    int source,
    int merged
  ) {
    var world = new TestWorld();
    var item = new ItemBenchStock {
      Code = new AssetLocation("iiex:nailplate"),
      ItemId = 961,
      MaxStackSize = 16,
    };
    world.Register(item);
    GlobalConstants.IgnoredStackAttributes ??= [];

    Assert.Equal(
      merged,
      item.GetMergableQuantity(
        Marked(item, sink),
        Marked(item, source),
        EnumMergePriority.AutoMerge
      )
    );
  }

  private static TestWorld Dies() {
    var world = new TestWorld();
    BenchDies.Register(world);
    return world;
  }

  // Fails when the grid takes a part-worked piece (mutant: the PartWorkedBench condition dropped from either item's
  // MatchesForCrafting).
  [Theory]
  [InlineData("iiex:nailplate", false)]
  [InlineData("iiex:headingrod", false)]
  [InlineData("iiex:smallsquare", false)]
  [InlineData("iiex:boltblank", false)]
  [InlineData("iiex:stock-smallsquare", true)]
  public void The_grid_refuses_a_part_worked_piece(string code, bool piece) {
    Item item = piece ? new ItemStockPiece() : new ItemBenchStock();
    item.Code = new AssetLocation(code);
    ReflectionHelpers.SetField(item, "api", Dies().Api);

    var recipe = Substitute.For<IRecipeBase>();
    var ingredient = Substitute.For<IRecipeIngredient>();
    Assert.True(item.MatchesForCrafting(Marked(item, 0), recipe, ingredient));
    Assert.False(item.MatchesForCrafting(Marked(item, 1), recipe, ingredient));
  }

  // Fails when the bench of a part-worked piece is taken from a list of codes and not from the dies' jobs (mutant:
  // MachineOf answering the shipped five paths only).
  [Fact]
  public void A_piece_a_die_has_a_job_for_belongs_to_that_bench() {
    TestWorld world = Dies();
    JobRegistry shared = JobRegistry.Shared;
    Job[] jobs = [.. shared.Jobs];
    try {
      BenchDies.Register(
        world,
        "iiex:die-rivet",
        BenchDieItemDefinitions.RivetMachine,
        "iiex:headingrod",
        "addon:rod"
      );
      Item rod = world.RegisterItem("addon:rod");

      Assert.Equal(
        BenchDieItemDefinitions.RivetMachine,
        BlockEntityFastenerBench.PartWorkedBench(Marked(rod, 1))
      );
      Assert.Null(
        BlockEntityFastenerBench.PartWorkedBench(
          Marked(world.RegisterItem("addon:stick"), 1)
        )
      );
    } finally {
      // A job of the made-up rod left behind is resolved, with a warning, by every world read after.
      var held = (List<Job>)ReflectionHelpers.GetField(shared, "_jobs")!;
      var byKey =
        (Dictionary<string, Job>)ReflectionHelpers.GetField(shared, "_byKey")!;
      foreach (Job own in held.Except(jobs).ToArray()) {
        held.Remove(own);
        byKey.Remove(own.Id);
      }
    }
  }

  // Fails when an asset starts or stops naming a bench's stock. A new file here that takes such a piece must refuse a
  // part-worked one through BlockEntityFastenerBench.RefusePartWorked.
  [Fact]
  public void The_assets_that_name_bench_stock_are_known() {
    var known = new SortedDictionary<string, string> {
      ["config/bayoccupancy/storagerack.json"] = "keeps the stack",
      ["config/gradeladders/iron.json"] = "grades the stack",
      ["config/jobs/boltcutter/boltblank-bolt.json"] = "bench",
      ["config/jobs/nailcutter/nailplate-nails.json"] = "bench",
      ["config/jobs/riveter/headingrod-rivet.json"] = "bench",
      ["config/jobs/riveter/smallsquare-boltblank.json"] = "bench",
      ["config/jobs/riveter/stock-smallsquare-boltblank.json"] = "bench",
      ["config/jobs/shear/platebar-nailplate.json"] = "makes it",
      ["config/jobs/shear/smallsquare-shaftkey.json"] = "taker: BlockShear",
      ["config/jobs/shear/stock-smallsquare-25-headingrod.json"] =
        "taker: BlockShear",
      ["config/jobs/shear/stock-squarebar-50-smallsquare.json"] = "makes it",
      ["config/processroutes/smallsquare.json"] = "taker: BlockRollingMill",
      ["config/stockforms/iiex.json"] =
        "takers: BlockRollingMill, BlockShear, BlockHollowFire",
      ["itemtypes/machined/rollset.json"] = "taker: BlockRollingMill",
      ["itemtypes/stock/boltblank.json"] = "the item",
      ["itemtypes/stock/headingrod.json"] = "the item",
      ["itemtypes/stock/nailplate.json"] = "the item",
      ["itemtypes/stock/smallsquare.json"] = "the item",
      ["itemtypes/stock/stock-smallsquare.json"] = "the item",
      ["recipes/smithing/boltblank.json"] = "makes it",
    };
    var stock = new Regex(
      "\"(iiex:)?(nailplate|headingrod|smallsquare|stock-smallsquare|boltblank)\""
    );
    string root = RepoPaths.Assets("iiex");

    var found = Directory
      .EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
      .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
      .Where(path => !path.StartsWith("lang/"))
      .Where(path => stock.IsMatch(File.ReadAllText(Path.Combine(root, path))))
      .OrderBy(path => path, System.StringComparer.Ordinal);

    Assert.Equal(
      known.Keys.OrderBy(k => k, System.StringComparer.Ordinal),
      found
    );
  }
}
