using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using SteelmakingExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>A barrel or mold parked on a tap or a pedestal comes out whole with its metal, once,
/// however the canal piece is destroyed.</summary>
public class ParkedVesselBreakTests {
  private const int Units = 120;

  // Red without the drop in OnBlockExploded (exploded rows), and with it in both the tap's and the
  // pedestal's own break (broken rows of the pedestal, two drops).
  [Theory]
  [InlineData("tap", "barrel", true)]
  [InlineData("tap", "barrel", false)]
  [InlineData("tap", "mold", true)]
  [InlineData("tap", "mold", false)]
  [InlineData("pedestal", "mold", true)]
  [InlineData("pedestal", "mold", false)]
  public void The_parked_vessel_drops_once_with_its_metal(
    string piece,
    string vessel,
    bool exploded
  ) {
    var line = new CanalLine("start", piece);
    TestWorld world = line.Scene.World;
    string key =
      vessel == "barrel"
        ? MoltenContents.BarrelUnitsKey
        : MoltenContents.MoldUnitsKey;
    Block block =
      vessel == "barrel"
        ? TestBlocks.Configure(
          new BlockMoltenBarrel(),
          "smex:moltenbarrel",
          950
        )
        : MoltenClock.DoubleIngotMold();
    world.Register(block);
    var parked = new ItemStack(block);
    MoltenContents.Write(
      parked,
      key,
      MoltenMetal.CreateStack(world.World, MoltenClock.Iron, 1700f)!,
      Units
    );
    if (piece == "pedestal")
      line.Pedestal.AddMold(parked);
    else if (vessel == "barrel")
      line.Tap.AddBarrel(parked);
    else
      line.Tap.AddMold(parked);
    BlockPos pos = line[1].Pos.Copy();
    Block canal = world.GetBlock(pos);

    if (exploded)
      canal.OnBlockExploded(
        world.World,
        pos,
        pos.AddCopy(2, 0, 0),
        EnumBlastType.RockBlast,
        null
      );
    else
      canal.OnBlockBroken(world.World, pos, null);

    ItemStack drop = Assert.Single(
      world.Drops,
      d => d.Collectible.Code.Equals(block.Code)
    );
    var (metal, units) = MoltenContents.Read(drop, key, world.World);
    Assert.Equal(MoltenClock.Iron, metal?.Collectible.Code.ToString());
    Assert.Equal(Units, units);
  }
}
