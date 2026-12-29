using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Items.Forgings;

/// <summary>The iron chain. Held at a puddling damper's pull it shows the chain a click there would hang.</summary>
[ItemRegister]
public class ItemChain : Item {
  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      AimedPlacement.Preview(this, capi, BlockPuddlingPull.ChainGhost);
  }
}
