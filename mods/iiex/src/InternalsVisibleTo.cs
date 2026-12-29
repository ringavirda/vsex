using System.Runtime.CompilerServices;

// The unit-test assembly may drive internal seams that must not be part of the mod's public
// API surface.
[assembly: InternalsVisibleTo("IronIndustryExpanded.Tests")]
