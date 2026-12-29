using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>The load pass over standing footprints, run as the load of a chunk column runs it.</summary>
internal static class LoadPass {
  /// <summary>Notes each of <paramref name="cells"/> as loaded and brings their footprints up to date.</summary>
  public static void Run(TestWorld world, params BlockPos[] cells) {
    var pass = new FootprintAtLoad();
    ReflectionHelpers.SetField(pass, "_sapi", world.Api);
    ReflectionHelpers.Invoke(pass, "EnsureInitialized");
    foreach (BlockPos at in cells)
      ReflectionHelpers.Invoke(pass, "VisitCell", world.Accessor, at, 0);
    pass.Run();
  }
}
