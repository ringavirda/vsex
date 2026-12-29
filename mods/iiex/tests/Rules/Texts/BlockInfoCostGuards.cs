using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Reading a placed block's name, its info and its interaction help allocates under
/// <see cref="EntityBoundKb"/> for every iiex block class that has an entity, the vice bench at every build
/// state and with a grid laid among them, and a charged furnace: the game reads all three again and again while
/// the player looks at the block. The bound is on bytes, which a parse, a lookup or a list each take and a loaded
/// machine does not change.</summary>
[Collection(ItemViewsCollection.Name)]
public class BlockInfoCostGuards(
  WorkbenchTextGoldenTests.BenchWorld shared,
  ITestOutputHelper output
) : IClassFixture<WorkbenchTextGoldenTests.BenchWorld> {
  /// <summary>The most one read of the vice bench's name, info and help may allocate, in KiB.</summary>
  internal const double BoundKb = 700;

  /// <summary>The most one read of an entity block's name, info and help may allocate, in KiB, the stand-in
  /// world's own share of each lookup included.</summary>
  internal const double EntityBoundKb = 650;

  /// <summary>The most one read of a charged cupola's door may allocate, in KiB.</summary>
  internal const double DoorBoundKb = 100;

  private const int Reads = 3;

  /// <summary>Entity blocks that throw a NullReferenceException when placed bare or read without
  /// their neighbours or contents, by code path prefix.</summary>
  internal static readonly string[] NotPlaceable =
  [
    "enginehorizontal-",
    "forming-bendingmachine-",
    "furnace-twintubblower-",
    "furnace-twintubblowermirror-",
    "mpenergy-takeoff-",
    "steelcrucible-smelted",
    "woodenaxlewall-",
  ];

  /// <summary>Entity blocks <see cref="RccFake.Complete"/> cannot complete, by code path prefix: the
  /// flask needs its dug pit and the ladle support its ladle.</summary>
  internal static readonly string[] NotCompletable =
  [
    "casting-floorflask-floor-",
    "molten-ladlesupport-",
  ];

  private readonly TestWorld _world = shared.World;

  /// <summary>What one read allocates in KiB, by part.</summary>
  public sealed record Cost(string Case, double Name, double Info, double Help) {
    internal double Total => Name + Info + Help;
  }

  private static bool HoldsConstruction(BlockEntity be) =>
    ReflectionHelpers.TryGetField(be, "_rcc", out _)
    || ReflectionHelpers.TryGetField(be, "_animator", out _)
    || ReflectionHelpers.TryGetField(be, "_construction", out _)
    || be.GetBehavior<ExRightClickConstructable>() != null;

  private static bool Starts(Block block, string[] prefixes) =>
    prefixes.Any(p =>
      block.Code.Path.StartsWith(p, System.StringComparison.Ordinal)
    );

  private static string[] Required() =>
    [
      .. new IEnumerable<ExBlockDef>[]
      {
        BlockWorkbench.Definitions("iiex"),
        BlockCastAnvil.Definitions("iiex"),
        BlockLathe.Definitions("iiex"),
        BlockRollingMill.Definitions("iiex"),
        BlockShear.Definitions("iiex"),
        BlockFastenerBench.Definitions("iiex"),
      }
        .SelectMany(defs => defs)
        .Select(def => def.QualifiedCode),
    ];

  private static bool IsRequired(Block block, string[] required) =>
    required.Any(code =>
      block.Code.ToString() == code
      || block
        .Code.ToString()
        .StartsWith(code + "-", System.StringComparison.Ordinal)
    );

  /// <summary>One placeable block of each (block class, entity class) pair among the entity blocks of
  /// iiex, and every placeable block of the required machines' codes the pairs miss.</summary>
  private Block[] Subjects(string[] required) {
    Block[] entities =
    [
      .. _world
        .World.Blocks.Where(b =>
          b?.Code?.Domain == "iiex"
          && b.EntityClass != null
          && !Starts(b, NotPlaceable)
        )
        .OrderBy(b => b.BlockId),
    ];
    var chosen = entities
      .GroupBy(b => (b.GetType(), b.EntityClass))
      .Select(g => g.First())
      .ToList();
    foreach (
      string code in required.Where(c => !chosen.Any(b => IsRequired(b, [c])))
    )
      chosen.Add(entities.First(b => IsRequired(b, [code])));
    return [.. chosen];
  }

  /// <summary>The least of <see cref="Reads"/> reads in KiB: the call record of a stand-in grows its list in one
  /// read and a scan allocates in every one.</summary>
  private static double Least(System.Action act, bool warm, int reads) {
    if (warm)
      act();
    long least = long.MaxValue;
    for (int i = 0; i < reads; i++) {
      long before = System.GC.GetAllocatedBytesForCurrentThread();
      act();
      least = System.Math.Min(
        least,
        System.GC.GetAllocatedBytesForCurrentThread() - before
      );
    }
    return least / 1024.0;
  }

  private static Cost Weigh(
    string label,
    System.Func<string> name,
    System.Func<string> info,
    System.Action help,
    bool warm = true,
    int reads = Reads
  ) =>
    new(
      label,
      Least(() => name(), warm, reads),
      Least(() => info(), warm, reads),
      Least(help, warm, reads)
    );

  private static Cost Weigh(BenchCase c, bool warm = true, int reads = Reads) {
    c.Look();
    return Weigh(c.Label, c.Name, c.Info, () => c.Help(), warm, reads);
  }

  /// <summary>The cases whose read allocates over <paramref name="boundKb"/>, named with their cost.</summary>
  public static IReadOnlyList<string> Over(
    IEnumerable<Cost> costs,
    double boundKb
  ) =>
    [
      .. costs
        .Where(c => c.Total > boundKb)
        .Select(c =>
          $"{c.Case}: {c.Total:0.000} KiB (name {c.Name:0.000}, info {c.Info:0.000}, help {c.Help:0.000})"
        ),
    ];

  /// <summary>The recipes whose cells are all empty: a grid with no stack in it could match one.</summary>
  public static IReadOnlyList<string> Hollow(IEnumerable<GridRecipe> recipes) =>
    [
      .. recipes
        .Where(r => r.ResolvedIngredients!.All(i => i == null))
        .Select(r => r.Name?.ToString() ?? "(unnamed)"),
    ];

  private void Report(IEnumerable<Cost> costs) {
    foreach (Cost c in costs)
      output.WriteLine(
        $"{c.Total,9:0.000} KiB  name {c.Name:0.000} info {c.Info:0.000} help {c.Help:0.000}  {c.Case}"
      );
  }

  // Fails when the world loads without its grid recipes, so that a slow scan over them could not show.
  [Fact]
  public void The_world_holds_the_real_grid_recipes_and_none_is_hollow() {
    IList<GridRecipe> recipes = _world.World.GridRecipes;

    Assert.True(recipes.Count > 10000, $"{recipes.Count} grid recipes");
    Assert.Empty(Hollow(recipes));
  }

  // Fails when Hollow passes a recipe with no ingredient in any cell.
  [Fact]
  [PlantedDefect(typeof(BlockInfoCostGuards), nameof(Hollow))]
  public void A_recipe_without_an_ingredient_is_named() {
    var hollow = new GridRecipe {
      Name = new AssetLocation("test:hollow"),
      ResolvedIngredients = [null, null],
    };
    var whole = new GridRecipe {
      Name = new AssetLocation("test:whole"),
      ResolvedIngredients = [null, new CraftingRecipeIngredient()],
    };

    Assert.Equal(["test:hollow"], Hollow([hollow, whole]));
  }

  // Fails when Over passes a case above the bound or names one under it.
  [Fact]
  [PlantedDefect(typeof(BlockInfoCostGuards), nameof(Over))]
  public void A_case_over_the_bound_is_named() {
    Assert.Equal(
      ["slow: 2.500 KiB (name 0.500, info 1.000, help 1.000)"],
      Over([new Cost("fast", 0.5, 0.5, 0.5), new Cost("slow", 0.5, 1, 1)], 2)
    );
  }

  // Fails when the list of blocks drops a machine the alpha ships.
  [Fact]
  public void The_machines_of_the_alpha_are_among_the_blocks_read() {
    string[] required = Required();
    Block[] subjects = Subjects(required);

    Assert.Equal(11, required.Length);
    Assert.All(
      required,
      code => Assert.Contains(subjects, b => IsRequired(b, [code]))
    );
    Assert.All(
      subjects,
      b => Assert.False(Starts(b, NotPlaceable), b.Code.ToString())
    );
  }

  // Fails when a block's name, info or help allocates over the bound, fresh or built: a construction that spells
  // out every collectible for its tool shows here.
  [Fact]
  public void Every_entity_block_reads_its_name_info_and_help_under_the_bound() {
    Block[] subjects =
    [
      .. Premise.NotEmpty(Subjects(Required()), "iiex entity blocks"),
    ];
    IPlayer reader = _world.Player("reader").Player;
    var sites = new BlockLaws.Sites();
    var costs = new List<Cost>();
    var findings = new List<string>();
    foreach (Block block in subjects) {
      BlockPos at = sites.Next();
      var step = new BlockLaws.EntityCase(_world, block, at, findings);
      Assert.True(step.Place(judged: false), $"{block.Code} placed");
      Assert.NotNull(step.Entity);
      var sel = new BlockSelection { Position = at.Copy() };
      reader.CurrentBlockSelection.Returns(sel);
      void Read(string state) =>
        costs.Add(
          Weigh(
            $"{block.Code} {state}",
            () => block.GetPlacedBlockName(_world.World, at),
            () => block.GetPlacedBlockInfo(_world.World, at, reader),
            () => block.GetPlacedBlockInteractionHelp(_world.World, sel, reader)
          )
        );
      Read("placed");
      if (Starts(block, NotCompletable))
        continue;
      if (!HoldsConstruction(step.Entity!))
        continue;
      RccFake.Complete(step.Entity!);
      Read("built");
    }
    Report(costs);

    Assert.Empty(findings);
    Assert.Empty(Over(costs, EntityBoundKb));
  }

  // Fails when the door of a charged cupola works out the materials or finds the door anew at each step of the
  // melt limit it names its box by.
  [Fact]
  public void A_charged_cupolas_door_reads_its_info_under_the_bound() {
    CupolaRig rig = new CupolaRig(charge: -1).WithTunnelDoor().FeedBlast();
    rig.Stock("game:coke");
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.Single();
    column.Push(
      "game:coke",
      rig.Furnace.BedCallUnits,
      rig.Furnace.ChargeTemperature,
      default
    );
    column.Push(
      "iiex:pig",
      ItemChargingBox.MetalMeasure,
      rig.Furnace.ChargeTemperature,
      default,
      1
    );
    IPlayer reader = rig.World.Player().Player;
    Cost cost = Weigh(
      "charged cupola's door",
      () => "",
      () => {
        var info = new StringBuilder();
        rig.Door!.GetBlockInfo(reader, info);
        return info.ToString();
      },
      () => { }
    );
    Report([cost]);

    Assert.True(rig.Furnace.BedMeltLimit([]) > 0f);
    Assert.Empty(Over([cost], DoorBoundKb));
  }

  // Fails when the vice bench's name, info or help allocates over the bound at any build state or with a grid
  // laid, or when the help after the grid is emptied is not answered without a scan.
  [Fact]
  public void The_vice_bench_reads_under_the_bound_at_every_build_state() {
    BenchCase stage0 = BenchCase.Stage0(_world, new BlockPos(2, 1, 2));
    BenchCase stage1 = BenchCase.Stage1(_world, new BlockPos(6, 1, 2));
    BenchCase built = BenchCase.Built(_world, new BlockPos(10, 1, 2));
    BenchCase onVice = built.OnVice();
    BenchCase laid = BenchCase.Built(_world, new BlockPos(14, 1, 2)).Laid();
    BenchCase stray = BenchCase.Built(_world, new BlockPos(18, 1, 2));
    stray.Bench.GridSlotArray[4].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("iiex:bolt")),
      1
    );
    var costs = new List<Cost>
    {
      Weigh(stage0),
      Weigh(stage1),
      Weigh(built),
      Weigh(onVice),
      Weigh(laid) with
      {
        Case = "built, grid laid",
      },
      Weigh(stray) with
      {
        Case = "built, grid holding a stack no recipe takes",
      },
    };
    string[] help =
    [
      .. new[] { stage0, stage1, built, onVice, laid }.Select(c =>
      {
        c.Look();
        return c.HelpText();
      }),
    ];

    foreach (var slot in laid.Bench.GridSlotArray)
      slot.Itemstack = null;
    costs.Add(
      Weigh(laid, warm: false, reads: 1) with {
        Case = "built, first read after the grid is emptied",
      }
    );
    Report(costs);

    Assert.Empty(Over(costs, BoundKb));
    Assert.Equal(
      [
        ":rollers-construct|:rollers-construct",
        ":iiex:blockhelp-workbench-open",
        ":iiex:blockhelp-workbench-open",
        ":iiex:blockhelp-vice-open",
        ":iiex:craftstep-mpenergy-flywheel-1|shift:iiex:blockhelp-workbench-open",
      ],
      help
    );
  }
}
