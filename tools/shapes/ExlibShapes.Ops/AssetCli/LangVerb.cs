using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset lang set|remove|rename</c>.</summary>
internal static class LangVerb {
  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    TextReader input,
    string folder
  ) {
    string verb = args.Length > 0 ? args[0] : "";
    if (verb is not ("set" or "remove" or "rename"))
      throw new CliUsageException("usage: asset lang {set,remove,rename}");
    string[] rest = args[1..];

    var (mod, index) = AssetCli.Mod(Peek(rest, "--mod"), folder);
    IReadOnlyList<string> domains = LangEdit.Domains(index);
    string domain =
      Peek(rest, "--domain")
      ?? (
        domains.Count == 1
          ? domains[0]
          : throw new CliUsageException(
            domains.Count == 0
              ? $"{AssetCli.Shown(folder, mod)}: no lang files"
              : $"{AssetCli.Shown(folder, mod)}: lang files in "
                + $"{string.Join(", ", domains)}; say --domain"
          )
      );
    if (!domains.Contains(domain))
      throw new CliUsageException(
        $"{AssetCli.Shown(folder, mod)}: no lang files in domain {domain}"
      );
    var edits = new EditSet();
    var lang = new LangEdit(edits, mod, domain);

    HashSet<string> values = ["--mod", "--domain"];
    HashSet<string> flags = ["--dry-run", "--all"];
    if (verb == "set") {
      values.UnionWith(["--after", "--from"]);
      values.UnionWith(lang.Codes.Select(c => "--" + c));
    } else {
      flags.Add("--code-seen");
    }
    Args a = Args.Parse(rest, values, flags);

    LangResult result;
    if (verb == "set") {
      var items = Items(a, lang, input, folder);
      result = lang.Set(items, a.Option("--after"));
    } else if (verb == "remove") {
      a.Required(0, "KEY");
      result = lang.Remove(a.Positional, a.Flag("--code-seen"));
    } else {
      string old = a.Required(0, "OLD");
      string key = a.Required(1, "NEW");
      a.AtMost(2);
      result = lang.Rename(old, key, a.Flag("--code-seen"));
    }

    if (result.Refusals.Count > 0) {
      foreach (LangRefusal r in result.Refusals)
        error.WriteLine($"{AssetCli.Shown(folder, r.File)}: {r.Message}");
      return result.Refusals.Any(r => r.Address) ? 2 : 1;
    }
    if (result.Changes.Count == 0) {
      output.WriteLine("nothing to change");
      return 0;
    }
    if (!a.Flag("--dry-run"))
      edits.Write();
    foreach (LangChange c in result.Changes)
      output.WriteLine(
        $"changed  {AssetCli.Shown(folder, c.File)}  {c.Key}  "
          + $"{c.Old ?? "none"} -> {c.New ?? "none"}"
      );
    foreach (var (code, key) in result.OutOfDate)
      output.WriteLine($"out of date  {code}  {key}");
    AssetCli.Dependents(
      [
        .. result.Dependents.Select(d =>
          $"see  {AssetCli.Shown(folder, d.File)}:{d.Line}  {d.Text}"
        ),
      ],
      a.Flag("--all"),
      output
    );
    return 0;
  }

  // The value of an option that decides what the other options may be.
  private static string? Peek(string[] args, string name) {
    for (int i = 0; i < args.Length; i++) {
      if (args[i].StartsWith(name + "=", StringComparison.Ordinal))
        return args[i][(name.Length + 1)..];
      if (args[i] == name && i + 1 < args.Length)
        return args[i + 1];
    }
    return null;
  }

  // KEY with a --<code> per language, or --from FILE|- of {"key": {"code": "text"}}.
  private static List<(string, IReadOnlyDictionary<string, string>)> Items(
    Args a,
    LangEdit lang,
    TextReader input,
    string folder
  ) {
    var given = lang
      .Codes.Select(c => (Code: c, Text: a.Option("--" + c)))
      .Where(p => p.Text != null)
      .ToDictionary(p => p.Code, p => p.Text!);
    if (a.Option("--from") is not { } from) {
      string key = a.Required(0, "KEY");
      a.AtMost(1);
      return given.Count > 0
        ? [(key, given)]
        : throw new CliUsageException("no text given, as --en TEXT");
    }
    a.AtMost(0);
    if (given.Count > 0)
      throw new CliUsageException("--from takes no text options");
    string name = from == "-" ? "stdin" : from;
    PositionedJson doc;
    try {
      doc = PositionedJson.Parse(
        from == "-"
          ? input.ReadToEnd()
          : File.ReadAllText(Path.GetFullPath(from, folder))
      );
    } catch (Exception e) when (e is FormatException or IOException) {
      throw new CliUsageException($"{name}: {e.Message}");
    }
    CliUsageException Malformed() =>
      new($"{name}: not {{\"key\": {{\"en\": \"text\", ...}}, ...}}");
    if (doc.Root.Kind != JsonKind.Object || doc.Root.Members.Count == 0)
      throw Malformed();
    var items = new List<(string, IReadOnlyDictionary<string, string>)>();
    foreach (JsonMember m in doc.Root.Members) {
      var texts = new Dictionary<string, string>();
      foreach (JsonMember t in m.Value.Members) {
        if (!lang.Codes.Contains(t.Key))
          throw new CliUsageException($"{name}: {m.Key}: no language {t.Key}");
        if (t.Value.Kind != JsonKind.String)
          throw Malformed();
        if (!texts.TryAdd(t.Key, t.Value.Text!))
          throw new CliUsageException($"{name}: {m.Key}: {t.Key} given twice");
      }
      if (texts.Count == 0)
        throw Malformed();
      items.Add((m.Key, texts));
    }
    return items;
  }
}
