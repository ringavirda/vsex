using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Definition for the <c>"Harmony"</c> collection name in this assembly: its tests patch
/// process-wide under the <c>iiex</c> id.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class HarmonyCollection {
  public const string Name = "Harmony";
}
