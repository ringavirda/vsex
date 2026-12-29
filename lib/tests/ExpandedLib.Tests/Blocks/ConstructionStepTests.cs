using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Tests the load of a part saved on a stage its construction no longer has.</summary>
public class ConstructionStepTests {
  private sealed class StubBlockEntity : BlockEntity;

  // Three stages where an older list had five: "hoops" (4) and "bands" (3) have gone.
  private static ConstructionStages Stages() =>
    new ConstructionStages()
      .Stage("base", _ => { })
      .Stage(
        "walls",
        s => s.Require("stub:brick-*", 4, storeWildCard: "lining")
      )
      .Stage("door", s => s.AddElements("Door"))
      .Gone(
        "hoops",
        "walls",
        row =>
          row.Key("brick", "lining")
            .Key("spare", null)
            .Paid("iron", "stub:hoop")
            .Mark("courses", 2)
            .Flag("hooped")
      )
      .Gone("bands", "walls", row => row.Key("a", "b").Key("b", "a"))
      .Gone("lost", "nowhere", row => row.Mark("courses", 9));

  // The order of the older list, with stages in it that neither the list nor a row names.
  private static readonly string[] Eight =
  [
    "base",
    "lining",
    "shell",
    "walls",
    "door",
    "cap",
    "hat",
    "hoops",
  ];

  private static (TestWorld, ExRightClickConstructable, JsonObject) Part(
    ConstructionStages? stages = null
  ) {
    var world = new TestWorld();
    world.RegisterItem("stub:brick-fire");
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:gone", 5004),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var properties = new JsonObject((stages ?? Stages()).Build());
    var behavior = new ExRightClickConstructable(be) {
      properties = properties,
    };
    return (world, behavior, properties);
  }

  private static TreeAttribute Saved(
    string? name,
    int stage,
    params (string Key, string Value)[] wildcards
  ) {
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", stage);
    if (name != null)
      tree.SetString("currentStageName", name);
    var stored = new TreeAttribute();
    foreach ((string key, string value) in wildcards)
      stored.SetString(key, value);
    tree["wildcards"] = stored;
    return tree;
  }

  private static TreeAttribute Resaved(ExRightClickConstructable behavior) {
    var tree = new TreeAttribute();
    behavior.ToTreeAttributes(tree);
    return tree;
  }

  private static (string, string)[] Stored(ITreeAttribute tree) =>
    [
      .. tree.GetTreeAttribute("wildcards")
        .Select(e => (e.Key, (string)e.Value.GetValue()))
        .OrderBy(e => e.Key, StringComparer.Ordinal),
    ];

  // Fails when a row's name, keys, paid value, mark or flag is not written, or the flag is written as
  // an int.
  [Fact]
  public void A_gone_stage_loads_with_its_name_keys_and_marks() {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved("hoops", 4, ("brick", "fire"), ("spare", "x"));

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(1, behavior.CurrentCompletedStage);
    Assert.Equal("walls", tree.GetString("currentStageName"));
    Assert.Equal(1, tree.GetInt("currentStage"));
    Assert.Equal([("iron", "stub:hoop"), ("lining", "fire")], Stored(tree));
    Assert.Equal(2, tree.GetInt("courses"));
    Assert.True(tree.GetBool("hooped"));
  }

  // Fails when the row's key is not renamed: the brick paid is left out of the drops.
  [Fact]
  public void A_converted_part_gives_back_the_brick_it_was_paid_in() {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);

    behavior.FromTreeAttributes(
      Saved("hoops", 4, ("brick", "fire")),
      world.World
    );

    Assert.Equal(
      ["stub:brick-fire 4"],
      behavior
        .GetConstructionDrops(1f, new Random(1))
        .Select(s => $"{s.Collectible.Code} {s.StackSize}")
    );
  }

  // Fails when keys move one by one: the first overwrites the second before it is read.
  [Fact]
  public void Two_keys_of_a_row_trade_places() {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved("bands", 3, ("a", "one"), ("b", "two"));

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal([("a", "two"), ("b", "one")], Stored(tree));
  }

  // Fails when the row is skipped: stage 4 is past the list and reads as its last, finished.
  [Fact]
  public void A_half_built_part_does_not_load_finished() {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);

    behavior.FromTreeAttributes(Saved("hoops", 4), world.World);

    Assert.False(behavior.IsComplete);
  }

  // Fails when the rewrite waits for Initialize: a chunk load reads the tree first.
  [Fact]
  public void A_tree_read_before_Initialize_is_rewritten() {
    var (world, behavior, properties) = Part();

    behavior.FromTreeAttributes(
      Saved("hoops", 4, ("brick", "fire")),
      world.World
    );
    behavior.Initialize(world.Api, properties);

    Assert.Equal(1, behavior.CurrentCompletedStage);
    Assert.Equal(
      [("iron", "stub:hoop"), ("lining", "fire")],
      Stored(Resaved(behavior))
    );
  }

  // Fails when the old name stays in the tree: the second load runs the row again and the mark the
  // machine has raised since falls back.
  [Fact]
  public void A_second_load_changes_nothing() {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved("hoops", 4, ("brick", "fire"));
    behavior.FromTreeAttributes(tree, world.World);
    tree.SetInt("courses", 5);
    byte[] once = tree.ToBytes();

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(once, tree.ToBytes());
  }

  // Fails when a tree whose name has no row, or that has no name, is rewritten.
  [Theory]
  [InlineData("walls")]
  [InlineData(null)]
  public void A_stage_with_no_row_is_not_touched(string? name) {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved(name, 1, ("brick", "fire"));
    byte[] before = tree.ToBytes();

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(before, tree.ToBytes());
    Assert.Equal(1, behavior.CurrentCompletedStage);
  }

  // Fails when a row that reads as no stage of the list is applied.
  [Fact]
  public void A_row_that_reads_as_no_stage_is_not_applied() {
    var (world, behavior, properties) = Part();
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved("lost", 1);
    byte[] before = tree.ToBytes();

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(before, tree.ToBytes());
  }

  // Fails when the number is not named before the rows run: stage 7 clamps to the door and no row runs.
  [Fact]
  public void A_numbered_tree_runs_the_row_of_the_name_its_number_had() {
    var (world, behavior, properties) = Part(Stages().Numbered(Eight));
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved(null, 7, ("brick", "fire"));

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(1, behavior.CurrentCompletedStage);
    Assert.Equal("walls", tree.GetString("currentStageName"));
    Assert.Equal(2, tree.GetInt("courses"));
    Assert.True(tree.GetBool("hooped"));
    byte[] once = Resaved(behavior).ToBytes();
    behavior.FromTreeAttributes(Resaved(behavior), world.World);
    Assert.Equal(once, Resaved(behavior).ToBytes());
  }

  // Fails when a list that gives no old order, or an empty one, renames a numbered tree.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_numbered_tree_without_the_old_order_is_read_by_its_number(
    bool empty
  ) {
    var (world, behavior, properties) = Part(
      empty ? Stages().Numbered() : null
    );
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved(null, 2);
    byte[] before = tree.ToBytes();

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(before, tree.ToBytes());
    Assert.Equal(2, behavior.CurrentCompletedStage);
  }

  // Fails when the number is not held inside the old list: past its end it must take the last name, below
  // 0 the first.
  [Theory]
  [InlineData(12, "walls")]
  [InlineData(11, "walls")]
  [InlineData(-1, "base")]
  public void A_number_outside_the_old_list_takes_its_nearest_end(
    int number,
    string read
  ) {
    string[] eleven =
    [
      "base",
      "s1",
      "s2",
      "s3",
      "s4",
      "s5",
      "s6",
      "s7",
      "s8",
      "door",
      "hoops",
    ];
    var (world, behavior, properties) = Part(Stages().Numbered(eleven));
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved(null, number);

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(read, tree.GetString("currentStageName"));
    Assert.Equal(read == "base" ? 0 : 1, behavior.CurrentCompletedStage);
  }

  // Fails when a named tree is read by its number.
  [Fact]
  public void A_named_tree_keeps_its_name_whatever_its_number() {
    var (world, behavior, properties) = Part(Stages().Numbered(Eight));
    behavior.Initialize(world.Api, properties);
    TreeAttribute tree = Saved("walls", 7);
    byte[] before = tree.ToBytes();

    behavior.FromTreeAttributes(tree, world.World);

    Assert.Equal(before, tree.ToBytes());
    Assert.Equal(1, behavior.CurrentCompletedStage);
  }

  // Fails when only a stage with a row takes its name, or a list with no row is skipped: number 0 stays the
  // first stage.
  [Fact]
  public void A_stage_that_moved_is_found_by_the_name_its_number_had() {
    var (world, behavior, properties) = Part(
      new ConstructionStages()
        .Stage("base", _ => { })
        .Stage("walls", _ => { })
        .Numbered("walls", "base")
    );
    behavior.Initialize(world.Api, properties);

    behavior.FromTreeAttributes(Saved(null, 0), world.World);

    Assert.Equal(1, behavior.CurrentCompletedStage);
  }
}
