using System.Runtime.CompilerServices;

// Runs DefinitionBuild for the definition build step.
[assembly: InternalsVisibleTo("ExpandedLib.Build.Host")]

// Reads what TestWorld.LoadAssets started and passed over, kept out of the harness's public API.
[assembly: InternalsVisibleTo("ExpandedLib.Tests")]

// Runs ViewGates.Findings over its whole domain.
[assembly: InternalsVisibleTo("IronIndustryExpanded.Tests")]

// Runs HandLaws over its whole domain.
[assembly: InternalsVisibleTo("BaggeBlower.Tests")]
