using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Serializes every test class that registers a locale besides <c>en</c>;
/// <c>Lang.AvailableLanguages</c> is a process-wide dictionary every test reads.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class LangCollection {
  public const string Name = "Lang";
}
