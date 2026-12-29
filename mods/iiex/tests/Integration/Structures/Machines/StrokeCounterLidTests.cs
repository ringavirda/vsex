using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.StrokeCounter;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the shared stroke counter's lid and dials on a fixture megablock whose def declares the lid as a
/// box: the saved lid bit, the clicks through the control box, the clip actions,
/// the needle angles and the block info.</summary>
public class StrokeCounterLidTests {
  private const string CounterCode = "iiex:strokecounter";
  private const string Properties =
    "{\"needles\":[\"CounterNeedle0\",\"CounterNeedle1\",\"CounterNeedle2\",\"CounterNeedle3\"],"
    + "\"halfStrokes\":true,\"needleAxis\":\"z\",\"needleSign\":-1}";
  private static readonly BlockPos Pos = new(0, 0, 0);

  private sealed class StubBlockEntity : BlockEntity {
    public int Redraws { get; private set; }

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      if (redrawOnClient)
        Redraws++;
    }
  }

  private sealed class LidBlock : BlockFilledMegastructure {
    public BEBehaviorStrokeCounter? Counter;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) =>
      new ControlRouter()
        .Verb(
          "counter",
          c =>
            Counter!.TryToggleLid(c.Player)
              ? ClickAnswer.Taken
              : ClickAnswer.Pass
        )
        .Route(world, byPlayer, blockSel, null);
  }

  private sealed class Scene {
    public readonly TestWorld World;
    public readonly LidBlock Block;
    public readonly StubBlockEntity Entity;
    public readonly BEBehaviorStrokeCounter Counter;
    public readonly TestPlayer Player;

    public Scene(string properties = Properties) {
      World = new TestWorld();
      Block = TestBlocks.Configure(
        new LidBlock(),
        "iiex:strokecounterfixture",
        1
      );
      var attributes = new JObject {
        ["principalCell"] = new JObject {
          ["collisionBoxes"] = new JArray(Box(0, 0, 0, 1, 0.25, 1)),
          ["selectionBoxes"] = new JArray(Box(0.75, 0, 0, 1, 1, 1)),
          ["controls"] = new JArray(
            new JObject {
              ["id"] = "counter",
              ["box"] = Box(0.75, 0, 0, 1, 1, 1),
            }
          ),
        },
        ["controls"] = new JArray(
          new JObject { ["id"] = "counter", ["kind"] = "instrument" }
        ),
      };
      Block.Attributes = new JsonObject(attributes);
      Entity = new StubBlockEntity { Pos = Pos, Block = Block };
      World.Place(Pos, Block, Entity);
      World.Attach(Entity);
      Counter = new BEBehaviorStrokeCounter(Entity);
      Block.Counter = Counter;
      Entity.Behaviors.Add(Counter);
      Counter.Initialize(World.Api, new JsonObject(JToken.Parse(properties)));
      Player = TestPlayer.Create(World);
      Claim(true);
      Player.Hold(new ItemStack(World.RegisterItem(CounterCode)));
      Counter.TryFit(Player.ActiveSlot);
    }

    public void Claim(bool granted) =>
      World
        .World.Claims.TryAccess(
          Arg.Any<IPlayer>(),
          Arg.Any<BlockPos>(),
          Arg.Any<EnumBlockAccessFlags>()
        )
        .Returns(granted);

    public bool Click() => Player.UseControl(Pos, "counter");

    private static JObject Box(
      double x1,
      double y1,
      double z1,
      double x2,
      double y2,
      double z2
    ) =>
      new() {
        ["x1"] = x1,
        ["y1"] = y1,
        ["z1"] = z1,
        ["x2"] = x2,
        ["y2"] = y2,
        ["z2"] = z2,
      };
  }

  // Fails when a click leaves the lid as it was, or a second click does not shut it again.
  [Fact]
  public void A_click_on_the_lid_flips_it_open_and_shut() {
    var scene = new Scene();

    Assert.True(scene.Click());
    Assert.True(scene.Counter.LidOpen);
    Assert.True(scene.Click());
    Assert.False(scene.Counter.LidOpen);
  }

  // Fails when a player the land claim refuses can flip the lid.
  [Fact]
  public void A_player_the_claim_refuses_leaves_the_lid() {
    var scene = new Scene();
    scene.Claim(false);

    Assert.False(scene.Click());
    Assert.False(scene.Counter.TryToggleLid(scene.Player.Player));
    Assert.False(scene.Counter.LidOpen);
  }

  // Fails when a lid flips with no counter fitted.
  [Fact]
  public void An_unfitted_counter_refuses_the_flip() {
    var scene = new Scene();
    scene.Counter.TryRemove(scene.Player.Player);

    Assert.False(scene.Counter.TryToggleLid(scene.Player.Player));
    Assert.False(scene.Counter.LidOpen);
  }

  // Fails when taking the counter off leaves the lid open for the next one fitted.
  [Fact]
  public void A_counter_taken_off_leaves_the_lid_shut() {
    var scene = new Scene();
    scene.Click();

    scene.Counter.TryRemove(scene.Player.Player);

    Assert.False(scene.Counter.LidOpen);
  }

  // Fails when the lid bit is not written to the tree or not read back from it.
  [Fact]
  public void The_open_lid_saves_and_reloads() {
    var scene = new Scene();
    scene.Click();
    var tree = new TreeAttribute();
    scene.Counter.ToTreeAttributes(tree);

    var loaded = new BEBehaviorStrokeCounter(scene.Entity);
    loaded.Initialize(
      scene.World.Api,
      new JsonObject(JToken.Parse(Properties))
    );
    loaded.FromTreeAttributes(tree, scene.World.World);

    Assert.True(loaded.LidOpen);
  }

  // Fails when a flip does not mark the entity dirty for sync, so the client never learns of it.
  [Fact]
  public void A_flip_marks_the_entity_dirty_for_sync() {
    var scene = new Scene();
    int before = scene.Entity.Redraws;

    scene.Click();

    Assert.Equal(before + 1, scene.Entity.Redraws);
  }

  // Fails when the needle's angle is not count x 18 / 10^k wrapped to a turn, or loses the declared sign.
  [Theory]
  [InlineData(7, 126f, 12.6f, 1.26f, 0.126f)]
  [InlineData(25, 90f, 45f, 4.5f, 0.45f)]
  [InlineData(0, 0f, 0f, 0f, 0f)]
  public void The_needles_stand_a_tenth_as_far_each(
    int count,
    float n0,
    float n1,
    float n2,
    float n3
  ) {
    var scene = new Scene();
    var counter = scene.Counter;
    scene.Click();
    counter.CountStrokes(count);

    float[] angles = counter.NeedleAngles();

    Assert.Equal(4, angles.Length);
    Assert.Equal(-n0, angles[0], 0.001f);
    Assert.Equal(-n1, angles[1], 0.001f);
    Assert.Equal(-n2, angles[2], 0.001f);
    Assert.Equal(-n3, angles[3], 0.001f);
  }

  // Fails when the needle angles depend on the lid, so a shut lid zeroes them while it swings.
  [Fact]
  public void The_needles_do_not_depend_on_the_lid() {
    var scene = new Scene();
    var counter = scene.Counter;
    counter.CountStrokes(7);
    float[] shut = counter.NeedleAngles();

    scene.Click();

    Assert.Equal(shut, counter.NeedleAngles());
    Assert.Equal(-126f, shut[0], 0.001f);
  }

  // Fails when the angle is written to the wrong axis, or an offset names another needle.
  [Fact]
  public void The_offsets_turn_each_needle_about_the_declared_axis() {
    var scene = new Scene();
    var counter = scene.Counter;
    scene.Click();
    counter.CountStrokes(7);

    var offsets = counter.NeedleOffsets();

    Assert.Equal("CounterNeedle0", offsets[0].Element);
    Assert.Equal(0f, offsets[0].Degrees.X);
    Assert.Equal(0f, offsets[0].Degrees.Y);
    Assert.Equal(-126f, offsets[0].Degrees.Z, 0.001f);
    Assert.Equal("CounterNeedle2", offsets[2].Element);
    Assert.Equal(-1.26f, offsets[2].Degrees.Z, 0.001f);
  }

  // Fails when the count shows while the lid is shut.
  [Fact]
  public void The_block_info_hides_the_count_while_shut() {
    var counter = new Scene().Counter;
    counter.CountStrokes(7);
    var info = new StringBuilder();

    counter.GetBlockInfo(null!, info);

    Assert.DoesNotContain("strokecounter", info.ToString());
  }

  // Fails when the open lid shows the ticks unscaled, or names the wrong unit for the declared half strokes flag.
  [Theory]
  [InlineData(1, false, "iiex:strokecounter-strokes", 7)]
  [InlineData(2, false, "iiex:strokecounter-strokes", 14)]
  [InlineData(3, false, "iiex:strokecounter-strokes", 21)]
  [InlineData(1, true, "iiex:strokecounter-halfstrokes", 7)]
  public void The_block_info_shows_the_strokes_the_ticks_make(
    int perTick,
    bool halfStrokes,
    string key,
    int shown
  ) {
    TestLang.Init();
    var scene = new Scene(
      $"{{\"strokesPerTick\":{perTick},\"halfStrokes\":{(halfStrokes ? "true" : "false")}}}"
    );
    var counter = scene.Counter;
    scene.Click();
    counter.CountStrokes(7);
    var info = new StringBuilder();

    counter.GetBlockInfo(null!, info);

    Assert.Contains(key, info.ToString());
    TestLang
      .Service.Received()
      .Get(key, Arg.Is<object[]>(args => (int)args[0] == shown));
  }

  // Fails when an unfitted machine whose lid bit is stale shows a count.
  [Fact]
  public void An_unfitted_machine_shows_no_count() {
    var scene = new Scene();
    var counter = scene.Counter;
    scene.Click();
    counter.TryRemove(scene.Player.Player);
    var info = new StringBuilder();

    counter.GetBlockInfo(null!, info);

    Assert.DoesNotContain("strokecounter", info.ToString());
  }
}
