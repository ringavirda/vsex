using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Assets;

/// <summary>One changed value of a shape.</summary>
/// <param name="Pointer">JSON pointer to the value, or to the element added or removed.</param>
/// <param name="Old">The text before, null for an added one; the name of a removed
/// element.</param>
/// <param name="New">The text after, null for a removed one; the name of an added
/// element.</param>
public sealed record ShapeChange(string Pointer, string? Old, string? New);

/// <summary>A changed shape.</summary>
/// <param name="Document">The new document.</param>
/// <param name="Changes">What changed.</param>
/// <param name="UvKept">Faces, as <c>PATH/face</c>, whose size changed and whose uv was not the
/// old size, so it stayed.</param>
/// <param name="ChildrenShifted">The children moved back to stay where they were.</param>
public sealed record ShapeResult(
  PositionedJson Document,
  IReadOnlyList<ShapeChange> Changes,
  IReadOnlyList<string> UvKept,
  int ChildrenShifted
);

/// <summary>Changes to the elements and textures of a shape that leave every character outside
/// the change as it was. Coordinates are the file's own, in voxels, relative to the parent. A
/// shifted number keeps a decimal point where it had one; a new one has a point where the numbers
/// of its array have.</summary>
public static class ShapeEdit {
  private static readonly string[] Corners = ["from", "to", "rotationOrigin"];

  // What a new element does not take from the one it is like.
  private static readonly string[] NotCopied =
  [
    "children",
    "rotationOrigin",
    "rotationX",
    "rotationY",
    "rotationZ",
    "scaleX",
    "scaleY",
    "scaleZ",
    "stepParentName",
    "attachmentpoints",
  ];

  /// <summary>Shifts <c>from</c>, <c>to</c> and, where present, <c>rotationOrigin</c> of the
  /// elements by <paramref name="by"/> (x, y, z). Their children are relative and stay.</summary>
  /// <exception cref="ArgumentException">One named element holds another.</exception>
  public static ShapeResult Move(
    PositionedJson doc,
    IReadOnlyList<ShapeElement> elements,
    IReadOnlyList<decimal> by
  ) {
    foreach (ShapeElement outer in elements)
      if (elements.FirstOrDefault(e => Below(e, outer)) is { } inner)
        throw new ArgumentException(
          $"{inner.Path} is below {outer.Path}; move one of them"
        );
    var splices = new Splices(doc);
    foreach (ShapeElement element in elements.DistinctBy(e => e.Pointer))
      Shift(splices, element.Value, element.Pointer, by);
    return new(splices.Apply(), splices.Changes, [], 0);
  }

  /// <summary>Gives an element a new <c>from</c> and <c>to</c>. Its <c>rotationOrigin</c> stays;
  /// its children are shifted so that they stay where they were.</summary>
  /// <param name="doc">The shape.</param>
  /// <param name="element">The element.</param>
  /// <param name="from">The low corner.</param>
  /// <param name="to">The high corner.</param>
  /// <param name="followUv">Whether a face drawn at its size takes the new size.</param>
  /// <exception cref="ArgumentException">The element has no <c>from</c> or <c>to</c>, or a followed
  /// uv is larger than the texture.</exception>
  public static ShapeResult Size(
    PositionedJson doc,
    ShapeElement element,
    IReadOnlyList<decimal> from,
    IReadOnlyList<decimal> to,
    bool followUv
  ) {
    var splices = new Splices(doc);
    decimal[] oldFrom = Vector(element, "from"),
      oldTo = Vector(element, "to");
    Set(splices, element.Value.Get("from")!, element.Pointer + "/from", from);
    Set(splices, element.Value.Get("to")!, element.Pointer + "/to", to);

    var kept = new List<string>();
    if (followUv)
      Follow(
        splices,
        doc,
        element.Value,
        element.Pointer,
        element.Path,
        Difference(oldTo, oldFrom),
        Difference(to, from),
        kept
      );

    decimal[] back = Difference(oldFrom, from);
    int shifted = 0;
    if (back.Any(d => d != 0) && element.Value.Get("children") is { } children)
      for (int i = 0; i < children.Items.Count; i++) {
        PositionedValue child = children.Items[i];
        string at = element.Pointer + "/children/" + i;
        Shift(splices, child, at, back);
        if (child.Get("rotationOrigin") == null && Turned(child))
          AddOrigin(splices, child, at, back);
        shifted++;
      }
    return new(splices.Apply(), splices.Changes, kept, shifted);
  }

  /// <summary>Adds an element as the last child of <paramref name="parent"/> with the faces, shade
  /// and flags of <paramref name="like"/>, its uv sized as <see cref="Size"/> follows it, without
  /// rotation or children.</summary>
  /// <param name="doc">The shape.</param>
  /// <param name="parent">The parent; null for the root.</param>
  /// <param name="name">The new element's name.</param>
  /// <param name="from">The low corner.</param>
  /// <param name="to">The high corner.</param>
  /// <param name="like">The element copied.</param>
  /// <exception cref="ArgumentException">A sibling has the name, <paramref name="like"/> has no
  /// <c>from</c> or <c>to</c>, or a followed uv is larger than the texture.</exception>
  public static ShapeResult Add(
    PositionedJson doc,
    ShapeElement? parent,
    string name,
    IReadOnlyList<decimal> from,
    IReadOnlyList<decimal> to,
    ShapeElement like
  ) {
    PositionedValue? list =
      parent == null ? doc.Root.Get("elements") : parent.Value.Get("children");
    if (list?.Items.Any(e => e.Get("name")?.Text == name) == true)
      throw new ArgumentException($"a sibling is already named {name}");
    decimal[] oldSize = Difference(Vector(like, "to"), Vector(like, "from"));

    PositionedJson part = PositionedJson.Parse(
      doc.Text[like.Value.Start..like.Value.End]
    );
    foreach (string member in NotCopied)
      if (part.Root.Get(member) != null)
        part = JsonEdit.RemoveMember(part, "/" + member);
    var splices = new Splices(part);
    splices.Put(part.Root.Get("name")!, JsonConvert.ToString(name));
    Set(splices, part.Root.Get("from")!, "/from", from);
    Set(splices, part.Root.Get("to")!, "/to", to);
    var kept = new List<string>();
    Follow(
      splices,
      doc,
      part.Root,
      "",
      parent == null ? name : parent.Path + "/" + name,
      oldSize,
      Difference(to, from),
      kept
    );
    string fragment = splices.Apply().Text;

    var (added, pointer) = Append(
      doc,
      parent?.Pointer ?? "",
      fragment,
      JsonEdit.LineIndent(doc.Text, like.Value.Start)
    );
    return new(added, [new(pointer, null, name)], kept, 0);
  }

  /// <summary>Moves <paramref name="element"/>, with everything below it, to be the last child
  /// of <paramref name="parent"/>, its <c>from</c>, <c>to</c> and <c>rotationOrigin</c> shifted so
  /// that it stays where it was. The last change is the element's: its old pointer, old path and
  /// new path.</summary>
  /// <param name="doc">The shape.</param>
  /// <param name="element">The element moved.</param>
  /// <param name="parent">The new parent; null for the root.</param>
  /// <exception cref="ArgumentException">The parent is the element or below it, has a child of
  /// that name, or an old or new ancestor is rotated or scaled.</exception>
  public static ShapeResult Reparent(
    PositionedJson doc,
    ShapeElement element,
    ShapeElement? parent
  ) {
    string owner = parent?.Pointer ?? "";
    if (
      parent != null
      && (parent.Pointer == element.Pointer || Below(parent, element))
    )
      throw new ArgumentException(
        $"{parent.Path} is {element.Path} or below it"
      );
    PositionedValue? siblings =
      parent == null ? doc.Root.Get("elements") : parent.Value.Get("children");
    if (siblings?.Items.Any(e => e.Get("name")?.Text == element.Name) == true)
      throw new ArgumentException($"a sibling is already named {element.Name}");

    decimal[] by = Difference(
      Place(doc, Above(element.Pointer)),
      Place(doc, parent == null ? [] : [.. Above(owner), owner])
    );
    var splices = new Splices(doc);
    Shift(splices, element.Value, element.Pointer, by);
    if (
      by.Any(d => d != 0)
      && element.Value.Get("rotationOrigin") == null
      && Turned(element.Value)
    )
      AddOrigin(splices, element.Value, element.Pointer, by);
    PositionedJson shifted = splices.Apply();
    PositionedValue moved = shifted.Find(element.Pointer)!;
    string fragment = shifted.Text[moved.Start..moved.End];
    string pad = JsonEdit.LineIndent(shifted.Text, moved.Start);

    // Taking the element out moves the later items of its array up by one.
    int slash = element.Pointer.LastIndexOf('/');
    string array = element.Pointer[..(slash + 1)];
    if (owner.StartsWith(array, StringComparison.Ordinal)) {
      string[] rest = owner[array.Length..].Split('/', 2);
      int at = int.Parse(rest[0], CultureInfo.InvariantCulture);
      if (
        at
        > int.Parse(
          element.Pointer[(slash + 1)..],
          CultureInfo.InvariantCulture
        )
      )
        rest[0] = (at - 1).ToString(CultureInfo.InvariantCulture);
      owner = array + string.Join('/', rest);
    }
    var (result, _) = Append(
      JsonEdit.RemoveItem(shifted, element.Pointer),
      owner,
      fragment,
      pad
    );
    string now =
      parent == null ? element.Name : parent.Path + "/" + element.Name;
    return new(
      result,
      [.. splices.Changes, new(element.Pointer, element.Path, now)],
      [],
      0
    );
  }

  // The pointers of the elements holding the one at pointer, outermost first.
  private static List<string> Above(string pointer) {
    var above = new List<string>();
    for (
      int at = pointer.IndexOf("/children/", StringComparison.Ordinal);
      at >= 0;
      at = pointer.IndexOf("/children/", at + 1, StringComparison.Ordinal)
    )
      above.Add(pointer[..at]);
    return above;
  }

  private static decimal[] Place(
    PositionedJson doc,
    IReadOnlyList<string> chain
  ) {
    decimal[] place = [0, 0, 0];
    foreach (string pointer in chain) {
      PositionedValue value = doc.Find(pointer)!;
      string name = value.Get("name")?.Text ?? pointer;
      if (Turned(value))
        throw new ArgumentException($"{name} is rotated or scaled");
      decimal[] from = Vector(new(name, name, pointer, value), "from");
      place = [place[0] + from[0], place[1] + from[1], place[2] + from[2]];
    }
    return place;
  }

  // Puts the element text fragment, indented as likePad, at the end of the children of the
  // element at owner, "" for the root. Returns the document and the new element's pointer.
  private static (PositionedJson Document, string Pointer) Append(
    PositionedJson doc,
    string owner,
    string fragment,
    string likePad
  ) {
    PositionedValue? list =
      owner.Length == 0
        ? doc.Root.Get("elements")
        : doc.Find(owner)!.Get("children");
    string At(string pad) => fragment.Replace("\n" + likePad, "\n" + pad);
    string eol = doc.Text.Contains("\r\n") ? "\r\n" : "\n";
    // An array holding only the new element, its opening line indented by pad.
    string Alone(string pad) {
      if (!fragment.Contains('\n'))
        return "[" + fragment + "]";
      string deeper = pad + JsonEdit.Unit(doc.Text);
      return "[" + eol + deeper + At(deeper) + eol + pad + "]";
    }

    string array = owner + (owner.Length == 0 ? "/elements" : "/children");
    int index = list?.Items.Count ?? 0;
    PositionedJson added =
      list == null
        ? JsonEdit.InsertMember(
          doc,
          owner,
          "children",
          new JArray(),
          write: (_, pad) => Alone(pad)
        )
      : index == 0
        ? JsonEdit.SetValue(doc, array, new JArray(), (_, pad) => Alone(pad))
      : JsonEdit.InsertItem(
        doc,
        array,
        index,
        new JObject(),
        (_, pad) => At(pad)
      );
    return (added, array + "/" + index);
  }

  /// <summary>Takes the elements out, each with everything below it.</summary>
  public static ShapeResult Remove(
    PositionedJson doc,
    IReadOnlyList<ShapeElement> elements
  ) {
    var changes = new List<ShapeChange>();
    PositionedJson result = doc;
    // Last first, so that the pointers of those before still hold.
    foreach (
      ShapeElement element in elements
        .DistinctBy(e => e.Pointer)
        .OrderByDescending(e => e.Value.Start)
    ) {
      result = JsonEdit.RemoveItem(result, element.Pointer);
      changes.Insert(0, new(element.Pointer, element.Name, null));
    }
    return new(result, changes, [], 0);
  }

  /// <summary>The paths of the elements and of everything below them.</summary>
  public static IReadOnlyList<string> Subtrees(
    PositionedJson doc,
    IReadOnlyList<ShapeElement> elements
  ) =>
    [
      .. ShapeElements
        .Of(doc)
        .Where(e => elements.Any(o => o.Pointer == e.Pointer || Below(e, o)))
        .Select(e => e.Path),
    ];

  /// <summary>The keyframe entries of the shape's own clips that are keyed by one of
  /// <paramref name="names"/>: each the key and its 1-based line.</summary>
  public static IReadOnlyList<(string Name, int Line)> ClipsNaming(
    PositionedJson doc,
    IReadOnlySet<string> names
  ) =>
    [
      .. (doc.Root.Get("animations")?.Items ?? [])
        .SelectMany(a => a.Get("keyframes")?.Items ?? [])
        .SelectMany(k => k.Get("elements")?.Members ?? [])
        .Where(m => names.Contains(m.Key))
        .Select(m => (m.Key, doc.LineColumn(m.KeyStart).Line)),
    ];

  /// <summary>Puts <paramref name="value"/> under <paramref name="key"/> in the shape's
  /// <c>textures</c>, and with <paramref name="size"/> its width and height under
  /// <c>textureSizes</c>.</summary>
  public static ShapeResult SetTexture(
    PositionedJson doc,
    string key,
    string value,
    (int Width, int Height)? size = null
  ) {
    var changes = new List<ShapeChange>();
    PositionedJson result = Entry(doc, "textures", key, value, changes);
    if (size is { } s)
      result = Entry(
        result,
        "textureSizes",
        key,
        new JArray(s.Width, s.Height),
        changes
      );
    return new(result, changes, [], 0);
  }

  /// <summary>Points faces of the elements at the texture <paramref name="key"/>.</summary>
  /// <param name="doc">The shape.</param>
  /// <param name="elements">The elements.</param>
  /// <param name="key">A key of the shape's <c>textures</c>, without <c>#</c>.</param>
  /// <param name="faces">The face names; every face an element has when null.</param>
  /// <param name="below">Whether everything below the elements is repainted too.</param>
  /// <exception cref="ArgumentException">The table has no such key.</exception>
  public static ShapeResult SetFaces(
    PositionedJson doc,
    IReadOnlyList<ShapeElement> elements,
    string key,
    IReadOnlySet<string>? faces,
    bool below
  ) {
    if (doc.Root.Get("textures")?.Get(key) == null)
      throw new ArgumentException(
        $"the shape's textures have no {key}; add it with `asset texture set`"
      );
    var splices = new Splices(doc);
    string text = JsonConvert.ToString("#" + key);
    foreach (
      ShapeElement element in ShapeElements
        .Of(doc)
        .Where(e =>
          elements.Any(o => o.Pointer == e.Pointer || below && Below(e, o))
        )
    )
      foreach (var face in element.Value.Get("faces")?.Members ?? [])
        if (
          faces?.Contains(face.Key) != false
          && face.Value.Get("texture") is { } texture
          && texture.Text != "#" + key
        )
          splices.Change(
            texture,
            element.Pointer + "/faces/" + face.Key + "/texture",
            text
          );
    return new(splices.Apply(), splices.Changes, [], 0);
  }

  private static PositionedJson Entry(
    PositionedJson doc,
    string table,
    string key,
    JToken value,
    List<ShapeChange> changes
  ) {
    string pointer = JsonEdit.Pointer("/" + table, key);
    PositionedValue? had = doc.Root.Get(table);
    PositionedValue? old = had?.Get(key);
    PositionedJson result =
      had == null
        ? JsonEdit.InsertMember(doc, "", table, new JObject { [key] = value })
      : old == null ? JsonEdit.InsertMember(doc, "/" + table, key, value)
      : JToken.DeepEquals(JToken.Parse(doc.Text[old.Start..old.End]), value)
        ? doc
      : JsonEdit.SetValue(doc, pointer, value);
    if (result.Text != doc.Text) {
      PositionedValue now = result.Find(pointer)!;
      changes.Add(
        new(
          pointer,
          old == null ? null : doc.Text[old.Start..old.End],
          result.Text[now.Start..now.End]
        )
      );
    }
    return result;
  }

  private static bool Below(ShapeElement element, ShapeElement outer) =>
    element.Pointer.StartsWith(outer.Pointer + "/", StringComparison.Ordinal);

  private static bool Turned(PositionedValue element) =>
    element.Members.Any(m =>
      m.Key.StartsWith("rotation", StringComparison.Ordinal)
        && m.Key != "rotationOrigin"
        && Number(m.Value) != 0
      || m.Key.StartsWith("scale", StringComparison.Ordinal)
        && Number(m.Value) != 1
    );

  private static decimal Number(PositionedValue value) =>
    decimal.Parse(
      value.Text!,
      NumberStyles.Float,
      CultureInfo.InvariantCulture
    );

  private static string Text(decimal value, bool point) {
    // The division drops the trailing zeros.
    string text = (value / 1.000000000000000000000000000000m).ToString(
      CultureInfo.InvariantCulture
    );
    return point && !text.Contains('.') ? text + ".0" : text;
  }

  private static decimal[] Vector(ShapeElement element, string member) =>
    element.Value.Get(member) is { Items.Count: 3 } value
      ? [.. value.Items.Select(Number)]
      : throw new ArgumentException($"{element.Path} has no {member}");

  private static decimal[] Difference(
    IReadOnlyList<decimal> a,
    IReadOnlyList<decimal> b
  ) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

  private static void Shift(
    Splices splices,
    PositionedValue element,
    string pointer,
    IReadOnlyList<decimal> by
  ) {
    foreach (string member in Corners) {
      if (element.Get(member) is not { Items.Count: 3 } value)
        continue;
      splices.Vector(
        value,
        pointer + "/" + member,
        (i, item) =>
          by[i] == 0
            ? null
            : Text(Number(item) + by[i], item.Text!.Contains('.'))
      );
    }
  }

  private static void Set(
    Splices splices,
    PositionedValue array,
    string pointer,
    IReadOnlyList<decimal> values
  ) {
    bool point = array.Items.Any(i => i.Text!.Contains('.'));
    splices.Vector(
      array,
      pointer,
      (i, item) => Number(item) == values[i] ? null : Text(values[i], point)
    );
  }

  private static void AddOrigin(
    Splices splices,
    PositionedValue child,
    string pointer,
    IReadOnlyList<decimal> origin
  ) {
    PositionedValue to = child.Get("to")!;
    bool point = to.Items.Any(i => i.Text!.Contains('.'));
    string text =
      "[" + string.Join(", ", origin.Select(v => Text(v, point))) + "]";
    splices.Add(pointer, "rotationOrigin", text, "to");
    splices.Changes.Add(new(pointer + "/rotationOrigin", null, text));
  }

  private static void Follow(
    Splices splices,
    PositionedJson shape,
    PositionedValue element,
    string pointer,
    string path,
    decimal[] oldSize,
    decimal[] newSize,
    List<string> kept
  ) {
    (decimal, decimal) texture = (
      shape.Root.Get("textureWidth") is { } w ? Number(w) : 16,
      shape.Root.Get("textureHeight") is { } h ? Number(h) : 16
    );
    foreach (var face in element.Get("faces")?.Members ?? []) {
      var old = FaceUv.Size(face.Key, oldSize);
      var now = FaceUv.Size(face.Key, newSize);
      if (old == now || face.Value.Get("uv") is not { Items.Count: 4 } uv)
        continue;
      int rotation = face.Value.Get("rotation") is { } r ? (int)Number(r) : 0;
      decimal[]? follow = FaceUv.Follow(
        [.. uv.Items.Select(Number)],
        rotation,
        old,
        now,
        texture
      );
      if (follow == null)
        kept.Add(path + "/" + face.Key);
      else
        Set(splices, uv, pointer + "/faces/" + face.Key + "/uv", follow);
    }
  }

  // Replacements of stretches of one document, applied together.
  private sealed class Splices(PositionedJson doc) {
    private readonly List<(int Start, int End, string Text)> _list = [];
    private readonly List<(
      string Pointer,
      string Key,
      string Text,
      string AfterKey
    )> _members = [];

    public List<ShapeChange> Changes { get; } = [];

    public void Put(PositionedValue value, string text) =>
      _list.Add((value.Start, value.End, text));

    // A new member of the object at pointer, after the member afterKey.
    public void Add(string pointer, string key, string text, string afterKey) =>
      _members.Add((pointer, key, text, afterKey));

    public void Change(PositionedValue value, string pointer, string text) {
      Put(value, text);
      Changes.Add(new(pointer, doc.Text[value.Start..value.End], text));
    }

    // One change for the array, its items replaced where the function gives a text.
    public void Vector(
      PositionedValue array,
      string pointer,
      Func<int, PositionedValue, string?> item
    ) {
      var old = new List<string>();
      var now = new List<string>();
      bool changed = false;
      for (int i = 0; i < array.Items.Count; i++) {
        PositionedValue value = array.Items[i];
        string? text = item(i, value);
        old.Add(value.Text!);
        now.Add(text ?? value.Text!);
        if (text == null)
          continue;
        Put(value, text);
        changed = true;
      }
      if (changed)
        Changes.Add(
          new(
            pointer,
            "[" + string.Join(", ", old) + "]",
            "[" + string.Join(", ", now) + "]"
          )
        );
    }

    public PositionedJson Apply() {
      string text = doc.Text;
      foreach (var s in _list.OrderByDescending(s => s.Start))
        text = string.Concat(
          text.AsSpan(0, s.Start),
          s.Text,
          text.AsSpan(s.End)
        );
      PositionedJson changed = PositionedJson.Parse(text);
      foreach (var m in _members)
        changed = JsonEdit.InsertMember(
          changed,
          m.Pointer,
          m.Key,
          JValue.CreateNull(),
          m.AfterKey,
          (_, _) => m.Text
        );
      return changed;
    }
  }
}
