using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.Blocks;

/// <summary>iiex's plain pipe segment, a <see cref="BlockPipe"/> that joins the physical pipe network when <see cref="IiexConfig.FlowPipes"/> is set at placement.</summary>
[BlockRegister]
public class BlockPipeSegment : BlockPipe, INetworkConnector {
  /// <summary>The network a segment placed now joins: "pipeflow" while <see cref="IiexConfig.FlowPipes"/> is set, else "pipe".</summary>
  public override string NetworkType =>
    IiexValues.FlowPipes ? "pipeflow" : "pipe";

  /// <summary>The network of the segment at <paramref name="pos"/>, which it pinned when placed; <see cref="NetworkType"/> when there is no segment block entity there.</summary>
  public string NetworkTypeAt(IBlockAccessor world, BlockPos pos) =>
    world.GetBlockEntity(pos) is BlockEntityPipeSegment be
      ? be.NetworkType
      : NetworkType;

  /// <summary>The orientations of <see cref="BlockPipe"/>'s own definitions, which this class declares none of.</summary>
  public override Dictionary<string, string[]> AllowedOrientations =>
    _allowedOrientations ??= ExDefinitions.OrientationMap(
      ExDefinitions.DefinitionsOf(typeof(BlockPipe), Code?.Domain ?? "")
    );

  private Dictionary<string, string[]>? _allowedOrientations;
}
