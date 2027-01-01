using System.Runtime.CompilerServices;
using ExpandedLib.Testing;

namespace PipesAndPowerExpanded.Tests;

/// <summary>Registers the game assembly resolver, the headless Lang and the published releases before
/// the runner touches a test type.</summary>
internal static class ModuleInit {
  [ModuleInitializer]
  internal static void Init() {
    VsAssemblyResolver.Register();
    TestLang.Init();
    PublishedReleases.Register();
  }
}
