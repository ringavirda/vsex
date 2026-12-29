using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Another mod's assembly, compiled against an <c>OptionalLib</c> that is not loaded, as a mod with
/// optional support for an absent one is. Use it in <see cref="ExHarmonyCollection"/>: every scan of the
/// process's assemblies sees it while it is loaded.</summary>
internal static class OddMod {
  private const string Usings =
    "using Vintagestory.API.Common; using Vintagestory.API.MathTools; using OptionalLib;";

  private const string Optional = """
    namespace OptionalLib;
    public class Extra { public static void Placed() { } }
    public class ExtraBlock : Vintagestory.API.Common.Block { }
    public class ExtraAttribute : System.Attribute { }
    """;

  /// <summary>Compiles and loads <paramref name="source"/>, hands it to <paramref name="use"/>, and unloads it
  /// whatever <paramref name="use"/> does. Fails when something still holds the assembly.</summary>
  internal static void Run(string source, Action<Assembly> use) {
    WeakReference context = Use(source, use);
    for (int i = 0; context.IsAlive && i < 20; i++) {
      GC.Collect();
      GC.WaitForPendingFinalizers();
    }
    Assert.False(context.IsAlive, "the odd mod's assembly stays loaded");
  }

  // Its own frame, so that no local of it holds the assembly while Run collects.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static WeakReference Use(string source, Action<Assembly> use) {
    byte[] optional = Compile("OptionalLib", Optional);
    byte[] image = Compile(
      "OddMod",
      Usings + source,
      MetadataReference.CreateFromImage(optional)
    );
    var context = new AssemblyLoadContext("OddMod", isCollectible: true);
    try {
      use(context.LoadFromStream(new MemoryStream(image)));
    } finally {
      context.Unload();
    }
    return new WeakReference(context);
  }

  private static byte[] Compile(
    string name,
    string source,
    params MetadataReference[] more
  ) {
    var references = (
      (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!
    )
      .Split(Path.PathSeparator)
      .Append(typeof(Vintagestory.API.Common.Block).Assembly.Location)
      .Distinct()
      .Select(path =>
        (MetadataReference)MetadataReference.CreateFromFile(path)
      );
    using var image = new MemoryStream();
    var result = CSharpCompilation
      .Create(
        name,
        [CSharpSyntaxTree.ParseText(source)],
        [.. references, .. more],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
      )
      .Emit(image);
    Assert.True(result.Success, string.Join("\n", result.Diagnostics));
    return image.ToArray();
  }
}
