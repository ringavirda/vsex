using System;
using System.Reflection;
using System.Reflection.Emit;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;

namespace ExpandedLib.Tests;

/// <summary>A real assembly of another name, standing for a second mod: the registries read it as the
/// calling assembly.</summary>
internal static class SecondAssembly {
  /// <summary>An assembly named <paramref name="name"/> with one type, carrying
  /// <paramref name="attributes"/>.</summary>
  internal static Assembly Of(
    string name,
    params CustomAttributeBuilder[] attributes
  ) => Define(name, attributes).CreateType().Assembly;

  /// <summary><paramref name="method"/> as called from an assembly named <paramref name="name"/>;
  /// the delegate takes the target (null for a static) and the arguments.</summary>
  internal static Action<object?, object?[]> Calls(
    string name,
    MethodInfo method,
    params CustomAttributeBuilder[] attributes
  ) {
    TypeBuilder type = Define(name, attributes);
    ILGenerator il = type.DefineMethod(
        "Call",
        MethodAttributes.Public | MethodAttributes.Static,
        typeof(void),
        [typeof(object), typeof(object[])]
      )
      .GetILGenerator();
    if (!method.IsStatic) {
      il.Emit(OpCodes.Ldarg_0);
      il.Emit(OpCodes.Castclass, method.DeclaringType!);
    }
    ParameterInfo[] parameters = method.GetParameters();
    for (int i = 0; i < parameters.Length; i++) {
      il.Emit(OpCodes.Ldarg_1);
      il.Emit(OpCodes.Ldc_I4, i);
      il.Emit(OpCodes.Ldelem_Ref);
      il.Emit(OpCodes.Unbox_Any, parameters[i].ParameterType);
    }
    il.Emit(OpCodes.Call, method);
    if (method.ReturnType != typeof(void))
      il.Emit(OpCodes.Pop);
    il.Emit(OpCodes.Ret);
    return type.CreateType()
      .GetMethod("Call")!
      .CreateDelegate<Action<object?, object?[]>>();
  }

  internal static CustomAttributeBuilder Domain(string domain) =>
    new(typeof(ExDomainAttribute).GetConstructor([typeof(string)])!, [domain]);

  internal static CustomAttributeBuilder Ships(string ships, string[] order) =>
    new(
      typeof(ExShipsAttribute).GetConstructor([typeof(string)])!,
      [ships],
      [typeof(ExShipsAttribute).GetProperty(nameof(ExShipsAttribute.Order))!],
      [order]
    );

  internal static CustomAttributeBuilder Pages(string release, string name) =>
    new(
      typeof(ExReleasePagesAttribute).GetConstructor([
        typeof(string),
        typeof(string[]),
      ])!,
      [release, new[] { name }]
    );

  internal static CustomAttributeBuilder Assets(string release, string path) =>
    new(
      typeof(ExReleaseAssetsAttribute).GetConstructor([
        typeof(string),
        typeof(string[]),
      ])!,
      [release, new[] { path }]
    );

  private static TypeBuilder Define(
    string name,
    CustomAttributeBuilder[] attributes
  ) =>
    AssemblyBuilder
      .DefineDynamicAssembly(
        new AssemblyName(name),
        AssemblyBuilderAccess.Run,
        attributes
      )
      .DefineDynamicModule(name)
      .DefineType("Caller", TypeAttributes.Public);
}
