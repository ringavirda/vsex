using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Mono.Cecil;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Tests.Released;

/// <summary>What a mod's dll uses of exlib against the public API of the exlib version its
/// <c>modinfo.json</c> asks for.</summary>
/// <remarks>A released floor is read from its tag <c>lib/v&lt;version&gt;</c>. A floor without a tag has to be the
/// version of the tree, and the tree's <c>PublicAPI.*.txt</c> stand for it.</remarks>
internal static class ModFloor {
  private static readonly string[] Records =
  [
    "lib/src/ExpandedLib/PublicAPI.Shipped.txt",
    "lib/src/ExpandedLib/PublicAPI.Unshipped.txt",
    "lib/src/ExpandedLib.Industry/PublicAPI.Shipped.txt",
    "lib/src/ExpandedLib.Industry/PublicAPI.Unshipped.txt",
  ];

  private static readonly Dictionary<string, string> Keywords = new() {
    ["bool"] = "Boolean",
    ["byte"] = "Byte",
    ["sbyte"] = "SByte",
    ["short"] = "Int16",
    ["ushort"] = "UInt16",
    ["int"] = "Int32",
    ["uint"] = "UInt32",
    ["long"] = "Int64",
    ["ulong"] = "UInt64",
    ["float"] = "Single",
    ["double"] = "Double",
    ["decimal"] = "Decimal",
    ["char"] = "Char",
    ["string"] = "String",
    ["object"] = "Object",
    ["dynamic"] = "Object",
    ["void"] = "Void",
    ["nint"] = "IntPtr",
    ["nuint"] = "UIntPtr",
  };

  /// <summary>The faults of a mod of the tree; empty when all is well.</summary>
  /// <param name="mod">The mod id.</param>
  /// <param name="assembly">The mod's assembly, in a folder with the exlib dlls it was built against.</param>
  public static IReadOnlyList<string> Faults(string mod, Assembly assembly) =>
    Faults(
      (string?)Modinfo(mod)["dependencies"]!["exlib"]!,
      (string?)Modinfo("exlib")["version"]!,
      [.. Git("tag", "--list", "lib/v*")],
      TaggedApi,
      Uses(assembly)
    );

  /// <summary>As <see cref="Faults(string, Assembly)"/>, of what it reads.</summary>
  /// <param name="floor">The exlib version the mod asks for.</param>
  /// <param name="tree">The exlib version of the tree.</param>
  /// <param name="tags">The release tags of exlib.</param>
  /// <param name="tagged">The lines of the public API records at a tag.</param>
  /// <param name="uses">What the mod uses, as <see cref="Uses"/> gives it.</param>
  public static IReadOnlyList<string> Faults(
    string floor,
    string tree,
    IReadOnlyCollection<string> tags,
    Func<string, IEnumerable<string>> tagged,
    IEnumerable<string> uses
  ) {
    if (tags.Count == 0)
      return
      [
        "no tag lib/v*: a shallow or tagless clone has none; run `git fetch --tags`, or check out with "
          + "actions/checkout's fetch-depth: 0",
      ];
    string tag = "lib/v" + floor;
    bool released = tags.Contains(tag);
    if (!released && floor != tree)
      return
      [
        $"asks for exlib {floor}, which is neither released nor the tree's {tree}",
      ];
    HashSet<string> api =
    [
      .. (released ? tagged(tag) : TreeApi()).SelectMany(Keys),
    ];
    return
    [
      .. uses.Where(u => !api.Contains(u))
        .Order(StringComparer.Ordinal)
        .Select(u => $"exlib {floor} has no public {u}"),
    ];
  }

  /// <summary>The public types and members of exlib a mod's dll uses, as <see cref="Keys"/> writes them.</summary>
  /// <param name="assembly">The mod's assembly, in a folder with the exlib dlls.</param>
  public static IReadOnlyList<string> Uses(Assembly assembly) =>
    [
      .. ReleasedModsUse
        .Of(
          assembly.Location,
          "exlib",
          [Path.GetDirectoryName(assembly.Location)!],
          member => IsVisible(member) ? Key(member) : null
        )
        .OfType<string>()
        .Distinct(),
    ];

  /// <summary>The lines of the tree's own public API records.</summary>
  public static IEnumerable<string> TreeApi() =>
    Records.SelectMany(r => File.ReadLines(Path.Combine(RepoPaths.Root, r)));

  private static IEnumerable<string> TaggedApi(string tag) =>
    Records.SelectMany(r => Git("show", $"{tag}:{r}"));

  private static JObject Modinfo(string mod) =>
    JObject.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Src(mod), "modinfo.json"))
    );

  private static string[] Git(params string[] arguments) {
    using Process git = Process.Start(
      new ProcessStartInfo("git", arguments) {
        WorkingDirectory = RepoPaths.Root,
        RedirectStandardOutput = true,
        UseShellExecute = false,
      }
    )!;
    string output = git.StandardOutput.ReadToEnd();
    git.WaitForExit();
    if (git.ExitCode != 0)
      throw new InvalidOperationException(
        $"git {string.Join(' ', arguments)} exited with {git.ExitCode}"
      );
    return output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
  }

  #region Keys

  /// <summary>The keys of one line of a <c>PublicAPI.*.txt</c>: the declaring type in full, the member's metadata
  /// name, and its types by their last names, every type parameter as <c>!</c>. A nullable type is written as the type
  /// itself, a setter and an event accessor by name alone. A line without parameters or accessor may be a field or an
  /// event and has the keys of both; a blank line or a directive has none.</summary>
  public static IEnumerable<string> Keys(string line) {
    if (line.Length == 0 || line[0] == '#')
      return [];
    string rest = Regex.Replace(
      line.TrimStart('~').Replace("!", "").Replace("?", ""),
      "^((static|const|readonly|abstract|virtual|override|sealed|extern|required) )+",
      ""
    );
    int arrow = rest.LastIndexOf(" -> ", StringComparison.Ordinal);
    if (arrow < 0)
      return [Open(rest, [])];

    int open = rest.IndexOf('(');
    if (open > arrow)
      open = -1;
    int close = open < 0 ? -1 : rest.LastIndexOf(')', arrow);
    int indexer = rest.IndexOf(".this[", StringComparison.Ordinal);
    var generic = new HashSet<string>();
    if (indexer >= 0) {
      string on = Open(rest[..indexer], generic);
      int end = rest.LastIndexOf(']', arrow);
      return rest[..arrow].EndsWith(".get", StringComparison.Ordinal)
        ?
        [
          $"{on}.get_Item({Parameters(rest[(indexer + 6)..end], generic)}):{Type(rest[(arrow + 4)..], generic)}",
        ]
        : [$"{on}.set_Item"];
    }
    if (open >= 0) {
      string method = Open(rest[..open], generic);
      int dot = method.LastIndexOf('.');
      string declaring = method[..dot];
      string name = method[(dot + 1)..];
      if (
        name
        == Regex.Replace(
          declaring[(declaring.LastIndexOf('.') + 1)..],
          "`\\d+$",
          ""
        )
      )
        name = ".ctor";
      return
      [
        $"{declaring}.{name}({Parameters(rest[(open + 1)..close], generic)}):{Type(rest[(arrow + 4)..], generic)}",
      ];
    }

    string member = Regex.Replace(rest[..arrow], " = .*$", "");
    Match accessor = Regex.Match(member, @"^(.*)\.(get|set|init)$");
    string full = Open(
      accessor.Success ? accessor.Groups[1].Value : member,
      generic
    );
    int last = full.LastIndexOf('.');
    string owner = full[..last];
    string own = full[(last + 1)..];
    string type = Type(rest[(arrow + 4)..], generic);
    if (!accessor.Success)
      return
      [
        $"{owner}.{own}:{type}",
        $"{owner}.add_{own}",
        $"{owner}.remove_{own}",
      ];
    return accessor.Groups[2].Value == "get"
      ? [$"{owner}.get_{own}():{type}"]
      : [$"{owner}.set_{own}"];
  }

  // "A.B<T, U>.C<V>" is "A.B`2.C`1"; the names in the brackets go into generic.
  private static string Open(string name, HashSet<string> generic) =>
    Regex.Replace(
      name,
      "<([^<>]*)>",
      m => {
        string[] names = m.Groups[1].Value.Split(',');
        generic.UnionWith(
          names.Select(n => Regex.Replace(n.Trim(), "^(in|out) ", ""))
        );
        return "`" + names.Length;
      }
    );

  private static string Parameters(string list, HashSet<string> generic) =>
    string.Join(
      ",",
      Split(list)
        .Select(p => {
          int value = p.IndexOf(" = ", StringComparison.Ordinal);
          p = Regex.Replace(
            value < 0 ? p : p[..value],
            "^((this|params|ref|out|in|readonly|scoped) )+",
            ""
          );
          return Type(Unnamed(p), generic);
        })
    );

  private static string Type(string type, HashSet<string> generic) {
    type = Regex.Replace(type.Trim(), "^(ref|readonly) ", "");
    if (type.EndsWith(']')) {
      int array = type.LastIndexOf('[');
      return Type(type[..array], generic) + type[array..].Replace(" ", "");
    }
    if (type.EndsWith('*'))
      return Type(type[..^1], generic) + "*";
    if (type.StartsWith('('))
      return "ValueTuple<"
        + string.Join(
          ",",
          Split(type[1..^1]).Select(e => Type(Unnamed(e), generic))
        )
        + ">";
    int open = type.IndexOf('<');
    if (open >= 0)
      return Last(type[..open])
        + "<"
        + string.Join(
          ",",
          Split(type[(open + 1)..^1]).Select(a => Type(a, generic))
        )
        + ">";
    return generic.Contains(type)
      ? "!"
      : Keywords.GetValueOrDefault(type, Last(type));
  }

  private static string Last(string name) =>
    name[(name.LastIndexOfAny(['.', '/']) + 1)..];

  // A parameter or a tuple's element without its name.
  private static string Unnamed(string part) {
    int depth = 0;
    for (int i = part.Length - 1; i > 0; i--) {
      if (part[i] is '>' or ')' or ']')
        depth++;
      else if (part[i] is '<' or '(' or '[')
        depth--;
      else if (part[i] == ' ' && depth == 0)
        return part[..i];
    }
    return part;
  }

  private static IEnumerable<string> Split(string list) {
    int depth = 0,
      start = 0;
    for (int i = 0; i < list.Length; i++) {
      if (list[i] is '<' or '(' or '[')
        depth++;
      else if (list[i] is '>' or ')' or ']')
        depth--;
      else if (list[i] == ',' && depth == 0) {
        yield return list[start..i].Trim();
        start = i + 1;
      }
    }
    if (list.Trim().Length > 0)
      yield return list[start..].Trim();
  }

  // A mod's class reaches an internal base or interface of the library only through a public one.
  private static bool IsVisible(IMemberDefinition member) =>
    member switch {
      TypeDefinition t => t.IsPublic
        || (t.IsNestedPublic || t.IsNestedFamily || t.IsNestedFamilyOrAssembly)
          && IsVisible(t.DeclaringType),
      MethodDefinition m => (m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly)
        && IsVisible(m.DeclaringType),
      FieldDefinition f => (f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly)
        && IsVisible(f.DeclaringType),
      _ => throw new InvalidOperationException(member.FullName),
    };

  // The members the compiler gives a record are on no public API record.
  private static bool IsOfRecord(IMemberDefinition member) =>
    member.Name is "<Clone>$" or "op_Equality" or "op_Inequality" or "Equals"
    && member.CustomAttributes.Any(a =>
      a.AttributeType.Name == "CompilerGeneratedAttribute"
    );

  private static string Key(IMemberDefinition member) {
    if (member is TypeDefinition type)
      return type.FullName.Replace('/', '.');
    string on = member.DeclaringType.FullName.Replace('/', '.');
    // A delegate's own constructor is on no public API record.
    if (
      member.DeclaringType.BaseType?.FullName == "System.MulticastDelegate"
      || IsOfRecord(member)
    )
      return on;
    return member switch {
      FieldDefinition field => $"{on}.{field.Name}:{Name(field.FieldType)}",
      MethodDefinition { IsSetter: true }
      or MethodDefinition { IsAddOn: true }
      or MethodDefinition { IsRemoveOn: true } => $"{on}.{member.Name}",
      MethodDefinition method => $"{on}.{method.Name}"
        + (
          method.HasGenericParameters
            ? "`" + method.GenericParameters.Count
            : ""
        )
        + $"({string.Join(",", method.Parameters.Select(p => Name(p.ParameterType)))})"
        + $":{Name(method.ReturnType)}",
      _ => throw new InvalidOperationException(member.FullName),
    };
  }

  private static string Name(TypeReference type) =>
    type switch {
      GenericParameter => "!",
      GenericInstanceType { ElementType.FullName: "System.Nullable`1" } n =>
        Name(n.GenericArguments[0]),
      GenericInstanceType g => Regex.Replace(g.ElementType.Name, "`\\d+$", "")
        + $"<{string.Join(",", g.GenericArguments.Select(Name))}>",
      ArrayType a => $"{Name(a.ElementType)}[{new string(',', a.Rank - 1)}]",
      ByReferenceType r => Name(r.ElementType),
      PointerType p => Name(p.ElementType) + "*",
      IModifierType m => Name(m.ElementType),
      _ => type.Name,
    };

  #endregion
}
