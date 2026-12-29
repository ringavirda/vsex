using System;
using System.IO;
using ExpandedLib.Shapes.Ops;
using ExpandedLib.Shapes.Ops.Boxes;

namespace ExpandedLib.Shapes.Serve;

/// <summary>The <c>serve</c> verb: the box editor's server on 127.0.0.1 and [::1].</summary>
public static class ServeCommand {
  /// <summary>The port the server takes when <c>--port</c> is not given.</summary>
  public const int DefaultPort = 5180;

  /// <summary>Serves until interrupted.</summary>
  /// <param name="args">Options after the verb: <c>--exmods DIR</c> (the checkout that holds mods/, default the
  /// nearest ancestor of the working directory holding <c>exmod.json</c>), <c>--port N</c>,
  /// <c>--ui DIR</c> (static files served at <c>/</c>), <c>--game DIR</c> (the game install).</param>
  /// <returns>0 once stopped.</returns>
  /// <exception cref="UsageException">An option is unknown or not a value.</exception>
  public static int Run(string[] args) {
    string? exmods = null,
      ui = null,
      game = null;
    int port = DefaultPort;
    for (int i = 0; i < args.Length; i++) {
      string name = args[i];
      if (name is not ("--exmods" or "--port" or "--ui" or "--game"))
        throw new UsageException(
          $"serve does not take {name} (it takes --exmods, --port, --ui, --game)"
        );
      if (i + 1 >= args.Length)
        throw new UsageException($"{name} needs a value");
      string value = args[++i];
      switch (name) {
        case "--exmods":
          exmods = value;
          break;
        case "--game":
          game = value;
          break;
        case "--ui":
          ui = value;
          break;
        default:
          if (!int.TryParse(value, out port) || port is < 0 or > 65535)
            throw new UsageException($"--port needs a number, not {value}");
          break;
      }
    }
    exmods = Path.GetFullPath(
      exmods ?? TreeOf(Directory.GetCurrentDirectory())
    );
    using BoxServer server = BoxServer.Start(
      new BoxProject(exmods),
      port,
      ui,
      new MeshSource(exmods, game)
    );
    Console.WriteLine($"serving {exmods} on {server.Url}");
    server.Wait();
    return 0;
  }

  /// <summary>The nearest ancestor of <paramref name="dir"/>, itself included, that holds
  /// <c>exmod.json</c>.</summary>
  /// <exception cref="UsageException">None holds it.</exception>
  public static string TreeOf(string dir) {
    for (
      string? d = Path.GetFullPath(dir);
      d != null;
      d = Path.GetDirectoryName(d)
    )
      if (File.Exists(Path.Combine(d, "exmod.json")))
        return d;
    throw new UsageException(
      $"no exmod.json in or above {dir}: pass --exmods DIR"
    );
  }
}
