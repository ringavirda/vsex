using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A block of another mod whose selection boxes read its container's inventory: indexing it neither
/// runs its code before its entity has initialised nor lets an exception of it out.</summary>
[Collection(ExHarmonyCollection.Name)]
public class ForeignBoxesTests {
  private sealed class Shelf : BlockEntityContainer {
    private readonly InventoryGeneric _inventory = new(1, null, null);
    public int Asked;
    public bool Broken;

    public override InventoryBase Inventory => _inventory;
    public override string InventoryClassName => "shelf";

    public Cuboidf[] Boxes() {
      Asked++;
      if (Broken)
        throw new InvalidOperationException("broken shelf");
      return _inventory.Api.Side == EnumAppSide.Server
        ? [new Cuboidf(0f, 0f, 0f, 1f, 1.5f, 1f)]
        : [];
    }
  }

  private sealed class ShelfBlock : Block {
    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => ((Shelf)blockAccessor.GetBlockEntity(pos)).Boxes();
  }

  private sealed class Scene : IDisposable {
    private readonly HarmonyFixture _fixture = new(
      "exlibtest.foreignboxes",
      typeof(FreeCellReach).Assembly
    );
    private readonly Queue<Action> _tasks = new();
    public readonly TestWorld World = new();
    public readonly ShelfBlock Block;
    public readonly BlockPos At;
    public BlockPos Above => At.UpCopy();
    public int Tasks => _tasks.Count;

    public Scene(int x) {
      At = new BlockPos(x, 5, 0);
      Block = TestBlocks.Configure(new ShelfBlock(), "othermod:shelf", 95);
      World.Register(Block);
      World
        .Api.Event.When(e =>
          e.EnqueueMainThreadTask(Arg.Any<Action>(), Arg.Any<string>())
        )
        .Do(c => _tasks.Enqueue(c.Arg<Action>()));
      ExDefinitions.Logger = World.Log;
    }

    public Shelf Stand(BlockPos? at = null) {
      var shelf = new Shelf();
      World.Place(at ?? At, Block, shelf);
      return shelf;
    }

    public void RunTasks() {
      while (_tasks.TryDequeue(out Action? task))
        task();
    }

    public void Dispose() {
      FreeCellReach.ResetForWorld();
      ExDefinitions.Logger = null;
      World.Dispose();
      _fixture.Dispose();
    }
  }

  // Fails when the boxes are asked inside the base Initialize, before the container's own part has run
  // (mutant: every block is indexed at once).
  [Fact]
  public void A_loading_container_is_asked_once_its_inventory_is_ready() {
    using var scene = new Scene(32000);
    Shelf shelf = scene.Stand();

    scene.World.Initialize(shelf);

    Assert.NotNull(shelf.Inventory.Api);
    Assert.Equal(0, shelf.Asked);
    scene.RunTasks();
    Assert.Equal([scene.At], FreeCellReach.OwnersOf(scene.Above));
  }

  // Fails when placing asks at once, or each hook of one placement asks again (mutant: no waiting set).
  [Fact]
  public void A_placed_container_is_asked_once() {
    using var scene = new Scene(32100);
    Shelf shelf = scene.Stand();

    scene.World.Initialize(shelf);
    scene.Block.OnBlockPlaced(scene.World.World, scene.At);

    Assert.Equal(0, shelf.Asked);
    Assert.Equal(1, scene.Tasks);
    scene.RunTasks();
    Assert.Equal(1, shelf.Asked);
    Assert.Equal([scene.At], FreeCellReach.OwnersOf(scene.Above));
  }

  // Fails when an exchange asks inside the exchanging call, or through the accessor that exchanged
  // (mutant: Exchanged.Postfix indexes at once).
  [Fact]
  public void An_exchanged_container_is_asked_after_the_exchange() {
    using var scene = new Scene(32200);
    System.Reflection.Assembly.Load("VintagestoryLib");
    Type type = FreeCellReachPatch
      .Exchanged.Accessors()
      .Select(m => m.DeclaringType!)
      .First(t => t.Name == "BlockAccessorRelaxed");
    var accessor = (IBlockAccessor)RuntimeHelpers.GetUninitializedObject(type);
    AccessTools
      .Field(type, "worldAccessor")
      .SetValue(accessor, scene.World.World);
    Shelf shelf = scene.Stand();
    scene.World.Initialize(shelf);
    scene.RunTasks();
    FreeCellReach.Forget(scene.At);
    int asked = shelf.Asked;

    FreeCellReachPatch.Exchanged.Postfix(
      accessor,
      [scene.Block.BlockId, scene.At]
    );

    Assert.Equal(asked, shelf.Asked);
    scene.RunTasks();
    Assert.Equal([scene.At], FreeCellReach.OwnersOf(scene.Above));
  }

  // Fails when a waiting block that is gone is asked, or stops the ones after it.
  [Fact]
  public void A_container_gone_before_its_turn_is_dropped() {
    using var scene = new Scene(32300);
    Shelf shelf = scene.Stand();
    Shelf other = scene.Stand(scene.At.EastCopy());
    scene.World.Initialize(shelf);
    scene.World.Initialize(other);
    scene.World.Accessor.SetBlock(0, scene.At);

    scene.RunTasks();

    Assert.Equal(0, shelf.Asked);
    Assert.Empty(FreeCellReach.OwnersOf(scene.Above));
    Assert.Equal(
      [scene.At.EastCopy()],
      FreeCellReach.OwnersOf(scene.Above.EastCopy())
    );
  }

  // Fails when an exception of the box code comes out, is logged for each block, or keeps the block from being
  // indexed later (mutants: no catch; the entry kept under the block's id).
  [Fact]
  public void Boxes_that_throw_are_logged_once_a_code_and_tried_again() {
    using var scene = new Scene(32400);
    Shelf shelf = scene.Stand();
    Shelf other = scene.Stand(scene.At.EastCopy());
    shelf.Broken = other.Broken = true;
    scene.World.Log.Expect(EnumLogType.Warning, "othermod:shelf");
    scene.World.Initialize(shelf);
    scene.World.Initialize(other);

    scene.RunTasks();

    Assert.Empty(FreeCellReach.OwnersOf(scene.Above));
    Assert.Single(
      scene.World.Log.Warnings,
      w => w.Contains("othermod:shelf") && w.Contains("broken shelf")
    );
    shelf.Broken = false;
    scene.Block.OnBlockPlaced(scene.World.World, scene.At);
    scene.RunTasks();
    Assert.Equal([scene.At], FreeCellReach.OwnersOf(scene.Above));
  }

  private static BlockSelection? Look(
    TestWorld world,
    System.Func<BlockPos, Cuboidf[]> boxes,
    BlockPos cell
  ) {
    world.Air.SideSolid = new SmallBoolArray(0);
    var supplier = Substitute.For<IWorldIntersectionSupplier>();
    supplier.blockAccessor.Returns(world.Accessor);
    supplier
      .GetBlock(Arg.Any<BlockPos>())
      .Returns(c => world.Accessor.GetBlock(c.Arg<BlockPos>()));
    supplier
      .GetBlockIntersectionBoxes(Arg.Any<BlockPos>())
      .Returns(c => boxes(c.Arg<BlockPos>()));
    var from = new Vec3d(cell.X + 3.5, cell.Y + 0.25, cell.Z + 0.5);
    return new AABBIntersectionTest(supplier).GetSelectedBlock(
      from,
      from.AddCopy(-6, 0, 0)
    );
  }

  // Fails when the part of a loaded container's box over the next cell is not hit there.
  [Fact]
  public void A_loaded_container_is_selected_over_its_cells_edge() {
    using var scene = new Scene(32500);
    scene.World.Initialize(scene.Stand());
    scene.RunTasks();

    BlockSelection? hit = Look(
      scene.World,
      p =>
        scene
          .World.Accessor.GetBlock(p)
          .GetSelectionBoxes(scene.World.Accessor, p),
      scene.Above
    );

    Assert.Equal(scene.At, hit?.Position);
  }

  // Fails when the second read of a cell's boxes lets an exception out of the ray walk
  // (mutant: PassOverOwn without the guard).
  [Fact]
  public void Boxes_that_throw_on_the_second_read_keep_the_games_hit() {
    using var scene = new Scene(32600);
    scene.World.Log.Expect(EnumLogType.Error, "othermod:shelf");
    scene.World.Initialize(scene.Stand());
    scene.RunTasks();
    int reads = 0;

    BlockSelection? hit = Look(
      scene.World,
      p =>
        !p.Equals(scene.At) ? []
        : reads++ == 0 ? [new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f)]
        : throw new InvalidOperationException("second read"),
      scene.At
    );

    Assert.Equal(scene.At, hit?.Position);
    Assert.Equal(2, reads);
  }
}
