using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor's entity: laying, taking back, digging, the collision over the bed, what
/// persists and what a break drops.</summary>
public class BeddingFloorTests {
  private static readonly Vec3d Here = new(64.5, 111, 64.5);

  #region Laying and taking back

  // Fails when a lay without Ctrl lays the whole stack, or one with it lays a single item.
  [Fact]
  public void A_lay_moves_one_item_or_the_whole_stack() {
    var rig = new BeddingFloorRig();
    var one = new DummySlot(new ItemStack(rig.Ore, 20));
    var whole = new DummySlot(new ItemStack(rig.Lime, 20));

    Assert.Equal(LayResult.Laid, rig.Be.TryLay(one));
    Assert.Equal(LayResult.Laid, rig.Be.TryLay(whole, wholeStack: true));

    Assert.Equal(19, one.StackSize);
    Assert.True(whole.Empty);
    Assert.Equal(1, rig.Be.Bed.Ore);
    Assert.Equal(20, rig.Be.Bed.Flux);
  }

  // Fails when ore or lime is laid under the wrong role, so the stamp counts it on the wrong side.
  [Fact]
  public void The_role_follows_the_material() {
    var rig = new BeddingFloorRig();

    rig.Lay(rig.Ore, 5);
    rig.Lay(rig.Lime, 3);

    Assert.Equal(
      [BedRole.Ore, BedRole.Flux],
      rig.Be.Bed.Layers.Select(l => l.Role)
    );
  }

  // Fails when a stack the bed does not take is laid, or the refusal moves anything.
  [Fact]
  public void A_stack_the_bed_does_not_take_is_refused_and_kept() {
    var rig = new BeddingFloorRig();
    var held = new DummySlot(new ItemStack(rig.Shovel, 1));

    Assert.Equal(LayResult.NotBedding, rig.Be.TryLay(held));
    Assert.Equal(LayResult.NotBedding, rig.Be.TryLay(new DummySlot()));

    Assert.Equal(1, held.StackSize);
    Assert.True(rig.Be.Bed.IsEmpty);
  }

  // Fails when a cut bed answers Full, or lays.
  [Fact]
  public void A_cut_bed_refuses_a_lay_as_cut() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 200);
    rig.Be.TryDig(Here);
    var held = new DummySlot(new ItemStack(rig.Ore, 5));

    Assert.Equal(LayResult.Cut, rig.Be.TryLay(held));

    Assert.Equal(5, held.StackSize);
  }

  // Fails when the full answer is lost or a full bed takes more.
  [Fact]
  public void A_full_bed_refuses_a_lay_as_full() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, BeddingBed.Capacity);
    var held = new DummySlot(new ItemStack(rig.Lime, 5));

    Assert.Equal(LayResult.Full, rig.Be.TryLay(held));

    Assert.Equal(5, held.StackSize);
    Assert.Equal(BeddingBed.Capacity, rig.Be.Bed.Total);
  }

  // Fails when the take-back returns the bottom layer, or a different count than the layer holds.
  [Fact]
  public void Take_back_returns_the_top_layer() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 10);
    rig.Lay(rig.Ore, 30);

    ItemStack? taken = rig.Be.TryTakeBack();

    Assert.Equal("game:crushed-iron", taken?.Collectible.Code.ToString());
    Assert.Equal(30, taken?.StackSize);
    Assert.Equal(10, rig.Be.Bed.Total);
  }

  // Fails when a layer whose item has left the game is dropped from the bed on take-back, or the call throws.
  [Fact]
  public void Take_back_of_an_unknown_item_leaves_the_bed() {
    var rig = new BeddingFloorRig();
    rig.Be.Bed.Lay("game:gone", BedRole.Ore, 12);

    Assert.Null(rig.Be.TryTakeBack());

    Assert.Equal(12, rig.Be.Bed.Total);
  }

  // Fails when a cut bed or an empty one gives anything back.
  [Fact]
  public void Take_back_is_empty_on_an_empty_or_cut_bed() {
    var rig = new BeddingFloorRig();
    Assert.Null(rig.Be.TryTakeBack());

    rig.Lay(rig.Ore, 200);
    rig.Be.TryDig(Here);

    Assert.Null(rig.Be.TryTakeBack());
  }

  #endregion

  #region The dig

  // Fails when a dig stamps from the counts left rather than the bed's whole ratio, or spawns the wrong size.
  [Fact]
  public void A_dig_spawns_sixteen_burden_at_the_beds_ratio() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 60);
    rig.Lay(rig.Ore, 180);

    Assert.True(rig.Be.TryDig(Here));
    Assert.True(rig.Be.TryDig(Here));

    Assert.All(rig.World.Drops, d => Assert.Equal(16, d.StackSize));
    Assert.Equal(2, rig.World.Drops.Count);
    Assert.All(
      rig.World.Drops,
      d => Assert.Equal(0.25f, Burden.Read(d).FluxFrac, 3)
    );
    Assert.Equal(8, rig.Be.Bed.Left);
  }

  // Fails when a dig takes its stamp afresh from the counts still to dig, so the stacks of one bay differ.
  [Fact]
  public void Every_stack_dug_from_one_bay_carries_one_stamp() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 56);
    rig.Lay(rig.Ore, 1069);

    while (rig.Be.TryDig(Here)) { }

    var stacks = rig
      .World.Drops.Where(d => d.Collectible.Code.ToString() == "iiex:burden")
      .ToList();
    Assert.Equal(187, stacks.Sum(d => d.StackSize));
    Assert.Equal(12, stacks.Count);
    BurdenMix stamp = Burden.Read(stacks[0]);
    Assert.Equal(56f / 1125f, stamp.Flux, 3);
    Assert.All(stacks, d => Assert.Equal(stamp, Burden.Read(d)));
  }

  // Fails when the last dig of a bed does not spawn the laid items under the final burden item.
  [Fact]
  public void The_last_dig_spawns_the_returned_laid_items() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 56);
    rig.Lay(rig.Ore, 1069);

    while (rig.Be.TryDig(Here)) { }

    Assert.Equal(
      [("game:crushed-iron", 3)],
      rig.World.Drops.Where(d => d.Collectible.Code.ToString() != "iiex:burden")
        .Select(d => (d.Collectible.Code.ToString(), d.StackSize))
    );
  }

  // Fails when a dig on an empty bed spawns a stack or reports success.
  [Fact]
  public void A_dig_of_an_empty_bed_does_nothing() {
    var rig = new BeddingFloorRig();

    Assert.False(rig.Be.TryDig(Here));

    Assert.Empty(rig.World.Drops);
  }

  // Fails when the stacks are spawned somewhere other than the point given.
  [Fact]
  public void A_dig_spawns_at_the_point_given() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 24);

    rig.Be.TryDig(Here);

    Assert.Equal(Here, Assert.Single(rig.World.Spawns).At);
  }

  #endregion

  #region Collision

  private static Cuboidf? Over(BeddingFloorRig rig, int cx, int cz) =>
    rig.Be.CollisionAt(new Vec3i(cx, 0, cz), 0)?.LastOrDefault();

  // Fails when the collision over a cell stays the floor's after a lay.
  [Fact]
  public void A_laid_bed_raises_the_collision_to_its_height() {
    var rig = new BeddingFloorRig();
    Assert.Null(rig.Be.CollisionAt(new Vec3i(0, 0, 0), 0));

    rig.Lay(rig.Ore, 3);

    Assert.Equal(4 / 16f, Over(rig, 0, 0)!.Y2, 4);
  }

  // Fails when the height is not rounded up to 2 vx, so a full bed reaches past the wall.
  [Fact]
  public void A_full_bed_collides_to_twelve_voxels() {
    var rig = new BeddingFloorRig();

    rig.Lay(rig.Ore, BeddingBed.Capacity);

    Assert.Equal(12 / 16f, Over(rig, 0, 0)!.Y2, 4);
  }

  // Fails when the collision keeps the bed's full length after a dig, so the player stands on dug-out air.
  [Fact]
  public void A_dig_pulls_the_collision_back_to_the_face() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 96);
    rig.Lay(rig.Lime, 96);
    Assert.NotNull(rig.Be.CollisionAt(new Vec3i(0, 0, 1), 0));

    rig.Be.TryDig(Here);

    Assert.Null(rig.Be.CollisionAt(new Vec3i(0, 0, 1), 0));
    Cuboidf face = Over(rig, 0, 0)!;
    double toe = BeddingGeometry.ToeZ(rig.Be.Bed);
    Assert.Equal((toe - 2.0 / 3) / 16, face.Z2, 3);
  }

  // Fails when the answer is not turned to the placed frame.
  [Fact]
  public void The_collision_is_turned_by_the_structure_angle() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);
    Cuboidf[] north = rig.Be.CollisionAt(new Vec3i(-1, 0, -2), 0)!;

    Cuboidf[] east = rig.Be.CollisionAt(new Vec3i(-1, 0, -2), 90)!;

    Assert.Equal(
      ExOrientation
        .RotateBoxes(north, 90)
        .Select(b => (b.X1, b.Z1, b.X2, b.Z2)),
      east.Select(b => (b.X1, b.Z1, b.X2, b.Z2))
    );
    Assert.NotEqual(
      north.Select(b => (b.X1, b.Z1)),
      east.Select(b => (b.X1, b.Z1))
    );
  }

  // Fails when a cell outside the footprint, or above it, answers a box.
  [Fact]
  public void A_cell_outside_the_footprint_keeps_its_row() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 40);

    Assert.Null(rig.Be.CollisionAt(new Vec3i(2, 0, 0), 0));
    Assert.Null(rig.Be.CollisionAt(new Vec3i(0, 1, 0), 0));
  }

  #endregion

  #region Persistence

  // Fails when the bed field loses [Persist], or the collision is not rebuilt from the loaded tree.
  [Fact]
  public void The_bed_and_its_cut_survive_a_save() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 60);
    rig.Lay(rig.Ore, 180);
    rig.Be.TryDig(Here);
    var tree = new TreeAttribute();
    rig.Be.ToTreeAttributes(tree);

    var loaded = new BlockEntityBeddingFloor {
      Pos = BeddingFloorRig.At.Copy(),
      Block = rig.Block,
    };
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(rig.Be.Bed.Layers, loaded.Bed.Layers);
    Assert.True(loaded.Bed.IsCut);
    Assert.Equal(24, loaded.Bed.Left);
    Assert.Equal(
      Over(rig, 0, 0)!.Z2,
      loaded.CollisionAt(new Vec3i(0, 0, 0), 0)!.Last().Z2
    );
  }

  #endregion

  #region Drops

  // Fails when a broken uncut bed keeps its layers.
  [Fact]
  public void A_broken_uncut_bed_drops_its_layers() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 10);
    rig.Lay(rig.Ore, 30);

    rig.Be.OnBlockBroken(null);

    Assert.Equal(
      [("iiex:crushed-limestone", 10), ("game:crushed-iron", 30)],
      rig.World.Drops.Select(d => (d.Collectible.Code.ToString(), d.StackSize))
    );
  }

  // Fails when a broken cut bed drops its laid layers instead of the stamped remainder.
  [Fact]
  public void A_broken_cut_bed_drops_the_stamped_remainder() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Lime, 60);
    rig.Lay(rig.Ore, 180);
    rig.Be.TryDig(Here);
    rig.World.Drops.Clear();

    rig.Be.OnBlockBroken(null);

    ItemStack rest = Assert.Single(rig.World.Drops);
    Assert.Equal("iiex:burden", rest.Collectible.Code.ToString());
    Assert.Equal(24, rest.StackSize);
    Assert.Equal(0.25f, Burden.Read(rest).FluxFrac, 3);
  }

  #endregion

  #region Interaction help

  private static string[] BedHelp(BeddingFloorRig rig) =>
    [
      .. rig
        .Block.GetPlacedBlockInteractionHelp(
          rig.World.World,
          new BlockSelection
          {
            Position = BeddingFloorRig.At.Copy(),
            SelectionBoxId = BlockBeddingFloor.BedControl,
          },
          null!
        )
        .Select(w => w.ActionLangCode),
    ];

  // Fails when the take-back or dig line stands over an empty bed (mutant: CanTakeBack or CanDig true), take-back over a cut
  // bed (mutant: IsCut out of CanTakeBack), or dig drops from a cut bed still diggable (mutant: CanDig false when cut).
  [Fact]
  public void The_take_back_and_dig_lines_follow_the_bed() {
    var rig = new BeddingFloorRig();

    Assert.DoesNotContain("iiex:beddingfloor-help-takeback", BedHelp(rig));
    Assert.DoesNotContain("iiex:beddingfloor-help-dig", BedHelp(rig));

    rig.Lay(rig.Ore, 5);
    Assert.Contains("iiex:beddingfloor-help-takeback", BedHelp(rig));
    Assert.Contains("iiex:beddingfloor-help-dig", BedHelp(rig));

    Assert.True(
      ((BeddingBed)ReflectionHelpers.GetField(rig.Be, "_bed")!).Cut()
    );
    Assert.DoesNotContain("iiex:beddingfloor-help-takeback", BedHelp(rig));
    Assert.Contains("iiex:beddingfloor-help-dig", BedHelp(rig));
  }

  #endregion
}
