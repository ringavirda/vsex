using System.Runtime.CompilerServices;

// Drives the parsers, plot arithmetic and steps that need no running server.
[assembly: InternalsVisibleTo("ExpandedLib.Tests")]

// NSubstitute's proxies of the internal interfaces.
[assembly: InternalsVisibleTo("DynamicProxyGenAssembly2")]
