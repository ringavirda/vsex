using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Released;

/// <summary>Released mods are not rebuilt, so what their binaries use of the library has to stay as it
/// was: released-mods-use.txt lists it.</summary>
public class ReleasedModsContractTests {
  private const BindingFlags Declared =
    BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.Instance
    | BindingFlags.Static
    | BindingFlags.DeclaredOnly;

  private static readonly Assembly[] Built =
  [
    typeof(BlockEntityMultiblockStructure).Assembly,
    typeof(MoltenStream).Assembly,
  ];

  private static string Record =>
    Path.Combine(
      LibTree.Root,
      "tests",
      "ExpandedLib.Tests",
      "Rules",
      "Released",
      "released-mods-use.txt"
    );

  // Fails when a recorded field is made a property, or a recorded method is renamed.
  [Fact]
  public void WhatReleasedModsUse_StillResolves() {
    string? libDir = Environment.GetEnvironmentVariable("EXLIB_RELEASED_LIB");
    string? mods = Environment.GetEnvironmentVariable("EXLIB_RELEASED_MODS");
    if (libDir != null && mods != null)
      ReleasedModsUse.Write(
        libDir,
        mods,
        Path.GetDirectoryName(typeof(Block).Assembly.Location)!,
        Record
      );

    string[][] lines =
    [
      .. File.ReadAllLines(Record)
        .Where(l => l.Length > 0 && l[0] != '#')
        .Select(l => l.Split(' ')),
    ];
    Assert.Contains(lines, l => l[0].Contains("ppex"));
    Assert.Contains(lines, l => l[0].Contains("smex"));

    ILookup<string, string> recordedAbstract = lines
      .Where(l => l[1] == "abstract")
      .ToLookup(l => l[2], l => l[3]);
    var broken = new List<string>();
    var derived = new HashSet<string>();
    foreach (string[] line in lines) {
      string? fault = line[1] switch {
        "type" => TypeFault(line[2], line[3]),
        "field" => FieldFault(line[2], line[3], line[4], line[5]),
        "method" => MethodFault(line[2], line[3], line[4], line[5]),
        "override" => OverrideFault(line[2], line[3], line[4]),
        "derives" => DerivesFault(line[2], line[3]),
        "abstract" => null,
        _ => "is not a kind of line",
      };
      if (fault != null)
        broken.Add($"{string.Join(' ', line)}: {fault}");
      if (
        line[1] == "derives"
        && derived.Add(line[3])
        && Find(line[3]) is { } parent
      )
        broken.AddRange(
          Open(parent)
            .Select(Signature)
            .Except(recordedAbstract[line[3]])
            .Select(s => $"{line[0]} {line[3]}: new abstract member {s}")
        );
    }
    Assert.True(broken.Count == 0, string.Join('\n', broken));
  }

  private static Type? Find(string name) =>
    Built
      .Select(a => a.GetType(name.Replace('/', '+')))
      .FirstOrDefault(t => t != null);

  private static string Kind(Type type) =>
    type.IsInterface ? "interface"
    : type.IsEnum ? "enum"
    : type.IsValueType ? "struct"
    : "class";

  private static string? TypeFault(string name, string kind) {
    if (Find(name) is not { } type)
      return "no such type";
    if (!(type.IsPublic || type.IsNestedPublic || type.IsNestedFamily))
      return "not accessible";
    return Kind(type) == kind ? null : $"is now a {Kind(type)}";
  }

  private static string? DerivesFault(string kind, string name) {
    if (Find(name) is not { } type)
      return "no such type";
    if (Kind(type) != kind)
      return $"is now a {Kind(type)}";
    return kind == "class" && type.IsSealed ? "is now sealed" : null;
  }

  private static IEnumerable<Type> Chain(Type? type) {
    for (; type != null; type = type.BaseType)
      yield return type;
  }

  private static string? FieldFault(
    string access,
    string instance,
    string on,
    string signature
  ) {
    if (Find(on) is not { } type)
      return "no such type";
    string name = signature[..signature.IndexOf(':')];
    FieldInfo? field = Chain(type)
      .Select(t => t.GetField(name, Declared))
      .FirstOrDefault(f => f != null);
    if (field == null)
      return Chain(type).Any(t => t.GetProperty(name, Declared) != null)
        ? "is now a property"
        : "no such field";
    if ($"{name}:{Name(field.FieldType)}" != signature)
      return $"is now of type {Name(field.FieldType)}";
    if (field.IsStatic != (instance == "static"))
      return "changed between static and instance";
    bool open =
      field.IsPublic
      || (
        access == "protected" && (field.IsFamily || field.IsFamilyOrAssembly)
      );
    return open ? null : "not accessible";
  }

  private static MethodBase? Method(Type type, string signature) {
    IEnumerable<Type> levels =
      signature.StartsWith(".c") ? [type]
      : type.IsInterface ? type.GetInterfaces().Prepend(type)
      : Chain(type);
    return levels
      .SelectMany(t =>
        t.GetMethods(Declared)
          .Cast<MethodBase>()
          .Concat(t.GetConstructors(Declared))
      )
      .FirstOrDefault(m => Signature(m) == signature);
  }

  private static string? MethodFault(
    string access,
    string instance,
    string on,
    string signature
  ) {
    if (Find(on) is not { } type)
      return "no such type";
    if (Method(type, signature) is not { } method)
      return "no such method";
    if (method.IsStatic != (instance == "static"))
      return "changed between static and instance";
    return Accessible(method, access) ? null : "not accessible";
  }

  private static string? OverrideFault(
    string access,
    string on,
    string signature
  ) {
    if (Find(on) is not { } type)
      return "no such type";
    if (Method(type, signature) is not { } method)
      return "no such method, so the override is never called";
    if (!method.IsVirtual || (method.IsFinal && !type.IsInterface))
      return "can no longer be overridden";
    return Accessible(method, access) ? null : "not accessible";
  }

  private static bool Accessible(MethodBase method, string access) =>
    method.IsPublic
    || (
      access == "protected" && (method.IsFamily || method.IsFamilyOrAssembly)
    );

  private static IEnumerable<MethodInfo> Open(Type type) {
    if (type.IsInterface)
      return type.GetMethods(Declared).Where(m => m.IsAbstract && !m.IsStatic);
    var done = new HashSet<string>();
    return
    [
      .. Chain(type)
        .Where(t => Built.Contains(t.Assembly))
        .SelectMany(t => t.GetMethods(Declared))
        .Where(m => m.IsVirtual && done.Add(Signature(m)) && m.IsAbstract),
    ];
  }

  private static string Signature(MethodBase method) =>
    $"{method.Name}`{(method.IsGenericMethod ? method.GetGenericArguments().Length : 0)}("
    + string.Join(
      ",",
      method.GetParameters().Select(p => Name(p.ParameterType))
    )
    + $"):{(method is MethodInfo m ? Name(m.ReturnType) : "System.Void")}";

  // The form ReleasedModsUse gives a type read from a binary.
  private static string Name(Type type) {
    if (type.IsGenericParameter)
      return (type.DeclaringMethod != null ? "!!" : "!")
        + type.GenericParameterPosition;
    if (type.IsArray)
      return $"{Name(type.GetElementType()!)}[{new string(',', type.GetArrayRank() - 1)}]";
    if (type.IsByRef)
      return $"{Name(type.GetElementType()!)}&";
    if (type.IsPointer)
      return $"{Name(type.GetElementType()!)}*";
    if (type.IsGenericType && !type.IsGenericTypeDefinition)
      return Name(type.GetGenericTypeDefinition())
        + $"<{string.Join(",", type.GetGenericArguments().Select(Name))}>";
    return type.FullName!.Replace('+', '/');
  }
}
