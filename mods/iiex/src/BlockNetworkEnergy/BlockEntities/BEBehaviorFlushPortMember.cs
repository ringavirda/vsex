using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// The membership of a machine's port cell on the "mpshaft" run. A cell declaring <c>flushPort</c> draws its shaft
/// barrel up to the port face and its keyed lip wholly outside it, so a main shaft cell against the port draws its end
/// 3 voxels further in (<see cref="ShaftEnds"/>).
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorFlushPortMember(BlockEntity blockentity)
  : BEBehaviorNetworkMember(blockentity) {
  /// <summary>Whether the port's lip lies wholly outside its face; false until <see cref="Initialize"/> reads the
  /// <c>flushPort</c> property.</summary>
  public bool FlushPort { get; internal set; }

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    FlushPort = properties?["flushPort"].AsBool(false) == true;
    base.Initialize(api, properties);
  }
}
