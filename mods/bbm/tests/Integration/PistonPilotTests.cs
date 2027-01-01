using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The blower's parts made by a player's clicks, and one of them from its diagram to its stage.</summary>
public class PistonPilotTests : LoadedTest {
  private const string Casting = "bbm:cast-blower-piston";

  // Each machine reads a turning run with none laid in the world.
  private sealed class DrivenLathe : BlockEntityLathe {
    protected override MpRunReading ReadDrive() => new(5f, 1000f);
  }

  private sealed class DrivenShaper : BlockEntityShaper {
    // The shaper counts its strokes from the angle the run turns through.
    public double AngleRad;

    protected override MpRunReading ReadDrive() =>
      new(5f, 1000f) { AngleRad = AngleRad };
  }

  private sealed class DrivenPress : BlockEntityDrillingPress {
    protected override MpRunReading ReadDrive() => new(5f, 1000f);
  }

  [Theory]
  [InlineData("soleplate")]
  [InlineData("crosssole")]
  [InlineData("framehalf")]
  [InlineData("throw")]
  [InlineData("crankwheel")]
  [InlineData("guide")]
  [InlineData("toprail")]
  [InlineData("deck")]
  [InlineData("rod")]
  [InlineData("crosshead")]
  [InlineData("piston")]
  [InlineData("barrel")]
  [InlineData("cover")]
  public void Each_pattern_is_made_from_its_diagram_at_the_workbench(
    string part
  ) {
    using var patches = new HarmonyFixture(
      "exlib",
      typeof(CraftSequenceGate).Assembly
    );
    Craft(World, World.Player(), part);
  }

  [Theory]
  [InlineData(
    "corebox-cast-blower-barrel",
    "iiex:patternboard,,iiex:patternboard,,,,,iiex:patternboard,",
    "bbm:diagram-machinery"
  )]
  [InlineData(
    "greensandcore-cast-blower-barrel",
    "bbm:corebox-cast-blower-barrel,iiex:greensand",
    null
  )]
  public void The_barrel_core_box_is_made_at_the_bench_and_its_core_in_the_grid(
    string output,
    string cells,
    string? diagram
  ) {
    // The patch that keeps a diagram's recipe to its bench.
    using var patches = new HarmonyFixture(
      "exlib",
      typeof(CraftSequenceGate).Assembly
    );
    TestWorld world = World;
    GridRecipe recipe = Assert.Single(
      world.World.GridRecipes,
      r => r.Output.Code.ToString() == $"bbm:{output}"
    );
    ItemSlot[] grid =
    [
      .. cells
        .Split(',')
        .Select(code =>
          code.Length == 0
            ? new DummySlot()
            : new DummySlot(BuildingTests.Stack(world, code, 1))
        ),
    ];

    bool Matches() =>
      recipe.Matches(world.Player().Player, world.World, grid, recipe.Width);
    Assert.Equal(diagram == null, Matches());
    if (diagram != null)
      using (CraftSequenceGate.At(BlockEntityWorkbench.Machine, diagram))
        Assert.True(Matches());
  }

  // The castings a floor flask gives, as many as its job puts out.
  [Theory]
  [InlineData("cover", 1)]
  [InlineData("crankwheel", 1)]
  [InlineData("crosshead", 3)]
  [InlineData("deck", 1)]
  [InlineData("piston", 1)]
  [InlineData("toprail", 3)]
  public void A_floor_flask_casting_is_poured_by_clicks(string part, int count) {
    TestWorld world = World;
    ItemStack pattern = BuildingTests.Stack(
      world,
      $"bbm:pattern-cast-blower-{part}",
      1
    );

    Pour(world, world.Player(), pattern, $"bbm:cast-blower-{part}", count);
  }

  [Theory]
  [InlineData("lathe", "cast-blower-rod", "blower-rod-bored")]
  [InlineData("lathe", "cast-blower-piston", "blower-piston")]
  [InlineData("lathe", "cast-blower-throw", "blower-throw-turned")]
  [InlineData("shaper", "cast-blower-crosshead", "blower-crosshead-planed")]
  [InlineData("shaper", "cast-blower-guide", "blower-guide")]
  [InlineData("shaper", "blower-rod-bored", "blower-rod")]
  [InlineData("shaper", "blower-crankwheel-bored", "blower-crankwheel")]
  [InlineData("shaper", "blower-throw-turned", "blower-throw")]
  [InlineData("drillpress", "blower-crosshead-planed", "blower-crosshead")]
  public void A_piece_is_mounted_and_machined_by_clicks(
    string machine,
    string blank,
    string piece
  ) {
    TestWorld world = World;
    ItemStack held = BuildingTests.Stack(world, $"bbm:{blank}", 1);

    ItemStack made = Machine(world, world.Player(), machine, held);

    Assert.Equal($"bbm:{piece}", made.Collectible.Code.ToString());
  }

  [Fact]
  public void The_piston_is_drawn_cast_turned_and_fitted() {
    // The patch that keeps a diagram's recipe to its bench.
    using var patches = new HarmonyFixture(
      "exlib",
      typeof(CraftSequenceGate).Assembly
    );
    TestWorld world = World;
    var (player, pos) = BuildingTests.Place(world);

    ItemStack pattern = Craft(world, player, "piston");
    ItemStack cast = Pour(world, player, pattern, Casting, 1);
    ItemStack piston = Machine(world, player, "lathe", cast);

    player.Hold(null);
    foreach (var stage in BuildingTests.Stages[..10])
      BuildingTests.Pay(world, player, pos, stage);
    BuildingTests.Stage pistons = BuildingTests.Stages[10];
    Assert.Equal(pistons.Bill[0].Code, piston.Collectible.Code.ToString());
    BuildingTests.Pay(world, player, pos, pistons);

    var built = world
      .GetBlockEntity(pos)!
      .GetBehavior<ExRightClickConstructable>()!;
    Assert.Equal(11, built.CurrentCompletedStage);
    Assert.Null(player.Hotbar[1].Itemstack);
  }

  private static ItemStack Craft(
    TestWorld world,
    TestPlayer player,
    string part
  ) {
    string pattern = $"bbm:pattern-cast-blower-{part}";
    string diagram = part
      is "throw"
        or "crankwheel"
        or "rod"
        or "crosshead"
        or "piston"
        or "barrel"
        or "cover"
      ? "bbm:diagram-machinery"
      : "bbm:diagram-blower";
    GridRecipe recipe = Assert.Single(
      world.World.GridRecipes,
      r => r.Output.Code.ToString() == pattern
    );
    ItemSlot[] grid =
    [
      .. recipe
        .IngredientPattern.Replace(",", "")
        .Select(cell =>
          cell == '_'
            ? new DummySlot()
            : new DummySlot(BuildingTests.Stack(world, "iiex:patternboard", 1))
        ),
    ];
    Assert.False(
      recipe.Matches(player.Player, world.World, grid, recipe.Width)
    );
    using (CraftSequenceGate.At(BlockEntityWorkbench.Machine, diagram))
      Assert.True(
        recipe.Matches(player.Player, world.World, grid, recipe.Width)
      );
    return BuildingTests.Stack(world, pattern, 1);
  }

  private static ItemStack Pour(
    TestWorld world,
    TestPlayer player,
    ItemStack pattern,
    string casting,
    int count
  ) {
    var pos = new BlockPos(120, 10, 100);
    // Set into the world without its pit: the pit is checked on placement and on a neighbour's change.
    world.Accessor.SetBlock(
      world
        .World.GetBlock(new AssetLocation("iiex:casting-floorflask-floor-n"))
        .Id,
      pos
    );
    var station = (BlockEntitySandStation)world.GetBlockEntity(pos)!;

    player.Hold(BuildingTests.Stack(world, "iiex:greensand", 64));
    for (int i = 0; i < 64 && station.Sand != SandStationLevel.Full; i++)
      station.OnInteract(player.Player);
    Assert.Equal(SandStationLevel.Full, station.Sand);
    // A click with the pattern presses one piece.
    player.Hold(pattern);
    for (int i = 0; i < count; i++)
      Assert.True(station.OnInteract(player.Player));

    var cell = station.GetBehavior<BEBehaviorMoltenCell>()!;
    Assert.Equal(
      cell.MaxUnitCapacity,
      cell.PushMetalRaw(
        cell.MaxUnitCapacity,
        "iiex:ingot-castiron",
        1500f,
        world.World
      )
    );
    world.FireBlockEntityTicks(1f);
    world.AdvanceHours(200);
    world.FireBlockEntityTicks(1f);

    for (int slot = 0; slot < TestPlayer.HotbarSlots; slot++)
      player.Hotbar[slot].Itemstack = null;
    world.Drops.Clear();
    Assert.True(station.OnInteract(player.Player));

    ItemStack[] lifted =
    [
      .. Enumerable
        .Range(0, TestPlayer.HotbarSlots)
        .Select(player.StackInSlot)
        .Concat(world.Drops)
        .OfType<ItemStack>(),
    ];
    Assert.All(
      lifted,
      stack => Assert.Equal(casting, stack.Collectible.Code.ToString())
    );
    Assert.Equal(count, lifted.Sum(stack => stack.StackSize));
    player.Hold(null);
    return lifted[0];
  }

  private static ItemStack Machine(
    TestWorld world,
    TestPlayer player,
    string machine,
    ItemStack cast
  ) {
    var (code, tool, control, be) = machine switch {
      "lathe" => (
        "iiex:forming-lathe-n",
        "iiex:machinecutter-iron",
        BlockLathe.ChuckControl,
        (BlockEntityMachineTool)new DrivenLathe()
      ),
      "shaper" => (
        "iiex:forming-shaper-n",
        "iiex:machinecutter-iron",
        BlockShaper.WindowControl,
        new DrivenShaper()
      ),
      _ => (
        "iiex:forming-drillingpress-n",
        "iiex:machinedrill-iron",
        BlockDrillingPress.BedControl,
        new DrivenPress()
      ),
    };
    var pos = new BlockPos(130, 10, 100);
    Block block = world.World.GetBlock(new AssetLocation(code));
    block.OnBlockPlaced(world.World, pos);
    world.Place(pos, block, be);
    world.Initialize(be);
    RccFake.Complete(be);
    be.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack =
      BuildingTests.Stack(world, tool, 1);
    var at = new BlockSelection {
      Position = pos,
      SelectionBoxId = control,
      HitPosition = Aim(world, pos, control),
    };

    string blank = cast.Collectible.Code.ToString();
    player.Hold(cast);
    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        at,
        pos
      )
    );
    ItemSlot work = be.Inventory[BlockEntityMachineTool.WorkSlot];
    Assert.Equal(blank, work.Itemstack?.Collectible.Code.ToString());

    for (
      int i = 0;
      i < 4000 && work.Itemstack!.Collectible.Code.ToString() == blank;
      i++
    ) {
      be.Hold(player.Player.PlayerUID);
      if (be is DrivenShaper shaper)
        shaper.AngleRad += 5 * 0.25;
      world.FireBlockEntityTicks(0.25f);
    }
    return work.Itemstack!.Clone();
  }

  // The middle of the control's box, from the principal; a moving control takes a click only inside it. A control
  // with no box of its own takes the origin.
  private static Vec3d Aim(TestWorld world, BlockPos pos, string control) {
    for (int x = -3; x <= 3; x++)
      for (int y = 0; y <= 3; y++)
        for (int z = -3; z <= 3; z++) {
          BlockPos cell = pos.AddCopy(x, y, z);
          Block at = world.Accessor.GetBlock(cell);
          foreach (Cuboidf box in at.GetSelectionBoxes(world.Accessor, cell) ?? [])
            if (box is CuboidfWithId named && named.Id == control)
              return new Vec3d(x + box.MidX, y + box.MidY, z + box.MidZ);
        }
    return new Vec3d();
  }
}
