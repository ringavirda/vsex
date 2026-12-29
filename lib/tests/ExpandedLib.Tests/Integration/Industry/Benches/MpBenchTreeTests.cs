using ExpandedLib.Industry.Benches;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Benches;

/// <summary>The saved keys of a stroke bench, read from trees as a world holds them.</summary>
public sealed class MpBenchTreeTests {
  private sealed class Bench : BlockEntityMpBench {
    protected override MachineSlotSpec[] SlotSpecs => [];

    public override string InventoryClassName => "test-bench";

    protected override float StrokeRad => 10f;

    public override float StandingNm => 0f;

    public override float LoadTorque(float speed) => 0f;

    protected override void CompleteStroke() { }

    public ItemStack? Output(string code) => Resolve(code, 1);
  }

  private readonly TestWorld _w = new();

  private Bench Make() =>
    new() {
      Pos = new BlockPos(0, 0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "test:bench", 5110),
    };

  // Fails when the saved key is renamed or the shear's legacy key is dropped.
  [Theory]
  [InlineData("benchRemaining", 3.5f)]
  [InlineData("shearRemaining", 2.25f)]
  public void A_saved_stroke_is_read(string key, float remaining) {
    var tree = new TreeAttribute();
    tree.SetFloat(key, remaining);
    Bench bench = Make();

    bench.FromTreeAttributes(tree, _w.World);

    Assert.Equal(remaining, bench.Remaining);
    Assert.True(bench.IsStroking);
  }

  // Fails when the warning does not name the block's domain.
  [Fact]
  public void A_job_output_naming_nothing_is_logged_under_the_blocks_domain() {
    Bench bench = Make();
    bench.Api = _w.Api;
    _w.Log.Expect(EnumLogType.Warning, "names no item or block");

    Assert.Null(bench.Output("test:nothing"));
    Assert.Contains(
      _w.Log.Warnings,
      line => line.StartsWith("[test] bench job output 'test:nothing'")
    );
  }
}
