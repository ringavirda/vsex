using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace ExpandedLib.Tests.Released;

/// <summary>Writes released-mods-use.txt from the binaries of released mods and of the library they were
/// released against.</summary>
internal static class ReleasedModsUse {
  private const string Header = """
    # What released mods use of exlib's assemblies. ReleasedModsContractTests resolves every line
    # against the assemblies built here. Each line starts with the mods that use it.
    #   type <name> <kind>
    #   field|method <access> <static|instance> <type> <signature>
    #   override <access> <declaring type> <signature>
    #   derives <kind> <library type> <mod type>
    #   abstract <library type> <signature>    every member a derived class had to supply
    # Generated, never edited: run the ReleasedModsContractTests class with
    #   EXLIB_RELEASED_LIB=<folder of the released exlib dlls>
    #   EXLIB_RELEASED_MODS=<id version=path of the mod dll>;...

    """;

  /// <summary>Rewrites <paramref name="file"/>.</summary>
  /// <param name="libDir">Folder of the library dlls the mods were released against.</param>
  /// <param name="mods"><c>id version=path</c> entries, separated by semicolons.</param>
  /// <param name="gameDir">The game install the dlls resolve against.</param>
  /// <param name="file">The record to write.</param>
  public static void Write(
    string libDir,
    string mods,
    string gameDir,
    string file
  ) {
    var uses = new SortedDictionary<string, SortedSet<string>>(
      StringComparer.Ordinal
    );
    string[][] released = [.. mods.Split(';').Select(m => m.Split('=', 2))];
    foreach (string[] parts in released) {
      string id = parts[0].Split(' ')[0];
      using var resolver = new DefaultAssemblyResolver();
      foreach (
        string dir in new[]
        {
          libDir,
          gameDir,
          Path.Combine(gameDir, "Lib"),
          Path.Combine(gameDir, "Mods"),
        }
        // One mod may reference another.
        .Concat(released.Select(m => Path.GetDirectoryName(m[1])!))
      )
        resolver.AddSearchDirectory(dir);
      using var module = ModuleDefinition.ReadModule(
        parts[1],
        new ReaderParameters { AssemblyResolver = resolver }
      );
      foreach (string use in UsesOf(module)) {
        if (!uses.TryGetValue(use, out SortedSet<string>? users))
          uses[use] = users = new(StringComparer.Ordinal);
        users.Add(id);
      }
    }
    File.WriteAllText(
      file,
      Header
        + $"# {string.Join(", ", released.Select(m => m[0]))}\n"
        + string.Concat(
          uses.Select(u => $"{string.Join(",", u.Value)} {u.Key}\n")
        )
    );
  }

  private static bool IsLib(TypeDefinition type) =>
    type.Module.Assembly.Name.Name.StartsWith(
      "exlib",
      StringComparison.OrdinalIgnoreCase
    );

  private static IEnumerable<string> UsesOf(ModuleDefinition module) {
    foreach (TypeReference reference in module.GetTypeReferences())
      if (
        reference.Scope.Name.StartsWith("exlib", StringComparison.Ordinal)
        && reference.Resolve() is { } type
      )
        yield return $"type {Name(type)} {Kind(type)}";

    foreach (MemberReference reference in module.GetMemberReferences()) {
      if (reference.DeclaringType is ArrayType)
        continue;
      IMemberDefinition? found = reference switch {
        MethodReference method => method.Resolve(),
        FieldReference field => field.Resolve(),
        _ => null,
      };
      if (found == null || !IsLib(found.DeclaringType))
        continue;
      TypeDefinition named = reference.DeclaringType.Resolve();
      TypeDefinition on = IsLib(named) ? named : found.DeclaringType;
      yield return reference switch {
        MethodReference method => Method(
          (MethodDefinition)found,
          on,
          Signature(method)
        ),
        FieldReference field => Field(
          (FieldDefinition)found,
          on,
          $"{field.Name}:{Name(field.FieldType)}"
        ),
        _ => throw new InvalidOperationException(reference.FullName),
      };
    }

    foreach (TypeDefinition type in module.GetTypes()) {
      foreach (string use in AttributeUses(type))
        yield return use;
      foreach (string use in Derivations(type))
        yield return use;
    }
  }

  // Properties and fields set by name in an attribute have no member reference.
  private static IEnumerable<string> AttributeUses(TypeDefinition type) {
    IEnumerable<ICustomAttributeProvider> carriers =
    [
      type,
      .. type.Methods,
      .. type.Fields,
      .. type.Properties,
    ];
    foreach (
      CustomAttribute attribute in carriers.SelectMany(c => c.CustomAttributes)
    ) {
      if (attribute.AttributeType.Resolve() is not { } made || !IsLib(made))
        continue;
      foreach (var named in attribute.Properties) {
        MethodDefinition setter = Chain(made)
          .SelectMany(t => t.Properties)
          .First(p => p.Name == named.Name)
          .SetMethod;
        yield return Method(setter, made, Signature(setter));
      }
      foreach (var named in attribute.Fields) {
        FieldDefinition field = Chain(made)
          .SelectMany(t => t.Fields)
          .First(f => f.Name == named.Name);
        yield return Field(
          field,
          made,
          $"{field.Name}:{Name(field.FieldType)}"
        );
      }
    }
  }

  private static IEnumerable<string> Derivations(TypeDefinition type) {
    // Library bases and interfaces, each with the generic arguments the mod closed it with.
    var above =
      new Dictionary<TypeDefinition, Dictionary<GenericParameter, string>>();
    void Add(TypeReference reference, Dictionary<GenericParameter, string> map) {
      if (reference.Resolve() is not { } definition)
        return;
      var closed = new Dictionary<GenericParameter, string>();
      if (reference is GenericInstanceType generic)
        for (int i = 0; i < generic.GenericArguments.Count; i++)
          closed[definition.GenericParameters[i]] = Name(
            generic.GenericArguments[i],
            map
          );
      if (IsLib(definition))
        above.TryAdd(definition, closed);
      if (definition.BaseType != null)
        Add(definition.BaseType, closed);
      foreach (InterfaceImplementation implemented in definition.Interfaces)
        Add(implemented.InterfaceType, closed);
    }
    if (type.BaseType != null)
      Add(type.BaseType, []);
    foreach (InterfaceImplementation implemented in type.Interfaces)
      Add(implemented.InterfaceType, []);

    foreach (var (parent, map) in above) {
      yield return $"derives {Kind(parent)} {Name(parent)} {Name(type)}";
      foreach (MethodDefinition open in Open(parent))
        yield return $"abstract {Name(parent)} {Signature(open)}";
      foreach (MethodDefinition own in type.Methods.Where(m => m.IsVirtual))
        foreach (
          MethodDefinition under in parent.Methods.Where(m =>
            m.IsVirtual && Signature(m, map) == Signature(own)
          )
        )
          yield return $"override {Access(under.IsPublic)} {Name(parent)} {Signature(under)}";
    }
  }

  private static IEnumerable<MethodDefinition> Open(TypeDefinition type) {
    if (type.IsInterface)
      return type.Methods.Where(m => m.IsAbstract && !m.IsStatic);
    var done = new HashSet<string>();
    var open = new List<MethodDefinition>();
    foreach (TypeDefinition level in Chain(type).Where(IsLib))
      foreach (MethodDefinition method in level.Methods.Where(m => m.IsVirtual))
        if (done.Add(Signature(method)) && method.IsAbstract)
          open.Add(method);
    return open;
  }

  private static IEnumerable<TypeDefinition> Chain(TypeDefinition? type) {
    for (; type != null; type = type.BaseType?.Resolve())
      yield return type;
  }

  private static string Method(
    MethodDefinition found,
    TypeDefinition on,
    string signature
  ) =>
    $"method {Access(found.IsPublic)} {Instance(found.IsStatic)} {Name(on)} {signature}";

  private static string Field(
    FieldDefinition found,
    TypeDefinition on,
    string signature
  ) =>
    $"field {Access(found.IsPublic)} {Instance(found.IsStatic)} {Name(on)} {signature}";

  private static string Access(bool isPublic) =>
    isPublic ? "public" : "protected";

  private static string Instance(bool isStatic) =>
    isStatic ? "static" : "instance";

  private static string Kind(TypeDefinition type) =>
    type.IsInterface ? "interface"
    : type.IsEnum ? "enum"
    : type.IsValueType ? "struct"
    : "class";

  private static string Signature(
    MethodReference method,
    Dictionary<GenericParameter, string>? map = null
  ) =>
    $"{method.Name}`{method.GenericParameters.Count}("
    + string.Join(
      ",",
      method.Parameters.Select(p => Name(p.ParameterType, map))
    )
    + $"):{Name(method.ReturnType, map)}";

  // The form ReleasedModsContractTests gives a reflected type.
  private static string Name(
    TypeReference type,
    Dictionary<GenericParameter, string>? map = null
  ) =>
    type switch {
      GenericParameter p when p.Type == GenericParameterType.Method =>
        $"!!{p.Position}",
      GenericParameter p => map?.GetValueOrDefault(p) ?? $"!{p.Position}",
      GenericInstanceType g => $"{g.ElementType.FullName}<"
        + string.Join(",", g.GenericArguments.Select(a => Name(a, map)))
        + ">",
      ArrayType a =>
        $"{Name(a.ElementType, map)}[{new string(',', a.Rank - 1)}]",
      ByReferenceType r => $"{Name(r.ElementType, map)}&",
      PointerType p => $"{Name(p.ElementType, map)}*",
      RequiredModifierType m => Name(m.ElementType, map),
      OptionalModifierType m => Name(m.ElementType, map),
      _ => type.FullName,
    };
}
