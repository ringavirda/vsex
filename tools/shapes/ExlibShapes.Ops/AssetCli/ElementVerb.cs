using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset element move|size|add|remove|rename|reparent FILE ...</c>.</summary>
internal static class ElementVerb {
  private const string Usage =
    "usage: asset element {move,size,add,remove,rename,reparent}";

  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) =>
    args switch {
      ["move", .. var rest] => Move(rest, output, error, folder),
      ["size", .. var rest] => Size(rest, output, error, folder),
      ["add", .. var rest] => Add(rest, output, error, folder),
      ["remove", .. var rest] => Remove(rest, output, error, folder),
      ["rename", .. var rest] => Rename(rest, output, error, folder, false),
      ["reparent", .. var rest] => Rename(rest, output, error, folder, true),
      _ => throw new CliUsageException(Usage),
    };

  // rename FILE ELEMENT NEWNAME, or reparent FILE ELEMENT PARENT.
  private static int Rename(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder,
    bool reparent
  ) {
    var (kept, with) = With(args);
    Args a = Parse(kept, [], ["--code-seen"]);
    a.AtMost(3);
    ShapeFile file = ShapeFile.Open(a, folder);
    ShapeElement element = file.Element(a.Required(1, "ELEMENT"));
    string last = a.Required(2, reparent ? "PARENT" : "NEWNAME");
    ShapeElement? parent = null;
    if (reparent)
      parent = last == "/" ? null : file.Element(last);
    else if (
      last.Length == 0
      || last.StartsWith('-')
      || last.Contains('/')
      || last.Contains('*')
    )
      throw new CliUsageException($"not an element name: {last}");

    List<ShapeFile> files = [file];
    List<ElementMove> moves = [];
    foreach (string spec in with) {
      ShapeFile other = new(
        AssetCli.File(spec, a.Option("--mod"), folder),
        folder
      );
      if (files.All(f => f.Target.Path != other.Target.Path))
        files.Add(other);
    }
    foreach (ShapeFile f in files) {
      if (
        f.Target.Entry is not { } entry
        || f.Target.Folder != file.Target.Folder
      ) {
        error.WriteLine(
          $"{f.Shown}: not in {(f == file ? "a mod" : "the mod of " + file.Shown)}, "
            + "its dependents cannot be looked for"
        );
        return 1;
      }
      if (f.Made != null) {
        error.WriteLine($"{f.Shown}: {f.Made}");
        return 1;
      }
      moves.Add(
        new(
          entry,
          f == file ? element : f.At(element.Path),
          f == file || parent == null ? parent : f.At(parent.Path)
        )
      );
    }

    var edits = new EditSet();
    string mod = file.Target.Folder!;
    ElementRenameResult result;
    try {
      result = reparent
        ? ElementRename.Reparent(edits, file.Target.Index!, mod, moves)
        : ElementRename.Rename(edits, file.Target.Index!, mod, moves, last);
    } catch (ArgumentException e) {
      error.WriteLine($"{file.Shown}: {e.Message}");
      return 1;
    }
    if (result.Refusals.Count > 0) {
      foreach (var (path, message) in result.Refusals)
        error.WriteLine($"{AssetCli.Shown(folder, path)}: {message}");
      return 1;
    }
    if (result.Changes.Count == 0) {
      output.WriteLine("nothing to change");
      return 0;
    }
    if (result.Code.Count > 0 && !a.Flag("--code-seen")) {
      foreach (AssetHit hit in result.Code)
        error.WriteLine(
          $"{AssetCli.Shown(folder, hit.File)}:{hit.Line}: C# names what this takes away: {hit.Text}"
        );
      error.WriteLine(
        $"{file.Shown}: C# names what this takes away; --code-seen goes ahead"
      );
      return 1;
    }
    if (!a.Flag("--dry-run"))
      edits.Write();

    List<string> lines =
    [
      .. result.Changes.Select(c =>
        $"changed  {AssetCli.Shown(folder, c.File)}  {c.Change.Pointer}  "
        + $"{OneLine(c.Change.Old)} -> {OneLine(c.Change.New)}"
      ),
      .. result.Built.Select(b =>
        $"built  {AssetCli.Shown(folder, b.File)}  {b.Why}"
      ),
      .. result
        .Code.Concat(result.See)
        .Select(h =>
          $"see  {AssetCli.Shown(folder, h.File)}:{h.Line}  {h.Text}"
        ),
    ];
    AssetCli.Dependents(lines, a.Flag("--all"), output);
    return 0;
  }

  // --with may be given more than once, which Args refuses.
  private static (string[] Kept, List<string> With) With(string[] args) {
    var rest = new List<string>();
    var with = new List<string>();
    for (int i = 0; i < args.Length; i++)
      if (args[i].StartsWith("--with=", StringComparison.Ordinal))
        with.Add(args[i]["--with=".Length..]);
      else if (args[i] != "--with")
        rest.Add(args[i]);
      else if (++i < args.Length)
        with.Add(args[i]);
      else
        throw new CliUsageException("--with needs a value");
    return ([.. rest], with);
  }

  private static int Move(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = Parse(args, ["--by"], []);
    ShapeFile file = ShapeFile.Open(a, folder);
    decimal[] by = Vector(a, "--by");
    var elements = file.Elements(a, 1);
    return file.Finish(
      a,
      output,
      error,
      () => ShapeEdit.Move(file.Document, elements, by)
    );
  }

  private static int Size(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = Parse(args, ["--from", "--to", "--uv"], []);
    a.AtMost(2);
    ShapeFile file = ShapeFile.Open(a, folder);
    var (from, to) = Corners(a);
    bool follow = a.Option("--uv") switch {
      null or "follow" => true,
      "keep" => false,
      string other => throw new CliUsageException(
        $"--uv is follow or keep, not {other}"
      ),
    };
    ShapeElement element = file.Element(a.Required(1, "ELEMENT"));
    return file.Finish(
      a,
      output,
      error,
      () => ShapeEdit.Size(file.Document, element, from, to, follow)
    );
  }

  private static int Add(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = Parse(args, ["--from", "--to", "--like"], []);
    a.AtMost(3);
    ShapeFile file = ShapeFile.Open(a, folder);
    var (from, to) = Corners(a);
    string under = a.Required(1, "PARENT");
    string name = a.Required(2, "NAME");
    if (
      name.Length == 0
      || name.StartsWith('-')
      || name.Contains('/')
      || name.Contains('*')
    )
      throw new CliUsageException($"not an element name: {name}");
    ShapeElement? parent = under == "/" ? null : file.Element(under);
    ShapeElement like = file.Element(
      a.Option("--like") ?? throw new CliUsageException("missing --like")
    );
    return file.Finish(
      a,
      output,
      error,
      () => ShapeEdit.Add(file.Document, parent, name, from, to, like)
    );
  }

  private static int Remove(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = Parse(args, [], ["--code-seen"]);
    ShapeFile file = ShapeFile.Open(a, folder);
    var elements = file.Elements(a, 1);
    var paths = ShapeEdit.Subtrees(file.Document, elements);
    var leaves = paths.Select(p => p[(p.LastIndexOf('/') + 1)..]).ToHashSet();
    var see = new List<string>();
    return file.Finish(
      a,
      output,
      error,
      () => ShapeEdit.Remove(file.Document, elements),
      result => {
        var named = ShapeEdit
          .ClipsNaming(file.Document, leaves)
          .Select(c => $"{file.Shown}:{c.Line}: a clip names {c.Name}")
          .ToList();
        Target target = file.Target;
        if (target.Entry is { } entry)
          named.AddRange(
            AssetRefs
              .ToElements(target.Index!, entry, paths)
              .Select(h =>
                $"{AssetCli.Shown(folder, h.File)}:{h.Line}: names what is removed: {h.Text}"
              )
          );
        if (named.Count > 0) {
          foreach (string line in named.Distinct())
            error.WriteLine(line);
          return false;
        }
        if (target.Entry == null)
          return true;
        var gone = ValueEdit
          .Names(AssetKind.Shape, file.Document)
          .Except(ValueEdit.Names(AssetKind.Shape, result.Document))
          .ToHashSet();
        return AssetCli.CodeSeen(
          target,
          gone,
          a.Flag("--code-seen"),
          folder,
          error,
          see
        );
      },
      see
    );
  }

  internal static Args Parse(string[] args, string[] values, string[] flags) =>
    Args.Parse(
      args,
      new HashSet<string>(values) { "--mod" },
      new HashSet<string>(flags) { "--dry-run", "--all" }
    );

  internal static string OneLine(string? text) =>
    text == null
      ? "none"
      : string.Join(' ', text.Split('\n').Select(l => l.Trim()));

  private static (decimal[] From, decimal[] To) Corners(Args a) {
    decimal[] from = Vector(a, "--from"),
      to = Vector(a, "--to");
    return from.Zip(to).Any(p => p.Second < p.First)
      ? throw new CliUsageException("--to is below --from")
      : (from, to);
  }

  private static decimal[] Vector(Args a, string option) {
    string text =
      a.Option(option) ?? throw new CliUsageException($"missing {option}");
    string[] parts = text.Split(',');
    var values = new decimal[3];
    if (parts.Length != 3)
      throw new CliUsageException($"{option} takes x,y,z, not {text}");
    for (int i = 0; i < 3; i++)
      if (
        !decimal.TryParse(
          parts[i],
          NumberStyles.Float,
          CultureInfo.InvariantCulture,
          out values[i]
        )
      )
        throw new CliUsageException($"{option} takes x,y,z, not {text}");
    return values;
  }
}

// The shape file an element or texture verb edits.
internal sealed class ShapeFile {
  private readonly EditSet _edits = new();

  public string? Made { get; }

  public Target Target { get; }

  public string Shown { get; }

  public PositionedJson Document { get; }

  public ShapeFile(Target target, string folder) {
    Target = target;
    Shown = AssetCli.Shown(folder, target.Path);
    if (target.Entry is { } entry) {
      if (entry.Kind != AssetKind.Shape)
        throw new CliUsageException($"{Shown}: not a shape");
      Made = new MadeFiles(target.Folder!, target.Index!).Why(entry);
    }
    Document = _edits.Document(target.Path);
  }

  public static ShapeFile Open(Args a, string folder) =>
    new(
      AssetCli.File(a.Required(0, "FILE"), a.Option("--mod"), folder),
      folder
    );

  public ShapeElement Element(string name) =>
    ElementAddress.Find(Document, name, Shown);

  // The one element at exactly this path.
  public ShapeElement At(string path) =>
    ShapeElements.Of(Document).Where(e => e.Path == path).ToList() is [var one]
      ? one
      : throw new CliUsageException($"{Shown}: no one element at {path}");

  public IReadOnlyList<ShapeElement> Elements(Args a, int first) {
    a.Required(first, "ELEMENT");
    return [.. a.Positional.Skip(first).Select(Element)];
  }

  // Makes the change, asks allowed, writes unless --dry-run and prints what was done.
  public int Finish(
    Args a,
    TextWriter output,
    TextWriter error,
    Func<ShapeResult> change,
    Func<ShapeResult, bool>? allowed = null,
    IReadOnlyList<string>? see = null
  ) {
    if (Made != null) {
      error.WriteLine($"{Shown}: {Made}");
      return 1;
    }
    ShapeResult result;
    try {
      result = change();
    } catch (ArgumentException e) {
      error.WriteLine($"{Shown}: {e.Message}");
      return 1;
    }
    if (result.Document.Text == Document.Text) {
      output.WriteLine("nothing to change");
      return 0;
    }
    if (allowed?.Invoke(result) == false)
      return 1;
    _edits.Put(Target.Path, result.Document);
    if (!a.Flag("--dry-run"))
      _edits.Write();

    List<string> lines =
    [
      .. result.Changes.Select(c =>
        $"changed  {Shown}  {c.Pointer}  {ElementVerb.OneLine(c.Old)} -> {ElementVerb.OneLine(c.New)}"
      ),
    ];
    if (result.ChildrenShifted > 0)
      lines.Add($"{result.ChildrenShifted} children shifted");
    lines.AddRange(result.UvKept.Select(f => "uv kept  " + f));
    lines.AddRange(see ?? []);
    AssetCli.Dependents(lines, a.Flag("--all"), output);
    if (Target.Entry == null)
      output.WriteLine("not in a mod: dependents not looked for");
    output.WriteLine(
      "not checked for overlaps, gaps or coplanar faces: vsshape check, exmod render"
    );
    return 0;
  }
}
