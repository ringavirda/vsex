using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every block entity of the library, the dev tools and each mod that saves a stack maps it
/// for a schematic paste.</summary>
[GuardOf(
  typeof(CollectibleMappings),
  nameof(CollectibleMappings.UnmappedStacks)
)]
public class CollectibleMappingGuards {
  [Fact]
  public void Every_saved_stack_is_mapped() {
    IReadOnlyList<(string, string)> files = Premise.NotEmpty(
      CollectibleMappings.Sources(
        RepoManifest.Mods.Values.Append(
          Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib.DevTools")
        )
      ),
      "mod source files"
    );

    Assert.Empty(CollectibleMappings.UnmappedStacks(files));
  }
}
