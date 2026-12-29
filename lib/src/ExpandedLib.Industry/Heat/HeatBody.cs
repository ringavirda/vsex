using System;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Heat;

/// <summary>The temperature of one hot body, a furnace chamber or hearth, and of the air around it. The air
/// starts at 20 C; a body never heated stands at the air's temperature.</summary>
public sealed class HeatBody {
  // Null until the body is first put off the air's temperature.
  private float? _temperature;

  /// <summary>The body's temperature (C); <see cref="Ambient"/> while it was never heated.</summary>
  public float Temperature => _temperature ?? Ambient;

  /// <summary>Temperature of the air around the body (C), as the host last read or set it.</summary>
  public float Ambient { get; set; } = 20f;

  /// <summary>The climate's temperature now at a position.</summary>
  /// <param name="world">World to read; null gives <paramref name="fallback"/>.</param>
  /// <param name="pos">Where to read.</param>
  /// <param name="fallback">Temperature (C) where there is no climate to read.</param>
  /// <returns>The temperature in C.</returns>
  public static float AmbientAt(
    IWorldAccessor? world,
    BlockPos pos,
    float fallback
  ) => Surroundings.Ambient(world?.BlockAccessor, pos, fallback);

  /// <summary>Reads the climate at <paramref name="host"/> into <see cref="Ambient"/>.</summary>
  /// <param name="host">Block entity whose position is read; before it is initialized it reads
  /// <paramref name="fallback"/>.</param>
  /// <param name="fallback">Temperature (C) where there is no climate to read.</param>
  /// <returns>The new <see cref="Ambient"/>.</returns>
  public float ReadAmbient(BlockEntity host, float fallback) =>
    Ambient = AmbientAt(host.Api?.World, host.Pos, fallback);

  /// <summary>Moves the temperature toward <paramref name="target"/> without passing it: up at
  /// <paramref name="heatPerHour"/>, or down at <paramref name="coolPerHour"/> as <see cref="HeatCooling.Cool"/>
  /// does.</summary>
  /// <param name="target">Temperature the body is driven to (C).</param>
  /// <param name="heatPerHour">Rise (C per hour of <paramref name="hours"/>).</param>
  /// <param name="coolPerHour">Fall (C per hour of <paramref name="hours"/>); 0 or less cools nothing.</param>
  /// <param name="hours">Span, in the unit the two rates are per; 0 or more.</param>
  public void Chase(
    float target,
    float heatPerHour,
    float coolPerHour,
    float hours
  ) {
    if (Temperature < target)
      Set(Math.Min(Temperature + heatPerHour * hours, target));
    else if (Temperature > target)
      Set(HeatCooling.Cool(Temperature, target, coolPerHour, hours));
  }

  /// <summary>Cools toward <see cref="Ambient"/> with no heat coming in. A body under <see cref="Ambient"/> is
  /// raised to it.</summary>
  /// <param name="coolPerHour">Fall (C per game hour); 0 or less cools nothing.</param>
  /// <param name="hours">Elapsed game hours; 0 or less cools nothing.</param>
  public void Cool(float coolPerHour, float hours) =>
    Set(
      Math.Max(
        Ambient,
        HeatCooling.Cool(Temperature, Ambient, coolPerHour, hours)
      )
    );

  /// <summary>Puts the body at <paramref name="value"/> (C). A body never heated that is put at
  /// <see cref="Ambient"/> stays never heated and goes on following it.</summary>
  public void Set(float value) {
    if (_temperature != null || value != Ambient)
      _temperature = value;
  }

  /// <summary>Makes the body one never heated: it stands at <see cref="Ambient"/> and follows it.</summary>
  public void Reset() => _temperature = null;

  /// <summary>Lifts the body to <paramref name="value"/> (C), as ignition does; a hotter one is left as it
  /// stands.</summary>
  public void Raise(float value) => Set(Math.Max(Temperature, value));

  /// <summary>Declares the temperature as one float under <paramref name="key"/>. A body never heated writes no
  /// key, and a tree without the key reads as never heated. <see cref="Ambient"/> is not saved.</summary>
  /// <param name="state">The host's declared state.</param>
  /// <param name="key">Tree key the host saves the temperature under.</param>
  public void Declare(ExBlockState state, string key) =>
    state.Tree(
      key,
      tree => {
        if (_temperature is { } temperature)
          tree.SetFloat(key, temperature);
      },
      (tree, _) => _temperature = tree.TryGetFloat(key)
    );
}
