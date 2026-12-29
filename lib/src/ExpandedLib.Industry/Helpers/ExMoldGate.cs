using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Helpers;

/// <summary>Cross-mod hook for asking whether a tool-mold type is currently disabled by a config
/// gate, without the asker referencing the mod that owns the molds.</summary>
public static class ExMoldGate {
  private static System.Func<AssetLocation?, bool>? _isDisabled;
  private static readonly RegistryOwners _owners = new("ExMoldGate");

  /// <summary>Registers the predicate that decides whether a mold <c>code</c> is config-disabled. One predicate for every
  /// mod, the last one registered; another from another mod logs a Warning.</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static void RegisterIsDisabled(
    System.Func<AssetLocation?, bool> isDisabled
  ) {
    _owners.Take(
      "IsDisabled",
      RegistryOwners.NameOf(Assembly.GetCallingAssembly()),
      Equals(_isDisabled, isDisabled)
    );
    _isDisabled = isDisabled;
  }

  /// <summary>Drops the registered predicate; run when a world starts loading.</summary>
  internal static void ResetForWorld() {
    _isDisabled = null;
    _owners.Clear();
  }

  /// <summary>Whether the tool mold identified by <paramref name="code"/> is currently disabled.</summary>
  public static bool IsToolMoldDisabled(AssetLocation? code) =>
    _isDisabled?.Invoke(code) ?? false;
}
