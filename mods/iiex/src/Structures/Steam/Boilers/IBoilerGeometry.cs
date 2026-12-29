using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Steam.Boilers;

/// <summary>Boiler placement and render geometry offsets, resolved by <see cref="BlockBoiler"/> and its concrete leaves.</summary>
public interface IBoilerGeometry {
  JsonObject? FuelOffset { get; }
  JsonObject? ExhaustOutletOffset { get; }
  JsonObject? MainHatchOffset { get; }
  JsonObject? ManHatchOffset { get; }
  JsonObject? SteamConnectorOffset { get; }
  JsonObject? LightSampleOffset { get; }
  JsonObject? ExplosionCenterOffset { get; }
  JsonObject? SafetyValveOffset { get; }
  JsonObject? WaterRendererBox { get; }

  /// <summary>The footprint cell the feedwater couples at; absent means the principal. A cell that
  /// declares a port supplies its own face and <see cref="FeedwaterFace"/> is not read.</summary>
  JsonObject? FeedwaterOffset { get; }

  /// <summary>North-orientation face the feedwater pipe couples to on the principal, as a side word or letter; null falls back to down.</summary>
  string? FeedwaterFace { get; }
}
