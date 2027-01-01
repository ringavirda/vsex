using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Mono.Cecil;

namespace ExpandedLib.Tests.Released;

/// <summary>Writes a record of what released mods use of a library, from the binaries of the mods and of the
/// library they were released against.</summary>
/// <param name="library">What the names of the library's assemblies start with.</param>
internal sealed class ReleasedModsUse(string library) {
  /// <summary>Rewrites <paramref name="file"/>.</summary>
  /// <param name="mods"><c>id version=mod dll=folder</c> entries, separated by semicolons; the folder holds
  /// the library dlls that mod was released against, and more folders may follow for what those refer to.</param>
  /// <param name="library">What the names of the library's assemblies start with.</param>
  /// <param name="test">The test class that resolves the record.</param>
  /// <param name="variable">The environment variable that class reads <paramref name="mods"/> from.</param>
  /// <param name="file">The record to write.</param>
  public static void Write(
    string mods,
    string library,
    string test,
    string variable,
    string file
  ) => new ReleasedModsUse(library).WriteRecord(mods, test, variable, file);

  private string Header(string test, string variable) =>
    $"""
      # What released mods use of {library}'s assemblies. {test} resolves every line
      # against the assemblies built here. Each line starts with the mods that use it.
      #   type <name> <kind>
      #   field|method <access> <static|instance> <type> <signature>
      #   override <access> <declaring type> <signature>
      #   derives <kind> <library type> <mod type>
      #   abstract <library type> <signature>    every member a derived class had to supply
      # Generated, never edited: run the {test} class with
      #   {variable}=<id version=mod dll=folder of the {library} dlls it was released against>;...

      """;

  /// <summary>Every type and member of the library a mod's binary refers to, sets in an attribute, derives from,
  /// overrides or has to supply, each once.</summary>
  /// <param name="mod">The mod's dll.</param>
  /// <param name="library">What the names of the library's assemblies start with.</param>
  /// <param name="folders">The folders of the library's dlls and of what they refer to; the game's are
  /// added.</param>
  /// <param name="read">Turns a definition into the value returned, while its assembly is open.</param>
  public static IReadOnlyList<T> Of<T>(
    string mod,
    string library,
    string[] folders,
    Func<IMemberDefinition, T> read
  ) {
    using DefaultAssemblyResolver resolver = Resolver(folders);
    using var module = ModuleDefinition.ReadModule(
      mod,
      new ReaderParameters { AssemblyResolver = resolver }
    );
    return
    [
      .. new ReleasedModsUse(library)
        .UsesOf(module)
        .Select(u => u.Found)
        .Distinct()
        .Select(read),
    ];
  }

  private static DefaultAssemblyResolver Resolver(IEnumerable<string> folders) {
    string gameDir = VsAssemblyResolver.InstallPath!;
    var resolver = new DefaultAssemblyResolver();
    // The working folder, looked in first, may hold the library built here.
    foreach (string dir in resolver.GetSearchDirectories())
      resolver.RemoveSearchDirectory(dir);
    foreach (
      string dir in folders.Concat([
        gameDir,
        Path.Combine(gameDir, "Lib"),
        Path.Combine(gameDir, "Mods"),
      ])
    )
      resolver.AddSearchDirectory(dir);
    return resolver;
  }

  private void WriteRecord(
    string mods,
    string test,
    string variable,
    string file
  ) {
    var uses = new SortedDictionary<string, SortedSet<string>>(
      StringComparer.Ordinal
    );
    string[][] released = [.. mods.Split(';').Select(m => m.Split('='))];
    foreach (string[] parts in released) {
      string id = parts[0].Split(' ')[0];
      // One mod may reference another.
      using DefaultAssemblyResolver resolver = Resolver(
        parts[2..].Concat(released.Select(m => Path.GetDirectoryName(m[1])!))
      );
      using var module = ModuleDefinition.ReadModule(
        parts[1],
        new ReaderParameters { AssemblyResolver = resolver }
      );
      foreach (var (use, _) in UsesOf(module)) {
        if (!uses.TryGetValue(use, out SortedSet<string>? users))
          uses[use] = users = new(StringComparer.Ordinal);
        users.Add(id);
      }
    }
    File.WriteAllText(
      file,
      Header(test, variable)
        + $"# {string.Join(", ", released.Select(m => m[0]))}\n"
        + string.Concat(
          uses.Select(u => $"{string.Join(",", u.Value)} {u.Key}\n")
        )
    );
  }

  private bool IsLib(TypeDefinition type) =>
    type.Module.Assembly.Name.Name.StartsWith(
      library,
      StringComparison.OrdinalIgnoreCase
    );

  private IEnumerable<(string Line, IMemberDefinition Found)> UsesOf(
    ModuleDefinition module
  ) {
    foreach (TypeReference reference in module.GetTypeReferences())
      if (
        reference.Scope.Name.StartsWith(library, StringComparison.Ordinal)
        && reference.Resolve() is { } type
      )
        yield return ($"type {Name(type)} {Kind(type)}", type);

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
      string line = reference switch {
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
      yield return (line, found);
    }

    foreach (TypeDefinition type in module.GetTypes()) {
      foreach (var use in AttributeUses(type))
        yield return use;
      foreach (var use in Derivations(type))
        yield return use;
    }
  }

  // Properties and fields set by name in an attribute have no member reference.
  private IEnumerable<(string Line, IMemberDefinition Found)> AttributeUses(
    TypeDefinition type
  ) {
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
        yield return (Method(setter, made, Signature(setter)), setter);
      }
      foreach (var named in attribute.Fields) {
        FieldDefinition field = Chain(made)
          .SelectMany(t => t.Fields)
          .First(f => f.Name == named.Name);
        yield return (
          Field(field, made, $"{field.Name}:{Name(field.FieldType)}"),
          field
        );
      }
    }
  }

  private IEnumerable<(string Line, IMemberDefinition Found)> Derivations(
    TypeDefinition type
  ) {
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
      yield return (
        $"derives {Kind(parent)} {Name(parent)} {Name(type)}",
        parent
      );
      foreach (MethodDefinition open in Open(parent))
        yield return ($"abstract {Name(parent)} {Signature(open)}", open);
      foreach (MethodDefinition own in type.Methods.Where(m => m.IsVirtual))
        foreach (
          MethodDefinition under in parent.Methods.Where(m =>
            m.IsVirtual && Signature(m, map) == Signature(own)
          )
        )
          yield return (
            $"override {Access(under.IsPublic)} {Name(parent)} {Signature(under)}",
            under
          );
    }
  }

  private IEnumerable<MethodDefinition> Open(TypeDefinition type) {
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
