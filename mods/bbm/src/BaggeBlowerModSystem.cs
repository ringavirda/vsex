using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Client;

// The barrel's boring job waits for iiex's boring machine.
[assembly: ExShips("alpha", Order = new[] { "alpha", "later" })]
[assembly: ExReleaseAssets(
  "later",
  "config/jobs/boringmachine/bore-blower-barrel.json"
)]

namespace BaggeBlower;

/// <summary>Registers every attribute-marked class of this assembly, via <see cref="ExModSystem"/>.</summary>
public class BaggeBlowerModSystem : ExModSystem {
  public override void StartClientSide(ICoreClientAPI api) {
    base.StartClientSide(api);
    ExCreativeTabs.EnsureTab(Mod.Info.ModID);
  }
}
