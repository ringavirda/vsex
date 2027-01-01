using ExpandedLib.Industry.Pipes;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace SteelmakingExpanded.BlockStructures.Engine;

/// <summary>What keeps a blower's air out of its pipe run. Saved and synced as its number.</summary>
public enum BlowerStop {
  None = 0,
  Steam = 1,
  Water = 2,

  /// <summary>The run stands at the highest pressure the blower reaches.</summary>
  Full = 3,
}

/// <summary>The pipe run at a blower's outlet, by the rules both blowers keep.</summary>
public static class BlowerLine {
  /// <summary>Pushes air into <paramref name="net"/> unless it holds steam or water.</summary>
  /// <param name="net">The run at the blower's outlet.</param>
  /// <param name="litres">Litres of air offered.</param>
  /// <param name="temperature">Temperature of the air, deg C.</param>
  /// <param name="maxPressure">The highest pressure the blower raises the run to, absolute atm.</param>
  /// <param name="accessor">The world the run's pipes are in.</param>
  /// <param name="stop">What kept the air out; <see cref="BlowerStop.None"/> when any went in, and on a
  /// run with an open end.</param>
  /// <returns>Litres the run took.</returns>
  public static float Blow(
    PipeNetwork net,
    float litres,
    float temperature,
    float maxPressure,
    IBlockAccessor accessor,
    out BlowerStop stop
  ) {
    stop = net.State switch {
      { Volume: > 0f, IsLiquid: true } => BlowerStop.Water,
      { Volume: > 0f, MediumType: "Steam" } => BlowerStop.Steam,
      _ => BlowerStop.None,
    };
    if (stop != BlowerStop.None)
      return 0f;

    float taken = net.ProduceGasMeasured(
      litres,
      temperature,
      "Air",
      accessor,
      maxOutputPressure: maxPressure
    );
    if (taken <= 0f && net.State is { IsLeaking: false })
      stop = BlowerStop.Full;
    return taken;
  }

  /// <summary>The look-at line for <paramref name="stop"/>, or null for
  /// <see cref="BlowerStop.None"/>.</summary>
  public static string? Info(BlowerStop stop) =>
    stop switch {
      BlowerStop.Steam => Lang.Get("smex:blower-info-steam"),
      BlowerStop.Water => Lang.Get("smex:blower-info-water"),
      BlowerStop.Full => Lang.Get("smex:blower-info-full"),
      _ => null,
    };
}
