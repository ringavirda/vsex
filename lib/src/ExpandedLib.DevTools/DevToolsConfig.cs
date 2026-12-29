using System.ComponentModel;
using ExpandedLib.Config;

namespace ExpandedLib.DevTools;

/// <summary>
/// Settings of the dev tools mod (<c>exlibdev</c>), loaded from the <c>exlibdev</c> section of
/// <c>ModConfig/ex_values.json</c>.
/// </summary>
[ExConfigRegister(
  "ex_values.json",
  "exlibdev",
  MovedKeysFrom = "exlib",
  Manageable = true
)]
[EditorBrowsable(EditorBrowsableState.Never)]
public class DevToolsConfig : IExVersionedConfig {
  /// <summary>Mod version that last wrote this file. Managed by the config store - do not set by hand.</summary>
  public string? ConfigVersion { get; set; }

  /// <summary>Version-driven default resets, for a tunable whose new default must replace a tuned
  /// value too.</summary>
  public static readonly ExConfigMigration[] Migrations = [];

  /// <summary>Whether <c>/exmod record start</c> may begin a recording on this server; off, only
  /// <c>.exmod record</c> (the client half alone) still starts one. Read at <c>start</c>. Off by
  /// default: a world that records sets it in <c>ex_values.json</c>.</summary>
  public bool AllowPlayRecorder { get; set; } = false;
}
