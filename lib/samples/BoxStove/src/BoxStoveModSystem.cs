using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace BoxStove;

/// <summary>Registers every attribute-marked class of this assembly, via <see cref="ExModSystem"/>, and the ratings of
/// the stovepipe's tier.</summary>
public class BoxStoveModSystem : ExModSystem {
  /// <summary>The <c>tier</c> state of the stovepipe's blocktypes.</summary>
  public const string PipeTier = "boxstove_sheet";

  protected override void OnStart(ICoreAPI api) {
    BlockPipe.RegisterBurst(PipeTier, () => 1.2f);
    BlockPipe.RegisterThroughput(PipeTier, () => 20f);
    BlockPipe.RegisterJoint(PipeTier, "lapped");
  }
}
