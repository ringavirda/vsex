using System;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace ExpandedLib.DevTools;

/// <summary>The live scenario mod: registers <c>/exmod scenario</c> and <c>/exmod probe</c> on a server
/// whose environment holds <c>EXMOD_LIVE=1</c>, which the dev launcher sets; on any other it does
/// nothing.</summary>
public sealed class ScenarioModSystem : ModSystem {
  internal const string Switch = "EXMOD_LIVE";

  // Set when this instance holds the assembly's patches, which the recorder shares under the same id.
  private bool _patched;

  public override bool ShouldLoad(EnumAppSide forSide) =>
    forSide == EnumAppSide.Server;

  public override void StartServerSide(
    Vintagestory.API.Server.ICoreServerAPI api
  ) {
    if (Environment.GetEnvironmentVariable(Switch) != "1")
      return;
    ExHarmony.PatchOnce(Mod, typeof(ScenarioModSystem).Assembly);
    _patched = true;
    CommandRegistry.RegisterAll(api, Mod, typeof(ScenarioModSystem).Assembly);
  }

  public override void Dispose() {
    if (!_patched)
      return;
    _patched = false;
    ExHarmony.UnpatchAll(Mod);
  }
}
