using System;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's clicks while a piece is in it.</summary>
public partial class ShearStationTests {
  // A built, bladed shear holding a piece between two strokes, handed to `act`.
  private static void WithWaitingPiece(
    Action<TestWorld, BlockEntityShear, BlockShear, BlockPos> act
  ) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      WholeItemRegistry(2)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    StockForm probe = Probe(1f, 1f);
    Tests.Stock.Register(probe);
    try {
      Assert.True(shear.TryCrop(Piece(world, probe, 1f, HotC)).Accepted);
      for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
        Roll(shear, 0.25f);
      Assert.True(shear.IsWaiting);
      act(world, shear, (BlockShear)world.GetBlock(pos), pos);
    } finally {
      Tests.Stock.Unregister(probe.Name);
    }
  }

  private static ItemStack Held(TestWorld world, string code) =>
    new(world.RegisterItem(code));

  private static string[] Told(TestPlayer player) =>
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!),
    ];

  private static bool Has(TestPlayer player, string code) =>
    Enumerable
      .Range(0, TestPlayer.HotbarSlots)
      .Any(i => player.StackInSlot(i)?.Collectible.Code.ToString() == code);

  // Fails when a wrench away from the blade leaves a waiting piece in the shear, on a filler or the principal.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_wrench_click_frees_a_waiting_piece(bool direct) =>
    WithWaitingPiece(
      (world, shear, block, pos) => {
        TestPlayer player = world.Player();
        player.Hold(Held(world, "game:wrench-iron"));
        var sel = new BlockSelection { Position = pos };

        bool taken = direct
          ? block.OnBlockInteractStart(world.World, player.Player, sel)
          : ((IFillerInteractionTarget)block).OnFillerInteractStart(
            world.World,
            player.Player,
            sel,
            pos.AddCopy(1, 0, 0)
          );

        Assert.True(taken);
        Assert.False(shear.IsWaiting);
        Assert.False(shear.IsStroking);
      }
    );

  // Fails when a wrench click during a stroke leaves the piece in the shear.
  [Fact]
  public void A_wrench_click_frees_a_stroking_piece() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    Assert.True(shear.TryCrop(Stock(world)).Accepted);
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer player = world.Player();
    player.Hold(Held(world, "game:wrench-iron"));

    Assert.True(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos },
        block.NestCell(pos)
      )
    );

    Assert.False(shear.IsStroking);
    Assert.True(Has(player, StockCode));
  }

  // Fails when a waiting piece lets the blades out, or a machine cutter starts the next stroke.
  [Theory]
  [InlineData(null, "iiex-bench-busy")]
  [InlineData("iiex:lathecutter-tier1", BlockShear.NeedsBladesError)]
  public void Under_a_waiting_piece_tooling_is_refused(
    string? tool,
    string error
  ) =>
    WithWaitingPiece(
      (world, shear, block, pos) => {
        TestPlayer player = world.Player();
        if (tool == null)
          player.Player.Entity.Controls.ShiftKey = true;
        else {
          Item item = world.RegisterItem(tool);
          item.Attributes = new JsonObject(
            Newtonsoft.Json.Linq.JToken.Parse(
              """{ "machinetool": { "schema": 2, "tier": 1, "kind": "lathecutter" } }"""
            )
          );
          player.Hold(new ItemStack(item));
        }

        Assert.True(
          ((IFillerInteractionTarget)block).OnFillerInteractStart(
            world.World,
            player.Player,
            new BlockSelection { Position = pos },
            block.NestCell(pos)
          )
        );

        Assert.Equal([error], Told(player));
        Assert.True(shear.HasBlades);
        Assert.False(shear.IsStroking);
      }
    );

  // Fails when a click under the blade starts no stroke, or takes what is in the hand for it.
  [Fact]
  public void Stock_in_hand_begins_the_next_stroke_and_stays_in_the_hand() =>
    WithWaitingPiece(
      (world, shear, block, pos) => {
        TestPlayer player = world.Player();
        player.Hold(Stock(world));

        Assert.True(
          ((IFillerInteractionTarget)block).OnFillerInteractStart(
            world.World,
            player.Player,
            new BlockSelection { Position = pos },
            block.NestCell(pos)
          )
        );

        Assert.True(shear.IsStroking);
        Assert.Equal(1, player.ActiveSlot.StackSize);
      }
    );

  // Fails when an item the shear has no use for is taken away from the blade, on a filler or the principal.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Off_the_blade_an_item_of_no_use_is_left_to_act(bool direct) =>
    WithWaitingPiece(
      (world, shear, block, pos) => {
        TestPlayer player = world.Player();
        player.Hold(Held(world, "game:stick"));
        var sel = new BlockSelection { Position = pos };

        bool taken = direct
          ? block.OnBlockInteractStart(world.World, player.Player, sel)
          : ((IFillerInteractionTarget)block).OnFillerInteractStart(
            world.World,
            player.Player,
            sel,
            pos.AddCopy(1, 0, 0)
          );

        Assert.False(taken);
        Assert.True(shear.IsWaiting);
      }
    );

  // Fails when sneaking with a block on a filler under the blade begins the next stroke instead of placing.
  [Fact]
  public void Sneaking_with_a_block_under_the_blade_leaves_the_shear_alone() =>
    WithWaitingPiece(
      (world, shear, block, pos) => {
        TestPlayer player = world.Player();
        player.Hold(
          new ItemStack(TestBlocks.Configure(new Block(), "game:torch", 7))
        );
        player.Player.Entity.Controls.ShiftKey = true;

        Assert.False(
          ((IFillerInteractionTarget)block).OnFillerInteractStart(
            world.World,
            player.Player,
            new BlockSelection { Position = pos },
            block.NestCell(pos)
          )
        );

        Assert.False(shear.IsStroking);
        Assert.True(shear.IsWaiting);
      }
    );

  // Fails when a built shear with no piece in it takes a held block clicked on its own cell, which the engine
  // then cannot place beside it.
  [Fact]
  public void A_held_block_on_an_idle_built_shear_is_left_to_place() {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(
      WholeItemRegistry(2)
    );
    shear.TryFitBlades(Blades(world, 1), out _);
    var block = (BlockShear)world.GetBlock(pos);
    block.BlockBehaviors = [new BlockBehaviorBlockEntityInteract(block)];
    block.CollectibleBehaviors = block.BlockBehaviors;
    shear.Behaviors.Add(Constructable(shear, Stages - 1));
    TestPlayer player = world.Player();
    player.Hold(
      new ItemStack(
        TestBlocks.Configure(
          new Block(),
          "iiex:mpenergy-disengagingcoupling-s-drawn",
          7
        )
      )
    );

    Assert.False(
      block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos }
      )
    );
  }

  // Fails when a bar clicked on the nest's or the blades' box is not the body's click (mutant:
  // ControlRouter.GoesToBody is ids.Count == 0).
  [Theory]
  [InlineData("nest")]
  [InlineData("blades")]
  public void A_bar_clicked_on_a_named_box_is_cropped_and_freed(string box) {
    (TestWorld world, BlockEntityShear shear, BlockPos pos) = Shear(Registry());
    shear.TryFitBlades(Blades(world, 1), out _);
    Turning(world, pos);
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer player = world.Player();
    bool Click() =>
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos, SelectionBoxId = box },
        block.NestCell(pos)
      );

    player.Hold(Stock(world));
    Assert.True(Click());
    Assert.True(shear.IsStroking);

    player.Hold(Held(world, "game:wrench-iron"));
    Assert.True(Click());
    Assert.False(shear.IsStroking);
    Assert.True(Has(player, StockCode));
  }

  // Fails when an unbuilt shear fits a blade set its construction did not take.
  [Fact]
  public void An_unbuilt_shear_takes_no_blade_set_from_a_click() {
    (TestWorld world, _, BlockPos pos) = Shear(completed: Stages - 2);
    var block = (BlockShear)world.GetBlock(pos);
    TestPlayer player = world.Player();
    player.Hold(Blades(world, 1));

    Assert.False(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = pos },
        block.NestCell(pos)
      )
    );

    Assert.Equal(1, player.ActiveSlot.StackSize);
  }
}
