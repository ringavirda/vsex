using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>The block-entity trees under <c>Migrations/&lt;release&gt;</c>, a folder for the alpha and one for each
/// released version: one file a class key, each an array of saves in the key structure that release writes. The
/// alpha's values are invented, a later release's are recorded from its setups. A tree's keys carry their
/// attribute type as <see cref="TreeKeys.Of"/> spells it, a nested tree has none, a stack is held by
/// its code and a byte array as text, or as base64 behind <c>base64:</c>.</summary>
/// <remarks>A <c>made-</c> file of the alpha holds states no saved world of it was found to hold; one of a later
/// release is that release's own save of a machine set to a state its setups never reach.</remarks>
internal static class AlphaTrees {
  private const string Made = "made-";
  private const string Base64 = "base64:";

  /// <summary>One saved block entity.</summary>
  /// <param name="Release">The folder of the release that wrote it.</param>
  /// <param name="Name">The file name and the save's index in it, behind the folder's for any release but the
  /// alpha.</param>
  /// <param name="Class">The block-entity class key.</param>
  /// <param name="Block">The code of the block it stands in.</param>
  /// <param name="Beside">Offset from the entity, as "x y z", to the code of a block standing
  /// there.</param>
  /// <param name="Entities">Offset from the entity, as "x y z", to the tree of the block entity there: of the block
  /// <paramref name="Beside"/> names, a structure filler where it names none.</param>
  /// <param name="Tree">The tree as the file spells it.</param>
  internal sealed record Saved(
    string Release,
    string Name,
    string Class,
    string Block,
    IReadOnlyDictionary<string, string> Beside,
    IReadOnlyDictionary<string, JObject> Entities,
    JObject Tree
  );

  /// <summary>The folder of the alpha's saves.</summary>
  internal const string Alpha = "alpha";

  /// <summary>Every saved tree, the alpha's first, then by release and file name.</summary>
  internal static IReadOnlyList<Saved> All { get; } = Read();

  /// <summary>The folder that holds the saves of a history file: its own name, or the iiex version it
  /// ends with, for a version keeps its saves whichever library it was packed with.</summary>
  /// <param name="history">The history file, with or without its folder.</param>
  internal static string ReleaseOf(string history) =>
    Path.GetFileNameWithoutExtension(history).Split('_')[^1];

  private static List<Saved> Read() =>
    [
      .. Directory
        .GetDirectories(
          Path.Combine(RepoPaths.Mod("iiex"), "tests", "Saves", "Migrations")
        )
        .Select(dir => Path.GetFileName(dir))
        .OrderBy(release => release != Alpha)
        .ThenBy(release => release, StringComparer.Ordinal)
        .SelectMany(ReadRelease),
    ];

  private static List<Saved> ReadRelease(string release) {
    string dir = Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Saves",
      "Migrations",
      release
    );
    string prefix = release == Alpha ? "" : $"{release}/";
    var saves = new List<Saved>();
    foreach (
      string file in Directory
        .GetFiles(dir, "*.json")
        .Order(StringComparer.Ordinal)
    ) {
      string name = Path.GetFileNameWithoutExtension(file);
      string key = name.StartsWith(Made, StringComparison.Ordinal)
        ? name[Made.Length..]
        : name;
      int index = 0;
      foreach (JToken save in JArray.Parse(File.ReadAllText(file)))
        saves.Add(
          new Saved(
            release,
            $"{prefix}{name} {index++}",
            key,
            (string)save["block"]!,
            save["beside"]?.ToObject<Dictionary<string, string>>() ?? [],
            save["entities"]?.ToObject<Dictionary<string, JObject>>() ?? [],
            (JObject)save["tree"]!
          )
        );
    }
    return saves;
  }

  /// <summary>Class key to every tree key its saves hold, as <see cref="TreeKeys.Of"/> spells
  /// them.</summary>
  /// <param name="release">The release whose saves are read; null reads them all.</param>
  internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Keys(
    string? release = null
  ) =>
    All.Where(s => release == null || s.Release == release)
      .GroupBy(s => s.Class)
      .ToDictionary(
        g => g.Key,
        g =>
          (IReadOnlyList<string>)
            [.. g.SelectMany(s => KeysOf(s.Tree, "")).Distinct()]
      );

  private static IEnumerable<string> KeysOf(JObject tree, string prefix) =>
    tree.Properties()
      .SelectMany(p =>
        TagOf(p) >= 0
          ? [prefix + p.Name]
          : KeysOf((JObject)p.Value, prefix + p.Name + "/")
      );

  // Where a property's attribute type begins, at its colon; -1 for a nested tree, whose name may be a code.
  private static int TagOf(JProperty entry) =>
    entry.Value is JObject
    && !entry.Name.EndsWith(":itemstack", StringComparison.Ordinal)
      ? -1
      : entry.Name.LastIndexOf(':');

  /// <summary>Builds the tree a file spells, its stacks resolved by code in
  /// <paramref name="world"/>.</summary>
  /// <exception cref="InvalidOperationException">A stack names a code the world does not hold, or a
  /// key an attribute type no save uses.</exception>
  internal static TreeAttribute Build(JObject json, IWorldAccessor world) {
    var tree = new TreeAttribute();
    foreach (JProperty entry in json.Properties()) {
      int tag = TagOf(entry);
      if (tag < 0)
        tree[entry.Name] = Build((JObject)entry.Value, world);
      else
        tree[entry.Name[..tag]] = Value(
          entry.Name[(tag + 1)..],
          entry.Value,
          world
        );
    }
    return tree;
  }

  private static IAttribute Value(
    string type,
    JToken value,
    IWorldAccessor world
  ) =>
    type switch {
      "int" => new IntAttribute((int)value),
      "long" => new LongAttribute((long)value),
      "float" => new FloatAttribute((float)value),
      "double" => new DoubleAttribute((double)value),
      "bool" => new BoolAttribute((bool)value),
      "string" => new StringAttribute((string)value!),
      "bytearray" => new ByteArrayAttribute(Bytes((string)value!)),
      "intarray" => new IntArrayAttribute(value.ToObject<int[]>()),
      "floatarray" => new FloatArrayAttribute(value.ToObject<float[]>()),
      "stringarray" => new StringArrayAttribute(value.ToObject<string[]>()),
      "treearray" => new TreeArrayAttribute([
        .. value.Select(tree => Build((JObject)tree, world)),
      ]),
      "itemstack" => new ItemstackAttribute(Stack(value, world)),
      _ => throw new InvalidOperationException($"no attribute type {type}"),
    };

  private static byte[] Bytes(string text) =>
    text.StartsWith(Base64, StringComparison.Ordinal)
      ? Convert.FromBase64String(text[Base64.Length..])
      : Encoding.UTF8.GetBytes(text);

  private static ItemStack? Stack(JToken value, IWorldAccessor world) {
    if (value is not JObject json)
      return null;
    bool block = json["block"] != null;
    var code = new AssetLocation((string)(json["block"] ?? json["item"])!);
    CollectibleObject held =
      (block ? world.GetBlock(code) : (CollectibleObject?)world.GetItem(code))
      ?? throw new InvalidOperationException($"no stack of {code}");
    return new ItemStack(held, (int)json["size"]!) {
      Attributes = Build((JObject?)json["attributes"] ?? [], world),
    };
  }

  /// <summary>Every value <paramref name="tree"/> holds as text, by its key as
  /// <see cref="TreeKeys.Of"/> spells it. A stack reads as its code, size and attributes; an id never
  /// shows.</summary>
  internal static IReadOnlyDictionary<string, string> Values(
    ITreeAttribute tree
  ) {
    var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
    Collect(tree, "", values);
    return values;
  }

  private static void Collect(
    ITreeAttribute tree,
    string prefix,
    SortedDictionary<string, string> into
  ) {
    foreach (KeyValuePair<string, IAttribute> entry in tree) {
      string path = prefix + entry.Key;
      if (entry.Value is ITreeAttribute sub)
        Collect(sub, path + "/", into);
      else
        into[$"{path}:{Tag(entry.Value)}"] = Text(entry.Value);
    }
  }

  private static string Tag(IAttribute attribute) =>
    attribute.GetType().Name.Replace("Attribute", "").ToLowerInvariant();

  private static string Text(IAttribute attribute) =>
    attribute switch {
      ItemstackAttribute { value: null } => "none",
      ItemstackAttribute { value: { } stack } =>
        $"{stack.StackSize} {stack.Class} {stack.Collectible?.Code}"
          + string.Concat(
            Values(stack.Attributes).Select(v => $" [{v.Key} {v.Value}]")
          ),
      ByteArrayAttribute { value: { } bytes } => Convert.ToBase64String(bytes),
      TreeArrayAttribute { value: { } trees } => string.Join(
        ",",
        trees.Select(tree =>
          "{"
          + string.Join(" ", Values(tree).Select(v => $"{v.Key}={v.Value}"))
          + "}"
        )
      ),
      _ when attribute.GetValue() is Array array => string.Join(
        ",",
        array
          .Cast<object?>()
          .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))
      ),
      _ => Convert.ToString(attribute.GetValue(), CultureInfo.InvariantCulture)
        ?? "none",
    };
}
