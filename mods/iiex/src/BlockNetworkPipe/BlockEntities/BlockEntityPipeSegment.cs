using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockNetworkPipe.BlockEntities;

/// <summary>The block entity of an iiex pipe segment: it pins "pipe" or "pipeflow" from <see cref="IiexConfig.FlowPipes"/> when first initialised and saves it, so a placed segment keeps its network.</summary>
[BlockEntityRegister]
public class BlockEntityPipeSegment : BlockEntityPipe {
  private bool? _flow;

  public BlockEntityPipeSegment() =>
    Behaviors.Add(new BEBehaviorPipeFlowCell(this));

  /// <summary>"pipeflow" or "pipe". Setting any other value leaves the network as it is.</summary>
  public override string NetworkType {
    get => (_flow ?? IiexValues.FlowPipes) ? "pipeflow" : "pipe";
    set {
      if (value == "pipeflow")
        _flow = true;
      else if (value == "pipe")
        _flow = false;
    }
  }

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    _flow ??= IiexValues.FlowPipes;
    base.Initialize(api);
  }

  /// <summary>Adds the supports of the cell's solid neighbours to the caps the base adds, and leaves the block's own mesh.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is ICoreClientAPI capi)
      foreach (
        MeshData mesh in CastPipeSupports.Meshes(
          capi,
          tesselator,
          Block,
          capi.World.BlockAccessor,
          Pos
        )
      )
        mesher.AddMeshData(mesh);
    return base.OnTesselation(mesher, tesselator);
  }
}
