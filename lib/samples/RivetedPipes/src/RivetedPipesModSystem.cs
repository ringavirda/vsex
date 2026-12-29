using ExpandedLib.Checks;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace RivetedPipes;

/// <summary>Registers this assembly's config and code-first definitions, and the riveted tier's
/// burst, throughput and joint ratings into <see cref="BlockPipe"/>, and exempts the wall
/// passthroughs from <see cref="ObtainabilityCheck"/>: no recipe makes them.</summary>
public class RivetedPipesModSystem : ExModSystem {
  protected override void OnStart(ICoreAPI api) {
    BlockPipe.RegisterBurst(
      RivetedPipeDefinitions.Tier,
      () => RivetedPipesValues.RivetedPipeBurstPressure
    );
    BlockPipe.RegisterThroughput(
      RivetedPipeDefinitions.Tier,
      () => RivetedPipesValues.RivetedPipeThroughput
    );
    BlockPipe.RegisterJoint(
      RivetedPipeDefinitions.Tier,
      BlockPipe.FlangedJoint
    );
    string domain = Mod.Info.ModID;
    string[] bricks =
    [
      "black",
      "brown",
      "cream",
      "fire",
      "gray",
      "orange",
      "red",
      "tan",
    ];
    foreach (string brick in bricks)
      foreach (
        string shape in new[]
        {
        $"passthrough-{brick}-ns",
        $"passthroughbend-{brick}-nw",
        }
      )
        ExlibChecks.Exempt(
          domain,
          "Obtainability",
          $"{domain}:pipe-rivetedpipes_riveted-{shape}",
          "this sample builds the tier's segments; its wall fittings carry no recipe"
        );
  }
}
