using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's gear jobs on the real block: counted in strokes of the drawn ram, the arbor stroke framed by
/// the drive's angle, one stroke in two turns, and the arbor indexed a tooth a stroke as the ram comes back.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperStrokeTests : IClassFixture<IiexWorld> {
  private const float PeriodJoules = 140_000_000f;
  private const string Gear = "test:shapergearblank";
  private const string Cut = "test:shapergear";
  private const string Flat = "test:shaperflat";
  private const string Planed = "test:shaperflatdone";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;
  private readonly Item _cutter;

  public ShaperStrokeTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    foreach (string code in new[] { Gear, Cut, Flat, Planed })
      _world.RegisterItem(code);
    _cutter = _world.RegisterItem("test:shapercutter");
    _cutter.Durability = 3;
    _cutter.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
  }

  private sealed class TestShaper : BlockEntityShaper {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:shaper"),
        JobSet,
        Materials,
        Api?.World
      );

    public float? Spindle => SpindleAngleRad;

    public int Sense => StrokeSense;

    public MachineStroke Stroke => Kind!.Stroke;

    public int CountAt(double angleRad, float speedRadS) =>
      StrokesAt(angleRad, speedRadS);

    protected override bool OnClient => true;
  }

  private sealed record Stand(TestShaper Shaper, BlockPos Pos, Block Block);

  private static MachiningJob Job(
    string step,
    string input,
    string output,
    string clip,
    int? strokes
  ) =>
    new(
      step,
      input,
      output,
      1,
      "castiron",
      null,
      PeriodJoules,
      0,
      1,
      null,
      [],
      [],
      clip
    ) {
      Strokes = strokes,
    };

  private static TestShaper Made(int strokes) {
    var shaper = new TestShaper();
    shaper.JobSet.Contribute([
      Job("slot", Gear, Cut, "feed-arbor-pinion", strokes),
      Job("plane", Flat, Planed, "feed-lapfaces", null),
    ]);
    return shaper;
  }

  private Stand Stood(int strokes, string piece) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 3);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-shaper-n")
    );
    TestShaper shaper = Made(strokes);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, shaper);
    _world.Initialize(shaper);
    shaper.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new ItemStack(
      _cutter
    );
    SpinAt(new Stand(shaper, pos, block), 0d);
    shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation(piece))!
    );
    Assert.True(shaper.TryStart());
    _world.FireBlockEntityTicks(1f);
    return new Stand(shaper, pos, block);
  }

  private static BlockPos Drive(Stand s) => new(s.Pos.X, s.Pos.Y, s.Pos.Z - 1);

  private void SpinAt(Stand s, double turns, float speed = 5f) =>
    MpRunSeed.Turn(_world, Drive(s), speed, angle: turns * 2d * System.Math.PI);

  // The drive's angle with the stroke clip `strokes` passes on from its start, two turns to a pass.
  private static double AngleOf(Stand s, double strokes) =>
    s.Shaper.Sense * strokes * 4d * System.Math.PI;

  // A cut tick with the drive turned until the drawn ram stands `strokes` passes of its clip on from the start.
  private void RamAt(Stand s, double strokes) {
    SpinAt(s, s.Shaper.Sense * strokes * 2d, 5f * s.Shaper.Sense);
    Second();
  }

  private void RamThrough(Stand s, params double[] strokes) {
    foreach (double at in strokes)
      RamAt(s, at);
  }

  private void Second() => _world.FireBlockEntityTicks(1f);

  private static string? Piece(Stand s) =>
    s
      .Shaper.Inventory[BlockEntityMachineTool.WorkSlot]
      .Itemstack?.Collectible.Code.ToString();

  // Fails when a gear job is counted in drive turns and not in strokes of the ram: it would end at half the travel
  // (mutant: StrokePlace divides by Math.Tau alone).
  [Fact]
  public void A_gear_job_ends_on_its_last_stroke_at_a_fixed_speed() {
    Stand s = Stood(3, Gear);

    RamThrough(s, 0.5, 1, 1.5, 2, 2.5, 3, 3.5);
    Assert.Equal(Gear, Piece(s));
    Assert.Equal(2, s.Shaper.StrokesDone);

    RamAt(s, 4);
    Assert.Equal(Cut, Piece(s));
  }

  // Fails when the arbor stroke is posed from the cut's progress and not from the drive's angle (mutant: TurningFrame
  // returns HeldToolPose.JobFrame(Progress, frames)).
  [Fact]
  public void The_arbor_stroke_is_posed_from_the_drive_angle() {
    Stand s = Stood(24, Gear);
    Assert.Equal("cyclearbor", s.Shaper.TurningClip);
    double angle = System.Math.PI / 2;
    float before = s.Shaper.TurningFrame(angle, 60);

    RamThrough(s, 0.5, 1, 1.5, 2, 2.5, 3);
    Assert.Equal(2, s.Shaper.StrokesDone);
    Assert.True(s.Shaper.Progress > 0d);

    float structure =
      (s.Block as BlockFilledMegastructure)?.StructureAngle ?? 0;
    Assert.Equal(before, s.Shaper.TurningFrame(angle, 60));
    Assert.Equal(
      HeldToolPose.CycleFrame(
        (float)angle,
        1,
        structure,
        EnumAxis.X,
        BlockEntityShaper.CycleFramesPerTurn,
        60
      ),
      s.Shaper.TurningFrame(angle, 60)
    );
  }

  // Fails when the arbor's angle follows the cut's progress and not the strokes counted: a gear job of 3 strokes stopped
  // part way into its second stands one tooth on (2 pi / 3) (mutant: SpindleAngleRad returns Progress * 2 pi).
  [Fact]
  public void A_gear_job_indexes_one_tooth_a_stroke() {
    Stand s = Stood(3, Gear);
    Assert.Equal(0f, s.Shaper.Spindle);

    RamThrough(s, 0.5, 1, 1.5);
    Assert.Equal(0f, s.Shaper.Spindle);

    RamThrough(s, 2, 2.5);
    Assert.Equal(1, s.Shaper.StrokesDone);
    Assert.Equal(2f * (float)System.Math.PI / 3f, s.Shaper.Spindle!.Value, 5);
  }

  // Fails when a tooth is counted on anything but the drawn clip coming to its index frame, on a shaft of either sense
  // (mutants: the turns of the stroke ignored; its index 0).
  [Theory]
  [InlineData(1)]
  [InlineData(-1)]
  public void Twenty_four_teeth_take_24_strokes_of_the_drawn_clip(int way) {
    Stand s = Stood(24, Gear);
    float index = s.Shaper.Stroke.Index * 60f;
    float Drawn(double at) => s.Shaper.TurningFrame(AngleOf(s, at), 60);
    int passes = 0;
    float before = Drawn(0);

    for (int k = 1; Piece(s) == Gear && k <= 8 * 30; k++) {
      double at = way * k / 8d;
      float now = Drawn(at);
      // Unwrapped onto the pass the frame before was in.
      float to =
        way > 0 && now < before ? now + 60f
        : way < 0 && now > before ? now - 60f
        : now;
      if (
        way > 0
          ? before < index && to >= index
          : before > index && to <= index || to <= index - 60f
      )
        passes++;
      before = now;
      RamAt(s, at);
      if (Piece(s) == Gear)
        // The first pass ends the stroke the piece was mounted in.
        Assert.Equal(System.Math.Max(passes - 1, 0), s.Shaper.StrokesDone);
    }

    Assert.Equal(Cut, Piece(s));
    Assert.Equal(24, passes - 1);
  }

  // Fails when a shaft rocked back and forth over the index counts a tooth each time (mutant: StrokeCount.Advance keeps
  // a pass that ends no whole stroke).
  [Fact]
  public void A_shaft_rocked_over_the_index_counts_no_tooth() {
    Stand s = Stood(24, Gear);
    RamThrough(s, 0.5, 1, 1.5, 2);
    Assert.Equal(1, s.Shaper.StrokesDone);

    RamThrough(s, 1.9, 2, 1.9, 2);
    Assert.Equal(1, s.Shaper.StrokesDone);

    RamThrough(s, 1.5, 1, 0.5);
    Assert.Equal(2, s.Shaper.StrokesDone);
  }

  // Fails when a load loses the open stroke or leaves the ram at another place of its clip than the count stood at
  // (mutant: _angleDue is never set).
  [Fact]
  public void A_reload_in_mid_job_keeps_the_count_and_the_phase() {
    Stand s = Stood(3, Gear);
    RamThrough(s, 0.5, 1, 1.5, 2, 2.4);
    var tree = new TreeAttribute();
    s.Shaper.ToTreeAttributes(tree);
    double angle = AngleOf(s, 2.4);

    TestShaper loaded = Made(3);
    _world.Place(s.Pos, s.Block, loaded);
    loaded.FromTreeAttributes(tree, _world.World);
    _world.Initialize(loaded);
    s = s with { Shaper = loaded };
    MpRunSeed.Turn(_world, Drive(s), 0f);
    var again = new TreeAttribute();
    loaded.ToTreeAttributes(again);
    Assert.Equal(angle, again.GetDouble("toolStrokeAngle"), 5);

    Second();
    Assert.Equal(
      angle,
      MpRun.Read(_world.Networks, NodeKey.Centre(Drive(s))).AngleRad,
      5
    );
    Assert.Equal(1, loaded.StrokesDone);

    RamThrough(s, 2.4, 2.9);
    Assert.Equal(1, loaded.StrokesDone);
    RamAt(s, 3);
    Assert.Equal(2, loaded.StrokesDone);
    RamThrough(s, 3.5, 3.9);
    Assert.Equal(Gear, Piece(s));
    RamAt(s, 4);
    Assert.Equal(Cut, Piece(s));
  }

  // Fails when a piece taken out a hair before its index comes back a tooth on (mutant: Carry keeps the float as
  // rounded).
  [Fact]
  public void A_piece_taken_out_just_before_its_index_keeps_the_stroke_open() {
    Stand s = Stood(24, Gear);
    RamThrough(s, 0.5, 1, 1.5, 2, 2.5, 2d + s.Shaper.Stroke.Index - 2e-9);
    Assert.Equal(1, s.Shaper.StrokesDone);

    ItemStack piece = s.Shaper.TakeWork()!;

    float within = piece.Attributes.GetFloat(WorkProgress.WithinKey);
    Assert.InRange(within, 1.999f, System.MathF.BitDecrement(2f));
  }

  // Fails when the client's count waits for the sync or runs past the drawn ram (mutants: StrokesAt returns
  // StrokesDone; its test of the angle behind the sync dropped; its cap at the job's strokes dropped).
  [Theory]
  [InlineData(2.4, 1)]
  [InlineData(2.94, 1)]
  [InlineData(2.96, 2)]
  [InlineData(3.96, 3)]
  [InlineData(9, 3)]
  [InlineData(1.96, 1)]
  [InlineData(1.94, 0)]
  public void The_drawn_count_follows_the_ram_ahead_of_and_behind_the_sync(
    double at,
    int strokes
  ) {
    Stand s = Stood(3, Gear);
    RamThrough(s, 0.5, 1, 1.5, 2, 2.4);
    float speed = 5f * s.Shaper.Sense;
    Sync(s);

    Assert.Equal(strokes, s.Shaper.CountAt(AngleOf(s, at), speed));
    Assert.Equal(1, s.Shaper.CountAt(AngleOf(s, at), 0f));
  }

  // Fails when the kind's turns are not the clip's, or the arbor turns before the ram is back (mutants: the shaper
  // file's turns 1; its index 0.4).
  [Fact]
  public void The_stroke_of_the_kind_is_the_one_its_arbor_clips_draw() {
    MachineStroke stroke = ToolJobBridge.Shipped("iiex:shaper").Stroke;
    JToken[] arbor =
    [
      .. Clips().Where(c => ((string)c["code"]!).StartsWith("cyclearbor")),
    ];

    Assert.Equal(3, arbor.Length);
    Assert.All(
      arbor,
      clip => {
        int frames = (int)clip["quantityframes"]!;
        Assert.Equal(
          frames / BlockEntityShaper.CycleFramesPerTurn,
          stroke.Turns
        );
        float index = stroke.Index * frames;
        float[] ram =
        [
          .. clip["keyframes"]!
            .Where(k => (float)k["frame"]! <= index)
            .Select(k => (float)k["elements"]!["Ram"]!["offsetZ"]!),
        ];
        float next = clip["keyframes"]!
          .Where(k => (float)k["frame"]! > index)
          .Select(k => (float)k["elements"]!["Ram"]!["offsetZ"]!)
          .First();
        Assert.True(next < ram[^1]);
        float back = ram.Min();
        Assert.True(ram[^1] - back < 0.1f * (ram.Max() - back));
      }
    );
  }

  private void Sync(Stand s) {
    var tree = new TreeAttribute();
    s.Shaper.ToTreeAttributes(tree);
    s.Shaper.FromTreeAttributes(tree, _world.World);
  }

  private static float Frame(Stand s) {
    ((IRenderer)s.Shaper).OnRenderFrame(0.05f, EnumRenderStage.Before);
    return s.Shaper.DrawnFraction;
  }

  // Fails when an energy job's clip is set from the synced progress alone: two frames between syncs draw the same
  // fraction (mutant: OnRenderFrame sets DrawnFraction from MountClip.Fraction on every job).
  [Fact]
  public void An_energy_job_draws_further_each_frame_between_syncs() {
    Stand s = Stood(3, Flat);
    SpinAt(s, 1d);
    Second();
    Second();
    Sync(s);
    float synced = s.Shaper.MountClip!.Value.Fraction;
    Assert.True(s.Shaper.ProgressRate > 0f);

    float first = Frame(s);
    float second = Frame(s);

    Assert.True(first > synced);
    Assert.True(second > first);
  }

  // Fails when a gear job is carried between syncs, which indexes once a stroke and is drawn at the stroke it is on
  // (mutant: the StrokeJob test dropped from OnRenderFrame).
  [Fact]
  public void A_gear_job_is_drawn_at_its_synced_stroke() {
    Stand s = Stood(3, Gear);
    SpinAt(s, 1d);
    Second();
    SpinAt(s, 1.5d);
    Second();
    Sync(s);
    Assert.True(s.Shaper.ProgressRate > 0f);
    float synced = s.Shaper.MountClip!.Value.Fraction;

    Assert.Equal(synced, Frame(s), 5);
    Assert.Equal(synced, Frame(s), 5);
  }

  // Fails when a planing job turns the piece: the spindle answers null and the renderer spins it (mutant:
  // SpindleAngleRad returns null).
  [Fact]
  public void A_planing_job_holds_the_spindle_still() {
    Stand s = Stood(3, Flat);
    SpinAt(s, 1d);
    Second();

    Assert.True(s.Shaper.IsCutting);
    Assert.Equal(0f, s.Shaper.Spindle);
  }

  // Fails when the ram strokes once a turn of the line: the stroke clip must run its 60 frames over two turns (mutant:
  // CycleFramesPerTurn is 60).
  [Fact]
  public void The_ram_strokes_once_in_two_turns_of_the_line() {
    Stand s = Stood(24, Gear);
    float turn = 2f * (float)System.Math.PI;

    Assert.Equal(30f, s.Shaper.TurningFrame(turn, 60), 0.01f);
    Assert.Equal(0f, s.Shaper.TurningFrame(2f * turn, 60), 0.01f);
  }

  private static JArray Clips() =>
    (JArray)
      JObject.Parse(
        System.IO.File.ReadAllText(
          System.IO.Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "forming",
            "shaper.json"
          )
        )
      )["animations"]!;

  private static bool Swings(string clip) =>
    Clips().Single(c => (string?)c["code"] == clip)["keyframes"]!.Any(k =>
      k["elements"]!["Clapper"] is JObject clapper
      && clapper.Properties().Any(p => (float)p.Value != 0f)
    );

  // Fails when an empty table plays a stroke that swings the clapper, or a mounted piece one that holds it still
  // (mutants: TurningClip returns HeldToolPose.Cycle with the table empty; TurningClip returns EmptyCycleCode always).
  [Fact]
  public void The_clapper_swings_only_with_a_piece_on_the_table() {
    Stand s = Stood(3, Flat);
    string mounted = s.Shaper.TurningClip;
    s.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = null;
    string empty = s.Shaper.TurningClip;

    Assert.Equal(BlockEntityShaper.EmptyCycleCode, empty);
    Assert.True(Swings(mounted));
    Assert.False(Swings(empty));
  }

  // Fails when the empty stroke moves anything but the clapper differently from the stroke with a piece (mutant: a Ram
  // offset in cycle-empty changed).
  [Fact]
  public void The_empty_stroke_is_the_stroke_without_the_clapper() {
    JToken Keys(string clip) =>
      Clips().Single(c => (string?)c["code"] == clip)["keyframes"]!;
    JArray Without(JToken keys) =>
      new(
        keys.Select(k => {
          var copy = (JObject)k.DeepClone();
          ((JObject)copy["elements"]!).Remove("Clapper");
          return copy;
        })
      );

    Assert.True(
      JToken.DeepEquals(Without(Keys("cycle")), Without(Keys("cycle-empty")))
    );
  }

  // Fails when the drive port's lip half goes undrawn-unhidden: the shaper draws both halves beside the shaft cell's
  // (mutant: Undrawn answers none).
  [Fact]
  public void The_drive_port_hides_the_lip_half_its_shaft_shows() {
    Stand s = Stood(3, Gear);

    Assert.Contains(
      BlockShaper.HiddenPortLip(s.Block),
      ((IUndrawnElements)s.Block).Undrawn(_world.World)
    );
  }
}
