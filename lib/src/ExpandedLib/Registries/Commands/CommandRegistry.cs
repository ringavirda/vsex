using System;
using System.Collections.Generic;
using System.Reflection;
using ExpandedLib.FastForwarding;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ExpandedLib.Registries;

/// <summary>
/// Reflection-driven chat-command registration: scans an assembly for <see cref="IExCommand"/>
/// classes carrying <see cref="CommandRegisterAttribute"/> and <see cref="IExSubCommand"/> classes
/// carrying <see cref="SubCommandRegisterAttribute"/>, and builds each one.
/// </summary>
public static class CommandRegistry {
  /// <summary>Registers every attributed <see cref="IExCommand"/> and <see cref="IExSubCommand"/> in <paramref name="asm"/> (default: the calling assembly) whose declared side matches <paramref name="api"/>.</summary>
  public static void RegisterAll(ICoreAPI api, Mod mod, Assembly? asm = null) {
    asm ??= Assembly.GetCallingAssembly();
    string modId = mod.Info.ModID;

    ReflectionScan.ForEachAttributed<CommandRegisterAttribute, IExCommand>(
      api,
      modId,
      asm,
      (attr, command) => {
        if (attr.Side != EnumAppSide.Universal && attr.Side != api.Side)
          return;
        command.Register(api, mod);
      }
    );

    ReflectionScan.ForEachAttributed<
      SubCommandRegisterAttribute,
      IExSubCommand
    >(
      api,
      modId,
      asm,
      (attr, sub) => {
        if (attr.Side != EnumAppSide.Universal && attr.Side != api.Side)
          return;
        Attach(api, mod, sub);
      }
    );
  }

  /// <summary>
  /// Registers <paramref name="sub"/> on its parent. On the server, a sub-command of <c>exmod</c> from a mod
  /// compiled against an exlib older than 0.9.0, whose root asked for <c>controlserver</c>, asks for that
  /// privilege unless it names one of its own.
  /// </summary>
  internal static void Attach(ICoreAPI api, Mod mod, IExSubCommand sub) {
    IChatCommand parent = api.ChatCommands.GetOrCreate(sub.ParentName);
    if (
      api.Side != EnumAppSide.Server
      || sub.ParentName != "exmod"
      || !FastForwardModes.PredatesReplay(sub.GetType())
    ) {
      sub.Register(api, mod, parent);
      return;
    }

    HashSet<string> before = [.. parent.AllSubcommands.Keys];
    sub.Register(api, mod, parent);
    foreach (var (name, command) in parent.AllSubcommands)
      if (!before.Contains(name) && !NamesPrivilege(command))
        command.RequiresPrivilege(Privilege.controlserver);
  }

  // The interface tells only what a caller may do, which a parent's privilege also decides.
  private static bool NamesPrivilege(IChatCommand command) =>
    AccessTools.Field(command.GetType(), "privilege")?.GetValue(command)
    is string;
}
