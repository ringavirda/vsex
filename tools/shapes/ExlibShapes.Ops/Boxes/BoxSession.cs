using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>The open document of one block with its undo and redo journal and the text it was last saved as: the cells of
/// the layout file its golden names. A block whose golden names none is read-only.</summary>
public sealed class BoxSession {
  private readonly Stack<BoxDoc> undo = new();
  private readonly Stack<BoxDoc> redo = new();
  private string savedText;
  private BoxDoc savedDoc;
  private DateTime? draftSince;
  private readonly string goldenPath;
  private readonly string goldenSeen;
  private string? layoutSeen;
  private readonly AssetFile? layoutFile;
  private readonly JObject? written;

  /// <summary>The sheet the document was opened from.</summary>
  public Sheet Sheet { get; }

  /// <summary>The layout file the document is read from and saved to; null for a block with none.</summary>
  public string? LayoutPath => layoutFile?.Path;

  /// <summary>The other types of the golden's <c>attributesByType</c> that name the same layout file, and so change
  /// with it; empty when the block has none or no layout file.</summary>
  public IReadOnlyList<string> SharedWith { get; }

  /// <summary>The draft file, under the checkout's <c>.exmod/boxes</c>: the layout with the document's cells, written
  /// after every change that leaves the document dirty and removed when it is clean, so an edit survives a server that
  /// stops before Save; null for a block with no layout file.</summary>
  public string? DraftPath { get; }

  /// <summary>The layout file's shape element paths by control id; empty for a block with no layout file.</summary>
  public IReadOnlyDictionary<string, string[]> Elements { get; }

  /// <summary>The refits the golden's construction declares, with what the layout file draws at each stage; empty for
  /// a block with no layout file.</summary>
  public IReadOnlyList<MachineRefit> Refits { get; }

  /// <summary>The document now.</summary>
  public BoxDoc Doc { get; private set; }

  /// <summary>True when the document holds other cells than the layout file.</summary>
  public bool Dirty => LayoutDoc.Snapshot(Doc) != savedText;

  /// <summary>The offsets of the cells whose pinned boxes differ from the saved layout file.</summary>
  public IReadOnlyList<int[]> UnsavedCells =>
    [
      .. Doc
        .Cells.Select((c, i) => (Cell: c, Saved: savedDoc.Cells[i]))
        .Where(p => CellText(p.Cell) != CellText(p.Saved))
        .Select(p => new[] { p.Cell.X, p.Cell.Y, p.Cell.Z }),
    ];

  /// <summary>When the draft file was first written for the edits now unsaved, in UTC; for a draft left by an earlier
  /// session the time it was last written. Null when no draft exists.</summary>
  public DateTime? DraftSince => draftSince;

  private string CellText(Cell c) =>
    LayoutDoc
      .CellJson(c, Doc.Stages ?? [])
      .ToString(Newtonsoft.Json.Formatting.None);

  /// <summary>True when an undo is possible.</summary>
  public bool CanUndo => undo.Count > 0;

  /// <summary>True when a redo is possible.</summary>
  public bool CanRedo => redo.Count > 0;

  internal BoxSession(
    Sheet sheet,
    BoxDoc doc,
    string goldenPath,
    string goldenSeen,
    IReadOnlyDictionary<string, string[]>? elements = null,
    AssetFile? layoutFile = null,
    JObject? written = null,
    IReadOnlyList<string>? sharedWith = null,
    string? draftPath = null,
    IReadOnlyList<MachineRefit>? refits = null
  ) {
    Refits = refits ?? [];
    this.layoutFile = layoutFile;
    this.written = written;
    this.goldenPath = goldenPath;
    this.goldenSeen = goldenSeen;
    layoutSeen = layoutFile?.Document.Text;
    DraftPath = draftPath;
    SharedWith = sharedWith ?? [];
    Elements = elements ?? new Dictionary<string, string[]>();
    Sheet = sheet;
    Doc = doc;
    savedDoc = doc;
    savedText = LayoutDoc.Snapshot(doc);
  }

  /// <summary>Runs an op, or undo or redo, journals it and keeps the draft file.</summary>
  /// <param name="op">An op of <see cref="BoxOps.Apply"/>, or undo, redo or revert (the document back to the saved
  /// layout file, as one undo step).</param>
  /// <param name="args">The op's arguments.</param>
  /// <param name="refit">The refit stage edited, by its layout name: a box the op adds stands from it, and an op that
  /// changes a box of the base or of another refit is refused, but for the stage of this refit such a box is gone
  /// from. An added box that can be selected and names no control takes the one control the refit's other boxes in its
  /// cell belong to, when that control is built at the stage. Null edits any box, and an added one stands from the
  /// first stage. Undo, redo and revert take no account of it.</param>
  /// <returns>The cell the op changed, null when it changed none.</returns>
  /// <exception cref="BoxOpException">The op is refused; the document and the journal are unchanged.</exception>
  public int[]? Apply(string op, JObject args, string? refit = null) {
    int[]? changed = Run(op, args, refit);
    KeepDraft();
    return changed;
  }

  /// <summary>Seeds every unpinned cell with <see cref="CoarseSeed"/> as one undo step, into the draft; the layout file is
  /// written only by <see cref="Save"/>.</summary>
  /// <param name="drawn">The drawn elements of the finished stage.</param>
  /// <exception cref="BoxOpException">The document is read-only.</exception>
  public void Seed(IReadOnlyList<DrawnPiece> drawn) {
    OpResult r = CoarseSeed.Apply(Doc, Elements, drawn);
    undo.Push(Doc);
    redo.Clear();
    Doc = r.Doc;
    KeepDraft();
  }

  private void KeepDraft() {
    if (DraftPath == null)
      return;
    if (!Dirty) {
      if (File.Exists(DraftPath))
        File.Delete(DraftPath);
      draftSince = null;
      return;
    }
    Directory.CreateDirectory(Path.GetDirectoryName(DraftPath)!);
    AtomicFile.WriteAllText(DraftPath, DraftText());
    draftSince ??= DateTime.UtcNow;
  }

  private string DraftText() {
    JObject layout = JObject.Parse(
      layoutFile!.Document.Text,
      new JsonLoadSettings { CommentHandling = CommentHandling.Ignore }
    );
    var cells = (JArray)layout["cells"]!;
    foreach (Cell cell in Doc.Cells) {
      JToken was = cells.First(c =>
        (int)c["at"]![0]! == cell.X
        && (int)c["at"]![1]! == cell.Y
        && (int)c["at"]![2]! == cell.Z
      );
      was.Replace(LayoutDoc.CellJson(cell, Doc.Stages ?? [], (JObject)was));
    }
    return layout.ToString(Newtonsoft.Json.Formatting.Indented);
  }

  private int[]? Run(string op, JObject args, string? refit) {
    if (Doc.ReadOnly && op is "undo" or "redo" or "revert")
      throw new BoxOpException($"{Doc.Machine} is read-only");
    switch (op) {
      case "undo": {
        if (undo.Count == 0)
          throw new BoxOpException("nothing to undo");
        redo.Push(Doc);
        Doc = undo.Pop();
        return null;
      }
      case "redo": {
        if (redo.Count == 0)
          throw new BoxOpException("nothing to redo");
        undo.Push(Doc);
        Doc = redo.Pop();
        return null;
      }
      case "revert": {
        undo.Push(Doc);
        redo.Clear();
        Doc = savedDoc;
        return null;
      }
      default: {
        OpResult r = BoxOps.Apply(Doc, op, args);
        if (refit != null)
          r = r with { Doc = OfRefit(r.Doc, refit) };
        undo.Push(Doc);
        redo.Clear();
        Doc = r.Doc;
        return r.Changed;
      }
    }
  }

  // The document after an op on the boxes of the refit whose stage is named.
  private BoxDoc OfRefit(BoxDoc after, string stage) {
    MachineRefit refit =
      Refits.FirstOrDefault(r => r.Stages.Any(s => s.Name == stage))
      ?? throw new BoxOpException($"the block has no refit stage {stage}");
    int at = refit.Stages.First(s => s.Name == stage).Index;
    HashSet<int> own = [.. refit.Stages.Select(s => s.Index)];
    var cells = after.Cells.ToBuilder();
    for (int i = 0; i < cells.Count; i++) {
      Cell cell = cells[i];
      int had = Doc.IndexOf(cell.X, cell.Y, cell.Z);
      if (ReferenceEquals(cell, Doc.Cells[had]))
        continue;
      Dictionary<string, DocBox> before = BoxOps
        .Pin(Doc.Cells[had])
        .Boxes.ToDictionary(b => b.Uid);
      Dictionary<string, DocBox> now = BoxOps
        .Pin(cell)
        .Boxes.ToDictionary(b => b.Uid);
      Cell was = Doc.Cells[had];
      bool OwnUntil(DocBox b) => b.Until is not { } u || own.Contains(u);
      foreach (DocBox b in before.Values)
        if (
          !own.Contains(b.Stage)
          && !(BoxDoes.IsRecord(was, b) && !now.ContainsKey(b.Uid))
          && !(
            now.TryGetValue(b.Uid, out DocBox? kept)
            && (
              Same(b, kept)
              || OwnUntil(b)
                && OwnUntil(kept)
                && Same(b with { Until = kept.Until }, kept)
            )
          )
        )
          throw new BoxOpException(
            $"the box is no part of {refit.Name}; press off to edit it, or set the stage it is gone from"
          );
      if (
        cell.Boxes.Any(b =>
          b.Kind == BoxKind.Door && !before.ContainsKey(b.Uid)
        )
      )
        throw new BoxOpException(BoxOps.DoorStands);
      bool Added(DocBox b) =>
        !before.ContainsKey(b.Uid) && !own.Contains(b.Stage);
      string? control = ControlOf(
        now.Values.Where(b =>
          before.ContainsKey(b.Uid) && own.Contains(b.Stage)
        ),
        at
      );
      cells[i] = cell with {
        Boxes = cell.Boxes.ConvertAll(b =>
          Added(BoxDoes.Copied(cell, b))
            ? Bound(b, control) with {
              Stage = at,
              Until = null,
            }
            : b
        ),
      };
    }
    return after with { Cells = cells.ToImmutable() };
  }

  // The one control the boxes belong to; null when they have none or several, or when it is not built at the stage.
  private string? ControlOf(IEnumerable<DocBox> boxes, int stage) {
    string[] ids =
    [
      .. boxes.Select(b => b.Control).OfType<string>().Distinct(),
    ];
    return
      ids.Length == 1
      && Doc.Controls.Any(c => c.Id == ids[0] && c.Stage <= stage)
      ? ids[0]
      : null;
  }

  private static DocBox Bound(DocBox b, string? control) =>
    control == null || b.Control != null || !BoxDoes.Selects(b)
      ? b
      : b with {
        Kind = b.Kind == BoxKind.Selection ? BoxKind.Control : b.Kind,
        Control = control,
      };

  private static bool Same(DocBox a, DocBox b) =>
    a with { Box = b.Box } == b && a.Box.SequenceEqual(b.Box);

  internal bool SourceChanged =>
    !File.Exists(goldenPath)
    || File.ReadAllText(goldenPath) != goldenSeen
    || (
      layoutFile != null
      && (
        !File.Exists(layoutFile.Path)
        || File.ReadAllText(layoutFile.Path) != layoutSeen
      )
    );

  internal void Restore(BoxDoc draft, DateTime written) {
    Doc = draft;
    draftSince = written;
  }

  /// <summary>Writes the layout file in place: the cells that differ from the saved document are put into it and
  /// nothing else of the file changes.</summary>
  /// <returns>The path and the number of lines of the new file the old file does not have.</returns>
  /// <exception cref="BoxOpException">The document is read-only, the layout file changed on disk since the session read
  /// it or last saved it, or the result is not a valid layout for the golden (the message names the field and the
  /// reason); nothing is written.</exception>
  public (string Path, int Changed) Save() {
    if (layoutFile == null || Doc.ReadOnly)
      throw new BoxOpException(
        $"{Doc.Machine} is read-only"
          + (Sheet.ReadOnly == null ? "" : ": " + Sheet.ReadOnly)
      );
    AssetFile file = layoutFile;
    var layout = JObject.Parse(
      file.Document.Text,
      new JsonLoadSettings { CommentHandling = CommentHandling.Ignore }
    );
    var cells = (JArray)layout["cells"]!;
    for (int i = 0; i < Doc.Cells.Count; i++) {
      Cell cell = Doc.Cells[i];
      if (CellText(cell) == CellText(savedDoc.Cells[i]))
        continue;
      JToken was = cells.First(c =>
        (int)c["at"]![0]! == cell.X
        && (int)c["at"]![1]! == cell.Y
        && (int)c["at"]![2]! == cell.Z
      );
      if (
        CellText(cell with { AttachFaces = savedDoc.Cells[i].AttachFaces })
        == CellText(savedDoc.Cells[i])
      )
        LayoutDoc.PutFaces((JObject)was, cell.AttachFaces);
      else
        was.Replace(LayoutDoc.CellJson(cell, Doc.Stages ?? [], (JObject)was));
    }
    string old = file.Document.Text;
    string text = LayoutPatch.Apply(file.Document, layout);
    if (text == old)
      return (file.Path, 0);
    try {
      DefinitionLayouts.Resolved(written!, goldenPath, Sheet.Type, text);
    } catch (LayoutFileException e) {
      throw new BoxOpException(e.Message);
    }
    try {
      AssetWriter.Write(file, PositionedJson.Parse(text));
    } catch (AssetChangedException) {
      throw new BoxOpException(
        "The layout file changed on disk; reopen the machine"
      );
    }
    layoutSeen = text;
    savedText = LayoutDoc.Snapshot(Doc);
    savedDoc = Doc;
    KeepDraft();
    List<string> before = [.. old.Split('\n')];
    int changed = 0;
    foreach (string line in text.Split('\n'))
      if (!before.Remove(line))
        changed++;
    return (file.Path, changed);
  }
}

/// <summary>The checkouts the box editor reads and the sessions it has open.</summary>
public sealed class BoxProject {
  private readonly Dictionary<string, BoxSession> open = [];
  private readonly string root;

  /// <summary>Names the checkout.</summary>
  /// <param name="root">The checkout that holds <c>mods/</c>; unsaved edits are kept under its
  /// <c>.exmod</c> folder.</param>
  public BoxProject(string root) {
    this.root = root;
  }

  /// <summary>The codes that have a box sheet in the <c>boxsheets</c> folder
  /// <see cref="TestData"/> finds in a mod's tests, sorted.</summary>
  public IReadOnlyList<string> Machines() {
    string mods = Path.Combine(root, "mods");
    if (!Directory.Exists(mods))
      return [];
    return
    [
      .. Directory
        .EnumerateDirectories(mods)
        .Select(SheetFolder)
        .OfType<string>()
        .SelectMany(d => Directory.EnumerateFiles(d, "*.json"))
        .Select(f => Path.GetFileNameWithoutExtension(f))
        .Order(StringComparer.Ordinal),
    ];
  }

  /// <summary>The session of a block, opened on first use: the cells of the layout file its golden names, or of the
  /// draft file when one is left from a session that stopped before Save, which opens dirty. A block with no layout
  /// file opens on the golden's cells, read-only.</summary>
  /// <returns>Null when no sheet has the code.</returns>
  /// <exception cref="InvalidDataException">The golden is malformed.</exception>
  /// <exception cref="LayoutFileException">The layout file the golden names is missing or invalid.</exception>
  /// <remarks>An open session that is not dirty is opened again when its golden or its layout file changed on disk; a
  /// dirty one is kept, and its Save refuses while the layout file differs from the one it read.</remarks>
  public BoxSession? Open(string code) {
    if (open.TryGetValue(code, out BoxSession? have)) {
      if (have.Dirty || !have.SourceChanged)
        return have;
      open.Remove(code);
    }
    string? file = SheetFile(code);
    if (file == null || code.Contains('/') || code.Contains('\\'))
      return null;
    Sheet sheet = Sheet.Read(file);
    string goldenPath = Path.Combine(root, sheet.Golden);
    string goldenText = File.ReadAllText(goldenPath);
    JObject written = JObject.Parse(goldenText);
    JObject golden = DefinitionLayouts.Resolved(
      written,
      goldenPath,
      sheet.Type
    );
    string? layout = DefinitionLayouts.FileOf(written, goldenPath, sheet.Type);
    return open[code] =
      layout == null
        ? new BoxSession(
          sheet,
          BoxDoc.FromGolden(golden, sheet, Words(sheet)),
          goldenPath,
          goldenText
        )
        : OpenLayout(sheet, written, goldenPath, goldenText, layout);
  }

  private BoxSession OpenLayout(
    Sheet sheet,
    JObject written,
    string goldenPath,
    string goldenText,
    string layout
  ) {
    AssetFile file = AssetWriter.Read(layout);
    JObject read = JObject.Parse(
      file.Document.Text,
      new JsonLoadSettings { CommentHandling = CommentHandling.Ignore }
    );
    BoxDoc doc = LayoutDoc.Read(read, sheet, Words(sheet));
    string[] types = written["attributesByType"] is JObject byType
      ?
      [
        .. byType
          .Properties()
          .Select(p => p.Name)
          .Where(t =>
            t != sheet.Type
            && DefinitionLayouts.FileOf(written, goldenPath, t) == layout
          ),
      ]
      : [];
    var session = new BoxSession(
      sheet,
      doc,
      goldenPath,
      goldenText,
      ControlElements(read),
      file,
      written,
      types,
      Path.Combine(
        root,
        ".exmod",
        "boxes",
        Path.GetFileName(ModOf(sheet)),
        sheet.Code + ".layout.draft.json"
      ),
      RefitsOf(DefinitionLayouts.StagesOf(written, sheet.Type), read)
    );
    if (File.Exists(session.DraftPath))
      session.Restore(
        LayoutDoc.Read(
          JObject.Parse(File.ReadAllText(session.DraftPath)),
          sheet,
          Words(sheet)
        ),
        File.GetLastWriteTimeUtc(session.DraftPath)
      );
    return session;
  }

  private static List<MachineRefit> RefitsOf(JArray? stages, JObject layout) {
    List<JToken> drawn = [.. (JArray?)layout["stages"] ?? []];
    static string[] Paths(JToken? list) =>
      [.. (list as JArray ?? []).Select(p => (string)p!)];
    return
    [
      .. DefinitionLayouts
        .RefitsOf(stages)
        .Select(r => new MachineRefit(
          (string)r["name"]!,
          (string?)r["slot"] ?? (string)r["name"]!,
          (string?)r["need"],
          [
            .. drawn
              .Select((s, i) => (Stage: s, Name: (string)s["name"]!, Index: i))
              .Where(s =>
                DefinitionLayouts.RefitOf(s.Name) == (string)r["name"]!
              )
              .Select(s => new RefitStage(
                s.Name,
                s.Index,
                Paths(s.Stage["elements"]),
                Paths(s.Stage["removes"])
              )),
          ]
        )),
    ];
  }

  private string? SheetFile(string code) {
    string mods = Path.Combine(root, "mods");
    return Directory.Exists(mods)
      ? Directory
        .EnumerateDirectories(mods)
        .Select(SheetFolder)
        .OfType<string>()
        .Select(d => Path.Combine(d, code + ".json"))
        .FirstOrDefault(File.Exists)
      : null;
  }

  private static string? SheetFolder(string mod) =>
    TestData.Folder(Path.Combine(mod, "tests"), "boxsheets");

  // The mods/NAME folder that holds the sheet.
  private string ModOf(Sheet sheet) {
    string mods = Path.GetFullPath(Path.Combine(root, "mods"));
    string file = Path.GetRelativePath(mods, SheetFile(sheet.Code)!);
    return Path.Combine(mods, file.Split(Path.DirectorySeparatorChar)[0]);
  }

  private static Dictionary<string, string[]> ControlElements(JObject layout) =>
    ((JArray?)layout["controls"] ?? [])
      .Where(c => c["elements"] != null)
      .ToDictionary(
        c => (string)c["id"]!,
        c => c["elements"]!.Select(v => (string)v!).ToArray()
      );

  // The lang keys handbook-control-<block code>-<control id> of the sheet's mod.
  private Dictionary<string, string> Words(Sheet sheet) {
    string mod = ModOf(sheet);
    string lang = Path.Combine(
      mod,
      "assets",
      Path.GetFileName(mod),
      "lang",
      "en.json"
    );
    if (!File.Exists(lang))
      return [];
    string prefix = $"handbook-control-{sheet.Code}-";
    return JObject
      .Parse(File.ReadAllText(lang))
      .Properties()
      .Where(p => p.Name.StartsWith(prefix, StringComparison.Ordinal))
      .ToDictionary(p => p.Name[prefix.Length..], p => (string)p.Value!);
  }
}
