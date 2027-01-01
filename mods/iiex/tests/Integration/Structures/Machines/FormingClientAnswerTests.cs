using System;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A forming machine's click handlers on the client answer true and leave the player, the
/// held slot and the machine to the server.</summary>
public class FormingClientAnswerTests {
  /// <summary>The built machine a handler reads before its side check, its tooling fitted, and the tooling held
  /// against it; null for a handler that reads none.</summary>
  private static (object Machine, ItemStack Held)? Tooled(string handler) {
    switch (handler) {
      case "FitBlades" or "TakeBlades" or "TakePiece" or "Lay" or "Pull":
        (TestWorld world, BlockEntityShear shear, _) =
          ShearStationTests.Shear();
        Assert.True(
          shear.TryFitBlades(ShearStationTests.Blades(world, 1), out _)
        );
        return (shear, ShearStationTests.Blades(world, 2));
      case "FitRollSet":
        (TestWorld rolls, BlockEntityRollingMill mill) = GradeCarryTests.Mill();
        return (mill, GradeCarryTests.GroovedSet(rolls));
      case "FitDie" or "TakeDie":
        (TestWorld dies, BlockEntityFastenerBench bench, _) =
          FastenerBenchTests.Bench();
        Assert.True(
          bench.TryFitDie(FastenerBenchTests.ShippedNailDie(dies), out _)
        );
        return (bench, FastenerBenchTests.ShippedNailDie(dies));
      default:
        return null;
    }
  }

  // Fails, with the machine passed as null or with its tooling fitted, when a handler's side check is dropped.
  [Theory]
  [InlineData(typeof(BlockShear), "TakePiece")]
  [InlineData(typeof(BlockShear), "FitBlades")]
  [InlineData(typeof(BlockShear), "TakeBlades")]
  [InlineData(typeof(BlockShear), "Lay")]
  [InlineData(typeof(BlockShear), "Pull")]
  [InlineData(typeof(BlockFastenerBench), "FreeStuckBlank")]
  [InlineData(typeof(BlockFastenerBench), "FitDie")]
  [InlineData(typeof(BlockFastenerBench), "TakeDie")]
  [InlineData(typeof(BlockFastenerBench), "TakeBin")]
  [InlineData(typeof(BlockRollingMill), "RaiseToTop")]
  [InlineData(typeof(BlockRollingMill), "FitRollSet")]
  [InlineData(typeof(BlockRollingMill), "Feed")]
  public void A_client_click_is_answered_and_left_to_the_server(
    Type block,
    string handler
  ) {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    (object Machine, ItemStack Held)? tooled = Tooled(handler);
    ItemStack held =
      tooled?.Held
      ?? new ItemStack(
        world.World.GetItem(new AssetLocation("game:ingot-iron"))
      );
    var slot = new DummySlot(held);
    var player = Substitute.For<IPlayer>();
    MethodInfo method = block.GetMethod(
      handler,
      BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance
    )!;
    object?[] args = method
      .GetParameters()
      .Select(p =>
        p.ParameterType == typeof(IWorldAccessor) ? world.ClientApi.World
        : p.ParameterType == typeof(IPlayer) ? player
        : p.ParameterType == typeof(ItemSlot) ? slot
        : p.ParameterType == typeof(ItemStack) ? held
        : p.ParameterType == typeof(BlockSelection)
          ? new BlockSelection { Position = new BlockPos(0, 1, 0) }
        : p.ParameterType == typeof(BlockPos) ? new BlockPos(0, 1, 0)
        : p.ParameterType.IsInstanceOfType(tooled?.Machine) ? tooled?.Machine
        : null
      )
      .ToArray();

    object? answer = method.Invoke(
      method.IsStatic ? null : Activator.CreateInstance(block),
      args
    );

    Assert.Equal(true, answer);
    Assert.DoesNotContain(
      player.ReceivedCalls(),
      c => c.GetMethodInfo().Name != "get_Entity"
    );
    Assert.Same(held, slot.Itemstack);
    Assert.Equal(1, held.StackSize);
  }
}
