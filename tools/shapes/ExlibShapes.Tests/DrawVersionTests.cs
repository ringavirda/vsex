using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Shapes.Checks;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>What <c>exlib-shapes fingerprint</c> hashes, and that no code outside that set draws.</summary>
public class DrawVersionTests {
  private static string Tool =>
    Path.Combine(FixturePath.ToolRoot, "ExlibShapes");

  private static string Layouts =>
    Path.Combine(
      FixturePath.ToolRoot,
      "ExlibShapes.Checks",
      "Common",
      "Layouts"
    );

  private static IEnumerable<string> Under(string dir, string pattern) =>
    Directory
      .EnumerateFiles(dir, pattern, SearchOption.AllDirectories)
      .Where(f =>
        !Path.GetRelativePath(dir, f)
          .Split(Path.DirectorySeparatorChar)
          .Any(part => part is "bin" or "obj")
      );

  private static string Code(string file) =>
    Regex.Replace(File.ReadAllText(file), "//.*|\"(\\\\.|[^\"\\\\\n])*\"", "");

  [Fact]
  public void TheEmbeddedVersionHashesTheDrawingSources() {
    string root = FixturePath.TreeRoot;
    string core = Path.Combine(FixturePath.ToolRoot, "ExlibShapes.Core");
    string assets = Path.Combine(root, "tools", "assets", "ExlibAssets");
    IEnumerable<string> files =
    [
      .. Under(Tool, "*.cs")
        .Where(f =>
          !Path.GetRelativePath(Tool, f)
            .StartsWith("Serve" + Path.DirectorySeparatorChar)
        ),
      .. Directory.GetFiles(Tool, "*.csproj"),
      .. Directory.GetFiles(Path.Combine(Tool, "Fonts"), "*.ttf"),
      .. Under(core, "*.cs"),
      .. Directory.GetFiles(core, "*.csproj"),
      .. Under(Layouts, "*.cs"),
      .. Under(assets, "*.cs"),
      .. Directory.GetFiles(assets, "*.csproj"),
      FixturePath.Tree("lib/build/schemas/layout.1.json"),
      FixturePath.Tree("Directory.Packages.props"),
    ];
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (
      (string name, string path) in files
        .Select(f => (Path.GetRelativePath(root, f).Replace('\\', '/'), f))
        .OrderBy(f => f.Item1, StringComparer.Ordinal)
    ) {
      hash.AppendData(Encoding.UTF8.GetBytes(name + "\n"));
      hash.AppendData(File.ReadAllBytes(path));
    }

    string embedded = typeof(Program)
      .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
      .Single(a => a.Key == "DrawVersion")
      .Value!;

    Assert.Equal(Convert.ToHexStringLower(hash.GetHashAndReset()), embedded);
  }

  [Fact]
  public void TheToolTakesOnlyTheLayoutResolverFromTheChecks() {
    using var pe = new PEReader(
      File.OpenRead(typeof(Program).Assembly.Location)
    );
    MetadataReader metadata = pe.GetMetadataReader();
    string[] taken =
    [
      .. metadata
        .TypeReferences.Select(metadata.GetTypeReference)
        .Where(t =>
          t.ResolutionScope.Kind == HandleKind.AssemblyReference
          && metadata.GetString(
            metadata
              .GetAssemblyReference((AssemblyReferenceHandle)t.ResolutionScope)
              .Name
          ) == "ExlibShapes.Checks"
        )
        .Select(t => metadata.GetString(t.Name))
        .Order(StringComparer.Ordinal),
    ];

    Assert.Equal(["DefinitionLayouts", "LayoutFileException"], taken);
  }

  [Fact]
  public void TheLayoutResolverUsesNoOtherCheckSource() {
    string[] inside = [.. Under(Layouts, "*.cs").Select(Code)];
    IEnumerable<string> others = typeof(DefinitionLayouts)
      .Assembly.GetTypes()
      .Where(t => !t.IsNested && !t.Name.StartsWith('<'))
      .Select(t => t.Name.Split('`')[0])
      .Where(name =>
        !inside.Any(code =>
          Regex.IsMatch(
            code,
            $@"\b(class|struct|record|enum|interface)\s+{name}\b"
          )
        )
      );

    // A member or method of the same name is not a use of the type.
    Assert.Empty(
      others.Where(name =>
        inside.Any(code =>
          Regex.IsMatch(
            code,
            $@"new\s+{name}\b|Checks\.{name}\b|(?<![.\w]){name}\b(?!\s*\()"
          )
        )
      )
    );
  }

  // A const is compiled into its user, which leaves no type reference for the test above.
  [Fact]
  public void TheToolSourcesNameOnlyTheLayoutResolverOfTheChecks() {
    string[] sources =
    [
      .. Under(Tool, "*.cs")
        .Where(f =>
          !Path.GetRelativePath(Tool, f)
            .StartsWith("Serve" + Path.DirectorySeparatorChar)
        )
        .Select(Code),
    ];
    string[] others =
    [
      .. typeof(DefinitionLayouts)
        .Assembly.GetTypes()
        .Where(t => !t.IsNested && !t.Name.StartsWith('<'))
        .Select(t => t.Name.Split('`')[0])
        .Except(["DefinitionLayouts", "LayoutFileException"])
        .Where(name =>
          !sources.Any(code =>
            Regex.IsMatch(
              code,
              $@"\b(class|struct|record|enum|interface)\s+{name}\b"
            )
          )
        ),
    ];

    Assert.DoesNotContain(
      others,
      name =>
        sources.Any(code =>
          Regex.IsMatch(code, $@"(\bChecks\.|(?<![.\w])){name}\s*\.")
        )
    );
  }

  [Fact]
  public void OnlyTheEntryPointAndTheBoxServerUseTheShapeOps() {
    string[] users =
    [
      .. Under(Tool, "*.cs")
        .Where(f => Regex.IsMatch(Code(f), @"\bOps\b"))
        .Select(f => Path.GetRelativePath(Tool, f).Replace('\\', '/'))
        .Where(f => !f.StartsWith("Serve/")),
    ];

    Assert.Equal(["Program.cs"], users);
  }
}
