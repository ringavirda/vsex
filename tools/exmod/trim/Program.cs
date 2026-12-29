using System;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;

namespace ExmodTrim;

public static class Program {
  public static int Main(string[] args) {
    if (args.Length < 4) {
      Console.Error.WriteLine(
        "usage: ExmodTrim <repo> <stage> <mod dll> <source folder>... [--list]"
      );
      return 2;
    }
    VsAssemblyResolver.Register();
    Run(args);
    return 0;
  }

  // Apart from Main so no game type is touched before the resolver is in place.
  private static void Run(string[] args) {
    bool list = args.Contains("--list");
    string[] paths = [.. args.Where(a => a != "--list")];
    Assembly asm = Assembly.LoadFrom(paths[2]);
    TrimResult result = PackTrim.Apply(paths[0], paths[1], asm, paths[3..]);
    Console.WriteLine(result.Summary);
    foreach (string doubt in result.Kept)
      Console.WriteLine("  kept, in doubt: " + doubt);
    Console.WriteLine(
      $"  {result.Unreached.Count} files nothing reaches stay"
    );
    if (!list)
      return;
    foreach (string file in result.Files)
      Console.WriteLine("  left out: " + file);
    foreach (string file in result.Cut)
      Console.WriteLine("  cut: " + file);
    foreach (string line in result.Lines)
      Console.WriteLine("  left out: " + line);
    foreach (string file in result.Unreached)
      Console.WriteLine("  unreached: " + file);
  }
}
