using System.IO;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Puddling cinder as the loaded game knows it: the shipped metal descriptor, its recovery rate and its
/// item.</summary>
public static class CinderMetal {
  public const string Code = "iiex:tapcinder";

  /// <summary>Registers the item in <paramref name="world"/>, and the descriptor and the rate in the process-wide
  /// metal registry until the test ends, leaving either as it stands when it is there.</summary>
  public static void Register(TestWorld world) {
    TestMetals.Register(
      JsonConvert.DeserializeObject<MetalDef>(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "config",
            "metals",
            "tapcinder.json"
          )
        )
      )!
    );
    if (MetalRegistry.RecoveryCountOf(new AssetLocation(Code)) == null) {
      IronIndustryExpandedModSystem.RegisterCinderRecovery();
      TestMetals.Keep(() => MetalRegistry.RemoveRecoveryCount(Code));
    }
    world.RegisterItem(Code, 720f);
  }
}
