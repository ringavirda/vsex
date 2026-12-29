using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

[Collection(ConsoleCapture.Name)]
public class BatchTests {
  private const string Selector = "game:stone-*";

  private static JObject[] Replies(Func<string[], int> command, string input) {
    TextWriter console = Console.Out;
    using var output = new StringWriter();
    Console.SetOut(output);
    try {
      Assert.Equal(0, Batch.Run(command, new StringReader(input)));
    } finally {
      Console.SetOut(console);
    }
    return
    [
      .. output
        .ToString()
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(JObject.Parse),
    ];
  }

  [Fact]
  public void CommandsShareOneReadOfTheBlocktypesAndNotWhatEachMet() {
    string root = Directory.CreateTempSubdirectory("shapes-batch").FullName;
    try {
      string blocktypes = Path.Combine(
        root,
        "assets",
        "survival",
        "blocktypes"
      );
      Directory.CreateDirectory(blocktypes);
      foreach (string rock in new[] { "granite", "coral" })
        File.WriteAllText(
          Path.Combine(blocktypes, rock + ".json"),
          $"{{\"code\":\"stone\",\"variantgroups\":[{{\"code\":\"rock\",\"states\":[\"{rock}\"]}}]}}"
        );

      string bad = Path.Combine(root, "bad.json");
      File.WriteAllText(bad, "{}");

      JObject[] replies = Replies(
        args => {
          BlockIndex index = BlockIndex.Build([root], root);
          if (args[0] == "first") {
            Assert.NotNull(index.Resolve(Selector));
            index.ItemVariants(bad);
            Console.Write(
              $"{index.Ambiguities.Count} {index.ParseWarnings.Count}"
            );
            Directory.Delete(blocktypes, true);
            return 0;
          }
          Console.Write(
            $"{index.Ambiguities.Count} {index.ParseWarnings.Count}"
          );
          Console.Error.Write(index.Resolve(Selector) != null);
          return 3;
        },
        "[\"first\"]\n[\"second\"]\n"
      );

      Assert.Equal(2, replies.Length);
      Assert.Equal(0, (int)replies[0]["code"]!);
      Assert.Equal("1 1", (string?)replies[0]["stdout"]);
      Assert.Equal("", (string?)replies[0]["stderr"]);
      Assert.Equal(3, (int)replies[1]["code"]!);
      Assert.Equal("0 0", (string?)replies[1]["stdout"]);
      Assert.Equal("True", (string?)replies[1]["stderr"]);
      Assert.Null(BlockIndex.Kept);
    } finally {
      Directory.Delete(root, true);
    }
  }

  // Standard output of one run of the built tool from a folder that resolves no game install.
  private static (int Code, string Out, string Err) Run(
    string dir,
    string input,
    params string[] args
  ) {
    string config = Path.GetFileName(
      Path.GetDirectoryName(
        AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)
      )!
    );
    var start = new ProcessStartInfo("dotnet") {
      WorkingDirectory = dir,
      RedirectStandardInput = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
    };
    start.ArgumentList.Add(
      Path.Combine(
        FixturePath.ToolRoot,
        "ExlibShapes",
        "bin",
        config,
        "net10.0",
        "exlib-shapes.dll"
      )
    );
    foreach (string arg in args)
      start.ArgumentList.Add(arg);
    start.Environment.Remove("VINTAGE_STORY");
    using Process tool = Process.Start(start)!;
    tool.StandardInput.Write(input);
    tool.StandardInput.Close();
    var error = tool.StandardError.ReadToEndAsync();
    string output = tool.StandardOutput.ReadToEnd();
    tool.WaitForExit();
    return (tool.ExitCode, output, error.Result);
  }

  [Fact]
  public void ARequestWithoutAGameAnswersAsItDoesAloneAfterOneWithOne() {
    string dir = Directory.CreateTempSubdirectory("shapes-batch").FullName;
    try {
      string shape = FixturePath.Of("anim/simple-clip.json");
      // The test binary's folder holds a VintagestoryAPI.dll, which makes it an install.
      string[] named = ["tree", shape, "--game", AppContext.BaseDirectory];
      string[] bare = ["tree", shape];
      string input = string.Concat(
        new[] { named, bare, named }.Select(a =>
          new JArray(a).ToString(Formatting.None) + "\n"
        )
      );

      var alone = Run(dir, "", bare);
      JObject[] replies =
      [
        .. Run(dir, input, "batch")
          .Out.Split('\n', StringSplitOptions.RemoveEmptyEntries)
          .Select(JObject.Parse),
      ];

      Assert.NotEqual(0, alone.Code);
      Assert.Equal(3, replies.Length);
      Assert.Equal(0, (int)replies[0]["code"]!);
      Assert.Equal(
        alone,
        (
          (int)replies[1]["code"]!,
          (string)replies[1]["stdout"]!,
          (string)replies[1]["stderr"]!
        )
      );
      Assert.Equal(0, (int)replies[2]["code"]!);
    } finally {
      Directory.Delete(dir, true);
    }
  }
}
