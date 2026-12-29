using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Pipes;

namespace RivetedPipes;

/// <summary>The riveted pipe tier: straight/bend/T/X segments plus wall passthroughs, under the
/// <c>rivetedpipes</c> domain. The thin per-mod <see cref="IExBlockDefProvider"/> binding to the
/// registered <c>exlib.BlockPipe</c>/<c>BlockEntityPipe</c> classes.</summary>
public class RivetedPipeDefinitions : IExBlockDefProvider {
  /// <summary>The tier name in this sample's block codes and registrations, one code segment with no dash
  /// (<see cref="ExpandedLib.Helpers.ExVariantCodes"/>); iiex's tier is <see cref="BlockPipe.RivetedTier"/>.</summary>
  public const string Tier = "rivetedpipes_riveted";

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      .. BlockPipe.Segments(domain, Tier),
      .. BlockPipePassthrough.Passthroughs(domain, Tier),
    ];
}
