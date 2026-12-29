using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Runs every generator under <c>tests/EndToEnd/live/gen</c> and compares what it writes with the
/// setup of the same name under <c>tests/EndToEnd/live/setups</c>; <c>steps.py</c> and <c>plant.py</c> are modules the
/// generators import, not generators, and <c>kept-*.py</c> writes setups that only make a kept world.</summary>
public class SetupGeneratorTests {
  private const int TimeoutMs = 120_000;

  private static readonly string Live = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "tests",
    "EndToEnd",
    "live"
  );

  public static IEnumerable<object[]> Rows() =>
    Directory
      .GetFiles(Path.Combine(Live, "gen"), "*.py")
      .Select(Path.GetFileName)
      .Where(n =>
        n != "steps.py"
        && n != "plant.py"
        && !n!.StartsWith("kept-", StringComparison.Ordinal)
      )
      .OrderBy(n => n, StringComparer.Ordinal)
      .Select(n => new object[] { n! });

  [Theory, MemberData(nameof(Rows))]
  public void Generator_reproduces_its_setups(string generator) {
    var setups = Path.Combine(Live, "setups");
    var rerun =
      $"python3 -I mods/iiex/tests/EndToEnd/live/gen/{generator} mods/iiex/tests/EndToEnd/live/setups";
    var outDir = Path.Combine(
      Path.GetTempPath(),
      "setupgen-" + Guid.NewGuid().ToString("N")
    );
    Directory.CreateDirectory(outDir);
    try {
      var (exit, stderr) = Run(
        Path.Combine(Live, "gen", generator),
        setups,
        outDir
      );
      if (exit != 0)
        Assert.Fail(
          $"{generator} exited {exit}; stderr ends:\n{string.Join("\n", stderr.TrimEnd().Split('\n').TakeLast(8))}"
        );

      var written = Directory.GetFiles(outDir, "*.json");
      if (written.Length == 0)
        Assert.Fail($"{generator} wrote no .json file into its out dir.");

      foreach (var file in written.OrderBy(f => f, StringComparer.Ordinal)) {
        var name = Path.GetFileName(file);
        var setup = Path.Combine(setups, name);
        if (!File.Exists(setup))
          Assert.Fail(
            $"{generator} wrote {name}, which has no setup of that name under tests/EndToEnd/live/setups."
          );
        if (
          !File.ReadAllBytes(file)
            .AsSpan()
            .SequenceEqual(File.ReadAllBytes(setup))
        )
          Assert.Fail(
            $"{name} differs from what {generator} writes: the setup was edited without its generator, or the generator changed without a rerun. "
              + $"Edit {generator} and rerun `{rerun}` from the repository root."
          );
      }
    } finally {
      Directory.Delete(outDir, true);
    }
  }

  private static (int Exit, string Stderr) Run(
    string generator,
    string setups,
    string outDir
  ) {
    var info = new ProcessStartInfo("python3") {
      RedirectStandardError = true,
      RedirectStandardOutput = true,
      UseShellExecute = false,
    };
    info.ArgumentList.Add("-I");
    info.ArgumentList.Add(generator);
    info.ArgumentList.Add(setups);
    info.ArgumentList.Add(outDir);
    info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
    using var process = Process.Start(info)!;
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(TimeoutMs)) {
      process.Kill(true);
      Assert.Fail(
        $"{Path.GetFileName(generator)} ran past {TimeoutMs / 1000} s and was killed."
      );
    }
    process.WaitForExit();
    stdout.Wait();
    return (process.ExitCode, stderr.Result);
  }
}
