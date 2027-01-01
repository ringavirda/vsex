using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Serve;

/// <summary>The box editor's HTTP surface: one route per query or edit, each a thin call into
/// <c>ExlibShapes.Ops.Boxes</c>. Every API answer is JSON; a refused op answers 400 with <c>error</c>. Listens on
/// 127.0.0.1 and on localhost (which takes [::1] where the host resolves it there), never on a LAN address, and answers 403 to a peer that is not loopback.</summary>
public sealed class BoxServer : IDisposable {
  private readonly BoxProject project;
  private readonly string? ui;
  private readonly MeshSource? mesh;
  private readonly HttpListener listener = new();
  private readonly object gate = new();

  /// <summary>The address the server listens on, <c>http://127.0.0.1:PORT</c>; <c>http://localhost:PORT</c> answers too, over [::1] where localhost resolves to it.</summary>
  public string Url { get; }

  private BoxServer(BoxProject project, int port, string? ui, MeshSource? mesh) {
    this.project = project;
    this.mesh = mesh;
    this.ui = ui == null ? null : Path.GetFullPath(ui);
    if (port == 0)
      port = FreeLoopbackPort();
    Url = $"http://127.0.0.1:{port}";
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    listener.Prefixes.Add($"http://localhost:{port}/");
  }

  private static int FreeLoopbackPort() {
    for (int attempt = 0; ; attempt++) {
      var v4 = new TcpListener(IPAddress.Loopback, 0);
      v4.Start();
      int port = ((IPEndPoint)v4.LocalEndpoint).Port;
      v4.Stop();
      var v6 = new TcpListener(IPAddress.IPv6Loopback, port);
      try {
        v6.Start();
        v6.Stop();
        return port;
      } catch (SocketException) {
        if (attempt >= 32)
          return port;
      }
    }
  }

  /// <summary>Starts serving.</summary>
  /// <param name="project">The checkouts and open documents.</param>
  /// <param name="port">The port on loopback, IPv4 and IPv6; 0 takes one free on both.</param>
  /// <param name="ui">A folder of static files served at <c>/</c>, null for none.</param>
  /// <param name="mesh">The source of the mesh and texture routes; null answers both 404.</param>
  /// <exception cref="HttpListenerException">The port is taken.</exception>
  public static BoxServer Start(
    BoxProject project,
    int port,
    string? ui,
    MeshSource? mesh = null
  ) {
    var server = new BoxServer(project, port, ui, mesh);
    server.listener.Start();
    _ = Task.Run(server.Loop);
    return server;
  }

  /// <summary>Stops listening.</summary>
  public void Dispose() => listener.Close();

  /// <summary>Blocks until the server is disposed.</summary>
  public void Wait() {
    while (listener.IsListening)
      System.Threading.Thread.Sleep(200);
  }

  private async Task Loop() {
    while (listener.IsListening) {
      HttpListenerContext ctx;
      try {
        ctx = await listener.GetContextAsync();
      } catch (Exception e)
          when (e
              is HttpListenerException
                or ObjectDisposedException
                or InvalidOperationException
          ) {
        return;
      }
      _ = Task.Run(() => Answer(ctx));
    }
  }

  private void Answer(HttpListenerContext ctx) {
    try {
      if (!IPAddress.IsLoopback(ctx.Request.RemoteEndPoint.Address)) {
        ctx.Response.StatusCode = 403;
        return;
      }
      (int status, string type, byte[] body) = Route(ctx.Request);
      ctx.Response.StatusCode = status;
      ctx.Response.ContentType = type;
      ctx.Response.OutputStream.Write(body);
    } catch (Exception e) {
      ctx.Response.StatusCode = 500;
      byte[] body = Encoding.UTF8.GetBytes(
        new JObject { ["error"] = e.Message }.ToString(
          Newtonsoft.Json.Formatting.None
        )
      );
      ctx.Response.OutputStream.Write(body);
    } finally {
      ctx.Response.Close();
    }
  }

  private static (int, string, byte[]) Json(JToken body, int status = 200) =>
    (
      status,
      "application/json",
      Encoding.UTF8.GetBytes(body.ToString(Newtonsoft.Json.Formatting.None))
    );

  private static (int, string, byte[]) Error(string message, int status) =>
    Json(new JObject { ["error"] = message }, status);

  private (int, string, byte[]) Route(HttpListenerRequest r) {
    string path = r.Url!.AbsolutePath;
    var query = HttpUtility.ParseQueryString(r.Url.Query);
    string[] part = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
    if (part.Length == 0 || part[0] != "api")
      return r.HttpMethod == "GET" ? Static(path) : Error("not found", 404);
    bool post = r.HttpMethod == "POST";
    if (part.Length >= 3 && part[1] == "tex" && !post)
      return Texture(
        Uri.UnescapeDataString(r.RawUrl!.Split('?')[0]["/api/tex/".Length..])
      );
    if (part.Length == 2 && part[1] == "machines" && !post)
      return Json(new JArray(project.Machines()));
    if (part.Length != 3)
      return Error("not found", 404);
    string code = part[2];
    string? body = null;
    if (post) {
      using var reader = new StreamReader(r.InputStream, Encoding.UTF8);
      body = reader.ReadToEnd();
    }
    lock (gate) {
      BoxSession? session;
      try {
        session = project.Open(code);
      } catch (Exception e)
          when (e is InvalidDataException or LayoutFileException) {
        return Error(e.Message, 500);
      }
      if (session == null)
        return Error($"no box sheet for {code}", 404);
      try {
        return (part[1], post) switch {
          ("machine", false) => Json(BoxJson.Machine(session)),
          ("boxes", false) => Json(BoxJson.Document(session)),
          ("compose", false) => Json(
            BoxJson.Composed(
              session,
              States(session, query),
              StageOf(session, query)
            )
          ),
          ("mesh", false) => Mesh(session, query),
          ("pick", false) => PickAt(session, query),
          ("op", true) => Op(session, body!),
          ("save", true) => Save(session),
          _ => Error("not found", 404),
        };
      } catch (BoxOpException e) {
        return Error(e.Message, 400);
      }
    }
  }

  private (int, string, byte[]) Mesh(
    BoxSession s,
    System.Collections.Specialized.NameValueCollection q
  ) {
    if (mesh == null)
      return Error("this server has no mesh source", 404);
    Built built = StageOf(s, q);
    return Json(
      mesh.Mesh(
        s.Sheet,
        BaseOf(s, q),
        Overrides(q),
        s.Doc.Controls,
        Fitted(q),
        built
      )
    );
  }

  private static Dictionary<string, string> Fitted(
    System.Collections.Specialized.NameValueCollection q
  ) {
    var fitted = new Dictionary<string, string>();
    foreach (
      string pair in (q["fitted"] ?? "").Split(
        ',',
        StringSplitOptions.RemoveEmptyEntries
      )
    ) {
      string[] part = pair.Split(':');
      if (part.Length != 2)
        throw new BoxOpException($"fitted are slot:choice, not {pair}");
      fitted[part[0]] = part[1];
    }
    return fitted;
  }

  private (int, string, byte[]) Texture(string key) {
    string? file = mesh?.TexturePath(key);
    return file == null
      ? Error($"no texture {key}", 404)
      : (200, "image/png", File.ReadAllBytes(file));
  }

  private static (int, string, byte[]) PickAt(
    BoxSession s,
    System.Collections.Specialized.NameValueCollection q
  ) {
    double[] ray;
    try {
      ray =
      [
        .. (q["ray"] ?? "")
          .Split(',')
          .Select(v => double.Parse(v, CultureInfo.InvariantCulture)),
      ];
    } catch (FormatException) {
      throw new BoxOpException("ray is origin and direction, six numbers");
    }
    if (ray.Length != 6)
      throw new BoxOpException("ray is origin and direction, six numbers");
    return Json(
      BoxJson.Picked(
        Pick.At(s.Doc, States(s, q), ray[..3], ray[3..], StageOf(s, q))
      )
    );
  }

  private (int, string, byte[]) Op(BoxSession s, string text) {
    JObject body;
    try {
      body = JObject.Parse(text);
    } catch (Newtonsoft.Json.JsonException e) {
      throw new BoxOpException(e.Message);
    }
    string op =
      (string?)body["op"] ?? throw new BoxOpException("the body needs an op");
    int[]? changed = null;
    string? refit = (string?)body["refit"];
    if (op == "coarseSeed") {
      if (refit != null)
        throw new BoxOpException("the seed fills the base build, not a refit");
      if (mesh == null)
        return Error("this server has no mesh source", 404);
      if (s.Doc.ReadOnly)
        throw new BoxOpException($"{s.Doc.Machine} is read-only");
      s.Seed(mesh.Drawn(s.Sheet, s.Sheet.FinishedStage, s.Doc.Controls));
    } else
      changed = s.Apply(op, body["args"] as JObject ?? [], refit);
    return Json(
      new JObject {
        ["document"] = BoxJson.Document(s),
        ["changed"] = changed == null ? null : new JArray(changed),
      }
    );
  }

  private static (int, string, byte[]) Save(BoxSession s) {
    (string path, int changed) = s.Save();
    return Json(new JObject { ["path"] = path, ["changed"] = changed });
  }

  private static int BaseOf(
    BoxSession s,
    System.Collections.Specialized.NameValueCollection q
  ) => int.TryParse(q["stage"], out int n) ? n : s.Sheet.FinishedStage;

  // built= is the last built stage of each refit begun, by layout name, joined by commas.
  private static Built StageOf(
    BoxSession s,
    System.Collections.Specialized.NameValueCollection q
  ) =>
    Built.Of(
      s.Refits,
      s.Sheet.FinishedStage,
      BaseOf(s, q),
      (q["built"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
    );

  private static Func<string, ControlState> States(
    BoxSession s,
    System.Collections.Specialized.NameValueCollection q
  ) => Compose.States(s.Doc, StageOf(s, q), Overrides(q));

  private static Dictionary<string, ControlState> Overrides(
    System.Collections.Specialized.NameValueCollection q
  ) {
    var overrides = new Dictionary<string, ControlState>();
    foreach (
      string pair in (q["states"] ?? "").Split(
        ',',
        StringSplitOptions.RemoveEmptyEntries
      )
    ) {
      string[] part = pair.Split(':');
      if (
        part.Length != 2
        || !Enum.TryParse(part[1], true, out ControlState state)
        || !Enum.IsDefined(state)
      )
        throw new BoxOpException(
          $"states are id:Shown, id:Open or id:Hidden, not {pair}"
        );
      overrides[part[0]] = state;
    }
    return overrides;
  }

  private (int, string, byte[]) Static(string path) {
    if (ui == null)
      return Error("not found", 404);
    string rel = path.TrimStart('/');
    string file = Path.GetFullPath(
      Path.Combine(ui, rel == "" ? "index.html" : rel)
    );
    if (
      !file.StartsWith(
        ui + Path.DirectorySeparatorChar,
        StringComparison.Ordinal
      ) || !File.Exists(file)
    )
      return Error("not found", 404);
    string type = Path.GetExtension(file) switch {
      ".html" => "text/html",
      ".js" => "text/javascript",
      ".css" => "text/css",
      ".json" or ".map" => "application/json",
      ".svg" => "image/svg+xml",
      ".png" => "image/png",
      _ => "application/octet-stream",
    };
    return (200, type, File.ReadAllBytes(file));
  }
}
