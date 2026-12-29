using System;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What stands in a canal tap's cell, a ladle, a mold or spilled metal, has a selection box of its own, and a solid one a collision box, as the loaded game draws it.</summary>
[Collection(ItemViewsCollection.Name)]
public class MoltenTapBoxTests(MoltenTapBoxTests.BoxWorld shared)
  : IClassFixture<MoltenTapBoxTests.BoxWorld> {
  /// <summary>One loaded game, shared by every case.</summary>
  public sealed class BoxWorld : IDisposable {
    public TestWorld World { get; } = Load();

    private static TestWorld Load() {
      var world = new TestWorld();
      try {
        world.LoadAsGame([RepoPaths.Mod("iiex")]);
      } finally {
        ItemViewsCollection.Reseed();
      }
      return world;
    }

    public void Dispose() => World.Dispose();
  }

  private const string Iron = "game:ingot-iron";
  private static int _row;

  private IBlockAccessor Blocks => shared.World.World.BlockAccessor;

  private BlockPos NextPos() =>
    new(8 + 16 * System.Threading.Interlocked.Increment(ref _row), 8, 8);

  private void Stand(string code, BlockPos pos, BlockEntity be) {
    Block block = shared.World.World.GetBlock(new AssetLocation(code));
    be.Pos = pos;
    be.Block = block;
    shared.World.Place(pos, block, be);
    shared.World.Initialize(be);
  }

  private BlockEntityMoltenCanalTap Tap(string side = "n") {
    var be = new BlockEntityMoltenCanalTap();
    Stand($"iiex:molten-canal-tap-red-{side}", NextPos(), be);
    return be;
  }

  private Block LargeMold() =>
    shared.World.World.Blocks.First(b => MoldFits.IsOversize(b));

  private Cuboidf[] Selection(BlockEntity be) =>
    be.Block.GetSelectionBoxes(Blocks, be.Pos);

  private Cuboidf[] Collision(BlockEntity be) =>
    be.Block.GetCollisionBoxes(Blocks, be.Pos);

  private static Cuboidf? Named(Cuboidf[] boxes, string id) =>
    boxes.OfType<CuboidfWithId>().FirstOrDefault(b => b.Id == id);

  private void Park(BlockEntityMoltenCanalTap tap, string side) {
    Block ladle = shared.World.World.GetBlock(
      new AssetLocation($"iiex:molten-shankladle-riveted-dried-{side}")
    );
    tap.AddLadle(new ItemStack(ladle), side);
  }

  private void Spill(
    BlockEntityMoltenCanalTap tap,
    int units,
    float temperature
  ) {
    tap.Spill.PushMetalRaw(units, Iron, temperature, shared.World.World);
    tap.Spill.UpdateThermal(shared.World.World);
  }

  // Fails when the tap adds no box for a parked ladle (mutant: the IsLadle branch of BlockEntityMoltenCanalTap.HeldBoxes
  // removed), which leaves the ladle with the spout's box alone.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_ladle_parked_in_the_tap_is_selected_and_collided_where_its_bowl_is_drawn(
    string side
  ) {
    BlockEntityMoltenCanalTap tap = Tap();
    Park(tap, side);

    Cuboidf? selected = Named(Selection(tap), "ladle");
    Cuboidf expected = BlockShankLadle.BowlBoxes(side)[0];

    Assert.NotNull(selected);
    Assert.Equal(expected.X1, selected.X1, 4);
    Assert.Equal(expected.Z1, selected.Z1, 4);
    Assert.Equal(expected.X2, selected.X2, 4);
    Assert.Equal(expected.Z2, selected.Z2, 4);
    Assert.Equal(expected.Y2, selected.Y2, 4);
    Assert.Contains(
      Collision(tap),
      b =>
        Math.Abs(b.X1 - expected.X1) < 1e-4
        && Math.Abs(b.Z2 - expected.Z2) < 1e-4
    );
  }

  // Fails when the held boxes replace the spout's box (mutant: HeldBoxes ahead of base.GetSelectionBoxes in the result).
  [Fact]
  public void The_spout_keeps_its_box_and_comes_first() {
    BlockEntityMoltenCanalTap tap = Tap();
    Cuboidf[] bare = Selection(tap);
    Park(tap, "n");

    Cuboidf[] parked = Selection(tap);

    Assert.Equal(bare.Length + 1, parked.Length);
    Assert.Equal(bare[0].Y2, parked[0].Y2, 4);
    Assert.Equal(bare[0].Z2, parked[0].Z2, 4);
  }

  // Fails when a large mold parked in the tap is given no box, or a box of the wrong turn (mutant: rotY passed as 0 in the
  // tap's HeldBoxes).
  [Theory]
  [InlineData("n")]
  [InlineData("w")]
  public void A_mold_parked_in_the_tap_is_selected_by_its_own_boxes_turned_with_the_tap(
    string side
  ) {
    BlockEntityMoltenCanalTap tap = Tap(side);
    Block mold = LargeMold();
    tap.AddMold(new ItemStack(mold));

    Cuboidf? selected = Named(Selection(tap), "mold");
    Cuboidf expected = BlockEntityMoltenCanalTap.MoldBox(
      mold,
      (int)tap.Block.Shape.rotateY,
      0f
    );

    Assert.NotNull(selected);
    Assert.Equal(expected.X1, selected.X1, 4);
    Assert.Equal(expected.Z1, selected.Z1, 4);
    Assert.Equal(expected.X2, selected.X2, 4);
    Assert.Equal(expected.Z2, selected.Z2, 4);
    Assert.Contains(Collision(tap), b => Math.Abs(b.Z2 - expected.Z2) < 1e-4);
  }

  // Fails when the spill's box ignores its level (mutant: level 1 always in BlockEntityMoltenCanalTap.HeldBoxes).
  [Theory]
  [InlineData(10)]
  [InlineData(100)]
  public void Spilled_metal_is_selected_as_wide_as_its_level_is_drawn(int units) {
    BlockEntityMoltenCanalTap tap = Tap();
    Spill(tap, units, 1500f);
    int level = PuddleShapes.LevelOf((float)units / tap.Spill.MaxUnitCapacity);
    Cuboidf expected = PuddleShapes.Bounds(
      PuddleShapes.Get(shared.World.World.Api, 0)!.Levels[level - 1]
    );

    Cuboidf? selected = Named(Selection(tap), "spill");

    Assert.NotNull(selected);
    Assert.Equal(expected.X1, selected.X1, 4);
    Assert.Equal(expected.X2, selected.X2, 4);
    Assert.Equal(expected.Z1, selected.Z1, 4);
    Assert.Equal(expected.Z2, selected.Z2, 4);
    Assert.Equal(expected.Y2, selected.Y2, 4);
  }

  // Fails when the highest level is no wider than the lowest, which a box that ignores the level would pass.
  [Fact]
  public void A_bigger_spill_is_selected_wider() {
    BlockEntityMoltenCanalTap low = Tap();
    Spill(low, 10, 1500f);
    BlockEntityMoltenCanalTap high = Tap();
    Spill(high, 100, 1500f);

    Cuboidf lowBox = Named(Selection(low), "spill")!;
    Cuboidf highBox = Named(Selection(high), "spill")!;

    Assert.True(highBox.XSize * highBox.ZSize > lowBox.XSize * lowBox.ZSize);
  }

  // Fails when liquid metal collides (mutant: the `!collision || Spill.Solidified` guard dropped) or a set spill does not.
  [Fact]
  public void A_set_spill_is_collided_and_a_liquid_one_is_not() {
    BlockEntityMoltenCanalTap liquid = Tap();
    Spill(liquid, 50, 1500f);
    BlockEntityMoltenCanalTap set = Tap();
    Spill(set, 50, 100f);

    Assert.False(liquid.Spill.Solidified);
    Assert.True(set.Spill.Solidified);
    Assert.Equal(Collision(liquid).Length, Selection(liquid).Length - 1);
    Assert.Equal(Collision(set).Length, Selection(set).Length);
  }

  // Fails when a click aimed at the parked ladle's box is refused or does otherwise than the click aimed at the spout
  // (mutant: BlockMoltenCanalTap.OnBlockInteractStart returns false for a SelectionBoxIndex above 0).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_sneak_click_aimed_at_the_ladle_box_takes_the_ladle_off_as_one_at_the_spout_does(
    bool atLadle
  ) {
    BlockEntityMoltenCanalTap tap = Tap();
    var ground = new Block();
    ground.SideSolid = new SmallBoolArray(0x3F);
    shared.World.Place(tap.Pos.DownCopy(), ground);
    Park(tap, "n");
    int index = Array.FindIndex(
      Selection(tap),
      b => b is CuboidfWithId { Id: "ladle" }
    );
    Assert.True(index > 0);
    TestPlayer player = shared.World.Player();
    player.Entity.Controls.ShiftKey = true;

    bool handled = tap.Block.OnBlockInteractStart(
      shared.World.World,
      player.Player,
      new BlockSelection {
        Position = tap.Pos.Copy(),
        SelectionBoxIndex = atLadle ? index : 0,
      }
    );

    Assert.True(handled);
    Assert.False(tap.IsLadle);
    Assert.False(tap.HasContent);
  }

  // Fails when an empty tap is given a held box (mutant: the spill guard `CellAmount > 0` dropped).
  [Fact]
  public void An_empty_tap_has_only_its_spout_box() {
    BlockEntityMoltenCanalTap tap = Tap();

    Assert.Single(Selection(tap));
    Assert.Empty(Selection(tap).OfType<CuboidfWithId>());
  }
}
