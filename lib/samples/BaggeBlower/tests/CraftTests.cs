using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The blower's diagrams drafted through the design table's window, its long and pit flask castings moulded,
/// filled and lifted, and its vice jobs worked. Metal goes straight into a flask's pour sink, and the world's hours
/// are advanced to cool it.</summary>
public class CraftTests : LoadedTest {
  private const string Core = "drysandcore-cast-blower-barrel";

  [Theory]
  [InlineData("blower")]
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
  public void Each_diagram_is_drawn_at_the_design_table(string part) {
    TestWorld world = World;
    TestPlayer player = world.Player();
    var pos = new BlockPos(140, 10, 100);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-designtable-n")
    );
    var table = new BlockEntityDesignTable { Pos = pos, Block = block };
    world.Place(pos, block, table);
    world.Initialize(table);
    RccFake.Complete(table);
    TestWindow window = player.Window(table);
    window.Open();
    player.Hold(Stack("game:charcoal"));
    window.Put(BlockEntityDesignTable.MediumSlot);
    player.Hold(Stack("game:paper-parchment"));
    window.Put(BlockEntityDesignTable.ParchmentSlot);

    window.Press(
      BlockEntityDesignTable.PacketIdDraft,
      SerializerUtil.Serialize($"bbm:diagram-{part}")
    );

    Assert.Equal($"bbm:diagram-{part}", table.DrawnCode);
    Assert.Equal(0, table.MediumCount);
    Assert.Equal(0, table.ParchmentCount);
  }

  [Theory]
  [InlineData("soleplate", 2)]
  [InlineData("crosssole", 4)]
  [InlineData("framehalf", 2)]
  [InlineData("throw", 3)]
  [InlineData("guide", 3)]
  [InlineData("rod", 3)]
  public void A_long_flask_casting_is_poured_by_clicks(string part, int count) {
    TestWorld world = World;
    var (player, pos) = LongFlask();
    var flask = (BlockEntitySandCastingLongFlask)world.GetBlockEntity(pos)!;

    for (int i = 0; i < 64 && flask.Sand != SandStationLevel.Full; i++)
      player.Interact(pos, Stack("iiex:greensand", 64));
    ItemStack pattern = Stack($"bbm:pattern-cast-blower-{part}");
    for (int i = 0; i < count; i++)
      player.Interact(pos, pattern);
    Assert.Equal(count, flask.Pressed);
    bool closed = flask.Spec!.Mould == MouldKind.Closed;
    if (closed) {
      Control(player, pos, BlockSandCastingLongFlask.CopeControl);
      Control(
        player,
        pos,
        BlockSandCastingLongFlask.CopeControl,
        Stack("iiex:greensand", 64)
      );
      Wedges(player, pos);
      Assert.True(flask.Wedged);
    }

    Fill(flask);
    Cool();
    if (closed) {
      Wedges(player, pos);
      Control(player, pos, BlockSandCastingLongFlask.CopeControl);
      Assert.True(flask.CopeOpen);
    }

    Lift(player, pos, $"bbm:cast-blower-{part}", count);
  }

  [Fact]
  public void The_barrel_is_poured_in_the_pit_flask_on_its_dried_core() {
    TestWorld world = World;
    TestPlayer player = world.Player();
    var core = new DummySlot(Stack("bbm:greensandcore-cast-blower-barrel"));
    Dry(core);
    world.AdvanceHours(25);
    Dry(core);
    Assert.Equal($"bbm:{Core}", core.Itemstack!.Collectible.Code.ToString());

    var pos = new BlockPos(150, 10, 100);
    // Set into the world without its pit: the pit is checked on placement and on a neighbour's change.
    world.Accessor.SetBlock(
      world
        .World.GetBlock(new AssetLocation("iiex:casting-floorflask-pit-n"))
        .Id,
      pos
    );
    var flask = (BlockEntitySandStation)world.GetBlockEntity(pos)!;
    player.Hold(Stack("iiex:greensand", 64));
    for (int i = 0; i < 64 && flask.Sand != SandStationLevel.Full; i++)
      flask.OnInteract(player.Player);
    player.Hold(Stack("bbm:pattern-cast-blower-barrel"));
    Assert.True(flask.OnInteract(player.Player));
    player.Hold(core.Itemstack);
    Assert.True(flask.OnInteract(player.Player));
    Assert.True(player.ActiveSlot.Empty);

    Fill(flask);
    Cool();
    Empty(player);
    Assert.True(flask.OnInteract(player.Player));

    Lifted(player, "bbm:cast-blower-barrel", 1);
  }

  [Theory]
  [InlineData("cast-blower-barrel", "blower-barrel")]
  [InlineData("cast-blower-crankwheel", "blower-crankwheel-bored")]
  public void A_casting_is_worked_in_the_vice_by_clicks(
    string blank,
    string piece
  ) {
    TestWorld world = World;
    TestPlayer player = world.Player();
    var pos = new BlockPos(160, 10, 100);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);

    Vise(player, bench, Stack($"bbm:{blank}"));
    Assert.True(player.ActiveSlot.Empty);

    // Each hold works one step of the route and ends with it.
    if (piece == "blower-barrel") {
      player.HoldOffHand(Stack("game:hammer-iron"));
      player.Interact(pos, Stack("game:chisel-iron"), seconds: 30f);
      player.HoldOffHand(null);
      player.Interact(pos, Stack("iiex:file-iron"), seconds: 30f);
      player.Interact(pos, Stack("iiex:calipers-iron"), seconds: 30f);
    } else {
      player.Interact(pos, Stack("iiex:handdrill-iron"), seconds: 30f);
      player.Interact(pos, Stack("iiex:file-iron"), seconds: 30f);
    }
    Empty(player);
    Vise(player, bench, null);

    Assert.Equal(
      [$"bbm:{piece}", "iiex:metalbit-castiron"],
      Carried(player).Select(stack => stack.Collectible.Code.ToString()).Order()
    );
  }

  private ItemStack Stack(string code, int count = 1) =>
    BuildingTests.Stack(World, code, count);

  // A blank that lies on the bench top, and the piece lying there, takes its clicks on the top, not on the vice.
  private void Vise(
    TestPlayer player,
    BlockEntityWorkbench bench,
    ItemStack? held
  ) {
    if (held == null)
      player.ActiveSlot.Itemstack = null;
    else
      player.Hold(held);
    if (bench.TopLaid || bench.LaysOnTop(player.ActiveSlot.Itemstack)) {
      player.Interact(bench.Pos);
      return;
    }
    var filler = (IFillerInteractionTarget)bench.Block;
    var at = new BlockSelection {
      Position = bench.Pos.Copy(),
      SelectionBoxId = BlockWorkbench.ViceControl,
    };
    BlockPos cell = bench.Pos.AddCopy(0, 0, 1);
    Assert.True(
      filler.OnFillerInteractStart(World.World, player.Player, at, cell)
    );
    filler.OnFillerInteractStop(0f, World.World, player.Player, at, cell);
  }

  private (TestPlayer Player, BlockPos Pos) LongFlask() {
    TestWorld world = World;
    var pos = new BlockPos(170, 10, 100);
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(pos.X + 0.5, pos.Y + 0.5, pos.Z + 4.5);
    ItemStack placed = Stack("iiex:casting-longflask-fire-n");
    string failure = "";
    Assert.True(
      placed.Block.TryPlaceBlock(
        world.World,
        player.Player,
        placed,
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );

    ExConstructionStage[] stages = placed
      .Block.BlockEntityBehaviors.Single(b =>
        b.properties?["stages"].Exists == true
      )
      .properties["stages"]
      .AsObject<ExConstructionStage[]>();
    var built = world
      .GetBlockEntity(pos)!
      .GetBehavior<ExRightClickConstructable>()!;
    // Stage 0 is the flask as placed.
    for (int i = 1; i < stages.Length; i++) {
      Empty(player);
      ExConstructionIngredient[] bill = stages[i].RequireStacks!;
      for (int slot = 0; slot < bill.Length; slot++)
        player.Hotbar[slot].Itemstack = Stack(
          bill[slot].Code.ToString(),
          bill[slot].Quantity
        );
      player.Interact(pos);
      Assert.Equal(i, built.CurrentCompletedStage);
    }
    Empty(player);
    return (player, pos);
  }

  private void Control(
    TestPlayer player,
    BlockPos principal,
    string control,
    ItemStack? held = null
  ) {
    player.ActiveSlot.Itemstack = null;
    Assert.True(player.UseControl(CellOf(principal, control), control, held));
  }

  private void Wedges(TestPlayer player, BlockPos pos) {
    Control(
      player,
      pos,
      BlockSandCastingLongFlask.Cramp1Control,
      Stack("game:hammer-iron")
    );
    Control(
      player,
      pos,
      BlockSandCastingLongFlask.Cramp2Control,
      Stack("game:hammer-iron")
    );
  }

  private BlockPos CellOf(BlockPos principal, string control) {
    for (int x = -6; x <= 6; x++)
      for (int y = -2; y <= 3; y++)
        for (int z = -6; z <= 6; z++) {
          BlockPos cell = principal.AddCopy(x, y, z);
          if (
            World
              .Accessor.GetBlock(cell)
              .GetSelectionBoxes(World.Accessor, cell)
              ?.Any(box => box is CuboidfWithId named && named.Id == control)
            == true
          )
            return cell;
        }
    throw new Xunit.Sdk.XunitException($"No box carries {control}.");
  }

  // A pour is taken only when aimed into a cup or onto an open mould's piece, whose boxes no public member gives.
  private void Fill(BlockEntitySandStation flask) {
    var cell = flask.GetBehavior<BEBehaviorMoltenCell>()!;
    ItemStack metal = Stack("iiex:ingot-castiron");
    int left = cell.MaxUnitCapacity;
    foreach (float y in new[] { -0.125f, 0.125f, 0.375f, 0.625f })
      foreach (float x in new[] { 0.5f, 0.75f, 0.25f })
        for (float z = -5f; z <= 1f && left > 0; z += 0.125f) {
          flask.BeginFill(new Vec3d(x, y, z));
          flask.ReceiveLiquidMetal(metal, ref left, 1500f);
          flask.OnPourOver();
        }
    Assert.Equal(0, left);
  }

  private void Cool() {
    World.FireBlockEntityTicks(1f);
    World.AdvanceHours(200);
    World.FireBlockEntityTicks(1f);
  }

  private void Dry(ItemSlot slot) {
    CollectibleObject core = slot.Itemstack!.Collectible;
    // The loaded world leaves the stack a transition gives unresolved; the game resolves it at load.
    foreach (
      TransitionableProperties props in core.GetTransitionableProperties(
        World.World,
        slot.Itemstack,
        null
      ) ?? []
    )
      props.TransitionedStack.Resolve(World.World, "core");
    core.UpdateAndGetTransitionStates(World.World, slot);
  }

  private void Lift(TestPlayer player, BlockPos pos, string casting, int count) {
    Empty(player);
    player.Interact(pos);
    Lifted(player, casting, count);
  }

  private void Empty(TestPlayer player) {
    for (int slot = 0; slot < TestPlayer.HotbarSlots; slot++)
      player.Hotbar[slot].Itemstack = null;
    player.ActiveSlot.Itemstack = null;
    player.HoldOffHand(null);
    World.Drops.Clear();
  }

  private ItemStack[] Carried(TestPlayer player) =>
    [
      .. Enumerable
        .Range(0, TestPlayer.HotbarSlots)
        .Select(player.StackInSlot)
        .Append(player.ActiveSlot.Itemstack)
        .Concat(World.Drops)
        .OfType<ItemStack>()
        .Distinct(),
    ];

  private void Lifted(TestPlayer player, string casting, int count) {
    // The feeds come away as bits beside the castings.
    ItemStack[] lifted =
    [
      .. Carried(player)
        .Where(stack =>
          stack.Collectible.Code.ToString() != "iiex:metalbit-castiron"
        ),
    ];
    Assert.Equal(
      [casting],
      lifted.Select(stack => stack.Collectible.Code.ToString()).Distinct()
    );
    Assert.Equal(count, lifted.Sum(stack => stack.StackSize));
  }
}
