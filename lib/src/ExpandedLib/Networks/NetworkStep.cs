using Vintagestory.API.Common;

namespace ExpandedLib.Networks;

/// <summary>One step of a <see cref="BlockNetwork"/>, as <see cref="BlockNetwork.OnTick(in NetworkStep)"/> takes it.</summary>
/// <param name="World">The block accessor the step reads and writes through.</param>
/// <param name="Dt">Seconds of server time the step covers.</param>
/// <param name="GameHours">Calendar game hours since this network instance's previous step, 0 or more; 0 on its
/// first step, without a calendar, and when the clock went back. Hours given to a step are not given again,
/// whether or not the step did anything with them.</param>
/// <param name="Manager">The owning graph.</param>
public readonly record struct NetworkStep(
  IBlockAccessor World,
  float Dt,
  double GameHours,
  BlockNetworkModSystem Manager
);
