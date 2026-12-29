using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A bench placed in a loaded world at one build state, with the player who stands at it and the
/// selection that player looks along.</summary>
internal sealed record BenchCase(
  string Label,
  TestWorld World,
  BlockWorkbench Block,
  BlockEntityWorkbench Bench,
  TestPlayer Player,
  BlockSelection Selection
) {
  /// <summary>The block's name.</summary>
  internal string Name() => Block.GetPlacedBlockName(World.World, Bench.Pos);

  /// <summary>The block's info as the player reads it.</summary>
  internal string Info() =>
    Block.GetPlacedBlockInfo(World.World, Bench.Pos, Player.Player);

  /// <summary>The interaction help along <see cref="Selection"/>.</summary>
  internal WorldInteraction[] Help() =>
    Block.GetPlacedBlockInteractionHelp(World.World, Selection, Player.Player);

  /// <summary>The help as <c>hotkey:langcode</c> joined by <c>|</c>.</summary>
  internal string HelpText() =>
    string.Join("|", Help().Select(w => w.HotKeyCode + ":" + w.ActionLangCode));

  /// <summary>Points the player's look at <see cref="Selection"/>; call before reading a case that
  /// shares its player with another.</summary>
  internal void Look() =>
    Player.Player.CurrentBlockSelection.Returns(Selection);

  /// <summary>Name, info and help as text, one line each.</summary>
  internal string Read() {
    Look();
    return $"name={Name()}\ninfo={ExInfo.Plain(Info()).Replace("\n", "\\n")}\nhelp={HelpText()}\n";
  }

  private static BenchCase Place(TestWorld world, BlockPos pos, string label) {
    var (block, bench) = WorkbenchBuildTests.PlaceBench(world, "n", pos);
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    return new BenchCase(
      label,
      world,
      block,
      bench,
      player,
      new BlockSelection { Position = pos.Copy() }
    );
  }

  internal static BenchCase Stage0(TestWorld world, BlockPos pos) {
    BenchCase c = Place(world, pos, "stage 0 of 2");
    c.Look();
    return c;
  }

  internal static BenchCase Stage1(TestWorld world, BlockPos pos) {
    BenchCase c = Place(world, pos, "stage 1 of 2");
    c.Player.Hotbar[0].Itemstack = new ItemStack(
      WorkbenchBuildTests.Registered(world, "game:plank-aged", "wood", "aged"),
      5
    );
    c.Player.Hotbar[1].Itemstack = new ItemStack(
      world.RegisterItem("iiex:bolt"),
      1
    );
    WorkbenchBuildTests.ClickBench(world, c.Block, c.Player, pos);
    c.Look();
    return c;
  }

  /// <summary>The bench with its top and its vice paid, the selection on the body box.</summary>
  internal static BenchCase Built(TestWorld world, BlockPos pos) {
    BenchCase c = Stage1(world, pos);
    WorkbenchBuildTests.HoldVice(world, c.Player);
    WorkbenchBuildTests.ClickBench(world, c.Block, c.Player, pos);
    return c with { Label = "built, body box" };
  }

  /// <summary>This case with the grid laid for the flywheel's sequenced recipe and its diagram in the
  /// diagram slot.</summary>
  internal BenchCase Laid() {
    GridRecipe recipe = World.World.GridRecipes.First(r =>
      r.Name.ToString() == "iiex:flywheel (from diagram)"
    );
    CraftOrder order = Bench
      .Orders(World.World)
      .Single(o => ReferenceEquals(o.Grid, recipe));
    foreach (CraftInput input in order.Inputs) {
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize = input.Ingredient.Quantity;
      Bench.Inventory[input.Slot].Itemstack = laid;
    }
    return this with { Label = "built, grid laid" };
  }

  /// <summary>This case with the selection on the vice's box.</summary>
  internal BenchCase OnVice() {
    BenchCase c = this with {
      Label = "built, vice box",
      Selection = new BlockSelection {
        Position = Bench.Pos.Copy(),
        SelectionBoxId = BlockWorkbench.ViceControl,
      },
    };
    c.Look();
    return c;
  }
}

/// <summary>What the vice bench shows at each build state, name, info and help, against a golden: a cache or
/// a shortcut in how the help is read may not change a word of it.</summary>
public class WorkbenchTextGoldenTests
  : IClassFixture<WorkbenchTextGoldenTests.BenchWorld> {
  private readonly TestWorld _world;

  public WorkbenchTextGoldenTests(BenchWorld shared) => _world = shared.World;

  /// <summary>The loaded game and its recipes, shared by every case.</summary>
  public sealed class BenchWorld : System.IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public BenchWorld() => CraftSequenceGate.Register(World.Api.Event);

    public void Dispose() => World.Dispose();
  }

  // Fails when the shown name, info or help of the bench at any build state differs from the golden.
  [Fact]
  public void The_bench_shows_its_golden_text_at_each_build_state() {
    BenchCase stage0 = BenchCase.Stage0(_world, new BlockPos(2, 1, 2));
    BenchCase stage1 = BenchCase.Stage1(_world, new BlockPos(6, 1, 2));
    BenchCase built = BenchCase.Built(_world, new BlockPos(10, 1, 2));
    BenchCase onVice = built.OnVice();
    BenchCase laid = BenchCase.Built(_world, new BlockPos(14, 1, 2)).Laid();

    string actual = string.Concat(
      new[] { stage0, stage1, built, onVice, laid }.Select(c =>
        $"[{c.Label}]\n{c.Read()}"
      )
    );
    string file = DefinitionGoldens.SolutionRelative(
      "mods/iiex/tests/Data/goldens/iiex/benchtext/workbench.txt"
    );
    if (DefinitionGoldens.WriteRequested) {
      Directory.CreateDirectory(Path.GetDirectoryName(file)!);
      File.WriteAllText(file, actual);
      return;
    }

    Assert.Equal(File.ReadAllText(file), actual);
  }
}
