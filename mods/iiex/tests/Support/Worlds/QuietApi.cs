using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace IronIndustryExpanded.Tests;

/// <summary>A double of an interface that allocates nothing on a call: it counts the call and answers what was set for
/// the member, else the default.</summary>
internal sealed class Quiet<T>
  where T : class {
  private static readonly MethodInfo[] Methods =
  [
    .. typeof(T)
      .GetInterfaces()
      .Prepend(typeof(T))
      .SelectMany(i => i.GetMethods())
      .Where(m => m.IsAbstract),
  ];

  private static readonly Type Made = Make();

  private readonly object?[] _answers;
  private readonly int[] _calls;

  internal T Object { get; }

  internal Quiet() {
    _answers =
    [
      .. Methods.Select(m =>
        m.ReturnType.IsValueType
        && m.ReturnType != typeof(void)
        && !m.ReturnType.ContainsGenericParameters
          ? Activator.CreateInstance(m.ReturnType)
          : null
      ),
    ];
    _calls = new int[Methods.Length];
    Object = (T)Activator.CreateInstance(Made, _answers, _calls)!;
  }

  /// <summary>Sets what a property or a method answers. A method of one reference parameter also takes a function of
  /// its argument.</summary>
  internal Quiet<T> Answer(string member, Func<object?, object?> value) =>
    Answer(member, (object?)value);

  /// <summary>Sets what a property or a method answers.</summary>
  internal Quiet<T> Answer(string member, object? value) {
    foreach (int i in Named(member))
      _answers[i] = value;
    return this;
  }

  /// <summary>Calls of a method so far, every overload.</summary>
  internal int Calls(string member) => Named(member).Sum(i => _calls[i]);

  private static IEnumerable<int> Named(string member) =>
    Enumerable
      .Range(0, Methods.Length)
      .Where(i =>
        Methods[i].Name == member || Methods[i].Name == "get_" + member
      );

  private static Type Make() {
    var module = AssemblyBuilder
      .DefineDynamicAssembly(
        new AssemblyName("Quiet." + typeof(T).Name),
        AssemblyBuilderAccess.Run
      )
      .DefineDynamicModule("Quiet");
    TypeBuilder type = module.DefineType(
      "Quiet" + typeof(T).Name,
      TypeAttributes.Public,
      typeof(object),
      [typeof(T)]
    );
    FieldBuilder answers = type.DefineField(
      "answers",
      typeof(object[]),
      FieldAttributes.Private
    );
    FieldBuilder calls = type.DefineField(
      "calls",
      typeof(int[]),
      FieldAttributes.Private
    );
    ILGenerator il = type.DefineConstructor(
        MethodAttributes.Public,
        CallingConventions.Standard,
        [typeof(object[]), typeof(int[])]
      )
      .GetILGenerator();
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes)!);
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldarg_1);
    il.Emit(OpCodes.Stfld, answers);
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldarg_2);
    il.Emit(OpCodes.Stfld, calls);
    il.Emit(OpCodes.Ret);
    for (int i = 0; i < Methods.Length; i++)
      Define(type, Methods[i], i, answers, calls);
    return type.CreateType();
  }

  private static void Define(
    TypeBuilder type,
    MethodInfo method,
    int index,
    FieldInfo answers,
    FieldInfo calls
  ) {
    ParameterInfo[] parameters = method.GetParameters();
    MethodBuilder body = type.DefineMethod(
      $"{method.DeclaringType!.Name}.{method.Name}.{index}",
      MethodAttributes.Private
        | MethodAttributes.Virtual
        | MethodAttributes.Final
        | MethodAttributes.HideBySig
        | MethodAttributes.NewSlot
    );
    Type[] generics = method.GetGenericArguments();
    var made = new Dictionary<Type, Type>();
    if (generics.Length > 0) {
      GenericTypeParameterBuilder[] own = body.DefineGenericParameters([
        .. generics.Select(g => g.Name),
      ]);
      for (int i = 0; i < own.Length; i++)
        made[generics[i]] = own[i];
      for (int i = 0; i < own.Length; i++) {
        own[i]
          .SetGenericParameterAttributes(
            generics[i].GenericParameterAttributes
          );
        Type[] bounds = generics[i].GetGenericParameterConstraints();
        Type? from = bounds.FirstOrDefault(b => !b.IsInterface);
        if (from != null)
          own[i].SetBaseTypeConstraint(Own(from, made));
        own[i]
          .SetInterfaceConstraints([
            .. bounds.Where(b => b.IsInterface).Select(b => Own(b, made)),
          ]);
      }
    }
    Type answer = Own(method.ReturnType, made);
    body.SetSignature(
      answer,
      method.ReturnParameter.GetRequiredCustomModifiers(),
      method.ReturnParameter.GetOptionalCustomModifiers(),
      [.. parameters.Select(p => Own(p.ParameterType, made))],
      [.. parameters.Select(p => p.GetRequiredCustomModifiers())],
      [.. parameters.Select(p => p.GetOptionalCustomModifiers())]
    );
    ILGenerator il = body.GetILGenerator();
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldfld, calls);
    il.Emit(OpCodes.Ldc_I4, index);
    il.Emit(OpCodes.Ldelema, typeof(int));
    il.Emit(OpCodes.Dup);
    il.Emit(OpCodes.Ldind_I4);
    il.Emit(OpCodes.Ldc_I4_1);
    il.Emit(OpCodes.Add);
    il.Emit(OpCodes.Stind_I4);
    if (method.ReturnType.IsByRef)
      il.ThrowException(typeof(NotSupportedException));
    else {
      if (method.ReturnType.ContainsGenericParameters) {
        LocalBuilder none = il.DeclareLocal(answer);
        il.Emit(OpCodes.Ldloc, none);
      } else if (answer != typeof(void)) {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, answers);
        il.Emit(OpCodes.Ldc_I4, index);
        il.Emit(OpCodes.Ldelem_Ref);
        if (
          parameters is [{ ParameterType: { IsValueType: false } only }]
          && !only.IsByRef
          && !only.ContainsGenericParameters
        ) {
          il.Emit(OpCodes.Ldarg_1);
          il.Emit(
            OpCodes.Call,
            typeof(QuietAnswer).GetMethod(nameof(QuietAnswer.Of))!
          );
        }
        il.Emit(OpCodes.Unbox_Any, answer);
      }
      il.Emit(OpCodes.Ret);
    }
    type.DefineMethodOverride(body, method);
  }

  // The method's own generic parameters in place of the interface's.
  private static Type Own(Type type, Dictionary<Type, Type> made) {
    if (made.TryGetValue(type, out Type? own))
      return own;
    if (type.IsByRef)
      return Own(type.GetElementType()!, made).MakeByRefType();
    if (type.IsArray)
      return type.GetArrayRank() == 1
        ? Own(type.GetElementType()!, made).MakeArrayType()
        : Own(type.GetElementType()!, made).MakeArrayType(type.GetArrayRank());
    return type.IsGenericType && type.ContainsGenericParameters
      ? type.GetGenericTypeDefinition()
        .MakeGenericType([
          .. type.GetGenericArguments().Select(a => Own(a, made)),
        ])
      : type;
  }
}

/// <summary>What a <see cref="Quiet{T}"/> calls from the types it makes.</summary>
public static class QuietAnswer {
  public static object? Of(object? set, object? argument) =>
    set is Func<object?, object?> of ? of(argument) : set;
}
