using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes;

// The batch verb: one process that runs many commands, so the runtime's start and the block index are
// paid for once.
internal static class Batch {
  // Answers each line of input, a JSON array of one command's arguments, with one line
  // {"code":N,"stdout":"..","stderr":".."} on standard output, until the input ends. The files the
  // commands read must not change while it runs.
  public static int Run(Func<string[], int> command, TextReader input) {
    TextWriter output = Console.Out;
    TextWriter error = Console.Error;
    BlockIndex.Kept = [];
    try {
      while (input.ReadLine() is { } line) {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Console.SetOut(stdout);
        Console.SetError(stderr);
        int code = command(JArray.Parse(line).ToObject<string[]>()!);
        var reply = new JObject {
          ["code"] = code,
          ["stdout"] = stdout.ToString(),
          ["stderr"] = stderr.ToString(),
        };
        output.WriteLine(reply.ToString(Formatting.None));
        output.Flush();
      }
    } finally {
      Console.SetOut(output);
      Console.SetError(error);
      BlockIndex.Kept = null;
    }
    return 0;
  }

  // Runs one request in this process, or in one of its own where it would resolve another game than the one whose
  // assembly this process has loaded, or none: a loaded assembly stays.
  public static int Request(string[] args, Func<string[], int> here) =>
    LoadedGame() is { } loaded && loaded != ResolvedGame(args)
      ? Alone(args)
      : here(args);

  private static string? LoadedGame() =>
    AppDomain
      .CurrentDomain.GetAssemblies()
      .FirstOrDefault(a => a.GetName().Name == "VintagestoryAPI")
      is { } api
      ? Path.GetDirectoryName(api.Location)
      : null;

  // Null where the request resolves no install.
  private static string? ResolvedGame(string[] args) {
    try {
      return Path.TrimEndingDirectorySeparator(
        GameInstall.Resolve(Program.OptOf(args.Skip(1).ToArray(), "--game"))
      );
    } catch (Exception e) when (e is DirectoryNotFoundException or UsageException) {
      return null;
    }
  }

  private static int Alone(string[] args) {
    string host = Environment.ProcessPath!;
    // Standard input is redirected so the child cannot read the batch's requests.
    var start = new ProcessStartInfo(host) {
      RedirectStandardInput = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
    };
    if (Path.GetFileNameWithoutExtension(host) == "dotnet")
      start.ArgumentList.Add(typeof(Program).Assembly.Location);
    foreach (string arg in args)
      start.ArgumentList.Add(arg);
    using Process child = Process.Start(start)!;
    child.StandardInput.Close();
    var error = child.StandardError.ReadToEndAsync();
    Console.Out.Write(child.StandardOutput.ReadToEnd());
    child.WaitForExit();
    Console.Error.Write(error.Result);
    return child.ExitCode;
  }
}
