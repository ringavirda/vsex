using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Assets;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset set FILE POINTER VALUE|--insert VALUE|--remove</c>.</summary>
internal static class SetVerb {
  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = Args.Parse(
      args,
      new HashSet<string> { "--mod", "--schemas", "--insert" },
      new HashSet<string> { "--remove", "--dry-run", "--code-seen", "--all" }
    );
    string spec = a.Required(0, "FILE");
    string pointer = a.Required(1, "POINTER");
    string? inserted = a.Option("--insert");
    var action =
      a.Flag("--remove") ? ValueAction.Remove
      : inserted != null ? ValueAction.Insert
      : ValueAction.Set;
    if (a.Flag("--remove") && inserted != null)
      throw new CliUsageException("--remove and --insert exclude each other");
    a.AtMost(action == ValueAction.Set ? 3 : 2);
    JToken? value =
      action == ValueAction.Remove
        ? null
        : Value(inserted ?? a.Required(2, "VALUE"));
    if (pointer.Length > 0 && !pointer.StartsWith('/'))
      throw new CliUsageException($"not a pointer: {pointer}");

    Target target = AssetCli.File(spec, a.Option("--mod"), folder);
    string shown = AssetCli.Shown(folder, target.Path);
    AssetEntry? entry = target.Entry;
    int Refuse(string reason) {
      error.WriteLine($"{shown}: {reason}");
      return 1;
    }
    if (entry?.Kind == AssetKind.Lang)
      return Refuse("a lang file is changed with asset lang");
    MadeFiles? made = entry == null ? null : new(target.Folder!, target.Index!);
    if (entry != null && made!.Why(entry, true) is { } why)
      return Refuse(why);

    var edits = new EditSet();
    PositionedJson old = edits.Document(target.Path);
    ValueChange change;
    try {
      change = ValueEdit.Apply(old, pointer, action, value);
    } catch (KeyNotFoundException e) {
      throw new CliUsageException($"{shown}: {e.Message}");
    } catch (ArgumentException e) {
      return Refuse(e.Message);
    }
    if (change.Document.Text == old.Text) {
      output.WriteLine("nothing to change");
      return 0;
    }
    edits.Put(target.Path, change.Document);

    IReadOnlyList<CheckFinding> stood = [];
    List<string> see = [];
    if (entry != null) {
      AssetIndex before = target.Index!;
      AssetIndex after = AssetIndex.Open(
        target.Folder!,
        new Dictionary<string, string> { [target.Path] = change.Document.Text }
      );
      string? schemas = AssetCli.Schemas(
        a.Option("--schemas"),
        target.Folder!,
        folder
      );
      if (schemas == null && AssetCheck.SchemaName(entry.Kind) != null)
        throw new CliUsageException("no schemas found; say --schemas DIR");
      CheckReport Check(AssetIndex index) =>
        AssetCheck.Run(
          index,
          index.Entries.Where(e =>
            e.Kind != AssetKind.Shape || e.FullPath == target.Path
          ),
          schemas,
          e => e.FullPath == target.Path
        );
      stood = Check(before).Findings;
      var added = AssetCheck.New(stood, Check(after).Findings);
      if (added.Count > 0) {
        foreach (CheckFinding f in added)
          error.WriteLine(AssetCli.Line(folder, f));
        return 1;
      }

      var gone = ValueEdit
        .Names(entry.Kind, old)
        .Except(ValueEdit.Names(entry.Kind, change.Document))
        .ToHashSet();
      if (
        !AssetCli.CodeSeen(
          target,
          gone,
          a.Flag("--code-seen"),
          folder,
          error,
          see
        )
      )
        return 1;
      see.AddRange(
        made!
          .BuiltFrom(entry)
          .Select(p =>
            $"built  {AssetCli.Shown(folder, Path.Combine(target.Folder!, p))}"
          )
      );
    }

    if (!a.Flag("--dry-run"))
      edits.Write();
    output.WriteLine(
      $"changed  {shown}  {pointer}  {OneLine(change.Old)} -> {OneLine(change.New)}"
    );
    foreach (CheckFinding f in stood.Where(f => f.File.FullPath == target.Path))
      output.WriteLine("old finding  " + AssetCli.Line(folder, f));
    if (entry == null)
      output.WriteLine("not in a mod: dependents not looked for");
    else
      AssetCli.Dependents(see, a.Flag("--all"), output);
    return 0;
  }

  private static JToken Value(string text) {
    try {
      using var _ = JsonDocument.Parse(text);
    } catch (System.Text.Json.JsonException) {
      throw new CliUsageException($"not JSON: {text}");
    }
    return JsonConvert.DeserializeObject<JToken>(
        text,
        new JsonSerializerSettings {
          DateParseHandling = DateParseHandling.None,
        }
      ) ?? JValue.CreateNull();
  }

  private static string OneLine(string? text) =>
    text == null
      ? "none"
      : string.Join(' ', text.Split('\n').Select(l => l.Trim()));
}
