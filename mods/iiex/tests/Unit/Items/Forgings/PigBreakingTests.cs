using IronIndustryExpanded.Items.Materials;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The mass arithmetic of breaking a pig on the anvil: a 75 u pig fills 30 voxels at 2.5 u each, paid
/// out as whole 25 u chunks with the sub-chunk remainder carried to the next hit.
/// </summary>
public class PigBreakingTests {
  #region The density rule

  [Fact]
  public void A_pig_is_worth_exactly_two_and_a_half_units_per_voxel() {
    Assert.Equal(2.5f, PigBreaking.UnitsPerVoxel, 4);
  }

  // 2.5 u/vx3 is the mod's one density rule. Asserts the product, not merely the ratio.
  [Fact]
  public void The_voxel_count_and_the_mass_move_together() {
    Assert.Equal(
      ItemPig.PigUnits,
      PigBreaking.PigVoxels * PigBreaking.UnitsPerVoxel,
      4
    );
  }

  #endregion

  #region Denomination

  [Theory]
  [InlineData(30, 3)] // the whole pig at once -> three chunks (75u)
  [InlineData(28, 2)] // 70u -> two chunks, the rest carried
  [InlineData(20, 2)] // the shed voxels -> two chunks (50u)
  [InlineData(10, 1)] // the recipe target's worth -> one chunk (25u)
  [InlineData(9, 0)] // 22.5u -> nothing yet (carried)
  [InlineData(1, 0)] // one voxel, 2.5u -> nothing yet (carried)
  public void Emit_pays_out_whole_chunks_for_the_voxels_removed(
    int voxelsRemoved,
    int chunks
  ) {
    float remainder = 0f;
    Assert.Equal(chunks, PigBreaking.Emit(voxelsRemoved, ref remainder));
    Assert.Equal(
      voxelsRemoved * PigBreaking.UnitsPerVoxel - chunks * ItemPig.ChunkUnits,
      remainder,
      4
    );
  }

  [Fact]
  public void The_sub_chunk_remainder_carries_between_hits() {
    float remainder = 0f;

    // 22.5u then 25.0u -> the second crosses a chunk.
    Assert.Equal(0, PigBreaking.Emit(9, ref remainder));
    Assert.Equal(1, PigBreaking.Emit(1, ref remainder));
  }

  [Fact]
  public void Breaking_a_whole_pig_one_voxel_at_a_time_conserves_the_mass() {
    float remainder = 0f;
    int chunks = 0;
    for (int i = 0; i < PigBreaking.PigVoxels; i++)
      chunks += PigBreaking.Emit(1, ref remainder);

    Assert.Equal(3, chunks);
    Assert.Equal(0f, remainder, 4);
  }

  #endregion

  #region The finishing hit

  [Theory]
  [InlineData(11, 10, false, 1)] // an ordinary hit sheds the voxel it removed
  [InlineData(9, 10, false, 0)] // a hit that fills a voxel sheds nothing
  [InlineData(11, 0, true, 1)] // the finishing hit empties the anvil but sheds only the voxel above the chunk
  [InlineData(10, 0, true, 0)] // nothing above the chunk's voxels
  [InlineData(9, 0, true, 0)] // below them nothing is owed
  public void A_hit_sheds_the_voxels_above_what_stays(
    int before,
    int after,
    bool finished,
    int shed
  ) {
    Assert.Equal(shed, PigBreaking.VoxelsShed(before, after, finished));
  }

  [Fact]
  public void The_recipes_chunk_takes_ten_voxels() {
    Assert.Equal(10, PigBreaking.ChunkVoxels);
  }

  [Fact]
  public void Breaking_a_pig_a_voxel_a_hit_pays_every_unit_beside_the_recipes_chunk() {
    float remainder = 0f;
    int units = ItemPig.ChunkUnits;
    int voxels = PigBreaking.PigVoxels;
    while (voxels > PigBreaking.ChunkVoxels) {
      int before = voxels--;
      bool finished = voxels == PigBreaking.ChunkVoxels;
      int shed = PigBreaking.VoxelsShed(before, voxels, finished);
      units += PigBreaking.Emit(shed, ref remainder) * ItemPig.ChunkUnits;
    }

    Assert.Equal(ItemPig.PigUnits, units);
    Assert.Equal(0f, remainder, 4);
  }

  #endregion
}
