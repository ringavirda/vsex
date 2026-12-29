using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bench tells the working player, as a notice line, what a finished step or craft leaves and which
/// tool the next step takes, and refuses on the line above the hotbar. A second locale echoes its arguments, so the
/// lines can be read.</summary>
[Collection(LangCollection.Name)]
public class WorkbenchLineTests
  : IClassFixture<WorkbenchSequenceTests.BenchWorld>,
    IDisposable {
  private const string Locale = "xx";
  private const string Straight = "iiex:molten canal (straight, fire brick)";
  private const string Coloured = "iiex:molten canal (straight, colored brick)";
  private const string OneKind = "iiex:workbench-onekind-brick";
  private const string Tap = "iiex:molten canal (tap, fire brick)";

  private readonly WorkbenchSequenceTests.BenchWorld _shared;
  private readonly IServerNetworkChannel _notices;

  public WorkbenchLineTests(WorkbenchSequenceTests.BenchWorld shared) {
    _shared = shared;
    TestLang.Init();
    var svc = Substitute.For<ITranslationService>();
    svc.LanguageCode.Returns(Locale);
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci =>
        string.Join("|", ci.Arg<object[]>().Prepend(ci.Arg<string>()))
      );
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    Lang.AvailableLanguages[Locale] = svc;
    _notices = StartNotices(shared.World);
  }

  // ExNoticeModSystem is internal to exlib, so it is built by reflection; its server channel is swapped for a
  // recorder because the test channel delivers only to its own player.
  private static IServerNetworkChannel StartNotices(TestWorld world) {
    Type type = typeof(ExNotice).Assembly.GetType(
      "ExpandedLib.Helpers.ExNoticeModSystem"
    )!;
    var system = (ModSystem?)world.Mods.GetModSystem(type.FullName!);
    if (system == null) {
      system = (ModSystem)Activator.CreateInstance(type, nonPublic: true)!;
      world.Mods.Register(system);
    }
    var channel = Substitute.For<IServerNetworkChannel>();
    type.GetField(
          "_serverChannel",
          BindingFlags.NonPublic | BindingFlags.Instance
        )!
      .SetValue(system, channel);
    return channel;
  }

  public void Dispose() => Lang.AvailableLanguages.Remove(Locale);

  private GridRecipe Recipe(string name) =>
    _shared.World.World.GridRecipes.Single(r => r.Name.ToString() == name);

  private BlockEntityWorkbench Laid(GridRecipe recipe) {
    TestWorld world = _shared.World;
    var pos = new BlockPos(6, 1, 6);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);
    CraftOrder order = bench
      .Orders(world.World)
      .Single(o => ReferenceEquals(o.Grid, recipe));
    foreach (CraftInput input in order.Inputs) {
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize = input.Ingredient.Quantity;
      bench.Inventory[input.Slot].Itemstack = laid;
    }
    return bench;
  }

  private TestPlayer Player() {
    TestPlayer player = TestPlayer.Create(_shared.World);
    player.ServerPlayer!.LanguageCode.Returns(Locale);
    return player;
  }

  private ItemStack Item(string code) =>
    new(_shared.World.World.GetItem(new AssetLocation(code)));

  private static string[] Errors(TestPlayer player) =>
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
          && (string)c.GetArguments()[0]! == BlockEntityWorkbench.StepLineCode
        )
        .Select(c => (string)c.GetArguments()[1]!),
    ];

  private string[] Messages() =>
    [
      .. _notices
        .ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendPacket")
        .Select(c => c.GetArguments()[0]!)
        .Where(p => Field(p, "Code") == BlockEntityWorkbench.StepLineCode)
        .Select(p => Field(p, "Text")),
    ];

  private static string Field(object packet, string name) =>
    (string)
      packet
        .GetType()
        .GetField(name, BindingFlags.Public | BindingFlags.Instance)!
        .GetValue(packet)!;

  private GridRecipe TwoStep(int nextHits = 3) {
    GridRecipe two = Recipe(Tap).Clone();
    string name = $"iiex:test two-step tap {nextHits}";
    two.Name = new AssetLocation(name);
    CraftSequenceRegistry.Shared.Contribute(
      new CraftSequenceSet(
        CraftSequenceSet.CurrentSchema,
        BlockEntityWorkbench.Machine,
        [
          new CraftSequence(
            name,
            [
              new CraftStep(
                "game:hammer-*",
                null,
                1f,
                null,
                null,
                null,
                null,
                1
              ),
              new CraftStep(
                null,
                null,
                1f,
                null,
                "iiex:craftstep-molten-canal-straight-1",
                null,
                null,
                nextHits
              ),
            ],
            []
          ),
        ]
      )
    );
    return two;
  }

  // Fails when the made line is not sent when the last step ends: the player hears nothing of the craft.
  [Fact]
  public void The_finished_craft_tells_what_was_made() {
    BlockEntityWorkbench bench = Laid(Recipe(Straight));
    TestPlayer player = Player();

    player.Interact(bench.Pos, Item("game:hammer-copper"), seconds: 2.2f);

    ItemStack made = Assert.Single(
      player
        .Hotbar.Where(s =>
          !s.Empty && !s.Itemstack.Collectible.Code.Path.StartsWith("hammer-")
        )
        .Select(s => s.Itemstack)
    );
    string line = Assert.Single(Messages());
    Assert.Empty(Errors(player));
    Assert.Equal(
      $"iiex:workbench-made|{made.StackSize}|{made.GetName()}",
      line
    );
  }

  // Fails when a timed next step is told with a hit count: it reads "hits: 0".
  [Fact]
  public void A_timed_next_step_is_told_without_hits() {
    GridRecipe two = TwoStep(nextHits: 0);
    IList<GridRecipe> recipes = _shared.World.World.GridRecipes;
    recipes.Insert(0, two);
    try {
      BlockEntityWorkbench bench = Laid(two);
      TestPlayer player = Player();

      player.Interact(bench.Pos, Item("game:hammer-copper"), seconds: 1.2f);

      Assert.Equal(
        "iiex:workbench-next-timed|iiex:craftstep-molten-canal-straight-1|iiex:workbench-barehands",
        Assert.Single(Messages())
      );
      Assert.Empty(Errors(player));
    } finally {
      recipes.Remove(two);
    }
  }

  // Fails when a finished step that leaves another sends no line, or names the wrong step or tool.
  [Fact]
  public void A_finished_step_names_the_next_step_and_its_tool() {
    GridRecipe two = TwoStep();
    IList<GridRecipe> recipes = _shared.World.World.GridRecipes;
    recipes.Insert(0, two);
    try {
      BlockEntityWorkbench bench = Laid(two);
      TestPlayer player = Player();

      player.Interact(bench.Pos, Item("game:hammer-copper"), seconds: 1.2f);

      string line = Assert.Single(Messages());
      Assert.Empty(Errors(player));
      Assert.Equal(
        "iiex:workbench-next|iiex:craftstep-molten-canal-straight-1|iiex:workbench-barehands|3",
        line
      );
      Assert.True(bench.OutputSlotArray.All(s => s.Empty));
    } finally {
      recipes.Remove(two);
    }
  }

  // Fails when a click with a tool the step does not take is told nothing, or not the tool the step takes.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_wrong_tool_is_told_the_tool_the_step_takes(bool emptyHand) {
    BlockEntityWorkbench bench = Laid(Recipe(Straight));
    TestPlayer player = Player();

    player.Interact(
      bench.Pos,
      emptyHand ? null : Item("game:stick"),
      seconds: 0.5f
    );

    string line = Assert.Single(Errors(player));
    Assert.StartsWith("iiex:workbench-wrongtool|", line);
    Assert.Equal("iiex:workbench-wrongtool|iiex:workbench-tool-hammer", line);
    Assert.Empty(Messages());
    Assert.True(bench.OutputSlotArray.All(s => s.Empty));
  }

  // Fails when the wrong-tool line is sent to a sneaking click, which only opens the window.
  [Fact]
  public void A_sneaking_click_is_told_nothing() {
    BlockEntityWorkbench bench = Laid(Recipe(Straight));
    TestPlayer player = Player();

    player.Interact(bench.Pos, null, sneak: true, seconds: 0.5f);

    Assert.Empty(Errors(player));
  }

  private BlockEntityWorkbench Mixed(string recipeName, string swap) {
    GridRecipe recipe = _shared
      .World.World.GridRecipes.Where(r => r.Name.ToString() == recipeName)
      .First(r => r.Output.Code.Path.Contains("-black-"));
    BlockEntityWorkbench bench = Laid(recipe);
    ItemSlot brick = bench.Inventory.First(s =>
      s.Itemstack?.Collectible.Code.Path == "burnedbrick-black"
    );
    int stack = brick.Itemstack!.StackSize;
    brick.Itemstack = Item(swap);
    brick.Itemstack.StackSize = stack;
    return bench;
  }

  // Fails when a grid of black and red bricks, laid in the straight's bill, is told nothing or not the bricks.
  [Fact]
  public void Black_and_red_bricks_are_told_to_be_one_kind() {
    BlockEntityWorkbench bench = Mixed(Coloured, "game:burnedbrick-red");
    TestPlayer player = Player();

    player.Interact(bench.Pos, Item("game:hammer-copper"), seconds: 0.5f);

    Assert.Equal([OneKind], Errors(player));
    Assert.Empty(Messages());
    Assert.True(bench.OutputSlotArray.All(s => s.Empty));
  }

  // Fails when a fire brick laid among coloured bricks is not read as a variant of the bricks.
  [Fact]
  public void Coloured_and_fire_bricks_are_told_to_be_one_kind() {
    BlockEntityWorkbench bench = Mixed(Coloured, "game:burnedbrick-fire");
    TestPlayer player = Player();

    player.Interact(bench.Pos, Item("game:hammer-copper"), seconds: 0.5f);

    Assert.Equal([OneKind], Errors(player));
    Assert.Empty(Messages());
  }

  // Fails when the Craft button says nothing of a mixed bill.
  [Fact]
  public void The_craft_button_is_told_the_same_line() {
    BlockEntityWorkbench bench = Mixed(Coloured, "game:burnedbrick-red");
    TestPlayer player = Player();

    Assert.False(bench.TryCraft(player.Player));

    Assert.Equal([OneKind], Errors(player));
  }

  // Fails when a grid that fits no layout of the diagram is told the bricks are mixed.
  [Fact]
  public void A_grid_fitting_no_layout_is_told_nothing() {
    BlockEntityWorkbench bench = Mixed(Coloured, "game:burnedbrick-red");
    ItemSlot spare = bench.GridSlotArray.First(s => s.Empty);
    spare.Itemstack = Item("game:stick");
    TestPlayer player = Player();

    player.Interact(bench.Pos, Item("game:hammer-copper"), seconds: 0.5f);

    Assert.Empty(Errors(player));
  }

  // Fails when a grid that matches a recipe is told its bricks are mixed.
  [Fact]
  public void A_matched_grid_is_told_nothing_of_bricks() {
    BlockEntityWorkbench bench = Laid(Recipe(Straight));
    TestPlayer player = Player();

    Assert.Null(bench.MixedBillKey());
    player.Interact(bench.Pos, Item("game:stick"), seconds: 0.5f);

    Assert.DoesNotContain(OneKind, Errors(player));
  }

  // Fails when a mixed bill is told to a hand that holds nothing, which opens the window.
  [Fact]
  public void An_empty_hand_on_a_mixed_bill_is_told_nothing() {
    BlockEntityWorkbench bench = Mixed(Coloured, "game:burnedbrick-red");
    TestPlayer player = Player();

    player.Interact(bench.Pos, null, seconds: 0.5f);

    Assert.Empty(Errors(player));
  }

  // Fails when a tool family a step takes has no kind name in a shipped language: its line then names the first
  // item of the family.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_tool_family_a_step_takes_has_a_kind_name(string lang) {
    string assets = RepoPaths.Assets("iiex");
    var strings = JObject.Parse(
      File.ReadAllText(Path.Combine(assets, "lang", $"{lang}.json"))
    );
    string[] families =
    [
      .. Directory
        .EnumerateFiles(
          Path.Combine(assets, "config", "craftsequences"),
          "*.json"
        )
        .SelectMany(file => JObject.Parse(File.ReadAllText(file)).Descendants())
        .Concat(ViceJobFiles.Jobs().SelectMany(job => job.Descendants()))
        .OfType<JProperty>()
        .Where(p => p.Name is "tool" or "offhand")
        .Select(p => (string?)p.Value)
        .OfType<string>()
        .Where(pattern => pattern.EndsWith("-*"))
        .Select(pattern => pattern.Split(':', '-')[1])
        .Distinct(),
    ];

    Assert.Contains("chisel", families);
    Assert.Empty(
      families.Where(f =>
        string.IsNullOrWhiteSpace((string?)strings[$"workbench-tool-{f}"])
      )
    );
  }
}
