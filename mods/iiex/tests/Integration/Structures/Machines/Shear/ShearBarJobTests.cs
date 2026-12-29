using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's jobs on bars: a merchant bar is not cut, four of them join into a pile in the grid; a plate
/// bar is cut to nail plates.</summary>
public partial class ShearStationTests {
  private static readonly string Config = Path.Combine(
    RepoPaths.Assets("iiex"),
    "config"
  );

  // The shear's machine and jobs as shipped, in a registry of their own.
  internal static JobRegistry Shipped() =>
    Load(
      Directory
        .GetFiles(Path.Combine(Config, "jobs", "shear"), "*.json")
        .Select(f =>
          ("iiex:config/jobs/shear/" + Path.GetFileName(f), File.ReadAllText(f))
        )
        .OrderBy(f => f.Item1[..^".json".Length], System.StringComparer.Ordinal)
    );

  // The shipped jobs as the shear reads them, in load order.
  internal static StrokeJob[] Cuts() =>
    [.. Shipped().JobsOf(BlockEntityShear.MachineKey).Select(StrokeJob.Of)];

  // The shipped shear machine holding the job files given; fails on any refusal.
  internal static JobRegistry Load(IEnumerable<(string, string)> jobs) {
    var registry = new JobRegistry();
    registry.DefineSchema(new StrokesWork());
    (string, string)[] files = [.. jobs];
    Assert.Empty(
      JobLoader.Load(
        [
          (
            "iiex:config/jobmachines/shear.json",
            File.ReadAllText(Path.Combine(Config, "jobmachines", "shear.json"))
          ),
        ],
        files,
        out int accepted,
        registry
      )
    );
    Assert.Equal(files.Length, accepted);
    return registry;
  }

  // A registry of one job made up for a test.
  internal static JobRegistry Holding(
    string input,
    string output,
    int count,
    float? stage = null,
    string? family = null,
    int strokes = 1,
    float torque = 0f,
    int tier = 0
  ) {
    var work = new JObject { ["strokes"] = strokes };
    if (stage != null)
      work["stage"] = stage;
    if (family != null)
      work["family"] = family;
    var job = new JObject {
      ["schema"] = 1,
      ["id"] = "iiex:shear/test",
      ["machine"] = BlockEntityShear.MachineKey,
      ["inputs"] = new JArray(
        new JObject { ["type"] = "item", ["code"] = input }
      ),
      ["outputs"] = new JArray(
        new JObject {
          ["type"] = "item",
          ["code"] = output,
          ["quantity"] = count,
        }
      ),
      ["needs"] = new JObject { ["torque"] = torque, ["tier"] = tier },
      ["work"] = work,
    };
    return Load([("iiex:config/jobs/shear/test.json", job.ToString())]);
  }

  private static StrokeJob? CutOf(string input, string? family) =>
    StrokeJobs.For(
      Shipped(),
      BlockEntityShear.MachineKey,
      null,
      input,
      0.5f,
      family
    );

  // Fails when a merchant bar cut comes back to the shear's jobs: the bar has a job on that set.
  [Theory]
  [InlineData("grooved")]
  [InlineData("flat")]
  [InlineData(null)]
  public void A_merchant_bar_has_no_shear_job(string? family) =>
    Assert.Null(CutOf("iiex:stock-merchantbar", family));

  // Fails when TryCrop swaps a rolled plate bar for its stock item, which has no nail job.
  [Fact]
  public void A_plate_bar_offered_to_the_shear_keeps_its_nail_job_and_strokes() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Shipped());
    Item bar = world.RegisterItem("iiex:platebar");
    Item stock = world.RegisterItem("iiex:stock-platebar");
    stock.Attributes = new JsonObject(
      JToken.Parse("""{ "stockForm": "platebar" }""")
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);

    ShearDecision decision = shear.TryCrop(new ItemStack(bar));

    Assert.True(decision.Accepted);
    Assert.Equal("iiex:nailplate", decision.Job!.Output);
    Assert.True(shear.IsStroking);
  }

  // Fails when a whole bar's job gives one half or none, or is staged so a bar at any gauge finds no job (the count 1 or
  // a stage on either row).
  [Theory]
  [InlineData("iiex:merchantbar", "iiex:merchantbarhalf")]
  [InlineData("iiex:squarebar", "iiex:squarebarhalf")]
  public void A_whole_bar_is_cut_to_two_halves_at_any_gauge(
    string bar,
    string half
  ) {
    StrokeJob? job = CutOf(bar, "grooved");

    Assert.Equal(half, job!.Output);
    Assert.Equal(2, job.Count);
    Assert.Null(job.Stage);
  }

  // Fails when a half gets a job of its own, or a job keyed on the half's code: a half is not cut again.
  [Theory]
  [InlineData("iiex:merchantbarhalf")]
  [InlineData("iiex:squarebarhalf")]
  public void A_bar_half_has_no_shear_job(string half) =>
    Assert.Null(CutOf(half, "grooved"));

  // Fails when the cut of a whole merchant bar costs other than the 2 x 0.5 section cut 0.5 deep, 20 kJ hot (the
  // bar's section not read from its form).
  [Fact]
  public void A_hot_merchant_bar_cuts_on_20_kilojoules() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Shipped());
    Item bar = world.RegisterItem("iiex:merchantbar");
    world.RegisterItem("iiex:stock-merchantbar");
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    var stack = new ItemStack(bar);
    stack.Collectible.SetTemperature(world.World, stack, 1000f);

    Assert.True(shear.TryCrop(stack).Accepted);

    Assert.Equal(20_000f, shear.CutEnergyJ, 1);
  }

  // Fails when the two gauges of the four-bar pile share one cut, or the cut into piles loses its second stroke (mutant:
  // "strokes" removed from stock-pile4-125-stock-pile2.json).
  [Theory]
  [InlineData(1.0f, "iiex:squarebar", 4, 1)]
  [InlineData(1.25f, "iiex:stock-pile2", 2, 2)]
  public void A_four_bar_pile_is_cut_by_its_gauge(
    float gauge,
    string output,
    int count,
    int strokes
  ) {
    StrokeJob job = StrokeJobs.For(
      Shipped(),
      BlockEntityShear.MachineKey,
      null,
      "iiex:stock-pile4",
      gauge,
      "grooved"
    )!;

    Assert.Equal(
      (output, count, strokes),
      (job.Output, job.Count, job.Strokes)
    );
  }
}
