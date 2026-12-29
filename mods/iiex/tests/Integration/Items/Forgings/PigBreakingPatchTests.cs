using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Patches.Anvil;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The helve patch on the anvil: a hit on the marked pig work item pays the voxels it shed as chunks and
/// bits, and a hit on any other workpiece is left to vanilla.</summary>
[Collection(IiexWorldCollection.Name)]
public class PigBreakingPatchTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  #region Harness

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private ItemStack Work(string code, float temperature, bool pig) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    if (pig)
      stack.Attributes.SetBool(PigBreaking.MarkerKey, true);
    return stack;
  }

  private BlockEntityAnvil Anvil(ItemStack work) {
    shared.Cell();
    var anvil = new BlockEntityAnvil { Pos = new BlockPos(0, 1, 0) };
    _world.Attach(anvil);
    ItemPig.CreatePigVoxels(ref anvil.Voxels);
    ReflectionHelpers.SetField(anvil, "workItemStack", work);
    return anvil;
  }

  // One hit as vanilla leaves the anvil: the patch pair around the voxels the hit emptied.
  private static void Hit(BlockEntityAnvil anvil, int emptied) {
    AnvilPigBreakingPatches.HitState? state = null;
    AnvilPigBreakingPatches.Prefix(anvil, ref state);
    int left = emptied;
    for (int x = 14; x >= 0 && left > 0; x--)
      for (int z = 7; z < 9 && left > 0; z++)
        if (anvil.Voxels[x, 0, z] == (byte)EnumVoxelMaterial.Metal) {
          anvil.Voxels[x, 0, z] = (byte)EnumVoxelMaterial.Empty;
          left--;
        }
    AnvilPigBreakingPatches.Postfix(anvil, state);
  }

  private int Spawned(string code) =>
    _world
      .Spawns.Where(s => s.Stack.Collectible.Code.ToString() == code)
      .Sum(s => s.Stack.StackSize);

  #endregion

  // Fails when the patch stops acting on the marked work item (vanilla's path alone runs), pays a hit's voxels at
  // another rate, or drops the remainder between hits.
  [Fact]
  public void A_helve_hit_on_a_pig_sheds_and_pays() {
    BlockEntityAnvil anvil = Anvil(Work(PigBreaking.WorkItemCode, 1100f, true));

    Hit(anvil, 5);

    Assert.Empty(_world.Spawns);
    Assert.Equal(
      PigBreaking.UnitsPerVoxel * 5,
      anvil.WorkItemStack!.Attributes.GetFloat(PigBreaking.MarkerKey + "rem"),
      4
    );

    Hit(anvil, 5);

    Assert.Equal(1, Spawned("iiex:metalchunk-pigiron"));
    Assert.Equal(0, Spawned("iiex:metalbit-pigiron"));
    Assert.Equal(
      0f,
      anvil.WorkItemStack!.Attributes.GetFloat(PigBreaking.MarkerKey + "rem"),
      4
    );
  }

  // Fails when the patch acts on a work item that does not carry the pig mark.
  [Fact]
  public void A_helve_hit_on_another_workpiece_is_vanillas() {
    BlockEntityAnvil anvil = Anvil(Work("game:workitem-iron", 1100f, false));

    Hit(anvil, 12);

    Assert.Empty(_world.Spawns);
    Assert.Equal(
      0f,
      anvil.WorkItemStack!.Attributes.GetFloat(PigBreaking.MarkerKey + "rem"),
      4
    );
  }

  // Fails when a pig work item stops being workable below a temperature, so the anvil no longer lets the
  // helve hit it.
  [Fact]
  public void A_cold_pig_breaks() {
    ItemStack cold = Work(PigBreaking.WorkItemCode, 20f, true);
    BlockEntityAnvil anvil = Anvil(cold);

    Assert.True(((IAnvilWorkable)cold.Collectible).CanWork(cold));
    Assert.True(anvil.CanWorkCurrent);

    Hit(anvil, 10);

    Assert.Equal(1, Spawned("iiex:metalchunk-pigiron"));
    Assert.All(
      _world.Spawns,
      s =>
        Assert.True(
          s.Stack.Collectible.GetTemperature(_world.World, s.Stack) < 100f
        )
    );
  }
}
