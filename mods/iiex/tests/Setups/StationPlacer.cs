using System;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Places iiex's craft stations, the drawing table, the order ledger, the bare office table and the workbench, as the game does
/// with the engine's interaction-range test off, since the fake world's player stands nowhere near the cell.</summary>
internal sealed class StationPlacer : ISetupPlacer {
  public bool Takes(string code) =>
    code.StartsWith("iiex:crafting-designtable-")
    || code.StartsWith("iiex:crafting-officetable-")
    || code.StartsWith("iiex:crafting-ledger-")
    || code.StartsWith("iiex:crafting-workbench-");

  public string StandIn(string code) =>
    "the interaction-range test of the station's window is off; the game checks the player's reach";

  public void Place(SetupScene scene, Block block, BlockPos pos) {
    Block held = scene.World.GetBlock(pos);
    if (held.Id != 0)
      throw new InvalidOperationException(
        $"cell {pos} holds {held.Code}, not air."
      );
    scene.World.Accessor.SetBlock(block.BlockId, pos);
    if (block is IFillerHost)
      block.OnBlockPlaced(scene.World.World, pos, new ItemStack(block));
    if (scene.World.GetBlockEntity(pos) is BlockEntityMachineStation station)
      station.DisablePickRangeCheck();
  }
}
